using System.Globalization;
using System.Windows.Data;

namespace Restaurant.BackOffice.Converters;

/// <summary>
/// Convertit la hauteur réelle d'une vue en hauteur maximale pour sa zone de
/// formulaire : proportion de la hauteur disponible, bornée. Évite les
/// formulaires tronqués sur les petits écrans (ScrollViewer interne) tout en
/// laissant la liste et les boutons accessibles à toutes les résolutions.
/// </summary>
public sealed class ProportionHeightConverter : IValueConverter
{
    public double Proportion { get; set; } = 0.45;
    public double Minimum { get; set; } = 230;
    public double Maximum { get; set; } = 520;

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        // Proportion de la hauteur de vue, diminuée d'une réserve fixe pour les
        // zones adjacentes (filtre + liste + barre de boutons épinglée) :
        // garantit que le formulaire ne repousse jamais ses boutons hors écran.
        if (value is double height && height > 0)
            return Math.Clamp(height * Proportion - 55, Minimum, Maximum);
        return Maximum;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
