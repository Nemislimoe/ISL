using ISL.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace ISL.Infrastructure.Email;

public class ConsoleEmailSender(ILogger<ConsoleEmailSender> logger) : IEmailSender
{
    public Task SendAsync(string toEmail, string subject, string body, CancellationToken ct = default)
    {
        logger.LogInformation(
            "DEV EMAIL to {To} | Subject: {Subject} | Body: {Body}",
            toEmail, subject, body);

        return Task.CompletedTask;
    }
}