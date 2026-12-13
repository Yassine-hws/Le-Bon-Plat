using System.ComponentModel.DataAnnotations;

namespace Restaurant.FrontOffice.ViewModels;

public class ConnexionViewModel
{
    [Required, EmailAddress]
    public string Email { get; set; } = string.Empty;
    [Required, DataType(DataType.Password)]
    public string MotDePasse { get; set; } = string.Empty;
    public bool SeSouvenir { get; set; }
    public string? ReturnUrl { get; set; }
}
