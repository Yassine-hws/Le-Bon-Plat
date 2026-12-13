using Restaurant.Domain.Enums;

namespace Restaurant.Domain.Entities;

public class Reservation
{
    public int Id { get; set; }
    public int ClientId { get; set; }
    public int TableRestaurantId { get; set; }
    public DateTime DateReservation { get; set; }
    public TimeSpan HeureDebut { get; set; }
    public TimeSpan HeureFin { get; set; }
    public int NombrePersonnes { get; set; }
    public StatutReservation Statut { get; set; } = StatutReservation.EnAttente;
    public string CodeVerification { get; set; } = string.Empty;
    public DateTime DateCreation { get; set; } = DateTime.UtcNow;
    public string? Notes { get; set; }

    public Client Client { get; set; } = null!;
    public TableRestaurant TableRestaurant { get; set; } = null!;
    public ICollection<Commande> Commandes { get; set; } = new List<Commande>();
}
