using System.ComponentModel.DataAnnotations;

namespace Restaurant.FrontOffice.ViewModels;

public class InscriptionViewModel
{
    [Required, StringLength(100)]
    public string Nom { get; set; } = string.Empty;
    [Required, StringLength(100)]
    public string Prenom { get; set; } = string.Empty;
    [Required, EmailAddress, StringLength(200)]
    public string Email { get; set; } = string.Empty;
    [Required, Phone, StringLength(30)]
    public string Telephone { get; set; } = string.Empty;
    [Required, DataType(DataType.Password), MinLength(6)]
    public string MotDePasse { get; set; } = string.Empty;
    [Required, DataType(DataType.Password), Compare(nameof(MotDePasse), ErrorMessage = "Les mots de passe ne correspondent pas.")]
    public string ConfirmerMotDePasse { get; set; } = string.Empty;
}
