using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DocAssistant.Services;

/// <summary>
/// Retrieval-augmented answering:
/// 1. find the most relevant document sections (BM25),
/// 2. if nothing relevant is found, hand off to a person,
/// 3. otherwise ask the LLM to answer ONLY from those sections and cite them,
///    or reply HANDOFF when the sources don't cover the question.
/// Without an API key it runs in demo mode and returns the best matching section.
/// </summary>
public partial class AnswerService
{
    private readonly DocumentStore _store;
    private readonly HandoffService _handoff;
    private readonly AnswerLog _log;
    private readonly HttpClient _http;
    private readonly ILogger<AnswerService> _logger;

    private readonly string? _apiKey;
    private readonly string _model;
    private readonly string _endpoint;
    private readonly double _minScore;

    private const string HandoffToken = "HANDOFF";

    public AnswerService(DocumentStore store, HandoffService handoff, AnswerLog log,
        HttpClient http, IConfiguration config, ILogger<AnswerService> logger)
    {
        _store = store;
        _handoff = handoff;
        _log = log;
        _http = http;
        _logger = logger;

        _apiKey = config["OpenAI:ApiKey"];
        _model = config["OpenAI:Model"] ?? "gpt-4o-mini";
        _endpoint = config["OpenAI:Endpoint"] ?? "https://api.openai.com/v1/chat/completions";
        _minScore = config.GetValue("Retrieval:MinScore", 1.5);
        _http.Timeout = TimeSpan.FromSeconds(30);
    }

    private bool AiEnabled => !string.IsNullOrWhiteSpace(_apiKey);

    public async Task<AskResponse> AskAsync(AskRequest request, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var question = request.Question.Trim();
        var mode = AiEnabled ? "ai" : "demo";

        var hits = _store.Search(question);
        AskResponse response;
        string? handoffReason = null;

        if (hits.Count == 0 || hits[0].Score < _minScore)
        {
            handoffReason = "No relevant document section found";
        }

        if (handoffReason is null)
        {
            try
            {
                response = AiEnabled
                    ? await AnswerWithAiAsync(question, hits, ct)
                    : AnswerWithDemo(hits);

                if (response.HandedOff) handoffReason = "Model judged the sources insufficient";
            }
            catch (Exception ex)
            {
                // Never guess when the AI call fails: route to a person instead.
                _logger.LogError(ex, "AI call failed");
                handoffReason = "AI service error";
                response = null!;
            }
        }
        else
        {
            response = null!;
        }

        if (handoffReason is not null)
        {
            await _handoff.SendAsync(question, request.Email, handoffReason, ct);
            response = new AskResponse(
                "I'm not certain about this one, so I've passed your question to a member of our team. "
                + (string.IsNullOrWhiteSpace(request.Email)
                    ? "Add your email next time if you'd like a direct reply."
                    : $"They'll reply to {request.Email}."),
                new List<SourceRef>(), true, mode);
        }

        sw.Stop();
        await _log.WriteAsync(new LogEntry(DateTime.UtcNow, question, response.Answer, response.Sources,
            response.HandedOff, handoffReason, request.Email, mode, sw.ElapsedMilliseconds));

        return response;
    }

    private async Task<AskResponse> AnswerWithAiAsync(string question, List<ScoredChunk> hits, CancellationToken ct)
    {
        var sources = new StringBuilder();
        for (var i = 0; i < hits.Count; i++)
        {
            var c = hits[i].Chunk;
            sources.AppendLine($"[S{i + 1}] {c.Document} - {c.Section}");
            sources.AppendLine(c.Text);
            sources.AppendLine();
        }

        var system = $"""
            You are a support assistant. Answer the user's question using ONLY the sources provided.
            Rules:
            - Cite every fact with its source tag, e.g. [S1] or [S2].
            - Keep the answer short and clear (1-4 sentences).
            - If the sources do not clearly answer the question, or the question is out of scope,
              reply with exactly: {HandoffToken}
            - Never invent policies, numbers or dates.
            """;

        var user = $"SOURCES:\n{sources}\nQUESTION: {question}";

        var payload = new
        {
            model = _model,
            temperature = 0.0,
            messages = new object[]
            {
                new { role = "system", content = system },
                new { role = "user", content = user }
            }
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, _endpoint)
        {
            Content = JsonContent.Create(payload)
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);

        using var res = await _http.SendAsync(req, ct);
        res.EnsureSuccessStatusCode();

        using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        var answer = doc.RootElement.GetProperty("choices")[0]
            .GetProperty("message").GetProperty("content").GetString()?.Trim() ?? "";

        if (answer.Length == 0 || answer.Contains(HandoffToken, StringComparison.Ordinal))
            return new AskResponse("", new List<SourceRef>(), true, "ai");

        // Keep only the sources the model actually cited.
        var cited = CitationRegex().Matches(answer)
            .Select(m => int.Parse(m.Groups[1].Value) - 1)
            .Where(i => i >= 0 && i < hits.Count)
            .Distinct()
            .Select(i => new SourceRef(hits[i].Chunk.Document, hits[i].Chunk.Section))
            .ToList();

        // An answer without a valid citation is treated as uncertain.
        if (cited.Count == 0)
            return new AskResponse("", new List<SourceRef>(), true, "ai");

        return new AskResponse(answer, cited, false, "ai");
    }

    private static AskResponse AnswerWithDemo(List<ScoredChunk> hits)
    {
        var best = hits[0].Chunk;
        var text = best.Text.Length > 400 ? best.Text[..400].TrimEnd() + "…" : best.Text;
        return new AskResponse(
            $"(Demo mode, no AI key set) The most relevant section says:\n\n{text} [S1]",
            new List<SourceRef> { new(best.Document, best.Section) },
            false, "demo");
    }

    [GeneratedRegex(@"\[S(\d+)\]")]
    private static partial Regex CitationRegex();
}
