namespace Restaurant.Application.Interfaces;

public interface IEmailService
{
    Task EnvoyerAsync(string destinataire, string sujet, string corpsHtml, CancellationToken ct = default);
}
