using System.Text.Json;

namespace DocAssistant.Services;

/// <summary>
/// Append-only JSON Lines log of every answer and hand-off (logs/answers.jsonl).
/// Easy to open in Excel, load into a database or audit later.
/// </summary>
public class AnswerLog
{
    private readonly string _path;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public AnswerLog(IWebHostEnvironment env)
    {
        var folder = Path.Combine(env.ContentRootPath, "logs");
        Directory.CreateDirectory(folder);
        _path = Path.Combine(folder, "answers.jsonl");
    }

    public async Task WriteAsync(LogEntry entry)
    {
        var line = JsonSerializer.Serialize(entry, Json) + Environment.NewLine;
        await _lock.WaitAsync();
        try { await File.AppendAllTextAsync(_path, line); }
        finally { _lock.Release(); }
    }

    public async Task<List<LogEntry>> ReadRecentAsync(int count)
    {
        if (!File.Exists(_path)) return new();

        await _lock.WaitAsync();
        string[] lines;
        try { lines = await File.ReadAllLinesAsync(_path); }
        finally { _lock.Release(); }

        return lines.Where(l => !string.IsNullOrWhiteSpace(l))
            .TakeLast(count)
            .Reverse()
            .Select(l => JsonSerializer.Deserialize<LogEntry>(l, Json))
            .Where(e => e is not null)
            .Select(e => e!)
            .ToList();
    }
}
