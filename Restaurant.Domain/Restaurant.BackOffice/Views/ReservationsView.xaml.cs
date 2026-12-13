using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Win32;
using Restaurant.Application.Interfaces;
using Restaurant.BackOffice.Services;
using Restaurant.Domain.Entities;
using Restaurant.Domain.Enums;
using Restaurant.Infrastructure.Services;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Restaurant.BackOffice.Views;

public partial class ReservationsView : UserControl
{
    private int? _selectedId;
    private bool _suppressCreneauReload;

    public ReservationsView()
    {
        InitializeComponent();
        Pager.PageChanged += async (_, _) => await LoadReservationsAsync();
        Loaded += async (_, _) => await InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        _suppressCreneauReload = true;
        try
        {
            // Saisie d'heure moderne : liste déroulante éditable par pas de 30 minutes (format HH:mm)
            var heures = Enumerable.Range(0, 48).Select(i => TimeSpan.FromMinutes(i * 30).ToString(@"hh\:mm")).ToList();
            TxtHeureDebut.ItemsSource = heures;
            TxtHeureFin.ItemsSource = heures;
            TxtHeureDebut.Text = "19:00";
            TxtHeureFin.Text = "21:00";
            DpDate.SelectedDate = DateTime.Today;
            CmbFiltreStatut.ItemsSource = BuildStatutFilterItems();
            CmbFiltreStatut.SelectedIndex = 0;
            CmbStatutForm.ItemsSource = Enum.GetValues<StatutReservation>().Select(s => new StatutItem { Value = s, Label = LibelleStatut(s) }).ToList();
            CmbStatutForm.DisplayMemberPath = nameof(StatutItem.Label);
            CmbStatutForm.SelectedValuePath = nameof(StatutItem.Value);
            CmbStatutForm.SelectedValue = StatutReservation.EnAttente;

            await LoadReferenceDataAsync();
        }
        finally
        {
            _suppressCreneauReload = false;
        }

        await LoadReservationsAsync();
        await ReloadTablesDisponiblesAsync();
    }

    private static List<StatutItem> BuildStatutFilterItems()
    {
        var list = new List<StatutItem> { new() { Value = null, Label = "Tous les statuts" } };
        list.AddRange(Enum.GetValues<StatutReservation>().Select(s => new StatutItem { Value = s, Label = LibelleStatut(s) }));
        return list;
    }

    private async Task LoadReferenceDataAsync()
    {
        using var db = AppDb.CreateContext();

        var clients = await db.Clients.AsNoTracking()
            .OrderBy(c => c.Nom).ThenBy(c => c.Prenom)
            .Select(c => new ClientItem { Id = c.Id, Label = c.Nom + " " + c.Prenom + " (" + c.Email + ")" })
            .ToListAsync();
        CmbClient.ItemsSource = clients;

        var tables = await db.TablesRestaurant.AsNoTracking()
            .OrderBy(t => t.Numero)
            .Select(t => new TableFilterItem { Id = t.Id, Label = "Table " + t.Numero + " (" + t.Capacite + " pers.)" })
            .ToListAsync();
        var filterTables = new List<TableFilterItem> { new() { Id = null, Label = "Toutes les tables" } };
        filterTables.AddRange(tables);
        CmbFiltreTable.ItemsSource = filterTables;
        CmbFiltreTable.SelectedIndex = 0;
    }

    private async Task LoadReservationsAsync()
    {
        try
        {
            using var db = AppDb.CreateContext();
            var query = db.Reservations
                .AsNoTracking()
                .Include(r => r.Client)
                .Include(r => r.TableRestaurant)
                .AsQueryable();

            var nom = TxtRechercheClient.Text?.Trim();
            if (!string.IsNullOrWhiteSpace(nom))
            {
                var pattern = $"%{nom}%";
                query = query.Where(r =>
                    EF.Functions.Like(r.Client.Nom, pattern) ||
                    EF.Functions.Like(r.Client.Prenom, pattern) ||
                    EF.Functions.Like((r.Client.Prenom + " " + r.Client.Nom), pattern) ||
                    EF.Functions.Like((r.Client.Nom + " " + r.Client.Prenom), pattern));
            }

            var numTxt = TxtRechercheNumero.Text?.Trim();
            if (!string.IsNullOrWhiteSpace(numTxt))
            {
                if (int.TryParse(numTxt, out var num))
                    query = query.Where(r => r.Id == num);
                else
                {
                    ShowMessage("Le numéro de réservation doit être un nombre entier.", true);
                    return;
                }
            }

            if (DpFiltreDate.SelectedDate.HasValue)
            {
                var d = DpFiltreDate.SelectedDate.Value.Date;
                query = query.Where(r => r.DateReservation.Date == d);
            }

            if (CmbFiltreTable.SelectedValue is int tableId)
                query = query.Where(r => r.TableRestaurantId == tableId);

            if (CmbFiltreStatut.SelectedItem is StatutItem { Value: not null } statutItem)
                query = query.Where(r => r.Statut == statutItem.Value);

            var total = await query.CountAsync();
            if (Pager.SetTotal(total)) { await LoadReservationsAsync(); return; }

            var rows = await query
                .OrderByDescending(r => r.DateReservation)
                .ThenByDescending(r => r.HeureDebut)
                .ThenByDescending(r => r.Id)
                .Select(r => new ReservationRow
                {
                    Id = r.Id,
                    NumeroReservation = "RES-" + r.Id,
                    ClientNom = r.Client.Prenom + " " + r.Client.Nom,
                    ClientId = r.ClientId,
                    TableNumero = r.TableRestaurant.Numero,
                    TableRestaurantId = r.TableRestaurantId,
                    DateReservation = r.DateReservation,
                    HeureDebut = r.HeureDebut,
                    HeureFin = r.HeureFin,
                    HeureDebutAffiche = r.HeureDebut.ToString(@"hh\:mm"),
                    HeureFinAffiche = r.HeureFin.ToString(@"hh\:mm"),
                    NombrePersonnes = r.NombrePersonnes,
                    Statut = r.Statut,
                    StatutLibelle = LibelleStatut(r.Statut),
                    Notes = r.Notes
                })
                .Skip(Pager.Skip).Take(Pager.PageSize)
                .ToListAsync();

            GridReservations.ItemsSource = rows;
            TxtCount.Text = $"({total} réservation(s))";
        }
        catch (Exception ex)
        {
            ShowMessage("Erreur lors du chargement des réservations : " + ex.Message, true);
        }
    }

    private async void Rechercher_Click(object sender, RoutedEventArgs e) { Pager.ResetPage(); await LoadReservationsAsync(); }
    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        Pager.ResetPage();
        await LoadReferenceDataAsync();
        await LoadReservationsAsync();
        await ReloadTablesDisponiblesAsync();
    }

    private async void Reinitialiser_Click(object sender, RoutedEventArgs e)
    {
        TxtRechercheClient.Text = string.Empty;
        TxtRechercheNumero.Text = string.Empty;
        DpFiltreDate.SelectedDate = null;
        CmbFiltreTable.SelectedIndex = 0;
        CmbFiltreStatut.SelectedIndex = 0;
        Pager.ResetPage();
        await LoadReservationsAsync();
    }

    private async void ExporterCsv_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dlg = new SaveFileDialog { Title = "Exporter les réservations (CSV)", Filter = "Fichiers CSV (*.csv)|*.csv", FileName = "reservations.csv" };
            if (dlg.ShowDialog() != true) return;
            using var scope = App.Services.CreateScope();
            var svc = scope.ServiceProvider.GetRequiredService<ICsvService>();
            var contenu = await svc.ExporterReservationsAsync();
            await File.WriteAllTextAsync(dlg.FileName, contenu, new UTF8Encoding(true));
            ShowMessage($"Export terminé : les réservations ont été écrites dans « {dlg.FileName} ».", false);
        }
        catch (Exception ex) { ShowMessage("Erreur lors de l'export CSV : " + ex.Message, true); }
    }

    private async void ImporterCsv_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dlg = new OpenFileDialog { Title = "Importer des réservations (CSV)", Filter = "Fichiers CSV (*.csv)|*.csv" };
            if (dlg.ShowDialog() != true) return;
            var contenu = await File.ReadAllTextAsync(dlg.FileName, Encoding.UTF8);
            using var scope = App.Services.CreateScope();
            var svc = scope.ServiceProvider.GetRequiredService<ICsvService>();
            var result = await svc.ImporterReservationsAsync(contenu);
            Pager.ResetPage();
            await LoadReservationsAsync();
            var message = $"Import terminé : {result.Importes} réservation(s) importée(s), {result.Erreurs.Count} ligne(s) rejetée(s).";
            if (result.Erreurs.Count > 0)
                message += "\n" + string.Join("\n", result.Erreurs.Take(15)) + (result.Erreurs.Count > 15 ? $"\n… et {result.Erreurs.Count - 15} erreur(s) supplémentaire(s)." : string.Empty);
            ShowMessage(message, result.Erreurs.Count > 0);
        }
        catch (Exception ex) { ShowMessage("Erreur lors de l'import CSV : " + ex.Message, true); }
    }

    private async void GridReservations_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (GridReservations.SelectedItem is not ReservationRow row) return;
        _selectedId = row.Id;
        _suppressCreneauReload = true;
        try
        {
            CmbClient.SelectedValue = row.ClientId;
            DpDate.SelectedDate = row.DateReservation.Date;
            TxtHeureDebut.Text = row.HeureDebut.ToString(@"hh\:mm");
            TxtHeureFin.Text = row.HeureFin.ToString(@"hh\:mm");
            TxtNbPersonnes.Text = row.NombrePersonnes.ToString();
            CmbStatutForm.SelectedValue = row.Statut;
            TxtNotes.Text = row.Notes ?? string.Empty;
            TxtSelectionInfo.Text = $"Sélection : RES-{row.Id} | {row.ClientNom} | Table {row.TableNumero} | {row.DateReservation:dd/MM/yyyy} {row.HeureDebutAffiche}-{row.HeureFinAffiche} | {row.StatutLibelle}";
        }
        finally
        {
            _suppressCreneauReload = false;
        }
        await ReloadTablesDisponiblesAsync(row.TableRestaurantId);
        HideMessage();
    }

    private async void Creneau_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressCreneauReload) return;
        if (!IsLoaded) return;
        await ReloadTablesDisponiblesAsync(_selectedId.HasValue ? GetSelectedTableIdFromForm() : null);
    }

    private async void Creneau_Changed(object sender, TextChangedEventArgs e)
    {
        if (_suppressCreneauReload) return;
        if (!IsLoaded) return;
        // avoid reloading on every keystroke when invalid; only reload when basic parse is ok
        if (int.TryParse(TxtNbPersonnes.Text?.Trim(), out var nb) && nb > 0
            && TimeSpan.TryParse(TxtHeureDebut.Text?.Trim(), out _)
            && TimeSpan.TryParse(TxtHeureFin.Text?.Trim(), out _)
            && DpDate.SelectedDate.HasValue)
        {
            await ReloadTablesDisponiblesAsync(_selectedId.HasValue ? GetSelectedTableIdFromForm() : null);
        }
    }

    private int? GetSelectedTableIdFromForm()
    {
        return CmbTable.SelectedValue is int id ? id : null;
    }

    private async void RechargerTables_Click(object sender, RoutedEventArgs e) => await ReloadTablesDisponiblesAsync(_selectedId.HasValue ? GetSelectedTableIdFromForm() : null);

    private async Task ReloadTablesDisponiblesAsync(int? preferredTableId = null)
    {
        try
        {
            if (DpDate.SelectedDate == null) return;
            var debutOk = TimeSpan.TryParse(TxtHeureDebut.Text?.Trim(), out var debut);
            var finOk = TimeSpan.TryParse(TxtHeureFin.Text?.Trim(), out var fin);
            var erreurBrush = new SolidColorBrush(Color.FromRgb(198, 91, 85));
            var ligneBrush = (Brush)FindResource("LineBrush");
            TxtHeureDebut.BorderBrush = debutOk ? ligneBrush : erreurBrush;
            TxtHeureFin.BorderBrush = finOk && (!debutOk || fin > debut) ? ligneBrush : erreurBrush;
            if (!debutOk || !finOk) return;
            if (!int.TryParse(TxtNbPersonnes.Text?.Trim(), out var nb) || nb <= 0) return;
            if (fin <= debut) return;

            using var db = AppDb.CreateContext();
            var service = new ReservationService(db);
            var tables = await service.GetTablesDisponiblesAsync(DpDate.SelectedDate.Value.Date, debut, fin, nb, _selectedId);

            var list = tables.Select(t => new TableOption
            {
                Id = t.Id,
                Label = $"Table {t.Numero} - {t.Capacite} pers." + (string.IsNullOrWhiteSpace(t.Zone) ? "" : $" ({t.Zone})")
            }).ToList();

            // When editing, ensure the currently assigned table stays selectable if compatible
            if (_selectedId.HasValue && preferredTableId.HasValue && !list.Any(x => x.Id == preferredTableId.Value))
            {
                var current = await db.TablesRestaurant.AsNoTracking().FirstOrDefaultAsync(t => t.Id == preferredTableId.Value);
                if (current != null && current.EstActive && current.Capacite >= nb)
                {
                    // Show it (may be the same slot, excluded by service; or warn via label)
                    list.Insert(0, new TableOption { Id = current.Id, Label = $"Table {current.Numero} - {current.Capacite} pers. (table actuelle)" });
                }
            }

            CmbTable.ItemsSource = list;
            if (preferredTableId.HasValue && list.Any(x => x.Id == preferredTableId.Value))
                CmbTable.SelectedValue = preferredTableId.Value;
            else if (list.Count > 0)
                CmbTable.SelectedIndex = 0;
            else
                CmbTable.SelectedIndex = -1;
        }
        catch (Exception ex)
        {
            ShowMessage("Erreur lors du chargement des tables disponibles : " + ex.Message, true);
        }
    }

    private async void Ajouter_Click(object sender, RoutedEventArgs e)
    {
        if (!TryReadForm(out var model, out var error))
        {
            ShowMessage(error, true);
            return;
        }

        var confirm = ConfirmDialog.Confirm(this, "Confirmer la création de cette réservation ?");
        if (!confirm) return;

        try
        {
            using var db = AppDb.CreateContext();
            var service = new ReservationService(db);
            var reservation = new Reservation
            {
                ClientId = model.ClientId,
                TableRestaurantId = model.TableId,
                DateReservation = model.Date.Date,
                HeureDebut = model.HeureDebut,
                HeureFin = model.HeureFin,
                NombrePersonnes = model.NombrePersonnes,
                Statut = model.Statut,
                Notes = model.Notes
            };

            var created = await service.CreerReservationAsync(reservation);
            await ReloadAndSelectRowAsync(created.Id);
            await ReloadTablesDisponiblesAsync(created.TableRestaurantId);
            ShowMessage($"Réservation RES-{created.Id} créée avec succès.", false);
        }
        catch (InvalidOperationException ex)
        {
            ShowMessage(ex.Message, true);
            await ReloadTablesDisponiblesAsync(GetSelectedTableIdFromForm());
        }
        catch (DbUpdateException)
        {
            ShowMessage("Impossible d'enregistrer la réservation. Vérifiez les données saisies.", true);
        }
        catch (Exception ex)
        {
            ShowMessage("Erreur lors de la création : " + ex.Message, true);
        }
    }

    private async void Modifier_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedId == null)
        {
            ShowMessage("Veuillez sélectionner une réservation à modifier.", true);
            return;
        }
        if (!TryReadForm(out var model, out var error))
        {
            ShowMessage(error, true);
            return;
        }

        var confirm = ConfirmDialog.Confirm(this, $"Confirmer la modification de la réservation RES-{_selectedId.Value} ?");
        if (!confirm) return;

        try
        {
            using var db = AppDb.CreateContext();
            var service = new ReservationService(db);
            var reservation = new Reservation
            {
                Id = _selectedId.Value,
                ClientId = model.ClientId,
                TableRestaurantId = model.TableId,
                DateReservation = model.Date.Date,
                HeureDebut = model.HeureDebut,
                HeureFin = model.HeureFin,
                NombrePersonnes = model.NombrePersonnes,
                Statut = model.Statut,
                Notes = model.Notes
            };

            var updated = await service.ModifierReservationAsync(reservation);
            await ReloadAndSelectRowAsync(updated.Id);
            await ReloadTablesDisponiblesAsync(updated.TableRestaurantId);
            ShowMessage($"Réservation RES-{updated.Id} modifiée avec succès.", false);
        }
        catch (InvalidOperationException ex)
        {
            ShowMessage(ex.Message, true);
            await ReloadTablesDisponiblesAsync(GetSelectedTableIdFromForm());
        }
        catch (DbUpdateException)
        {
            ShowMessage("Impossible de modifier la réservation. Vérifiez les données saisies.", true);
        }
        catch (Exception ex)
        {
            ShowMessage("Erreur lors de la modification : " + ex.Message, true);
        }
    }

    private async void Confirmer_Click(object sender, RoutedEventArgs e) => await ChangeStatusAsync(StatutReservation.Confirmee, "confirmer");
    private async void Refuser_Click(object sender, RoutedEventArgs e)
    {
        if (GridReservations.SelectedItem is ReservationRow row && row.Statut != StatutReservation.EnAttente)
        {
            ShowMessage("Seules les réservations en attente peuvent être refusées.", true);
            return;
        }
        await ChangeStatusAsync(StatutReservation.Annulee, "refuser");
    }
    private async void Annuler_Click(object sender, RoutedEventArgs e) => await ChangeStatusAsync(StatutReservation.Annulee, "annuler");
    private async void Terminer_Click(object sender, RoutedEventArgs e) => await ChangeStatusAsync(StatutReservation.Terminee, "marquer comme terminée");
    private async void NonHonoree_Click(object sender, RoutedEventArgs e) => await ChangeStatusAsync(StatutReservation.NonHonoree, "marquer comme non honorée");

    private async Task ChangeStatusAsync(StatutReservation nouveauStatut, string actionLabel)
    {
        if (_selectedId == null)
        {
            ShowMessage("Veuillez sélectionner une réservation.", true);
            return;
        }

        if (nouveauStatut == StatutReservation.Annulee)
        {
            // Distinguish message a bit based on button intent
        }

        var confirm = ConfirmDialog.Confirm(this, $"Confirmer l'action : {actionLabel} la réservation RES-{_selectedId.Value} ?", danger: nouveauStatut == StatutReservation.Annulee);
        if (!confirm) return;

        try
        {
            using var db = AppDb.CreateContext();
            var service = new ReservationService(db);
            var updated = await service.ChangerStatutAsync(_selectedId.Value, nouveauStatut);
            await ReloadAndSelectRowAsync(updated.Id);
            await ReloadTablesDisponiblesAsync(updated.TableRestaurantId);
            ShowMessage($"Réservation RES-{updated.Id} : statut mis à jour vers « {LibelleStatut(updated.Statut)} ».", false);
        }
        catch (InvalidOperationException ex)
        {
            ShowMessage(ex.Message, true);
        }
        catch (Exception ex)
        {
            ShowMessage("Erreur lors du changement de statut : " + ex.Message, true);
        }
    }

    private void Details_Click(object sender, RoutedEventArgs e)
    {
        if (GridReservations.SelectedItem is not ReservationRow row)
        {
            ShowMessage("Veuillez sélectionner une réservation pour voir les détails.", true);
            return;
        }

        var details =
            $"Réservation : RES-{row.Id}\n" +
            $"Client : {row.ClientNom}\n" +
            $"Table : {row.TableNumero}\n" +
            $"Date : {row.DateReservation:dd/MM/yyyy}\n" +
            $"Heure : {row.HeureDebutAffiche} - {row.HeureFinAffiche}\n" +
            $"Nombre de personnes : {row.NombrePersonnes}\n" +
            $"Statut : {row.StatutLibelle}\n" +
            $"Notes : {(string.IsNullOrWhiteSpace(row.Notes) ? "(aucune)" : row.Notes)}";

        ConfirmDialog.Info(this, details, $"Détails réservation RES-{row.Id}");
    }

    private void Vider_Click(object sender, RoutedEventArgs e)
    {
        _suppressCreneauReload = true;
        try
        {
            _selectedId = null;
            GridReservations.SelectedItem = null;
            CmbClient.SelectedIndex = -1;
            DpDate.SelectedDate = DateTime.Today;
            TxtHeureDebut.Text = "19:00";
            TxtHeureFin.Text = "21:00";
            TxtNbPersonnes.Text = "2";
            CmbStatutForm.SelectedValue = StatutReservation.EnAttente;
            TxtNotes.Text = string.Empty;
            TxtSelectionInfo.Text = "Aucune réservation sélectionnée.";
        }
        finally
        {
            _suppressCreneauReload = false;
        }
        HideMessage();
        _ = ReloadTablesDisponiblesAsync();
    }

    private bool TryReadForm(out ReservationFormModel model, out string error)
    {
        model = new ReservationFormModel();
        error = string.Empty;

        if (CmbClient.SelectedValue is not int clientId || clientId <= 0)
        {
            error = "Veuillez sélectionner un client.";
            return false;
        }
        if (DpDate.SelectedDate == null)
        {
            error = "Veuillez sélectionner une date.";
            return false;
        }
        if (!TimeSpan.TryParseExact(TxtHeureDebut.Text?.Trim(), @"hh\:mm", CultureInfo.InvariantCulture, out var heureDebut) &&
            !TimeSpan.TryParse(TxtHeureDebut.Text?.Trim(), out heureDebut))
        {
            error = "L'heure de début est invalide (format attendu HH:mm).";
            return false;
        }
        if (!TimeSpan.TryParseExact(TxtHeureFin.Text?.Trim(), @"hh\:mm", CultureInfo.InvariantCulture, out var heureFin) &&
            !TimeSpan.TryParse(TxtHeureFin.Text?.Trim(), out heureFin))
        {
            error = "L'heure de fin est invalide (format attendu HH:mm).";
            return false;
        }
        if (heureFin <= heureDebut)
        {
            error = "L'heure de fin doit être après l'heure de début.";
            return false;
        }
        if (!int.TryParse(TxtNbPersonnes.Text?.Trim(), out var nb) || nb <= 0)
        {
            error = "Le nombre de personnes doit être un entier supérieur à 0.";
            return false;
        }
        if (CmbTable.SelectedValue is not int tableId || tableId <= 0)
        {
            error = "Veuillez sélectionner une table disponible.";
            return false;
        }

        var statut = CmbStatutForm.SelectedValue is StatutReservation s ? s : StatutReservation.EnAttente;

        model = new ReservationFormModel
        {
            ClientId = clientId,
            TableId = tableId,
            Date = DpDate.SelectedDate.Value.Date,
            HeureDebut = heureDebut,
            HeureFin = heureFin,
            NombrePersonnes = nb,
            Statut = statut,
            Notes = string.IsNullOrWhiteSpace(TxtNotes.Text) ? null : TxtNotes.Text.Trim()
        };

        return true;
    }

    private bool SelectRowById(int id)
    {
        if (GridReservations.ItemsSource is not IEnumerable<ReservationRow> rows) return false;
        var row = rows.FirstOrDefault(r => r.Id == id);
        if (row == null) return false;
        GridReservations.SelectedItem = row;
        GridReservations.ScrollIntoView(row);
        return true;
    }

    /// <summary>Recharge puis sélectionne la ligne, même hors page/filtres actifs (voir TablesView).</summary>
    private async Task ReloadAndSelectRowAsync(int id)
    {
        await LoadReservationsAsync();
        if (SelectRowById(id)) return;

        Pager.ResetPage();
        await LoadReservationsAsync();
        if (SelectRowById(id)) return;

        TxtRechercheClient.Text = string.Empty;
        TxtRechercheNumero.Text = string.Empty;
        DpFiltreDate.SelectedDate = null;
        CmbFiltreTable.SelectedIndex = 0;
        CmbFiltreStatut.SelectedIndex = 0;
        Pager.ResetPage();
        while (true)
        {
            await LoadReservationsAsync();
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

    private static string LibelleStatut(StatutReservation statut) => statut switch
    {
        StatutReservation.EnAttente => "En attente",
        StatutReservation.Confirmee => "Confirmée",
        StatutReservation.Annulee => "Annulée",
        StatutReservation.Terminee => "Terminée",
        StatutReservation.NonHonoree => "Non honorée",
        _ => statut.ToString()
    };

    private sealed class ReservationRow
    {
        public int Id { get; set; }
        public string NumeroReservation { get; set; } = string.Empty;
        public string ClientNom { get; set; } = string.Empty;
        public int ClientId { get; set; }
        public string TableNumero { get; set; } = string.Empty;
        public int TableRestaurantId { get; set; }
        public DateTime DateReservation { get; set; }
        public TimeSpan HeureDebut { get; set; }
        public TimeSpan HeureFin { get; set; }
        public string HeureDebutAffiche { get; set; } = string.Empty;
        public string HeureFinAffiche { get; set; } = string.Empty;
        public int NombrePersonnes { get; set; }
        public StatutReservation Statut { get; set; }
        public string StatutLibelle { get; set; } = string.Empty;
        public string? Notes { get; set; }
    }

    private sealed class ClientItem { public int Id { get; set; } public string Label { get; set; } = string.Empty; }
    private sealed class TableFilterItem { public int? Id { get; set; } public string Label { get; set; } = string.Empty; }
    private sealed class TableOption { public int Id { get; set; } public string Label { get; set; } = string.Empty; }
    private sealed class StatutItem { public StatutReservation? Value { get; set; } public string Label { get; set; } = string.Empty; }
    private sealed class ReservationFormModel
    {
        public int ClientId { get; set; }
        public int TableId { get; set; }
        public DateTime Date { get; set; }
        public TimeSpan HeureDebut { get; set; }
        public TimeSpan HeureFin { get; set; }
        public int NombrePersonnes { get; set; }
        public StatutReservation Statut { get; set; }
        public string? Notes { get; set; }
    }
}

