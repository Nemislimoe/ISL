using System.Net;
using System.Net.Mail;
using ISL.Application.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace ISL.Infrastructure.Email;

public class SmtpEmailSender(IConfiguration configuration, ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public async Task SendAsync(string toEmail, string subject, string body, CancellationToken ct = default)
    {
        var username = configuration["Email:Username"]!;
        var password = configuration["Email:Password"]!;

        using var client = new SmtpClient("smtp.gmail.com", 587)
        {
            EnableSsl = true,
            Credentials = new NetworkCredential(username, password)
        };

        using var message = new MailMessage(new MailAddress(username, "ISL"), new MailAddress(toEmail))
        {
            Subject = subject,
            Body = body
        };

        try
        {
            await client.SendMailAsync(message, ct);
        }
        catch (SmtpException ex)
        {
            logger.LogError(ex, "Не вдалося надіслати лист.");
        }
    }
}