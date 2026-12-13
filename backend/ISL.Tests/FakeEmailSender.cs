using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using ISL.Application.Abstractions;

namespace ISL.Tests;

public class FakeEmailSender : IEmailSender
{
    private readonly ConcurrentDictionary<string, string> _lastCodes = new();

    public Task SendAsync(string toEmail, string subject, string body, CancellationToken ct = default)
    {
        var match = Regex.Match(body, @"\d{6}");
        if (match.Success)
            _lastCodes[toEmail] = match.Value;

        return Task.CompletedTask;
    }

    public string? GetLastCode(string email) =>
        _lastCodes.TryGetValue(email, out var code) ? code : null;
}