using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Win32;
using Restaurant.Application.Interfaces;
using Restaurant.BackOffice.Services;
using Restaurant.Domain.Entities;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Restaurant.BackOffice.Views;

public partial class ClientsView : UserControl
{
    private int? _selectedId;

    public ClientsView()
    {
        InitializeComponent();
        Pager.PageChanged += async (_, _) => await LoadClientsAsync();
        Loaded += async (_, _) => await LoadClientsAsync();
    }

    private async void Rechercher_Click(object sender, RoutedEventArgs e) { Pager.ResetPage(); await LoadClientsAsync(); }
    private async void Refresh_Click(object sender, RoutedEventArgs e) { Pager.ResetPage(); await LoadClientsAsync(); }

    private async void Reinitialiser_Click(object sender, RoutedEventArgs e)
    {
        TxtFiltreNom.Text = string.Empty;
        TxtFiltrePrenom.Text = string.Empty;
        TxtFiltreTelephone.Text = string.Empty;
        TxtFiltreEmail.Text = string.Empty;
        TxtFiltreMinResa.Text = string.Empty;
        Pager.ResetPage();
        await LoadClientsAsync();
    }

    private async void ExporterCsv_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dlg = new SaveFileDialog { Title = "Exporter les clients (CSV)", Filter = "Fichiers CSV (*.csv)|*.csv", FileName = "clients.csv" };
            if (dlg.ShowDialog() != true) return;
            using var scope = App.Services.CreateScope();
            var svc = scope.ServiceProvider.GetRequiredService<ICsvService>();
            var contenu = await svc.ExporterClientsAsync();
            await File.WriteAllTextAsync(dlg.FileName, contenu, new UTF8Encoding(true));
            ShowMessage($"Export terminé : les clients ont été écrits dans « {dlg.FileName} ».", false);
        }
        catch (Exception ex) { ShowMessage("Erreur lors de l'export CSV : " + ex.Message, true); }
    }

    private async void ImporterCsv_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dlg = new OpenFileDialog { Title = "Importer des clients (CSV)", Filter = "Fichiers CSV (*.csv)|*.csv" };
            if (dlg.ShowDialog() != true) return;
            var contenu = await File.ReadAllTextAsync(dlg.FileName, Encoding.UTF8);
            using var scope = App.Services.CreateScope();
            var svc = scope.ServiceProvider.GetRequiredService<ICsvService>();
            var result = await svc.ImporterClientsAsync(contenu);
            Pager.ResetPage();
            await LoadClientsAsync();
            var message = $"Import terminé : {result.Importes} client(s) importé(s), {result.Erreurs.Count} ligne(s) rejetée(s).";
            if (result.Erreurs.Count > 0)
                message += "\n" + string.Join("\n", result.Erreurs.Take(15)) + (result.Erreurs.Count > 15 ? $"\n… et {result.Erreurs.Count - 15} erreur(s) supplémentaire(s)." : string.Empty);
            ShowMessage(message, result.Erreurs.Count > 0);
        }
        catch (Exception ex) { ShowMessage("Erreur lors de l'import CSV : " + ex.Message, true); }
    }

    private async Task LoadClientsAsync()
    {
        try
        {
            using var db = AppDb.CreateContext();
            var query = db.Clients.AsNoTracking().AsQueryable();

            var nom = TxtFiltreNom.Text?.Trim();
            if (!string.IsNullOrWhiteSpace(nom))
                query = query.Where(c => EF.Functions.Like(c.Nom, $"%{nom}%"));

            var prenom = TxtFiltrePrenom.Text?.Trim();
            if (!string.IsNullOrWhiteSpace(prenom))
                query = query.Where(c => EF.Functions.Like(c.Prenom, $"%{prenom}%"));

            var tel = TxtFiltreTelephone.Text?.Trim();
            if (!string.IsNullOrWhiteSpace(tel))
                query = query.Where(c => EF.Functions.Like(c.Telephone, $"%{tel}%"));

            var email = TxtFiltreEmail.Text?.Trim();
            if (!string.IsNullOrWhiteSpace(email))
                query = query.Where(c => EF.Functions.Like(c.Email, $"%{email}%"));

            if (!string.IsNullOrWhiteSpace(TxtFiltreMinResa.Text))
            {
                if (!int.TryParse(TxtFiltreMinResa.Text.Trim(), out var minResa) || minResa < 0)
                {
                    ShowMessage("Le filtre « Min. réservations » doit être un entier positif ou nul.", true);
                    return;
                }
                query = query.Where(c => c.Reservations.Count >= minResa);
            }

            var total = await query.CountAsync();
            if (Pager.SetTotal(total)) { await LoadClientsAsync(); return; }

            var rows = await query
                .OrderBy(c => c.Nom).ThenBy(c => c.Prenom).ThenBy(c => c.Id)
                .Select(c => new ClientRow
                {
                    Id = c.Id,
                    Nom = c.Nom,
                    Prenom = c.Prenom,
                    Telephone = c.Telephone,
                    Email = c.Email,
                    DateCreation = c.DateCreation,
                    NombreReservations = c.Reservations.Count,
                    EstActif = c.EstActif,
                    StatutAffiche = c.EstActif ? "Oui" : "Non",
                    IdentityUserId = c.IdentityUserId
                })
                .Skip(Pager.Skip).Take(Pager.PageSize)
                .ToListAsync();

            GridClients.ItemsSource = rows;
            TxtCount.Text = $"({total} client(s))";
        }
        catch (Exception ex)
        {
            ShowMessage("Erreur lors du chargement des clients : " + ex.Message, true);
        }
    }

    private async void GridClients_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (GridClients.SelectedItem is not ClientRow row)
        {
            ClearHistory();
            return;
        }

        _selectedId = row.Id;
        TxtNom.Text = row.Nom;
        TxtPrenom.Text = row.Prenom;
        TxtTelephone.Text = row.Telephone;
        TxtEmail.Text = row.Email;
        ChkActif.IsChecked = row.EstActif;
        HideMessage();
        await LoadHistoriqueAsync(row.Id, row.Prenom + " " + row.Nom);
    }

    private async Task LoadHistoriqueAsync(int clientId, string clientName)
    {
        try
        {
            using var db = AppDb.CreateContext();
            var rows = await db.Reservations
                .AsNoTracking()
                .Include(r => r.TableRestaurant)
                .Where(r => r.ClientId == clientId)
                .OrderByDescending(r => r.DateReservation).ThenByDescending(r => r.HeureDebut)
                .Select(r => new ReservationHistoryRow
                {
                    NumeroReservation = "RES-" + r.Id,
                    DateReservation = r.DateReservation,
                    Heure = r.HeureDebut.ToString(@"hh\:mm") + " - " + r.HeureFin.ToString(@"hh\:mm"),
                    TableNumero = r.TableRestaurant.Numero,
                    NombrePersonnes = r.NombrePersonnes,
                    Statut = r.Statut.ToString(),
                    Notes = r.Notes
                })
                .ToListAsync();

            GridHistorique.ItemsSource = rows;
            TxtHistoriqueInfo.Text = $"- {clientName} ({rows.Count} réservation(s))";
        }
        catch (Exception ex)
        {
            ShowMessage("Erreur lors du chargement de l'historique : " + ex.Message, true);
        }
    }

    private async void Ajouter_Click(object sender, RoutedEventArgs e)
    {
        if (!TryReadForm(out var nom, out var prenom, out var tel, out var email, out var estActif, out var error))
        {
            ShowMessage(error, true);
            return;
        }

        try
        {
            using var db = AppDb.CreateContext();
            var normalizedEmail = email.ToLowerInvariant();
            var duplicate = await db.Clients.AnyAsync(c => c.Email.ToLower() == normalizedEmail);
            if (duplicate)
            {
                ShowMessage("Un client avec cet email existe déjà.", true);
                return;
            }

            var client = new Client
            {
                Nom = nom,
                Prenom = prenom,
                Telephone = tel,
                Email = email,
                EstActif = estActif,
                DateCreation = DateTime.UtcNow
            };

            db.Clients.Add(client);
            await db.SaveChangesAsync();

            await ReloadAndSelectRowAsync(client.Id);
            ShowMessage($"Client '{prenom} {nom}' ajouté avec succès.", false);
        }
        catch (DbUpdateException)
        {
            ShowMessage("Impossible d'ajouter le client. Vérifiez l'unicité de l'email et les données saisies.", true);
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
            ShowMessage("Veuillez sélectionner un client à modifier.", true);
            return;
        }
        if (!TryReadForm(out var nom, out var prenom, out var tel, out var email, out var estActif, out var error))
        {
            ShowMessage(error, true);
            return;
        }

        try
        {
            using var db = AppDb.CreateContext();
            var client = await db.Clients.FirstOrDefaultAsync(c => c.Id == _selectedId.Value);
            if (client == null)
            {
                ShowMessage("Client introuvable. Actualisez la liste.", true);
                await LoadClientsAsync();
                return;
            }

            var normalizedEmail = email.ToLowerInvariant();
            var duplicate = await db.Clients.AnyAsync(c => c.Email.ToLower() == normalizedEmail && c.Id != client.Id);
            if (duplicate)
            {
                ShowMessage("Un autre client utilise déjà cet email.", true);
                return;
            }

            client.Nom = nom;
            client.Prenom = prenom;
            client.Telephone = tel;
            client.Email = email;
            client.EstActif = estActif;

            // Keep Identity display name in sync if linked (do NOT touch credentials/roles)
            if (!string.IsNullOrEmpty(client.IdentityUserId))
            {
                var user = await db.Users.FirstOrDefaultAsync(u => u.Id == client.IdentityUserId);
                if (user != null)
                {
                    user.Nom = nom;
                    user.Prenom = prenom;
                    // keep user.Email/UserName consistent only if they match the old email
                    if (string.Equals(user.Email, user.UserName, StringComparison.OrdinalIgnoreCase))
                    {
                        // do not force-change login email automatically; admin edit of client record is separate
                    }
                    user.EstActif = estActif;
                }
            }

            await db.SaveChangesAsync();
            await ReloadAndSelectRowAsync(client.Id);
            ShowMessage($"Client '{prenom} {nom}' modifié avec succès.", false);
        }
        catch (DbUpdateException)
        {
            ShowMessage("Impossible de modifier le client. Vérifiez les données saisies.", true);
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
            ShowMessage("Veuillez sélectionner un client.", true);
            return;
        }

        try
        {
            using var db = AppDb.CreateContext();
            var client = await db.Clients.FirstOrDefaultAsync(c => c.Id == _selectedId.Value);
            if (client == null)
            {
                ShowMessage("Client introuvable. Actualisez la liste.", true);
                await LoadClientsAsync();
                return;
            }

            client.EstActif = !client.EstActif;

            // If linked to an Identity account, mirror the active flag (do not delete account)
            if (!string.IsNullOrEmpty(client.IdentityUserId))
            {
                var user = await db.Users.FirstOrDefaultAsync(u => u.Id == client.IdentityUserId);
                if (user != null) user.EstActif = client.EstActif;
            }

            await db.SaveChangesAsync();
            await ReloadAndSelectRowAsync(client.Id);
            ShowMessage(client.EstActif
                ? $"Client '{client.Prenom} {client.Nom}' activé."
                : $"Client '{client.Prenom} {client.Nom}' désactivé.", false);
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
            ShowMessage("Veuillez sélectionner un client à supprimer.", true);
            return;
        }

        try
        {
            using var db = AppDb.CreateContext();
            var client = await db.Clients.Include(c => c.Reservations).FirstOrDefaultAsync(c => c.Id == _selectedId.Value);
            if (client == null)
            {
                ShowMessage("Client introuvable. Actualisez la liste.", true);
                await LoadClientsAsync();
                return;
            }

            if (client.Reservations.Any())
            {
                ShowMessage("Suppression impossible : ce client possède des réservations historiques. Vous pouvez le désactiver à la place.", true);
                return;
            }

            if (!string.IsNullOrEmpty(client.IdentityUserId))
            {
                var confirmLinked = ConfirmDialog.Confirm(this,
                    $"Le client '{client.Prenom} {client.Nom}' est lié à un compte utilisateur. Le compte Identity ne sera PAS supprimé. Continuer la suppression de la fiche client ?",
                    danger: true);
                if (!confirmLinked) return;
            }
            else
            {
                var confirm = ConfirmDialog.Confirm(this,
                    $"Confirmer la suppression du client '{client.Prenom} {client.Nom}' ?",
                    danger: true);
                if (!confirm) return;
            }

            db.Clients.Remove(client);
            await db.SaveChangesAsync();

            ClearForm();
            ClearHistory();
            await LoadClientsAsync();
            ShowMessage($"Client '{client.Prenom} {client.Nom}' supprimé.", false);
        }
        catch (DbUpdateException)
        {
            ShowMessage("Suppression impossible : ce client est lié à des données existantes.", true);
        }
        catch (Exception ex)
        {
            ShowMessage("Erreur lors de la suppression : " + ex.Message, true);
        }
    }

    private void Vider_Click(object sender, RoutedEventArgs e)
    {
        ClearForm();
        ClearHistory();
        HideMessage();
    }

    private bool TryReadForm(out string nom, out string prenom, out string telephone, out string email, out bool estActif, out string error)
    {
        nom = (TxtNom.Text ?? string.Empty).Trim();
        prenom = (TxtPrenom.Text ?? string.Empty).Trim();
        telephone = (TxtTelephone.Text ?? string.Empty).Trim();
        email = (TxtEmail.Text ?? string.Empty).Trim();
        estActif = ChkActif.IsChecked == true;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(nom)) { error = "Le nom est obligatoire."; return false; }
        if (string.IsNullOrWhiteSpace(prenom)) { error = "Le prénom est obligatoire."; return false; }
        if (string.IsNullOrWhiteSpace(telephone)) { error = "Le téléphone est obligatoire."; return false; }
        if (string.IsNullOrWhiteSpace(email)) { error = "L'email est obligatoire."; return false; }
        if (nom.Length > 100) { error = "Le nom ne doit pas dépasser 100 caractères."; return false; }
        if (prenom.Length > 100) { error = "Le prénom ne doit pas dépasser 100 caractères."; return false; }
        if (telephone.Length > 30) { error = "Le téléphone ne doit pas dépasser 30 caractères."; return false; }
        if (email.Length > 200) { error = "L'email ne doit pas dépasser 200 caractères."; return false; }

        if (!Regex.IsMatch(email, @"^[^@\s]+@[^@\s]+\.[^@\s]+$"))
        {
            error = "Le format de l'email est invalide.";
            return false;
        }

        // Simple phone validation: digits, spaces, +, -, ()
        if (!Regex.IsMatch(telephone, @"^[0-9+\-\s().]{6,30}$"))
        {
            error = "Le format du téléphone est invalide.";
            return false;
        }

        return true;
    }

    private bool SelectRowById(int id)
    {
        if (GridClients.ItemsSource is not IEnumerable<ClientRow> rows) return false;
        var row = rows.FirstOrDefault(r => r.Id == id);
        if (row == null) return false;
        GridClients.SelectedItem = row;
        GridClients.ScrollIntoView(row);
        return true;
    }

    /// <summary>Recharge puis sélectionne la ligne, même hors page/filtres actifs (voir TablesView).</summary>
    private async Task ReloadAndSelectRowAsync(int id)
    {
        await LoadClientsAsync();
        if (SelectRowById(id)) return;

        Pager.ResetPage();
        await LoadClientsAsync();
        if (SelectRowById(id)) return;

        TxtFiltreNom.Text = string.Empty;
        TxtFiltrePrenom.Text = string.Empty;
        TxtFiltreTelephone.Text = string.Empty;
        TxtFiltreEmail.Text = string.Empty;
        TxtFiltreMinResa.Text = string.Empty;
        Pager.ResetPage();
        while (true)
        {
            await LoadClientsAsync();
            if (SelectRowById(id)) return;
            if (Pager.CurrentPage >= Pager.TotalPages) return;
            Pager.GoToPage(Pager.CurrentPage + 1);
        }
    }

    private void ClearForm()
    {
        _selectedId = null;
        TxtNom.Text = string.Empty;
        TxtPrenom.Text = string.Empty;
        TxtTelephone.Text = string.Empty;
        TxtEmail.Text = string.Empty;
        ChkActif.IsChecked = true;
        GridClients.SelectedItem = null;
    }

    private void ClearHistory()
    {
        GridHistorique.ItemsSource = null;
        TxtHistoriqueInfo.Text = string.Empty;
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

    private sealed class ClientRow
    {
        public int Id { get; set; }
        public string Nom { get; set; } = string.Empty;
        public string Prenom { get; set; } = string.Empty;
        public string Telephone { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public DateTime DateCreation { get; set; }
        public int NombreReservations { get; set; }
        public bool EstActif { get; set; }
        public string StatutAffiche { get; set; } = string.Empty;
        public string? IdentityUserId { get; set; }
    }

    private sealed class ReservationHistoryRow
    {
        public string NumeroReservation { get; set; } = string.Empty;
        public DateTime DateReservation { get; set; }
        public string Heure { get; set; } = string.Empty;
        public string TableNumero { get; set; } = string.Empty;
        public int NombrePersonnes { get; set; }
        public string Statut { get; set; } = string.Empty;
        public string? Notes { get; set; }
    }
}
