using System.Net;
using System.Net.Mail;

namespace SimpleMarketplace.Services;

public sealed class ConfirmationEmailSender(IConfiguration configuration)
{
    public async Task SendAsync(string recipient, string confirmationUrl, CancellationToken cancellationToken = default)
    {
        var host = configuration["Email:SmtpHost"];
        var from = configuration["Email:From"];
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(from))
            throw new InvalidOperationException("Email confirmation delivery is not configured. Set Email:SmtpHost and Email:From.");

        using var message = new MailMessage(from, recipient)
        {
            Subject = "Confirm your SimpleMarketplace email",
            IsBodyHtml = true,
            Body = $"<p>Confirm your SimpleMarketplace account by opening this link:</p><p><a href=\"{System.Net.WebUtility.HtmlEncode(confirmationUrl)}\">Confirm email</a></p>"
        };
        using var client = new SmtpClient(host, configuration.GetValue("Email:SmtpPort", 587))
        {
            EnableSsl = configuration.GetValue("Email:EnableSsl", true),
            DeliveryMethod = SmtpDeliveryMethod.Network
        };
        var username = configuration["Email:Username"];
        var password = configuration["Email:Password"];
        if (!string.IsNullOrWhiteSpace(username)) client.Credentials = new NetworkCredential(username, password);
        await client.SendMailAsync(message, cancellationToken);
    }
}
