using System.Net;
using System.Net.Mail;
using ISL.Application.Abstractions;
using Microsoft.Extensions.Configuration;

namespace ISL.Infrastructure.Email;

public class SmtpEmailSender(IConfiguration configuration) : IEmailSender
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

        await client.SendMailAsync(message, ct);
    }
}