using Restaurant.Domain.Entities;

namespace Restaurant.FrontOffice.ViewModels;

/// <summary>
/// Vue « Mon compte » en lecture seule : identité Identity de l'utilisateur,
/// téléphone du Client lié (si disponible) et nombre réel de réservations.
/// Il n'existe pas de fonctionnalité de modification du profil dans l'application :
/// cette page ne présente que des informations existantes, sans backend fictif.
/// </summary>
public class MonCompteViewModel
{
    public string Nom { get; set; } = string.Empty;
    public string Prenom { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? Telephone { get; set; }
    public bool MustChangePassword { get; set; }
    public int NombreReservations { get; set; }
    public IEnumerable<string> Roles { get; set; } = Array.Empty<string>();

    /// <summary>Messages envoyés depuis le formulaire de contact avec l'email du compte (les plus récents d'abord).</summary>
    public List<MessageContact> MessagesEnvoyes { get; set; } = new();
}
