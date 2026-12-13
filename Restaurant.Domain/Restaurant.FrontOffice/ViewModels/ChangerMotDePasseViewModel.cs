using System.ComponentModel.DataAnnotations;

namespace Restaurant.FrontOffice.ViewModels;

public class ChangerMotDePasseViewModel
{
    [Required(ErrorMessage = "L'ancien mot de passe est obligatoire."), DataType(DataType.Password)]
    [Display(Name = "Ancien mot de passe")]
    public string AncienMotDePasse { get; set; } = string.Empty;

    [Required(ErrorMessage = "Le nouveau mot de passe est obligatoire."), DataType(DataType.Password), MinLength(6, ErrorMessage = "Le mot de passe doit comporter au moins 6 caractères.")]
    [Display(Name = "Nouveau mot de passe")]
    public string NouveauMotDePasse { get; set; } = string.Empty;

    [Required(ErrorMessage = "La confirmation est obligatoire."), DataType(DataType.Password), Compare(nameof(NouveauMotDePasse), ErrorMessage = "Les mots de passe ne correspondent pas.")]
    [Display(Name = "Confirmer le nouveau mot de passe")]
    public string ConfirmerMotDePasse { get; set; } = string.Empty;
}
