namespace Restaurant.Domain.Entities;

public class TableRestaurant
{
    public int Id { get; set; }
    public string Numero { get; set; } = string.Empty;
    public int Capacite { get; set; }
    public bool EstActive { get; set; } = true;
    public string? Zone { get; set; }
    public string? Description { get; set; }

    public ICollection<Reservation> Reservations { get; set; } = new List<Reservation>();
}
