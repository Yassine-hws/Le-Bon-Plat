using Microsoft.AspNetCore.Identity;

namespace Restaurant.Infrastructure.Identity;

public class ApplicationUser : IdentityUser
{
    public string Nom { get; set; } = string.Empty;
    public string Prenom { get; set; } = string.Empty;
    public bool EstActif { get; set; } = true;
    /// <summary>True après création/réinitialisation par un admin : l'utilisateur doit définir son propre mot de passe au premier accès web.</summary>
    public bool MustChangePassword { get; set; }
    public DateTime DateCreation { get; set; } = DateTime.UtcNow;
}
