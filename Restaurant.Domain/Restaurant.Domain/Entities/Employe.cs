namespace Restaurant.Domain.Entities;

public class Employe
{
    public int Id { get; set; }
    public string? IdentityUserId { get; set; }
    public string Nom { get; set; } = string.Empty;
    public string Prenom { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? Telephone { get; set; }
    public string Poste { get; set; } = string.Empty;
    public DateTime DateEmbauche { get; set; } = DateTime.UtcNow;
    public bool EstActif { get; set; } = true;
}
