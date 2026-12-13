using Restaurant.Domain.Enums;

namespace Restaurant.Domain.Entities;

public class Paiement
{
    public int Id { get; set; }
    public int CommandeId { get; set; }
    public decimal Montant { get; set; }
    public DateTime DatePaiement { get; set; } = DateTime.UtcNow;
    public MoyenPaiement MoyenPaiement { get; set; }
    public StatutPaiement Statut { get; set; } = StatutPaiement.EnAttente;

    public Commande Commande { get; set; } = null!;
}
