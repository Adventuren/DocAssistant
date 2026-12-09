using DocAssistant;
using DocAssistant.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<DocumentStore>();
builder.Services.AddSingleton<AnswerLog>();
builder.Services.AddSingleton<HandoffService>();
builder.Services.AddHttpClient<AnswerService>();

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

// Ask a question: { "question": "...", "email": "optional@example.com" }
app.MapPost("/api/ask", async (AskRequest request, AnswerService answers, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.Question))
        return Results.BadRequest(new { error = "Question is required." });
    if (request.Question.Length > 1000)
        return Results.BadRequest(new { error = "Question is too long." });

    return Results.Ok(await answers.AskAsync(request, ct));
});

// Recent answers and hand-offs, for the log page.
app.MapGet("/api/logs", async (AnswerLog log, int? count) =>
    Results.Ok(await log.ReadRecentAsync(Math.Clamp(count ?? 50, 1, 500))));

app.MapGet("/api/info", (DocumentStore store) =>
    Results.Ok(new { documents = store.DocumentNames, chunks = store.ChunkCount }));

app.Run();
