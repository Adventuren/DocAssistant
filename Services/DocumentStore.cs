using System.Text;
using System.Text.RegularExpressions;

namespace DocAssistant.Services;

/// <summary>
/// Loads Markdown/text documents, splits them into section-sized chunks and
/// ranks chunks for a question with BM25 (a classic keyword relevance score).
/// No external services or vector database needed.
/// </summary>
public partial class DocumentStore
{
    private readonly List<DocumentChunk> _chunks = new();
    private readonly List<Dictionary<string, int>> _termFreqs = new();
    private readonly Dictionary<string, int> _docFreq = new();
    private double _avgLength;

    private const double K1 = 1.5;
    private const double B = 0.75;

    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "a","an","the","and","or","but","if","of","to","in","on","for","with","at","by","from",
        "is","are","was","were","be","been","it","its","this","that","these","those","i","you",
        "we","our","your","my","me","do","does","did","can","could","will","would","should",
        "what","when","where","how","who","which","there","as","so","not","no","yes","any",
        "have","has","had","about","into","than","then","them","they","their","get","am"
    };

    public int ChunkCount => _chunks.Count;
    public IReadOnlyList<string> DocumentNames => _chunks.Select(c => c.Document).Distinct().ToList();

    public DocumentStore(IWebHostEnvironment env, ILogger<DocumentStore> logger)
    {
        var folder = Path.Combine(env.ContentRootPath, "Documents");
        if (!Directory.Exists(folder))
        {
            logger.LogWarning("Documents folder not found at {Folder}", folder);
            return;
        }

        foreach (var file in Directory.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories)
                     .Where(f => f.EndsWith(".md", StringComparison.OrdinalIgnoreCase)
                              || f.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                     .OrderBy(f => f))
        {
            AddDocument(Path.GetFileNameWithoutExtension(file), File.ReadAllText(file));
        }

        BuildIndex();
        logger.LogInformation("Loaded {Chunks} chunks from {Docs} documents", _chunks.Count, DocumentNames.Count);
    }

    // Splits on Markdown headings so each chunk keeps its section title for citations.
    private void AddDocument(string name, string content)
    {
        var title = name;
        var section = "General";
        var buffer = new StringBuilder();

        void Flush()
        {
            var text = buffer.ToString().Trim();
            if (text.Length > 0)
                _chunks.Add(new DocumentChunk(_chunks.Count, title, section, text));
            buffer.Clear();
        }

        foreach (var rawLine in content.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');
            if (line.StartsWith("# "))
            {
                Flush();
                title = line[2..].Trim();
            }
            else if (line.StartsWith("## ") || line.StartsWith("### "))
            {
                Flush();
                section = line.TrimStart('#').Trim();
            }
            else
            {
                buffer.AppendLine(line);
            }
        }
        Flush();
    }

    private void BuildIndex()
    {
        foreach (var chunk in _chunks)
        {
            // Index the section title too, it carries a lot of meaning.
            var tf = new Dictionary<string, int>();
            foreach (var term in Tokenize($"{chunk.Section} {chunk.Section} {chunk.Text}"))
                tf[term] = tf.GetValueOrDefault(term) + 1;

            _termFreqs.Add(tf);
            foreach (var term in tf.Keys)
                _docFreq[term] = _docFreq.GetValueOrDefault(term) + 1;
        }
        _avgLength = _termFreqs.Count == 0 ? 0 : _termFreqs.Average(t => t.Values.Sum());
    }

    public List<ScoredChunk> Search(string query, int top = 4)
    {
        var terms = Tokenize(query).Distinct().ToList();
        if (terms.Count == 0 || _chunks.Count == 0) return new();

        var n = _chunks.Count;
        var results = new List<ScoredChunk>();

        for (var i = 0; i < n; i++)
        {
            var tf = _termFreqs[i];
            var length = tf.Values.Sum();
            double score = 0;

            foreach (var term in terms)
            {
                if (!tf.TryGetValue(term, out var f)) continue;
                var df = _docFreq[term];
                var idf = Math.Log(1 + (n - df + 0.5) / (df + 0.5));
                score += idf * (f * (K1 + 1)) / (f + K1 * (1 - B + B * length / _avgLength));
            }

            if (score > 0) results.Add(new ScoredChunk(_chunks[i], score));
        }

        return results.OrderByDescending(r => r.Score).Take(top).ToList();
    }

    public static IEnumerable<string> Tokenize(string text) =>
        WordRegex().Matches(text.ToLowerInvariant())
            .Select(m => Stem(m.Value))
            .Where(t => t.Length > 1 && !StopWords.Contains(t));

    // Very light stemming so "refunds"/"refund" and "cancelled"/"cancel" match.
    private static string Stem(string w)
    {
        if (w.Length > 5 && w.EndsWith("ing")) return w[..^3];
        if (w.Length > 4 && w.EndsWith("led")) return w[..^3];
        if (w.Length > 4 && w.EndsWith("ed")) return w[..^2];
        if (w.Length > 4 && w.EndsWith("ies")) return w[..^3] + "y";
        if (w.Length > 3 && w.EndsWith('s') && !w.EndsWith("ss")) return w[..^1];
        return w;
    }

    [GeneratedRegex(@"[a-z0-9]+")]
    private static partial Regex WordRegex();
}
