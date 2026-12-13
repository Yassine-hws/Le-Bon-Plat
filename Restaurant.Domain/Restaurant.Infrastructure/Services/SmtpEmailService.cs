using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Restaurant.Application.Interfaces;
using System.Net;
using System.Net.Mail;

namespace Restaurant.Infrastructure.Services;

public class SmtpEmailService : IEmailService
{
    private readonly IConfiguration _config;
    private readonly ILogger<SmtpEmailService> _logger;

    public SmtpEmailService(IConfiguration config, ILogger<SmtpEmailService> logger)
    {
        _config = config;
        _logger = logger;
    }

    public async Task EnvoyerAsync(string destinataire, string sujet, string corpsHtml, CancellationToken ct = default)
    {
        var host = _config["Smtp:Host"];
        if (string.IsNullOrWhiteSpace(host))
        {
            _logger.LogInformation("SMTP non configuré. Email non envoyé à {Destinataire}. Sujet: {Sujet}", destinataire, sujet);
            return;
        }

        var port = int.TryParse(_config["Smtp:Port"], out var p) ? p : 587;
        var user = _config["Smtp:User"];
        var password = _config["Smtp:Password"];
        var from = _config["Smtp:From"] ?? "noreply@restaurant.local";
        var enableSsl = bool.TryParse(_config["Smtp:EnableSsl"], out var ssl) ? ssl : true;

        using var client = new SmtpClient(host, port)
        {
            EnableSsl = enableSsl,
            Credentials = string.IsNullOrWhiteSpace(user) ? CredentialCache.DefaultNetworkCredentials : new NetworkCredential(user, password)
        };

        using var message = new MailMessage(from, destinataire, sujet, corpsHtml) { IsBodyHtml = true };
        await client.SendMailAsync(message, ct);
        _logger.LogInformation("Email envoyé à {Destinataire} ({Sujet})", destinataire, sujet);
    }
}
