using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Restaurant.BackOffice.Views;

/// <summary>
/// Dialogue modal personnalisé (confirmation ou information), centré sur sa
/// fenêtre propriétaire. Remplace les MessageBox standard sans changer les
/// actions ni les validations des écrans appelants.
/// </summary>
public partial class ConfirmDialog : Window
{
    private ConfirmDialog(string title, string message, string confirmText, string cancelText, bool danger, bool showCancel)
    {
        InitializeComponent();
        Title = title;
        TxtTitle.Text = title;
        TxtMessage.Text = message;
        BtnConfirm.Content = confirmText;
        BtnCancel.Content = cancelText;
        BtnCancel.Visibility = showCancel ? Visibility.Visible : Visibility.Collapsed;
        BtnConfirm.IsCancel = false;

        if (danger)
        {
            BtnConfirm.Style = (Style)FindResource("DangerButton");
            TxtIcon.Text = "!";
            TxtIcon.Foreground = (Brush)FindResource("DangerBrush");
            IconBg.Background = (Brush)FindResource("DangerBgBrush");
        }
        else if (!showCancel)
        {
            TxtIcon.Text = "i";
        }
    }

    /// <summary>Demande de confirmation. Retourne true si l'utilisateur confirme.</summary>
    public static bool Confirm(DependencyObject? anchor, string message, string title = "Confirmation",
        string confirmText = "Oui", string cancelText = "Non", bool danger = false)
    {
        var dialog = new ConfirmDialog(title, message, confirmText, cancelText, danger, showCancel: true)
        {
            Owner = ResolveOwner(anchor)
        };
        return dialog.ShowDialog() == true;
    }

    /// <summary>Message d'information ou d'erreur, avec un seul bouton.</summary>
    public static void Info(DependencyObject? anchor, string message, string title = "Information", bool danger = false)
    {
        var dialog = new ConfirmDialog(title, message, "OK", "Non", danger, showCancel: false)
        {
            Owner = ResolveOwner(anchor)
        };
        dialog.BtnConfirm.IsDefault = true;
        dialog.ShowDialog();
    }

    private static Window? ResolveOwner(DependencyObject? anchor)
    {
        var owner = anchor == null ? null : Window.GetWindow(anchor);
        return owner != null && owner.IsVisible ? owner : null;
    }

    private void BtnConfirm_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    private void Window_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Déplacement de la fenêtre par son fond uniquement : si le clic part
        // d'un bouton (son OriginalSource est un élément du template, pas le
        // Button lui-même), on laisse le clic atteindre le bouton.
        if (IsSourceInsideButton(e.OriginalSource as DependencyObject)) return;
        try { DragMove(); } catch (InvalidOperationException) { /* fenêtre déjà en déplacement */ }
    }

    private static bool IsSourceInsideButton(DependencyObject? source)
    {
        while (source != null)
        {
            if (source is Button) return true;
            source = VisualTreeHelper.GetParent(source);
        }
        return false;
    }
}
