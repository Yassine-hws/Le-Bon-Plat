using Restaurant.Domain.Enums;

namespace Restaurant.Domain.Entities;

public class Commande
{
    public int Id { get; set; }
    public int? ReservationId { get; set; }
    public DateTime DateCommande { get; set; } = DateTime.UtcNow;
    public StatutCommande Statut { get; set; } = StatutCommande.EnCours;
    public decimal Total { get; set; }

    public Reservation? Reservation { get; set; }
    public ICollection<DetailCommande> Details { get; set; } = new List<DetailCommande>();
    public ICollection<Paiement> Paiements { get; set; } = new List<Paiement>();
}
