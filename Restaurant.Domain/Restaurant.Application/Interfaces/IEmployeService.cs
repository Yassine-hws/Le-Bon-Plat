using Restaurant.Domain.Entities;

namespace Restaurant.Application.Interfaces;

public interface IEmployeService
{
    Task<Employe> CreerEmployeAsync(Employe employe, bool creerCompte, string? motDePasseInitial, string adminUserId, CancellationToken ct = default);
    Task<Employe> ModifierEmployeAsync(Employe employe, string adminUserId, CancellationToken ct = default);
    Task<Employe> SetActifAsync(int employeId, bool actif, string adminUserId, CancellationToken ct = default);
    Task<Employe> AssocierCompteExistantAsync(int employeId, string emailCompte, string adminUserId, CancellationToken ct = default);
    Task ReinitialiserMotDePasseAsync(int employeId, string nouveauMotDePasse, string adminUserId, CancellationToken ct = default);
    Task<EmployeCompteInfo?> GetCompteInfoAsync(int employeId, CancellationToken ct = default);
}

public sealed class EmployeCompteInfo
{
    public int EmployeId { get; set; }
    public string? IdentityUserId { get; set; }
    public string? Email { get; set; }
    public string? UserName { get; set; }
    public bool CompteExiste { get; set; }
    public bool CompteActif { get; set; }
    public IList<string> Roles { get; set; } = new List<string>();
}
