using System.Net;
using System.Net.Mail;

namespace DocAssistant.Services;

/// <summary>
/// Sends uncertain or out-of-scope questions to a person by email.
/// If SMTP isn't configured (e.g. local demo), the hand-off is only logged.
/// </summary>
public class HandoffService
{
    private readonly IConfiguration _config;
    private readonly ILogger<HandoffService> _logger;

    public HandoffService(IConfiguration config, ILogger<HandoffService> logger)
    {
        _config = config;
        _logger = logger;
    }

    public async Task SendAsync(string question, string? customerEmail, string reason, CancellationToken ct)
    {
        var host = _config["Smtp:Host"];
        var to = _config["Handoff:ToEmail"];

        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(to))
        {
            _logger.LogInformation("Hand-off (email not configured): {Question} | reason: {Reason}", question, reason);
            return;
        }

        var body = $"""
            A customer question needs a person.

            Question: {question}
            Customer email: {(string.IsNullOrWhiteSpace(customerEmail) ? "(not provided)" : customerEmail)}
            Reason: {reason}
            Time (UTC): {DateTime.UtcNow:yyyy-MM-dd HH:mm}
            """;

        var from = _config["Smtp:From"] ?? to;
        using var message = new MailMessage(from, to, "Assistant hand-off: question needs a person", body);
        if (!string.IsNullOrWhiteSpace(customerEmail) && MailAddress.TryCreate(customerEmail, out var reply))
            message.ReplyToList.Add(reply);

        using var client = new SmtpClient(host, _config.GetValue("Smtp:Port", 587))
        {
            EnableSsl = _config.GetValue("Smtp:EnableSsl", true),
            Credentials = new NetworkCredential(_config["Smtp:User"], _config["Smtp:Password"])
        };

        try
        {
            await client.SendMailAsync(message, ct);
        }
        catch (Exception ex)
        {
            // A failed email must not break the chat; the log still records the hand-off.
            _logger.LogError(ex, "Failed to send hand-off email");
        }
    }
}
