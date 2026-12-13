using Microsoft.EntityFrameworkCore;
using Restaurant.BackOffice.Services;
using Restaurant.Domain.Enums;
using Restaurant.Infrastructure.Services;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Restaurant.BackOffice.Views;

public partial class CommandesView : UserControl
{
    private int? _selectedId;
    private readonly ObservableCollection<LigneCommandeVm> _lignes = new();

    public CommandesView()
    {
        InitializeComponent();
        Pager.PageChanged += async (_, _) => await LoadCommandesAsync();
        GridLignes.ItemsSource = _lignes;
        Loaded += async (_, _) => await InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        CmbFiltreStatut.ItemsSource = BuildStatutFilterItems();
        CmbFiltreStatut.SelectedIndex = 0;
        await LoadReferencesAsync();
        await LoadCommandesAsync();
        ResetForm();
    }

    private static List<StatutFilterItem> BuildStatutFilterItems()
    {
        var list = new List<StatutFilterItem> { new() { Value = null, Label = "Tous les statuts" } };
        list.AddRange(Enum.GetValues<StatutCommande>().Select(s => new StatutFilterItem { Value = s, Label = LibelleStatut(s) }));
        return list;
    }

    private async Task LoadReferencesAsync()
    {
        try
        {
            using var db = AppDb.CreateContext();

            var reservations = await db.Reservations.AsNoTracking()
                .Include(r => r.Client).Include(r => r.TableRestaurant)
                .OrderByDescending(r => r.DateReservation).ThenBy(r => r.HeureDebut)
                .ToListAsync();
            var resaItems = new List<ReservationItem> { new() { Id = null, Label = "(Aucune réservation)" } };
            resaItems.AddRange(reservations.Select(r => new ReservationItem
            {
                Id = r.Id,
                Label = $"#{r.Id} - {r.Client.Nom} {r.Client.Prenom} - Table {r.TableRestaurant.Numero} - {r.DateReservation:dd/MM/yyyy} {r.HeureDebut:hh\\:mm}"
            }));
            CmbReservation.ItemsSource = resaItems;
            CmbReservation.SelectedIndex = 0;

            var plats = await db.Plats.AsNoTracking().Include(p => p.Categorie)
                .Where(p => p.EstDisponible)
                .OrderBy(p => p.Categorie.Nom).ThenBy(p => p.Nom)
                .ToListAsync();
            CmbPlat.ItemsSource = plats.Select(p => new PlatItem { Id = p.Id, Label = $"{p.Nom} ({p.Categorie.Nom}) - {p.Prix:0.00} DH", Nom = p.Nom, Prix = p.Prix }).ToList();
        }
        catch (Exception ex)
        {
            ShowMessage("Erreur lors du chargement des références : " + ex.Message, true);
        }
    }

    private async Task LoadCommandesAsync()
    {
        try
        {
            using var db = AppDb.CreateContext();
            var query = db.Commandes.AsNoTracking()
                .Include(c => c.Reservation).ThenInclude(r => r!.Client)
                .Include(c => c.Details)
                .AsQueryable();

            var search = TxtRecherche.Text?.Trim();
            if (!string.IsNullOrWhiteSpace(search))
            {
                if (int.TryParse(search, out var id))
                {
                    query = query.Where(c => c.Id == id || (c.Reservation != null && c.Reservation.Id == id));
                }
                else
                {
                    var pattern = $"%{search}%";
                    query = query.Where(c => c.Reservation != null && (
                        EF.Functions.Like(c.Reservation.Client.Nom, pattern) ||
                        EF.Functions.Like(c.Reservation.Client.Prenom, pattern) ||
                        EF.Functions.Like(c.Reservation.Client.Nom + " " + c.Reservation.Client.Prenom, pattern) ||
                        EF.Functions.Like(c.Reservation.Client.Prenom + " " + c.Reservation.Client.Nom, pattern)));
                }
            }

            if (DpFiltreDate.SelectedDate.HasValue)
            {
                var d = DpFiltreDate.SelectedDate.Value.Date;
                query = query.Where(c => c.DateCommande.Date == d);
            }

            if (CmbFiltreStatut.SelectedItem is StatutFilterItem { Value: not null } st)
                query = query.Where(c => c.Statut == st.Value);

            var total = await query.CountAsync();
            if (Pager.SetTotal(total)) { await LoadCommandesAsync(); return; }

            var rows = await query.OrderByDescending(c => c.DateCommande).ThenByDescending(c => c.Id)
                .Select(c => new CommandeRow
                {
                    Id = c.Id,
                    NumeroCommande = "CMD-" + c.Id,
                    ClientNom = c.Reservation != null ? (c.Reservation.Client.Nom + " " + c.Reservation.Client.Prenom) : "(Sans client)",
                    ReservationNumero = c.ReservationId != null ? ("#" + c.ReservationId) : "-",
                    DateAffiche = c.DateCommande.ToLocalTime().ToString("dd/MM/yyyy HH:mm"),
                    NombrePlats = c.Details.Sum(d => d.Quantite),
                    Total = c.Total,
                    TotalAffiche = c.Total.ToString("0.00"),
                    Statut = c.Statut,
                    StatutAffiche = LibelleStatut(c.Statut)
                }).Skip(Pager.Skip).Take(Pager.PageSize).ToListAsync();

            GridCommandes.ItemsSource = rows;
            TxtCount.Text = $"({total} commande(s))";
        }
        catch (Exception ex)
        {
            ShowMessage("Erreur lors du chargement des commandes : " + ex.Message, true);
        }
    }

    private async void GridCommandes_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (GridCommandes.SelectedItem is not CommandeRow row) return;
        await LoadCommandeDetailsAsync(row.Id);
    }

    private async Task LoadCommandeDetailsAsync(int id)
    {
        try
        {
            using var db = AppDb.CreateContext();
            var svc = new CommandeService(db);
            var cmd = await svc.GetDetailsAsync(id);
            if (cmd == null) { ShowMessage("Commande introuvable. Actualisez la liste.", true); return; }

            _selectedId = cmd.Id;
            TxtStatut.Text = LibelleStatut(cmd.Statut);
            TxtTotal.Text = cmd.Total.ToString("0.00");

            EnsureReservationItem(cmd.ReservationId, cmd.Reservation);
            CmbReservation.SelectedValue = cmd.ReservationId;

            _lignes.Clear();
            foreach (var d in cmd.Details.OrderBy(d => d.Plat.Nom))
            {
                _lignes.Add(new LigneCommandeVm
                {
                    PlatId = d.PlatId,
                    PlatNom = d.Plat.Nom,
                    PrixUnitaire = d.PrixUnitaire,
                    Quantite = d.Quantite,
                    SousTotal = d.SousTotal
                });
            }
            RecalculerTotalUi();
            HideMessage();
        }
        catch (Exception ex)
        {
            ShowMessage("Erreur lors du chargement du détail : " + ex.Message, true);
        }
    }

    private void EnsureReservationItem(int? reservationId, Restaurant.Domain.Entities.Reservation? resa)
    {
        if (reservationId == null || resa == null) return;
        if (CmbReservation.ItemsSource is not List<ReservationItem> list) return;
        if (list.Any(x => x.Id == reservationId)) return;
        list.Add(new ReservationItem
        {
            Id = reservationId,
            Label = $"#{reservationId} - {resa.Client?.Nom} {resa.Client?.Prenom} - Table {resa.TableRestaurant?.Numero} - {resa.DateReservation:dd/MM/yyyy} {resa.HeureDebut:hh\\:mm}"
        });
        CmbReservation.ItemsSource = null;
        CmbReservation.ItemsSource = list;
    }

    private void AjouterLigne_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedId != null && !CanEditCurrentSelection())
        {
            ShowMessage("Cette commande n'est plus modifiable (terminée ou annulée).", true);
            return;
        }

        if (CmbPlat.SelectedItem is not PlatItem plat) { ShowMessage("Veuillez sélectionner un plat.", true); return; }
        if (!TryReadQuantite(TxtQuantite.Text, out var qte, out var err)) { ShowMessage(err, true); return; }

        var existing = _lignes.FirstOrDefault(l => l.PlatId == plat.Id);
        if (existing != null)
        {
            var newQte = existing.Quantite + qte;
            if (newQte > 999) { ShowMessage("La quantité totale pour un plat est trop élevée.", true); return; }
            existing.Quantite = newQte;
            existing.SousTotal = Math.Round(existing.PrixUnitaire * existing.Quantite, 2, MidpointRounding.AwayFromZero);
        }
        else
        {
            _lignes.Add(new LigneCommandeVm
            {
                PlatId = plat.Id,
                PlatNom = plat.Nom,
                PrixUnitaire = plat.Prix,
                Quantite = qte,
                SousTotal = Math.Round(plat.Prix * qte, 2, MidpointRounding.AwayFromZero)
            });
        }

        GridLignes.Items.Refresh();
        RecalculerTotalUi();
        TxtQuantite.Text = "1";
        HideMessage();
    }

    private void RetirerLigne_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedId != null && !CanEditCurrentSelection())
        {
            ShowMessage("Cette commande n'est plus modifiable (terminée ou annulée).", true);
            return;
        }
        if (sender is not Button btn || btn.Tag is not int platId) return;
        var line = _lignes.FirstOrDefault(l => l.PlatId == platId);
        if (line == null) return;
        _lignes.Remove(line);
        RecalculerTotalUi();
    }

    private void GridLignes_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
    {
        if (e.Column.Header?.ToString() != "Quantité") return;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (e.Row.Item is not LigneCommandeVm vm) return;
            if (_selectedId != null && !CanEditCurrentSelection())
            {
                ShowMessage("Cette commande n'est plus modifiable (terminée ou annulée).", true);
                _ = LoadCommandeDetailsAsync(_selectedId.Value);
                return;
            }
            if (vm.Quantite <= 0)
            {
                ShowMessage("La quantité doit être un entier strictement positif.", true);
                vm.Quantite = 1;
            }
            if (vm.Quantite > 999) { vm.Quantite = 999; ShowMessage("La quantité maximale est 999.", true); }
            vm.SousTotal = Math.Round(vm.PrixUnitaire * vm.Quantite, 2, MidpointRounding.AwayFromZero);
            GridLignes.Items.Refresh();
            RecalculerTotalUi();
        }));
    }

    private async void Ajouter_Click(object sender, RoutedEventArgs e)
    {
        if (!TryBuildLignes(out var lignes, out var err)) { ShowMessage(err, true); return; }
        var reservationId = CmbReservation.SelectedValue as int?;
        try
        {
            using var db = AppDb.CreateContext();
            var svc = new CommandeService(db);
            var cmd = await svc.CreerCommandeAsync(new Restaurant.Domain.Entities.Commande { ReservationId = reservationId }, lignes);
            await ReloadAndSelectRowAsync(cmd.Id);
            await LoadCommandeDetailsAsync(cmd.Id);
            ShowMessage($"Commande CMD-{cmd.Id} créée avec succès (total : {cmd.Total:0.00} DH).", false);
        }
        catch (InvalidOperationException ex) { ShowMessage(ex.Message, true); }
        catch (DbUpdateException) { ShowMessage("Impossible d'enregistrer la commande. Vérifiez les données.", true); }
        catch (Exception ex) { ShowMessage("Erreur lors de la création : " + ex.Message, true); }
    }

    private async void Modifier_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedId == null) { ShowMessage("Sélectionnez une commande à modifier.", true); return; }
        if (!CanEditCurrentSelection()) { ShowMessage("Seules les commandes en cours peuvent être modifiées.", true); return; }
        if (!TryBuildLignes(out var lignes, out var err)) { ShowMessage(err, true); return; }
        var reservationId = CmbReservation.SelectedValue as int?;
        try
        {
            using var db = AppDb.CreateContext();
            var svc = new CommandeService(db);
            var cmd = await svc.ModifierCommandeAsync(_selectedId.Value, reservationId, lignes);
            await ReloadAndSelectRowAsync(cmd.Id);
            await LoadCommandeDetailsAsync(cmd.Id);
            ShowMessage($"Commande CMD-{cmd.Id} modifiée avec succès (total : {cmd.Total:0.00} DH).", false);
        }
        catch (InvalidOperationException ex) { ShowMessage(ex.Message, true); }
        catch (DbUpdateException) { ShowMessage("Impossible de modifier la commande. Vérifiez les données.", true); }
        catch (Exception ex) { ShowMessage("Erreur lors de la modification : " + ex.Message, true); }
    }

    private async void Terminer_Click(object sender, RoutedEventArgs e) => await ChangeStatutAsync(StatutCommande.Terminee, "Marquer cette commande comme terminée ?");
    private async void Annuler_Click(object sender, RoutedEventArgs e) => await ChangeStatutAsync(StatutCommande.Annulee, "Annuler cette commande ?");

    private async Task ChangeStatutAsync(StatutCommande statut, string confirm)
    {
        if (_selectedId == null) { ShowMessage("Sélectionnez une commande.", true); return; }
        var answer = ConfirmDialog.Confirm(this, confirm, danger: statut == StatutCommande.Annulee);
        if (!answer) return;
        try
        {
            using var db = AppDb.CreateContext();
            var svc = new CommandeService(db);
            var cmd = await svc.ChangerStatutAsync(_selectedId.Value, statut);
            await ReloadAndSelectRowAsync(cmd.Id);
            await LoadCommandeDetailsAsync(cmd.Id);
            ShowMessage($"Commande CMD-{cmd.Id} mise à jour : {LibelleStatut(cmd.Statut)}.", false);
        }
        catch (InvalidOperationException ex) { ShowMessage(ex.Message, true); }
        catch (Exception ex) { ShowMessage("Erreur lors du changement de statut : " + ex.Message, true); }
    }

    private async void Rechercher_Click(object sender, RoutedEventArgs e) { Pager.ResetPage(); await LoadCommandesAsync(); }
    private async void Refresh_Click(object sender, RoutedEventArgs e) { Pager.ResetPage(); await LoadReferencesAsync(); await LoadCommandesAsync(); if (_selectedId != null) await LoadCommandeDetailsAsync(_selectedId.Value); }
    private async void Reinitialiser_Click(object sender, RoutedEventArgs e)
    {
        TxtRecherche.Text = string.Empty;
        DpFiltreDate.SelectedDate = null;
        CmbFiltreStatut.SelectedIndex = 0;
        Pager.ResetPage();
        await LoadCommandesAsync();
    }

    private async void Consulter_Click(object sender, RoutedEventArgs e)
    {
        if (GridCommandes.SelectedItem is not CommandeRow row)
        {
            ShowMessage("Sélectionnez une commande à consulter.", true);
            return;
        }
        await LoadCommandeDetailsAsync(row.Id);
    }

    private void Vider_Click(object sender, RoutedEventArgs e) { ResetForm(); HideMessage(); }

    private bool TryBuildLignes(out List<Restaurant.Application.Interfaces.CommandeLigneInput> lignes, out string error)
    {
        lignes = new List<Restaurant.Application.Interfaces.CommandeLigneInput>();
        error = string.Empty;
        if (_lignes.Count == 0) { error = "Ajoutez au moins un plat à la commande."; return false; }
        foreach (var l in _lignes)
        {
            if (l.PlatId <= 0) { error = "Ligne de commande invalide (plat manquant)."; return false; }
            if (l.Quantite <= 0) { error = $"La quantité pour '{l.PlatNom}' doit être un entier strictement positif."; return false; }
            lignes.Add(new Restaurant.Application.Interfaces.CommandeLigneInput { PlatId = l.PlatId, Quantite = l.Quantite });
        }
        return true;
    }

    private static bool TryReadQuantite(string? text, out int qte, out string error)
    {
        qte = 0; error = string.Empty;
        if (!int.TryParse((text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out qte) || qte <= 0)
        {
            error = "La quantité doit être un entier strictement positif.";
            return false;
        }
        if (qte > 999) { error = "La quantité maximale est 999."; return false; }
        return true;
    }

    private void RecalculerTotalUi()
    {
        foreach (var l in _lignes)
            l.SousTotal = Math.Round(l.PrixUnitaire * l.Quantite, 2, MidpointRounding.AwayFromZero);
        var total = _lignes.Sum(l => l.SousTotal);
        TxtTotal.Text = total.ToString("0.00");
    }

    private bool CanEditCurrentSelection()
    {
        if (GridCommandes.SelectedItem is CommandeRow row) return row.Statut == StatutCommande.EnCours;
        return _selectedId == null;
    }

    private bool SelectRow(int id)
    {
        if (GridCommandes.ItemsSource is not IEnumerable<CommandeRow> rows) return false;
        var row = rows.FirstOrDefault(r => r.Id == id);
        if (row == null) return false;
        GridCommandes.SelectedItem = row;
        GridCommandes.ScrollIntoView(row);
        return true;
    }

    /// <summary>Recharge puis sélectionne la ligne, même hors page/filtres actifs (voir TablesView).</summary>
    private async Task ReloadAndSelectRowAsync(int id)
    {
        await LoadCommandesAsync();
        if (SelectRow(id)) return;

        Pager.ResetPage();
        await LoadCommandesAsync();
        if (SelectRow(id)) return;

        TxtRecherche.Text = string.Empty;
        DpFiltreDate.SelectedDate = null;
        CmbFiltreStatut.SelectedIndex = 0;
        Pager.ResetPage();
        while (true)
        {
            await LoadCommandesAsync();
            if (SelectRow(id)) return;
            if (Pager.CurrentPage >= Pager.TotalPages) return;
            Pager.GoToPage(Pager.CurrentPage + 1);
        }
    }

    private void ResetForm()
    {
        _selectedId = null;
        GridCommandes.SelectedItem = null;
        CmbReservation.SelectedIndex = CmbReservation.Items.Count > 0 ? 0 : -1;
        TxtStatut.Text = "Nouvelle commande (en cours)";
        TxtQuantite.Text = "1";
        _lignes.Clear();
        RecalculerTotalUi();
    }

    private void ShowMessage(string message, bool isError)
    {
        TxtMessage.Text = message;
        TxtMessage.Foreground = new SolidColorBrush(isError ? Color.FromRgb(181, 74, 74) : Color.FromRgb(46, 125, 91));
        TxtMessage.Visibility = Visibility.Visible;
    }
    private void HideMessage() { TxtMessage.Text = string.Empty; TxtMessage.Visibility = Visibility.Collapsed; }

    private static string LibelleStatut(StatutCommande s) => s switch
    {
        StatutCommande.EnCours => "En cours",
        StatutCommande.Terminee => "Terminée",
        StatutCommande.Annulee => "Annulée",
        _ => s.ToString()
    };

    private sealed class CommandeRow
    {
        public int Id { get; set; }
        public string NumeroCommande { get; set; } = string.Empty;
        public string ClientNom { get; set; } = string.Empty;
        public string ReservationNumero { get; set; } = string.Empty;
        public string DateAffiche { get; set; } = string.Empty;
        public int NombrePlats { get; set; }
        public decimal Total { get; set; }
        public string TotalAffiche { get; set; } = string.Empty;
        public StatutCommande Statut { get; set; }
        public string StatutAffiche { get; set; } = string.Empty;
    }

    private sealed class LigneCommandeVm
    {
        public int PlatId { get; set; }
        public string PlatNom { get; set; } = string.Empty;
        public decimal PrixUnitaire { get; set; }
        public string PrixUnitaireAffiche => PrixUnitaire.ToString("0.00");
        public int Quantite { get; set; }
        public decimal SousTotal { get; set; }
        public string SousTotalAffiche => SousTotal.ToString("0.00");
    }

    private sealed class PlatItem { public int Id { get; set; } public string Label { get; set; } = string.Empty; public string Nom { get; set; } = string.Empty; public decimal Prix { get; set; } }
    private sealed class ReservationItem { public int? Id { get; set; } public string Label { get; set; } = string.Empty; }
    private sealed class StatutFilterItem { public StatutCommande? Value { get; set; } public string Label { get; set; } = string.Empty; }
}
