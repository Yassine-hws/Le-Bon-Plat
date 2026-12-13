using System.Windows;
using System.Windows.Controls;

namespace Restaurant.BackOffice.Controls;

/// <summary>
/// Barre de pagination côté serveur : l'appelant conserve les filtres,
/// fournit le nombre total (requête COUNT côté SQL Server) puis applique
/// Skip/Take au chargement. Déclenche PageChanged après navigation.
/// </summary>
public partial class PaginationBar : UserControl
{
    private int _totalCount;

    public PaginationBar()
    {
        InitializeComponent();
        UpdateUi();
    }

    public event EventHandler? PageChanged;

    public int CurrentPage { get; private set; } = 1;

    public int PageSize
    {
        get
        {
            if (CmbPageSize.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out var size)
                && (size == 10 || size == 20 || size == 50))
                return size;
            return 20;
        }
    }

    public int TotalCount => _totalCount;

    public int TotalPages => _totalCount == 0 ? 1 : (int)Math.Ceiling(_totalCount / (double)PageSize);

    public int Skip => (CurrentPage - 1) * PageSize;

    /// <summary>Repart à la page 1 (nouveaux filtres), sans émettre d'événement.</summary>
    public void ResetPage()
    {
        CurrentPage = 1;
        UpdateUi();
    }

    /// <summary>Navigation explicite vers une page (sans événement : l'appelant recharge).</summary>
    public void GoToPage(int page)
    {
        CurrentPage = Math.Clamp(page, 1, TotalPages);
        UpdateUi();
    }

    /// <summary>
    /// Met à jour le total. Si la page courante dépasse la dernière page
    /// (ex. suppression du dernier élément), elle est ramenée à la dernière.
    /// </summary>
    /// <returns>True si la page a été ramenée en arrière (rechargement conseillé).</returns>
    public bool SetTotal(int totalCount)
    {
        _totalCount = Math.Max(0, totalCount);
        var clamped = false;
        if (CurrentPage > TotalPages)
        {
            CurrentPage = TotalPages;
            clamped = _totalCount > 0;
        }
        UpdateUi();
        return clamped;
    }

    private void BtnPrev_Click(object sender, RoutedEventArgs e)
    {
        if (CurrentPage <= 1) return;
        CurrentPage--;
        UpdateUi();
        RaisePageChanged();
    }

    private void BtnNext_Click(object sender, RoutedEventArgs e)
    {
        if (CurrentPage >= TotalPages) return;
        CurrentPage++;
        UpdateUi();
        RaisePageChanged();
    }

    private void CmbPageSize_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // Changement de taille : retour page 1 en conservant les filtres
        CurrentPage = 1;
        UpdateUi();
        RaisePageChanged();
    }

    private void RaisePageChanged() => PageChanged?.Invoke(this, EventArgs.Empty);

    private void UpdateUi()
    {
        if (TxtPageInfo == null) return;
        TxtPageInfo.Text = $"Page {CurrentPage} / {TotalPages} — {_totalCount} résultat(s)";
        if (BtnPrev != null) BtnPrev.IsEnabled = CurrentPage > 1;
        if (BtnNext != null) BtnNext.IsEnabled = CurrentPage < TotalPages;
    }
}
