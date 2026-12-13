using Microsoft.EntityFrameworkCore;
using Restaurant.BackOffice.Services;
using Restaurant.Domain.Entities;
using Restaurant.Domain.Enums;
using Restaurant.Infrastructure.Services;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Restaurant.BackOffice.Views;

public partial class PaiementsView : UserControl
{
    private int? _selectedId;

    public PaiementsView()
    {
        InitializeComponent();
        Pager.PageChanged += async (_, _) => await LoadPaiementsAsync();
        Loaded += async (_, _) => await InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        CmbFiltreMoyen.ItemsSource = BuildMoyenFilterItems();
        CmbFiltreMoyen.SelectedIndex = 0;
        CmbFiltreStatut.ItemsSource = BuildStatutFilterItems();
        CmbFiltreStatut.SelectedIndex = 0;
        CmbMoyen.ItemsSource = Enum.GetValues<MoyenPaiement>().Select(m => new OptionItem<MoyenPaiement> { Value = m, Label = LibelleMoyen(m) }).ToList();
        CmbMoyen.SelectedValue = MoyenPaiement.Especes;
        CmbStatut.ItemsSource = BuildStatutFormItems();
        CmbStatut.SelectedValue = StatutPaiement.Paye;
        DpDatePaiement.SelectedDate = DateTime.Today;

        await LoadCommandesAsync();
        await LoadPaiementsAsync();
        ResetSolde();
    }

    private static List<OptionItem<MoyenPaiement?>> BuildMoyenFilterItems()
    {
        var list = new List<OptionItem<MoyenPaiement?>> { new() { Value = null, Label = "Tous les moyens" } };
        list.AddRange(Enum.GetValues<MoyenPaiement>().Select(m => new OptionItem<MoyenPaiement?> { Value = m, Label = LibelleMoyen(m) }));
        return list;
    }
    private static List<OptionItem<StatutPaiement?>> BuildStatutFilterItems()
    {
        var list = new List<OptionItem<StatutPaiement?>> { new() { Value = null, Label = "Tous les statuts" } };
        list.AddRange(Enum.GetValues<StatutPaiement>().Select(s => new OptionItem<StatutPaiement?> { Value = s, Label = LibelleStatut(s) }));
        return list;
    }
    private static List<OptionItem<StatutPaiement>> BuildStatutFormItems() =>
        new()
        {
            new OptionItem<StatutPaiement> { Value = StatutPaiement.EnAttente, Label = LibelleStatut(StatutPaiement.EnAttente) },
            new OptionItem<StatutPaiement> { Value = StatutPaiement.Paye, Label = LibelleStatut(StatutPaiement.Paye) },
            new OptionItem<StatutPaiement> { Value = StatutPaiement.Echoue, Label = LibelleStatut(StatutPaiement.Echoue) },
            new OptionItem<StatutPaiement> { Value = StatutPaiement.Annule, Label = LibelleStatut(StatutPaiement.Annule) }
        };

    private async Task LoadCommandesAsync()
    {
        try
        {
            using var db = AppDb.CreateContext();
            var commandes = await db.Commandes.AsNoTracking()
                .Include(c => c.Reservation).ThenInclude(r => r!.Client)
                .OrderByDescending(c => c.DateCommande).ThenByDescending(c => c.Id)
                .ToListAsync();
            var items = commandes.Select(c => new CommandeItem
            {
                Id = c.Id,
                Label = $"CMD-{c.Id} | {(c.Reservation?.Client != null ? c.Reservation.Client.Nom + " " + c.Reservation.Client.Prenom : "Sans client")} | {c.Total:0.00} DH | {LibelleStatutCommande(c.Statut)}"
            }).ToList();
            CmbCommande.ItemsSource = items;
            if (items.Count > 0 && CmbCommande.SelectedValue == null)
                CmbCommande.SelectedIndex = 0;
        }
        catch (Exception ex) { ShowMessage("Erreur lors du chargement des commandes : " + ex.Message, true); }
    }

    private async Task LoadPaiementsAsync()
    {
        try
        {
            using var db = AppDb.CreateContext();
            var query = db.Paiements.AsNoTracking()
                .Include(p => p.Commande).ThenInclude(c => c.Reservation).ThenInclude(r => r!.Client)
                .AsQueryable();

            var cmdText = (TxtFiltreCommande.Text ?? string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(cmdText))
            {
                if (int.TryParse(cmdText.Replace("CMD-", "", StringComparison.OrdinalIgnoreCase).Trim(), out var cmdId))
                    query = query.Where(p => p.CommandeId == cmdId);
                else
                {
                    ShowMessage("Le numéro de commande doit être un nombre (ex: 12 ou CMD-12).", true);
                    return;
                }
            }

            var client = (TxtFiltreClient.Text ?? string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(client))
            {
                var pattern = $"%{client}%";
                query = query.Where(p => p.Commande.Reservation != null && (
                    EF.Functions.Like(p.Commande.Reservation.Client.Nom, pattern) ||
                    EF.Functions.Like(p.Commande.Reservation.Client.Prenom, pattern) ||
                    EF.Functions.Like(p.Commande.Reservation.Client.Nom + " " + p.Commande.Reservation.Client.Prenom, pattern) ||
                    EF.Functions.Like(p.Commande.Reservation.Client.Prenom + " " + p.Commande.Reservation.Client.Nom, pattern)));
            }

            if (DpFiltreDate.SelectedDate.HasValue)
            {
                var d = DpFiltreDate.SelectedDate.Value.Date;
                query = query.Where(p => p.DatePaiement.Date == d);
            }
            if (CmbFiltreMoyen.SelectedItem is OptionItem<MoyenPaiement?> { Value: not null } m)
                query = query.Where(p => p.MoyenPaiement == m.Value);
            if (CmbFiltreStatut.SelectedItem is OptionItem<StatutPaiement?> { Value: not null } s)
                query = query.Where(p => p.Statut == s.Value);

            var total = await query.CountAsync();
            if (Pager.SetTotal(total)) { await LoadPaiementsAsync(); return; }

            var rows = await query.OrderByDescending(p => p.DatePaiement).ThenByDescending(p => p.Id)
                .Select(p => new PaiementRow
                {
                    Id = p.Id,
                    NumeroPaiement = "PAY-" + p.Id,
                    CommandeId = p.CommandeId,
                    NumeroCommande = "CMD-" + p.CommandeId,
                    ClientNom = p.Commande.Reservation != null ? (p.Commande.Reservation.Client.Nom + " " + p.Commande.Reservation.Client.Prenom) : "(Sans client)",
                    Montant = p.Montant,
                    MontantAffiche = p.Montant.ToString("0.00"),
                    DateAffiche = p.DatePaiement.ToLocalTime().ToString("dd/MM/yyyy HH:mm"),
                    MoyenPaiement = p.MoyenPaiement,
                    MoyenAffiche = LibelleMoyen(p.MoyenPaiement),
                    Statut = p.Statut,
                    StatutAffiche = LibelleStatut(p.Statut),
                    DatePaiement = p.DatePaiement
                }).Skip(Pager.Skip).Take(Pager.PageSize).ToListAsync();

            GridPaiements.ItemsSource = rows;
            TxtCount.Text = $"({total} paiement(s))";
        }
        catch (Exception ex) { ShowMessage("Erreur lors du chargement des paiements : " + ex.Message, true); }
    }

    private async void GridPaiements_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (GridPaiements.SelectedItem is not PaiementRow row) return;
        await LoadPaiementDetailsAsync(row.Id);
    }

    private async Task LoadPaiementDetailsAsync(int id)
    {
        try
        {
            using var db = AppDb.CreateContext();
            var svc = new PaiementService(db);
            var p = await svc.GetDetailsAsync(id);
            if (p == null) { ShowMessage("Paiement introuvable. Actualisez la liste.", true); return; }

            _selectedId = p.Id;
            EnsureCommandeItem(p.CommandeId, p.Commande);
            CmbCommande.SelectedValue = p.CommandeId;
            CmbCommande.IsEnabled = false; // commande d'un paiement existant non modifiable
            TxtMontant.Text = p.Montant.ToString("0.00", CultureInfo.InvariantCulture);
            DpDatePaiement.SelectedDate = p.DatePaiement.ToLocalTime().Date;
            CmbMoyen.SelectedValue = p.MoyenPaiement;
            EnsureStatutItem(p.Statut);
            CmbStatut.SelectedValue = p.Statut;
            await RefreshSoldeAsync(p.CommandeId);
            HideMessage();
        }
        catch (Exception ex) { ShowMessage("Erreur lors du chargement du paiement : " + ex.Message, true); }
    }

    private void EnsureCommandeItem(int commandeId, Commande? commande)
    {
        if (CmbCommande.ItemsSource is not List<CommandeItem> list) return;
        if (list.Any(x => x.Id == commandeId)) return;
        var client = commande?.Reservation?.Client != null ? $"{commande.Reservation.Client.Nom} {commande.Reservation.Client.Prenom}" : "Sans client";
        var total = commande?.Total ?? 0;
        list.Insert(0, new CommandeItem { Id = commandeId, Label = $"CMD-{commandeId} | {client} | {total:0.00} DH" });
        CmbCommande.ItemsSource = null;
        CmbCommande.ItemsSource = list;
    }

    private void EnsureStatutItem(StatutPaiement statut)
    {
        if (CmbStatut.ItemsSource is not List<OptionItem<StatutPaiement>> list) return;
        if (list.Any(x => x.Value.Equals(statut))) return;
        list.Add(new OptionItem<StatutPaiement> { Value = statut, Label = LibelleStatut(statut) });
        CmbStatut.ItemsSource = null;
        CmbStatut.ItemsSource = list;
    }

    private async void CmbCommande_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CmbCommande.SelectedValue is int cmdId)
            await RefreshSoldeAsync(cmdId);
    }

    private async Task RefreshSoldeAsync(int commandeId)
    {
        try
        {
            using var db = AppDb.CreateContext();
            var svc = new PaiementService(db);
            var solde = await svc.GetSoldeCommandeAsync(commandeId);
            TxtSoldeCommande.Text = $"N° commande : {solde.NumeroCommande}";
            TxtSoldeClient.Text = $"Client : {solde.ClientNom}";
            TxtSoldeDate.Text = $"Date commande : {solde.DateCommande.ToLocalTime():dd/MM/yyyy HH:mm}";
            TxtSoldeTotal.Text = $"Total commande : {solde.TotalCommande:0.00} DH";
            TxtSoldePaye.Text = $"Total déjà payé : {solde.TotalPaye:0.00} DH";
            TxtSoldeRestant.Text = $"Montant restant : {solde.MontantRestant:0.00} DH";
            TxtSoldeEtat.Text = solde.EstSoldee ? "État : commande soldée." : "État : paiement partiel / montant restant dû.";
            TxtSoldeRestant.Foreground = new SolidColorBrush(solde.EstSoldee ? Color.FromRgb(46, 125, 91) : Color.FromRgb(166, 93, 78));
        }
        catch (Exception ex)
        {
            ResetSolde();
            ShowMessage("Impossible de charger le solde de la commande : " + ex.Message, true);
        }
    }

    private async void Ajouter_Click(object sender, RoutedEventArgs e)
    {
        if (!TryReadForm(out var paiement, out var error)) { ShowMessage(error, true); return; }
        try
        {
            using var db = AppDb.CreateContext();
            var svc = new PaiementService(db);
            var created = await svc.CreerPaiementAsync(paiement);
            await ReloadAndSelectRowAsync(created.Id);
            await LoadPaiementDetailsAsync(created.Id);
            ShowMessage($"Paiement PAY-{created.Id} enregistré avec succès.", false);
        }
        catch (InvalidOperationException ex) { ShowMessage(ex.Message, true); await TryRefreshSoldeFromForm(); }
        catch (DbUpdateException) { ShowMessage("Impossible d'enregistrer le paiement. Vérifiez les données.", true); }
        catch (Exception ex) { ShowMessage("Erreur lors de l'enregistrement : " + ex.Message, true); }
    }

    private async void Modifier_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedId == null) { ShowMessage("Sélectionnez un paiement à modifier.", true); return; }
        if (!TryReadForm(out var paiement, out var error)) { ShowMessage(error, true); return; }
        paiement.Id = _selectedId.Value;
        try
        {
            using var db = AppDb.CreateContext();
            var svc = new PaiementService(db);
            var updated = await svc.ModifierPaiementAsync(paiement);
            await ReloadAndSelectRowAsync(updated.Id);
            await LoadPaiementDetailsAsync(updated.Id);
            ShowMessage($"Paiement PAY-{updated.Id} modifié avec succès.", false);
        }
        catch (InvalidOperationException ex) { ShowMessage(ex.Message, true); await TryRefreshSoldeFromForm(); }
        catch (DbUpdateException) { ShowMessage("Impossible de modifier le paiement. Vérifiez les données.", true); }
        catch (Exception ex) { ShowMessage("Erreur lors de la modification : " + ex.Message, true); }
    }

    private async void Annuler_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedId == null) { ShowMessage("Sélectionnez un paiement à annuler.", true); return; }
        var confirm = ConfirmDialog.Confirm(this, "Confirmer l'annulation de ce paiement ? (l'historique sera conservé)", danger: true);
        if (!confirm) return;
        try
        {
            using var db = AppDb.CreateContext();
            var svc = new PaiementService(db);
            var cancelled = await svc.AnnulerPaiementAsync(_selectedId.Value);
            await ReloadAndSelectRowAsync(cancelled.Id);
            await LoadPaiementDetailsAsync(cancelled.Id);
            ShowMessage($"Paiement PAY-{cancelled.Id} annulé. Le montant n'est plus comptabilisé.", false);
        }
        catch (InvalidOperationException ex) { ShowMessage(ex.Message, true); }
        catch (Exception ex) { ShowMessage("Erreur lors de l'annulation : " + ex.Message, true); }
    }

    private async void Consulter_Click(object sender, RoutedEventArgs e)
    {
        if (GridPaiements.SelectedItem is not PaiementRow row) { ShowMessage("Sélectionnez un paiement à consulter.", true); return; }
        await LoadPaiementDetailsAsync(row.Id);
    }

    private async void Rechercher_Click(object sender, RoutedEventArgs e) { Pager.ResetPage(); await LoadPaiementsAsync(); }
    private async void Refresh_Click(object sender, RoutedEventArgs e) { Pager.ResetPage(); await LoadCommandesAsync(); await LoadPaiementsAsync(); if (_selectedId != null) await LoadPaiementDetailsAsync(_selectedId.Value); else await TryRefreshSoldeFromForm(); }
    private async void Reinitialiser_Click(object sender, RoutedEventArgs e)
    {
        TxtFiltreCommande.Text = string.Empty; TxtFiltreClient.Text = string.Empty; DpFiltreDate.SelectedDate = null;
        CmbFiltreMoyen.SelectedIndex = 0; CmbFiltreStatut.SelectedIndex = 0;
        Pager.ResetPage();
        await LoadPaiementsAsync();
    }
    private void Vider_Click(object sender, RoutedEventArgs e) { ResetForm(); HideMessage(); }

    private bool TryReadForm(out Paiement paiement, out string error)
    {
        paiement = new Paiement();
        error = string.Empty;
        if (CmbCommande.SelectedValue is not int commandeId) { error = "Veuillez sélectionner une commande."; return false; }
        var montantText = (TxtMontant.Text ?? string.Empty).Trim().Replace(',', '.');
        if (!decimal.TryParse(montantText, NumberStyles.Number, CultureInfo.InvariantCulture, out var montant) || montant <= 0)
        { error = "Le montant doit être un nombre strictement positif."; return false; }
        if (DpDatePaiement.SelectedDate == null) { error = "La date du paiement est obligatoire."; return false; }
        if (CmbMoyen.SelectedValue is not MoyenPaiement moyen) { error = "Veuillez sélectionner un moyen de paiement."; return false; }
        if (CmbStatut.SelectedValue is not StatutPaiement statut) { error = "Veuillez sélectionner un statut."; return false; }

        paiement.CommandeId = commandeId;
        paiement.Montant = Math.Round(montant, 2, MidpointRounding.AwayFromZero);
        paiement.DatePaiement = DpDatePaiement.SelectedDate.Value.Date + DateTime.Now.TimeOfDay;
        paiement.MoyenPaiement = moyen;
        paiement.Statut = statut;
        return true;
    }

    private async Task TryRefreshSoldeFromForm()
    {
        if (CmbCommande.SelectedValue is int cmdId) await RefreshSoldeAsync(cmdId);
    }

    private bool SelectRow(int id)
    {
        if (GridPaiements.ItemsSource is not IEnumerable<PaiementRow> rows) return false;
        var row = rows.FirstOrDefault(r => r.Id == id);
        if (row == null) return false;
        GridPaiements.SelectedItem = row;
        GridPaiements.ScrollIntoView(row);
        return true;
    }

    /// <summary>Recharge puis sélectionne la ligne, même hors page/filtres actifs (voir TablesView).</summary>
    private async Task ReloadAndSelectRowAsync(int id)
    {
        await LoadPaiementsAsync();
        if (SelectRow(id)) return;

        Pager.ResetPage();
        await LoadPaiementsAsync();
        if (SelectRow(id)) return;

        TxtFiltreCommande.Text = string.Empty; TxtFiltreClient.Text = string.Empty; DpFiltreDate.SelectedDate = null;
        CmbFiltreMoyen.SelectedIndex = 0; CmbFiltreStatut.SelectedIndex = 0;
        Pager.ResetPage();
        while (true)
        {
            await LoadPaiementsAsync();
            if (SelectRow(id)) return;
            if (Pager.CurrentPage >= Pager.TotalPages) return;
            Pager.GoToPage(Pager.CurrentPage + 1);
        }
    }

    private void ResetForm()
    {
        _selectedId = null;
        GridPaiements.SelectedItem = null;
        CmbCommande.IsEnabled = true;
        if (CmbCommande.Items.Count > 0) CmbCommande.SelectedIndex = 0;
        TxtMontant.Text = string.Empty;
        DpDatePaiement.SelectedDate = DateTime.Today;
        CmbMoyen.SelectedValue = MoyenPaiement.Especes;
        CmbStatut.SelectedValue = StatutPaiement.Paye;
        _ = TryRefreshSoldeFromForm();
    }

    private void ResetSolde()
    {
        TxtSoldeCommande.Text = "N° commande : -";
        TxtSoldeClient.Text = "Client : -";
        TxtSoldeDate.Text = "Date commande : -";
        TxtSoldeTotal.Text = "Total commande : -";
        TxtSoldePaye.Text = "Total déjà payé : -";
        TxtSoldeRestant.Text = "Montant restant : -";
        TxtSoldeEtat.Text = "État : -";
    }

    private void ShowMessage(string message, bool isError)
    {
        TxtMessage.Text = message;
        TxtMessage.Foreground = new SolidColorBrush(isError ? Color.FromRgb(181, 74, 74) : Color.FromRgb(46, 125, 91));
        TxtMessage.Visibility = Visibility.Visible;
    }
    private void HideMessage() { TxtMessage.Text = string.Empty; TxtMessage.Visibility = Visibility.Collapsed; }

    private static string LibelleMoyen(MoyenPaiement m) => m switch
    {
        MoyenPaiement.Especes => "Espèces",
        MoyenPaiement.Carte => "Carte bancaire",
        MoyenPaiement.Autre => "Autre",
        _ => m.ToString()
    };
    private static string LibelleStatut(StatutPaiement s) => s switch
    {
        StatutPaiement.EnAttente => "En attente",
        StatutPaiement.Paye => "Payé",
        StatutPaiement.Echoue => "Échoué",
        StatutPaiement.Rembourse => "Remboursé",
        StatutPaiement.Annule => "Annulé",
        _ => s.ToString()
    };
    private static string LibelleStatutCommande(StatutCommande s) => s switch
    {
        StatutCommande.EnCours => "En cours",
        StatutCommande.Terminee => "Terminée",
        StatutCommande.Annulee => "Annulée",
        _ => s.ToString()
    };

    private sealed class PaiementRow
    {
        public int Id { get; set; }
        public string NumeroPaiement { get; set; } = string.Empty;
        public int CommandeId { get; set; }
        public string NumeroCommande { get; set; } = string.Empty;
        public string ClientNom { get; set; } = string.Empty;
        public decimal Montant { get; set; }
        public string MontantAffiche { get; set; } = string.Empty;
        public DateTime DatePaiement { get; set; }
        public string DateAffiche { get; set; } = string.Empty;
        public MoyenPaiement MoyenPaiement { get; set; }
        public string MoyenAffiche { get; set; } = string.Empty;
        public StatutPaiement Statut { get; set; }
        public string StatutAffiche { get; set; } = string.Empty;
    }

    private sealed class CommandeItem { public int Id { get; set; } public string Label { get; set; } = string.Empty; }
    private sealed class OptionItem<T> { public T? Value { get; set; } public string Label { get; set; } = string.Empty; }
}
