using Restaurant.Domain.Entities;
using Restaurant.Domain.Enums;

namespace Restaurant.Application.Interfaces;

public interface IPaiementService
{
    Task<Paiement> CreerPaiementAsync(Paiement paiement, CancellationToken ct = default);
    Task<Paiement> ModifierPaiementAsync(Paiement paiement, CancellationToken ct = default);
    Task<Paiement> AnnulerPaiementAsync(int paiementId, CancellationToken ct = default);
    Task<Paiement?> GetDetailsAsync(int paiementId, CancellationToken ct = default);
    Task<CommandeSolde> GetSoldeCommandeAsync(int commandeId, CancellationToken ct = default);
}

public sealed class CommandeSolde
{
    public int CommandeId { get; set; }
    public string NumeroCommande { get; set; } = string.Empty;
    public string ClientNom { get; set; } = string.Empty;
    public DateTime DateCommande { get; set; }
    public decimal TotalCommande { get; set; }
    public decimal TotalPaye { get; set; }
    public decimal MontantRestant { get; set; }
    public bool EstSoldee => MontantRestant <= 0;
}
