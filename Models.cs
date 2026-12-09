namespace DocAssistant;

public record AskRequest(string Question, string? Email);

public record SourceRef(string Document, string Section);

public record AskResponse(string Answer, List<SourceRef> Sources, bool HandedOff, string Mode);

public record DocumentChunk(int Id, string Document, string Section, string Text);

public record ScoredChunk(DocumentChunk Chunk, double Score);

public record LogEntry(
    DateTime TimestampUtc,
    string Question,
    string Answer,
    List<SourceRef> Sources,
    bool HandedOff,
    string? HandoffReason,
    string? CustomerEmail,
    string Mode,
    long LatencyMs);
