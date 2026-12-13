using Microsoft.EntityFrameworkCore;
using Restaurant.BackOffice.Services;
using Restaurant.Domain.Entities;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Restaurant.BackOffice.Views;

public partial class CategoriesView : UserControl
{
    private int? _selectedId;

    public CategoriesView()
    {
        InitializeComponent();
        Pager.PageChanged += async (_, _) => await LoadCategoriesAsync();
        Loaded += async (_, _) => await LoadCategoriesAsync();
    }

    private async void Rechercher_Click(object sender, RoutedEventArgs e) { Pager.ResetPage(); await LoadCategoriesAsync(); }
    private async void Refresh_Click(object sender, RoutedEventArgs e) { Pager.ResetPage(); await LoadCategoriesAsync(); }
    private async void Reinitialiser_Click(object sender, RoutedEventArgs e)
    {
        TxtRecherche.Text = string.Empty;
        Pager.ResetPage();
        await LoadCategoriesAsync();
    }

    private async Task LoadCategoriesAsync()
    {
        try
        {
            using var db = AppDb.CreateContext();
            var query = db.Categories.AsNoTracking().AsQueryable();
            var search = TxtRecherche.Text?.Trim();
            if (!string.IsNullOrWhiteSpace(search))
                query = query.Where(c => EF.Functions.Like(c.Nom, $"%{search}%"));

            var total = await query.CountAsync();
            if (Pager.SetTotal(total)) { await LoadCategoriesAsync(); return; }

            var rows = await query
                .OrderBy(c => c.Nom).ThenBy(c => c.Id)
                .Select(c => new CategoryRow
                {
                    Id = c.Id,
                    Nom = c.Nom,
                    Description = c.Description,
                    NombrePlats = c.Plats.Count
                })
                .Skip(Pager.Skip).Take(Pager.PageSize)
                .ToListAsync();

            GridCategories.ItemsSource = rows;
            TxtCount.Text = $"({total} catégorie(s))";
        }
        catch (Exception ex)
        {
            ShowMessage("Erreur lors du chargement des catégories : " + ex.Message, true);
        }
    }

    private void GridCategories_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (GridCategories.SelectedItem is not CategoryRow row) return;
        _selectedId = row.Id;
        TxtNom.Text = row.Nom;
        TxtDescription.Text = row.Description ?? string.Empty;
        HideMessage();
    }

    private async void Ajouter_Click(object sender, RoutedEventArgs e)
    {
        if (!TryReadForm(out var nom, out var description, out var error))
        {
            ShowMessage(error, true);
            return;
        }

        try
        {
            using var db = AppDb.CreateContext();
            var exists = await db.Categories.AnyAsync(c => c.Nom.ToLower() == nom.ToLower());
            if (exists)
            {
                ShowMessage("Une catégorie avec ce nom existe déjà.", true);
                return;
            }

            var cat = new Categorie { Nom = nom, Description = description, EstActive = true };
            db.Categories.Add(cat);
            await db.SaveChangesAsync();
            await ReloadAndSelectRowAsync(cat.Id);
            ShowMessage($"Catégorie '{cat.Nom}' ajoutée avec succès.", false);
        }
        catch (DbUpdateException)
        {
            ShowMessage("Impossible d'ajouter la catégorie. Vérifiez l'unicité du nom.", true);
        }
        catch (Exception ex)
        {
            ShowMessage("Erreur lors de l'ajout : " + ex.Message, true);
        }
    }

    private async void Modifier_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedId == null)
        {
            ShowMessage("Veuillez sélectionner une catégorie à modifier.", true);
            return;
        }
        if (!TryReadForm(out var nom, out var description, out var error))
        {
            ShowMessage(error, true);
            return;
        }

        try
        {
            using var db = AppDb.CreateContext();
            var cat = await db.Categories.FirstOrDefaultAsync(c => c.Id == _selectedId.Value);
            if (cat == null)
            {
                ShowMessage("Catégorie introuvable. Actualisez la liste.", true);
                await LoadCategoriesAsync();
                return;
            }

            var duplicate = await db.Categories.AnyAsync(c => c.Nom.ToLower() == nom.ToLower() && c.Id != cat.Id);
            if (duplicate)
            {
                ShowMessage("Une autre catégorie utilise déjà ce nom.", true);
                return;
            }

            cat.Nom = nom;
            cat.Description = description;
            await db.SaveChangesAsync();
            await ReloadAndSelectRowAsync(cat.Id);
            ShowMessage($"Catégorie '{cat.Nom}' modifiée avec succès.", false);
        }
        catch (DbUpdateException)
        {
            ShowMessage("Impossible de modifier la catégorie. Vérifiez l'unicité du nom.", true);
        }
        catch (Exception ex)
        {
            ShowMessage("Erreur lors de la modification : " + ex.Message, true);
        }
    }

    private async void Supprimer_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedId == null)
        {
            ShowMessage("Veuillez sélectionner une catégorie à supprimer.", true);
            return;
        }

        try
        {
            using var db = AppDb.CreateContext();
            var cat = await db.Categories.Include(c => c.Plats).FirstOrDefaultAsync(c => c.Id == _selectedId.Value);
            if (cat == null)
            {
                ShowMessage("Catégorie introuvable. Actualisez la liste.", true);
                await LoadCategoriesAsync();
                return;
            }

            if (cat.Plats.Any())
            {
                ShowMessage("Suppression impossible : cette catégorie contient des plats. Déplacez ou supprimez les plats d'abord (en respectant l'historique des commandes).", true);
                return;
            }

            var confirm = ConfirmDialog.Confirm(this, $"Confirmer la suppression de la catégorie '{cat.Nom}' ?", danger: true);
            if (!confirm) return;

            db.Categories.Remove(cat);
            await db.SaveChangesAsync();
            ClearForm();
            await LoadCategoriesAsync();
            ShowMessage($"Catégorie '{cat.Nom}' supprimée.", false);
        }
        catch (DbUpdateException)
        {
            ShowMessage("Suppression impossible : cette catégorie est liée à des données existantes.", true);
        }
        catch (Exception ex)
        {
            ShowMessage("Erreur lors de la suppression : " + ex.Message, true);
        }
    }

    private void Vider_Click(object sender, RoutedEventArgs e)
    {
        ClearForm();
        HideMessage();
    }

    private bool TryReadForm(out string nom, out string? description, out string error)
    {
        nom = (TxtNom.Text ?? string.Empty).Trim();
        description = string.IsNullOrWhiteSpace(TxtDescription.Text) ? null : TxtDescription.Text.Trim();
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(nom)) { error = "Le nom de la catégorie est obligatoire."; return false; }
        if (nom.Length > 100) { error = "Le nom ne doit pas dépasser 100 caractères."; return false; }
        if (description != null && description.Length > 500) { error = "La description ne doit pas dépasser 500 caractères."; return false; }
        return true;
    }

    private bool SelectRowById(int id)
    {
        if (GridCategories.ItemsSource is not IEnumerable<CategoryRow> rows) return false;
        var row = rows.FirstOrDefault(r => r.Id == id);
        if (row == null) return false;
        GridCategories.SelectedItem = row;
        GridCategories.ScrollIntoView(row);
        return true;
    }

    /// <summary>Recharge puis sélectionne la ligne, même hors page/filtres actifs (voir TablesView).</summary>
    private async Task ReloadAndSelectRowAsync(int id)
    {
        await LoadCategoriesAsync();
        if (SelectRowById(id)) return;

        Pager.ResetPage();
        await LoadCategoriesAsync();
        if (SelectRowById(id)) return;

        TxtRecherche.Text = string.Empty;
        Pager.ResetPage();
        while (true)
        {
            await LoadCategoriesAsync();
            if (SelectRowById(id)) return;
            if (Pager.CurrentPage >= Pager.TotalPages) return;
            Pager.GoToPage(Pager.CurrentPage + 1);
        }
    }

    private void ClearForm()
    {
        _selectedId = null;
        TxtNom.Text = string.Empty;
        TxtDescription.Text = string.Empty;
        GridCategories.SelectedItem = null;
    }

    private void ShowMessage(string message, bool isError)
    {
        TxtMessage.Text = message;
        TxtMessage.Foreground = new SolidColorBrush(isError ? Color.FromRgb(181, 74, 74) : Color.FromRgb(46, 125, 91));
        TxtMessage.Visibility = Visibility.Visible;
    }

    private void HideMessage() { TxtMessage.Text = string.Empty; TxtMessage.Visibility = Visibility.Collapsed; }

    private sealed class CategoryRow
    {
        public int Id { get; set; }
        public string Nom { get; set; } = string.Empty;
        public string? Description { get; set; }
        public int NombrePlats { get; set; }
    }
}
