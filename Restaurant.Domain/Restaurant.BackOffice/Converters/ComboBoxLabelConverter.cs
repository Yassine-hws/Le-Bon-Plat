using System.Globalization;
using System.Windows.Data;

namespace Restaurant.BackOffice.Converters;

/// <summary>
/// Texte d'affichage d'un item de liste déroulante dans le template personnalisé :
/// propriété Label si elle existe (items des vues), sinon Nom (entités), sinon
/// la représentation textuelle de l'item (chaînes XAML, enums…).
/// </summary>
public sealed class ComboBoxLabelConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value == null) return string.Empty;
        if (value is string s) return s;

        var type = value.GetType();
        var prop = type.GetProperty("Label") ?? type.GetProperty("Nom");
        if (prop?.GetValue(value) is string label) return label;

        return value.ToString() ?? string.Empty;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
