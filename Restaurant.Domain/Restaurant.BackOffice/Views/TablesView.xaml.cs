using Microsoft.EntityFrameworkCore;
using Restaurant.BackOffice.Services;
using Restaurant.Domain.Entities;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Restaurant.BackOffice.Views;

public partial class TablesView : UserControl
{
    private int? _selectedId;

    public TablesView()
    {
        InitializeComponent();
        Pager.PageChanged += async (_, _) => await LoadTablesAsync();
        Loaded += async (_, _) => await LoadTablesAsync();
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) { Pager.ResetPage(); await LoadTablesAsync(); }
    private async void Rechercher_Click(object sender, RoutedEventArgs e) { Pager.ResetPage(); await LoadTablesAsync(); }

    private async void ReinitialiserFiltres_Click(object sender, RoutedEventArgs e)
    {
        TxtRecherche.Text = string.Empty;
        TxtFiltreCapacite.Text = string.Empty;
        CmbFiltreActif.SelectedIndex = 0;
        Pager.ResetPage();
        await LoadTablesAsync();
    }

    private async Task LoadTablesAsync()
    {
        try
        {
            using var db = AppDb.CreateContext();
            var query = db.TablesRestaurant.AsNoTracking().AsQueryable();

            var recherche = TxtRecherche.Text?.Trim();
            if (!string.IsNullOrWhiteSpace(recherche))
            {
                var pattern = $"%{recherche}%";
                query = query.Where(t => EF.Functions.Like(t.Numero, pattern));
            }

            var capTexte = TxtFiltreCapacite.Text?.Trim();
            if (!string.IsNullOrWhiteSpace(capTexte))
            {
                if (!int.TryParse(capTexte, out var capMin) || capMin <= 0)
                {
                    ShowMessage("Le filtre capacité doit être un nombre entier positif.", true);
                    return;
                }
                query = query.Where(t => t.Capacite >= capMin);
            }

            if (CmbFiltreActif.SelectedItem is ComboBoxItem item)
            {
                var tag = item.Tag?.ToString();
                if (tag == "active") query = query.Where(t => t.EstActive);
                else if (tag == "inactive") query = query.Where(t => !t.EstActive);
            }

            var total = await query.CountAsync();
            if (Pager.SetTotal(total)) { await LoadTablesAsync(); return; }

            var tables = await query
                .OrderBy(t => t.Numero).ThenBy(t => t.Id)
                .Select(t => new TableRow
                {
                    Id = t.Id,
                    Numero = t.Numero,
                    Capacite = t.Capacite,
                    Zone = t.Zone,
                    Description = t.Description,
                    EstActive = t.EstActive,
                    StatutAffiche = t.EstActive ? "Oui" : "Non"
                })
                .Skip(Pager.Skip).Take(Pager.PageSize)
                .ToListAsync();

            GridTables.ItemsSource = tables;
            TxtCount.Text = $"({total} table(s))";
        }
        catch (Exception ex)
        {
            ShowMessage("Erreur lors du chargement des tables : " + ex.Message, true);
        }
    }

    private void GridTables_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (GridTables.SelectedItem is not TableRow row) return;
        _selectedId = row.Id;
        TxtNumero.Text = row.Numero;
        TxtCapacite.Text = row.Capacite.ToString();
        TxtZone.Text = row.Zone ?? string.Empty;
        TxtDescription.Text = row.Description ?? string.Empty;
        ChkActive.IsChecked = row.EstActive;
        HideMessage();
    }

    private async void Ajouter_Click(object sender, RoutedEventArgs e)
    {
        if (!TryReadForm(out var numero, out var capacite, out var zone, out var description, out var estActive, out var error))
        {
            ShowMessage(error, true);
            return;
        }

        try
        {
            using var db = AppDb.CreateContext();
            var exists = await db.TablesRestaurant.AnyAsync(t => t.Numero == numero);
            if (exists)
            {
                ShowMessage("Le numéro de table existe déjà. Veuillez choisir un numéro unique.", true);
                return;
            }

            var table = new TableRestaurant
            {
                Numero = numero,
                Capacite = capacite,
                Zone = zone,
                Description = description,
                EstActive = estActive
            };

            db.TablesRestaurant.Add(table);
            await db.SaveChangesAsync();

            await ReloadAndSelectRowAsync(table.Id);
            ShowMessage($"Table '{table.Numero}' ajoutée avec succès.", false);
        }
        catch (DbUpdateException)
        {
            ShowMessage("Impossible d'ajouter la table. Vérifiez que le numéro est unique et que les données sont valides.", true);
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
            ShowMessage("Veuillez sélectionner une table à modifier.", true);
            return;
        }

        if (!TryReadForm(out var numero, out var capacite, out var zone, out var description, out var estActive, out var error))
        {
            ShowMessage(error, true);
            return;
        }

        try
        {
            using var db = AppDb.CreateContext();
            var table = await db.TablesRestaurant.FirstOrDefaultAsync(t => t.Id == _selectedId.Value);
            if (table == null)
            {
                ShowMessage("La table sélectionnée est introuvable. Actualisez la liste.", true);
                await LoadTablesAsync();
                return;
            }

            var duplicate = await db.TablesRestaurant.AnyAsync(t => t.Numero == numero && t.Id != table.Id);
            if (duplicate)
            {
                ShowMessage("Le numéro de table existe déjà. Veuillez choisir un numéro unique.", true);
                return;
            }

            table.Numero = numero;
            table.Capacite = capacite;
            table.Zone = zone;
            table.Description = description;
            table.EstActive = estActive;

            await db.SaveChangesAsync();
            await ReloadAndSelectRowAsync(table.Id);
            ShowMessage($"Table '{table.Numero}' modifiée avec succès.", false);
        }
        catch (DbUpdateException)
        {
            ShowMessage("Impossible de modifier la table. Vérifiez que le numéro est unique et que les données sont valides.", true);
        }
        catch (Exception ex)
        {
            ShowMessage("Erreur lors de la modification : " + ex.Message, true);
        }
    }

    private async void ToggleActif_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedId == null)
        {
            ShowMessage("Veuillez sélectionner une table à activer ou désactiver.", true);
            return;
        }

        try
        {
            using var db = AppDb.CreateContext();
            var table = await db.TablesRestaurant.FirstOrDefaultAsync(t => t.Id == _selectedId.Value);
            if (table == null)
            {
                ShowMessage("La table sélectionnée est introuvable. Actualisez la liste.", true);
                await LoadTablesAsync();
                return;
            }

            table.EstActive = !table.EstActive;
            await db.SaveChangesAsync();

            await ReloadAndSelectRowAsync(table.Id);
            ShowMessage(table.EstActive
                ? $"Table '{table.Numero}' activée avec succès."
                : $"Table '{table.Numero}' désactivée avec succès.", false);
        }
        catch (Exception ex)
        {
            ShowMessage("Erreur lors du changement de statut : " + ex.Message, true);
        }
    }

    private async void Supprimer_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedId == null)
        {
            ShowMessage("Veuillez sélectionner une table à supprimer.", true);
            return;
        }

        try
        {
            using var db = AppDb.CreateContext();
            var table = await db.TablesRestaurant.FirstOrDefaultAsync(t => t.Id == _selectedId.Value);
            if (table == null)
            {
                ShowMessage("La table sélectionnée est introuvable. Actualisez la liste.", true);
                await LoadTablesAsync();
                return;
            }

            var hasReservations = await db.Reservations.AnyAsync(r => r.TableRestaurantId == table.Id);
            if (hasReservations)
            {
                ShowMessage("Suppression impossible : cette table possède des réservations historiques. Désactivez-la plutôt pour conserver l'historique.", true);
                return;
            }

            var confirm = ConfirmDialog.Confirm(this,
                $"Confirmer la suppression de la table '{table.Numero}' ? Cette action est irréversible.",
                "Confirmation de suppression", danger: true);

            if (!confirm) return;

            db.TablesRestaurant.Remove(table);
            await db.SaveChangesAsync();

            ClearForm();
            await LoadTablesAsync();
            ShowMessage($"Table '{table.Numero}' supprimée avec succès.", false);
        }
        catch (DbUpdateException)
        {
            ShowMessage("Suppression impossible : cette table est liée à des données existantes. Désactivez-la plutôt.", true);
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

    private bool TryReadForm(out string numero, out int capacite, out string? zone, out string? description, out bool estActive, out string error)
    {
        numero = TxtNumero.Text?.Trim() ?? string.Empty;
        zone = string.IsNullOrWhiteSpace(TxtZone.Text) ? null : TxtZone.Text.Trim();
        description = string.IsNullOrWhiteSpace(TxtDescription.Text) ? null : TxtDescription.Text.Trim();
        estActive = ChkActive.IsChecked == true;
        capacite = 0;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(numero))
        {
            error = "Le numéro de la table est obligatoire.";
            return false;
        }
        if (numero.Length > 20)
        {
            error = "Le numéro de la table ne doit pas dépasser 20 caractères.";
            return false;
        }
        if (!int.TryParse(TxtCapacite.Text?.Trim(), out capacite) || capacite <= 0)
        {
            error = "La capacité doit être un nombre entier supérieur à 0.";
            return false;
        }
        if (capacite > 100)
        {
            error = "La capacité semble invalide (maximum 100).";
            return false;
        }
        if (zone != null && zone.Length > 100)
        {
            error = "La zone ne doit pas dépasser 100 caractères.";
            return false;
        }
        if (description != null && description.Length > 500)
        {
            error = "La description ne doit pas dépasser 500 caractères.";
            return false;
        }

        return true;
    }

    private void ClearForm()
    {
        _selectedId = null;
        TxtNumero.Text = string.Empty;
        TxtCapacite.Text = string.Empty;
        TxtZone.Text = string.Empty;
        TxtDescription.Text = string.Empty;
        ChkActive.IsChecked = true;
        GridTables.SelectedItem = null;
    }

    private bool SelectRowById(int id)
    {
        if (GridTables.ItemsSource is not IEnumerable<TableRow> rows) return false;
        var row = rows.FirstOrDefault(r => r.Id == id);
        if (row == null) return false;
        GridTables.SelectedItem = row;
        GridTables.ScrollIntoView(row);
        return true;
    }

    /// <summary>
    /// Recharge puis sélectionne la ligne, même si elle se trouve sur une autre
    /// page ou hors des filtres actifs (page 1, puis filtres réinitialisés et
    /// balayage des pages). Évite les lignes « invisibles » après CRUD.
    /// </summary>
    private async Task ReloadAndSelectRowAsync(int id)
    {
        await LoadTablesAsync();
        if (SelectRowById(id)) return;

        Pager.ResetPage();
        await LoadTablesAsync();
        if (SelectRowById(id)) return;

        TxtRecherche.Text = string.Empty;
        TxtFiltreCapacite.Text = string.Empty;
        CmbFiltreActif.SelectedIndex = 0;
        Pager.ResetPage();
        while (true)
        {
            await LoadTablesAsync();
            if (SelectRowById(id)) return;
            if (Pager.CurrentPage >= Pager.TotalPages) return;
            Pager.GoToPage(Pager.CurrentPage + 1);
        }
    }

    private void ShowMessage(string message, bool isError)
    {
        TxtMessage.Text = message;
        TxtMessage.Foreground = new SolidColorBrush(isError ? Color.FromRgb(181, 74, 74) : Color.FromRgb(46, 125, 91));
        TxtMessage.Visibility = Visibility.Visible;
    }

    private void HideMessage()
    {
        TxtMessage.Text = string.Empty;
        TxtMessage.Visibility = Visibility.Collapsed;
    }

    private sealed class TableRow
    {
        public int Id { get; set; }
        public string Numero { get; set; } = string.Empty;
        public int Capacite { get; set; }
        public string? Zone { get; set; }
        public string? Description { get; set; }
        public bool EstActive { get; set; }
        public string StatutAffiche { get; set; } = string.Empty;
    }
}
