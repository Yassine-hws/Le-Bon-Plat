using System.ComponentModel.DataAnnotations;

namespace Restaurant.FrontOffice.ViewModels;

public class ContactViewModel
{
    [Required(ErrorMessage = "Votre nom est obligatoire.")]
    [StringLength(100, ErrorMessage = "Le nom ne doit pas dépasser 100 caractères.")]
    public string Nom { get; set; } = string.Empty;

    [Required(ErrorMessage = "Votre email est obligatoire.")]
    [EmailAddress(ErrorMessage = "L'email n'est pas valide.")]
    [StringLength(200, ErrorMessage = "L'email ne doit pas dépasser 200 caractères.")]
    public string Email { get; set; } = string.Empty;

    [Phone(ErrorMessage = "Le téléphone n'est pas valide.")]
    [StringLength(30, ErrorMessage = "Le téléphone ne doit pas dépasser 30 caractères.")]
    public string? Telephone { get; set; }

    [Required(ErrorMessage = "Le sujet est obligatoire.")]
    [StringLength(150, ErrorMessage = "Le sujet ne doit pas dépasser 150 caractères.")]
    public string Sujet { get; set; } = string.Empty;

    [Required(ErrorMessage = "Votre message est obligatoire.")]
    [StringLength(2000, MinimumLength = 10, ErrorMessage = "Le message doit contenir entre 10 et 2000 caractères.")]
    public string Message { get; set; } = string.Empty;
}
