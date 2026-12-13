namespace Restaurant.Domain.Entities;

/// <summary>
/// Message envoyé depuis le formulaire de contact public du site.
/// Persisté en base puis consultable dans la boîte de réception
/// du back-office (module Contact).
/// </summary>
public class MessageContact
{
    public int Id { get; set; }
    public string Nom { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? Telephone { get; set; }
    public string Sujet { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public DateTime DateReception { get; set; } = DateTime.Now;
    public bool EstLu { get; set; }

    /// <summary>Réponse rédigée par le restaurant depuis le back-office, visible par le client dans son compte.</summary>
    public string? Reponse { get; set; }
    public DateTime? DateReponse { get; set; }
}
