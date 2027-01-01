using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PCI.Application.Interfaces;

namespace PCI.Infrastructure.Services;

public class SmtpOptions
{
    public const string SectionName = "Smtp";
    public bool Enabled { get; set; }
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 587;
    public bool EnableSsl { get; set; } = true;
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string FromAddress { get; set; } = "noreply@pci.local";
    public string FromName { get; set; } = "Project Compliance Intelligence";
    public string? PickupDirectory { get; set; }
}

public class SmtpEmailSender : IEmailSender
{
    private readonly SmtpOptions _options;
    private readonly ILogger<SmtpEmailSender> _logger;

    public SmtpEmailSender(IOptions<SmtpOptions> options, ILogger<SmtpEmailSender> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(message.ToEmail))
            return;

        var hasPickup = !string.IsNullOrWhiteSpace(_options.PickupDirectory);
        if (!_options.Enabled && !hasPickup)
        {
            _logger.LogInformation(
                "SMTP disabled; skipping outbound email to {Recipient} with subject '{Subject}'.",
                message.ToEmail,
                message.Subject);
            return;
        }

        using var mail = new MailMessage
        {
            From = new MailAddress(_options.FromAddress, _options.FromName),
            Subject = message.Subject,
            Body = string.IsNullOrWhiteSpace(message.HtmlBody) ? message.PlainTextBody : message.HtmlBody,
            IsBodyHtml = !string.IsNullOrWhiteSpace(message.HtmlBody)
        };
        mail.To.Add(new MailAddress(message.ToEmail, string.IsNullOrWhiteSpace(message.ToName) ? message.ToEmail : message.ToName));

        using var client = new SmtpClient();
        if (hasPickup)
        {
            var dir = Path.GetFullPath(_options.PickupDirectory!);
            Directory.CreateDirectory(dir);
            client.DeliveryMethod = SmtpDeliveryMethod.SpecifiedPickupDirectory;
            client.PickupDirectoryLocation = dir;
        }
        else
        {
            client.DeliveryMethod = SmtpDeliveryMethod.Network;
            client.Host = _options.Host;
            client.Port = _options.Port;
            client.EnableSsl = _options.EnableSsl;
            if (!string.IsNullOrWhiteSpace(_options.Username))
            {
                client.Credentials = new NetworkCredential(_options.Username, _options.Password ?? string.Empty);
            }
        }

        await client.SendMailAsync(mail, cancellationToken);
        _logger.LogInformation("Email sent to {Recipient} with subject '{Subject}'.", message.ToEmail, message.Subject);
    }
}
