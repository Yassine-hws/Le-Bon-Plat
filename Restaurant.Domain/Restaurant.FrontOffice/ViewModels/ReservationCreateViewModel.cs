using System.ComponentModel.DataAnnotations;
using Restaurant.Domain.Entities;

namespace Restaurant.FrontOffice.ViewModels;

public class ReservationCreateViewModel
{
    [Required(ErrorMessage = "La date est obligatoire.")]
    [DataType(DataType.Date)]
    public DateTime DateReservation { get; set; } = DateTime.Today.AddDays(1);

    [Required(ErrorMessage = "L'heure est obligatoire.")]
    public string HeureDebut { get; set; } = "19:00";

    [Required, Range(1, 20, ErrorMessage = "Nombre de personnes invalide.")]
    public int NombrePersonnes { get; set; } = 2;

    public int? TableRestaurantId { get; set; }

    [StringLength(1000)]
    public string? Notes { get; set; }

    // For display
    public List<TableRestaurant> TablesDisponibles { get; set; } = new();
    public bool RechercheEffectuee { get; set; }
    public string? MessageErreur { get; set; }
}
