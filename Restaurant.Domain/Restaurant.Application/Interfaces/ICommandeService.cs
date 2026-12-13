using Restaurant.Domain.Entities;
using Restaurant.Domain.Enums;

namespace Restaurant.Application.Interfaces;

public interface ICommandeService
{
    Task<Commande> CreerCommandeAsync(Commande commande, IReadOnlyList<CommandeLigneInput> lignes, CancellationToken ct = default);
    Task<Commande> ModifierCommandeAsync(int commandeId, int? reservationId, IReadOnlyList<CommandeLigneInput> lignes, CancellationToken ct = default);
    Task<Commande> ChangerStatutAsync(int commandeId, StatutCommande nouveauStatut, CancellationToken ct = default);
    Task<Commande?> GetDetailsAsync(int commandeId, CancellationToken ct = default);
}

public sealed class CommandeLigneInput
{
    public int PlatId { get; set; }
    public int Quantite { get; set; }
}
