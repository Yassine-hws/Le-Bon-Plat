using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Restaurant.BackOffice.Services;
using Restaurant.Domain.Entities;
using Restaurant.Infrastructure.Identity;
using Restaurant.Infrastructure.Services;
using Restaurant.Application.Interfaces;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Extensions.DependencyInjection;

namespace Restaurant.BackOffice.Views;

public partial class EmployesView : UserControl
{
    private int? _selectedId;
    private bool _isAdmin;

    public EmployesView()
    {
        InitializeComponent();
        Pager.PageChanged += async (_, _) => await LoadEmployesAsync();
        Loaded += async (_, _) => await InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        _isAdmin = App.CurrentRoles.Contains("Admin");
        ApplyPermissions();
        await LoadEmployesAsync();
    }

    private void ApplyPermissions()
    {
        // Admin only for sensitive actions; employee can view list/details only (read-only)
        BtnAjouter.IsEnabled = _isAdmin;
        BtnModifier.IsEnabled = _isAdmin;
        BtnToggleActif.IsEnabled = _isAdmin;
        BtnAssocier.IsEnabled = _isAdmin;
        BtnResetMdp.IsEnabled = _isAdmin;
        ChkCreerCompte.IsEnabled = _isAdmin;
        TxtMotDePasseInitial.IsEnabled = _isAdmin;
        if (!_isAdmin)
        {
            ShowMessage("Accès en lecture seule. La gestion des employés est réservée à l'administrateur.", false);
        }
    }

    private async Task LoadEmployesAsync()
    {
        try
        {
            using var db = AppDb.CreateContext();
            var query = db.Employes.AsNoTracking().AsQueryable();

            var nom = (TxtFiltreNom.Text ?? string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(nom)) query = query.Where(e => EF.Functions.Like(e.Nom, $"%{nom}%"));
            var prenom = (TxtFiltrePrenom.Text ?? string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(prenom)) query = query.Where(e => EF.Functions.Like(e.Prenom, $"%{prenom}%"));
            var email = (TxtFiltreEmail.Text ?? string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(email)) query = query.Where(e => EF.Functions.Like(e.Email, $"%{email}%"));
            var poste = (TxtFiltrePoste.Text ?? string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(poste)) query = query.Where(e => EF.Functions.Like(e.Poste, $"%{poste}%"));

            if (CmbFiltreStatut.SelectedItem is ComboBoxItem item)
            {
                var tag = item.Tag?.ToString();
                if (tag == "active") query = query.Where(e => e.EstActif);
                else if (tag == "inactive") query = query.Where(e => !e.EstActif);
            }

            var total = await query.CountAsync();
            if (Pager.SetTotal(total)) { await LoadEmployesAsync(); return; }

            var rows = await query.OrderBy(e => e.Nom).ThenBy(e => e.Prenom).ThenBy(e => e.Id)
                .Select(e => new EmployeRow
                {
                    Id = e.Id,
                    Nom = e.Nom,
                    Prenom = e.Prenom,
                    Email = e.Email,
                    Telephone = e.Telephone,
                    Poste = e.Poste,
                    DateEmbauche = e.DateEmbauche,
                    DateEmbaucheAffiche = e.DateEmbauche.ToString("dd/MM/yyyy"),
                    EstActif = e.EstActif,
                    StatutAffiche = e.EstActif ? "Actif" : "Inactif",
                    IdentityUserId = e.IdentityUserId,
                    CompteAffiche = string.IsNullOrWhiteSpace(e.IdentityUserId) ? "Non" : "Oui"
                }).Skip(Pager.Skip).Take(Pager.PageSize).ToListAsync();

            GridEmployes.ItemsSource = rows;
            TxtCount.Text = $"({total} employé(s))";
        }
        catch (Exception ex) { ShowMessage("Erreur lors du chargement des employés : " + ex.Message, true); }
    }

    private async void GridEmployes_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (GridEmployes.SelectedItem is not EmployeRow row) return;
        _selectedId = row.Id;
        TxtNom.Text = row.Nom;
        TxtPrenom.Text = row.Prenom;
        TxtEmail.Text = row.Email;
        TxtTelephone.Text = row.Telephone ?? string.Empty;
        TxtPoste.Text = row.Poste;
        DpDateEmbauche.SelectedDate = row.DateEmbauche.Date;
        ChkActif.IsChecked = row.EstActif;
        ChkCreerCompte.IsChecked = false;
        TxtMotDePasseInitial.Password = string.Empty;
        TxtNouveauMdp.Password = string.Empty;
        TxtAssocierEmail.Text = string.Empty;
        await LoadCompteInfoAsync(row.Id);
        HideMessageIfReadOnly();
    }

    private async Task LoadCompteInfoAsync(int employeId)
    {
        try
        {
            using var scope = App.Services.CreateScope();
            var svc = scope.ServiceProvider.GetRequiredService<IEmployeService>();
            var info = await svc.GetCompteInfoAsync(employeId);
            if (info == null) { TxtCompteInfo.Text = "Employé introuvable."; return; }
            if (!info.CompteExiste)
            {
                TxtCompteInfo.Text = "Aucun compte utilisateur associé.";
                return;
            }
            var roles = info.Roles.Count == 0 ? "(aucun)" : string.Join(", ", info.Roles);
            TxtCompteInfo.Text = $"Compte : {info.Email}\nActif : {(info.CompteActif ? "Oui" : "Non")}\nRôles : {roles}\nIdentifiant : {info.IdentityUserId}";
        }
        catch (Exception ex) { TxtCompteInfo.Text = "Erreur chargement compte : " + ex.Message; }
    }

    private async void Ajouter_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureAdmin()) return;
        if (!TryReadForm(out var employe, out var error)) { ShowMessage(error, true); return; }
        var creerCompte = ChkCreerCompte.IsChecked == true;
        var mdp = TxtMotDePasseInitial.Password;
        if (creerCompte && string.IsNullOrWhiteSpace(mdp)) { ShowMessage("Le mot de passe initial est obligatoire pour créer un compte.", true); return; }
        try
        {
            using var scope = App.Services.CreateScope();
            var svc = scope.ServiceProvider.GetRequiredService<IEmployeService>();
            var created = await svc.CreerEmployeAsync(employe, creerCompte, mdp, App.CurrentUser!.Id);
            await ReloadAndSelectRowAsync(created.Id);
            await LoadCompteInfoAsync(created.Id);
            ShowMessage($"Employé '{created.Prenom} {created.Nom}' ajouté avec succès.", false);
        }
        catch (Exception ex) { ShowMessage(ex.Message, true); }
    }

    private async void Modifier_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureAdmin()) return;
        if (_selectedId == null) { ShowMessage("Sélectionnez un employé à modifier.", true); return; }
        if (!TryReadForm(out var employe, out var error)) { ShowMessage(error, true); return; }
        employe.Id = _selectedId.Value;
        try
        {
            using var scope = App.Services.CreateScope();
            var svc = scope.ServiceProvider.GetRequiredService<IEmployeService>();
            var updated = await svc.ModifierEmployeAsync(employe, App.CurrentUser!.Id);
            await ReloadAndSelectRowAsync(updated.Id);
            await LoadCompteInfoAsync(updated.Id);
            ShowMessage("Employé modifié avec succès.", false);
        }
        catch (Exception ex) { ShowMessage(ex.Message, true); }
    }

    private async void ToggleActif_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureAdmin()) return;
        if (_selectedId == null) { ShowMessage("Sélectionnez un employé.", true); return; }
        var row = GridEmployes.SelectedItem as EmployeRow;
        var newState = !(row?.EstActif ?? false);
        var confirm = ConfirmDialog.Confirm(this, newState ? "Réactiver cet employé (et son compte associé) ?" : "Désactiver cet employé ? Son compte utilisateur sera également désactivé.", danger: !newState);
        if (!confirm) return;
        try
        {
            using var scope = App.Services.CreateScope();
            var svc = scope.ServiceProvider.GetRequiredService<IEmployeService>();
            var updated = await svc.SetActifAsync(_selectedId.Value, newState, App.CurrentUser!.Id);
            await ReloadAndSelectRowAsync(updated.Id);
            await LoadCompteInfoAsync(updated.Id);
            ShowMessage(newState ? "Employé réactivé." : "Employé désactivé.", false);
        }
        catch (Exception ex) { ShowMessage(ex.Message, true); }
    }

    private async void ConsulterCompte_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedId == null) { ShowMessage("Sélectionnez un employé.", true); return; }
        await LoadCompteInfoAsync(_selectedId.Value);
    }

    private async void AssocierCompte_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureAdmin()) return;
        if (_selectedId == null) { ShowMessage("Sélectionnez un employé.", true); return; }
        var email = (TxtAssocierEmail.Text ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(email)) { ShowMessage("Saisissez l'email du compte existant à associer.", true); return; }
        var confirm = ConfirmDialog.Confirm(this, $"Associer le compte '{email}' à cet employé et lui attribuer le rôle Employé ?");
        if (!confirm) return;
        try
        {
            using var scope = App.Services.CreateScope();
            var svc = scope.ServiceProvider.GetRequiredService<IEmployeService>();
            await svc.AssocierCompteExistantAsync(_selectedId.Value, email, App.CurrentUser!.Id);
            await ReloadAndSelectRowAsync(_selectedId.Value);
            await LoadCompteInfoAsync(_selectedId.Value);
            ShowMessage("Compte associé avec succès.", false);
        }
        catch (Exception ex) { ShowMessage(ex.Message, true); }
    }

    private async void ResetMdp_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureAdmin()) return;
        if (_selectedId == null) { ShowMessage("Sélectionnez un employé.", true); return; }
        var mdp = TxtNouveauMdp.Password;
        if (string.IsNullOrWhiteSpace(mdp)) { ShowMessage("Saisissez le nouveau mot de passe.", true); return; }
        var confirm = ConfirmDialog.Confirm(this, "Confirmer la réinitialisation du mot de passe de ce compte ?", danger: true);
        if (!confirm) return;
        try
        {
            using var scope = App.Services.CreateScope();
            var svc = scope.ServiceProvider.GetRequiredService<IEmployeService>();
            await svc.ReinitialiserMotDePasseAsync(_selectedId.Value, mdp, App.CurrentUser!.Id);
            TxtNouveauMdp.Password = string.Empty;
            ShowMessage("Mot de passe réinitialisé avec succès. Communiquez-le de manière sécurisée à l'employé et demandez un changement.", false);
        }
        catch (Exception ex) { ShowMessage(ex.Message, true); }
    }

    private async void Rechercher_Click(object sender, RoutedEventArgs e) { Pager.ResetPage(); await LoadEmployesAsync(); }
    private async void Refresh_Click(object sender, RoutedEventArgs e) { Pager.ResetPage(); await LoadEmployesAsync(); if (_selectedId != null) await LoadCompteInfoAsync(_selectedId.Value); }
    private async void Reinitialiser_Click(object sender, RoutedEventArgs e)
    {
        TxtFiltreNom.Text = string.Empty; TxtFiltrePrenom.Text = string.Empty; TxtFiltreEmail.Text = string.Empty; TxtFiltrePoste.Text = string.Empty; CmbFiltreStatut.SelectedIndex = 0;
        Pager.ResetPage();
        await LoadEmployesAsync();
    }
    private void Vider_Click(object sender, RoutedEventArgs e) { ResetForm(); HideMessage(); }

    private bool TryReadForm(out Employe employe, out string error)
    {
        employe = new Employe();
        error = string.Empty;
        var nom = (TxtNom.Text ?? string.Empty).Trim();
        var prenom = (TxtPrenom.Text ?? string.Empty).Trim();
        var email = (TxtEmail.Text ?? string.Empty).Trim();
        var tel = (TxtTelephone.Text ?? string.Empty).Trim();
        var poste = (TxtPoste.Text ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(nom)) { error = "Le nom est obligatoire."; return false; }
        if (string.IsNullOrWhiteSpace(prenom)) { error = "Le prénom est obligatoire."; return false; }
        if (string.IsNullOrWhiteSpace(email)) { error = "L'email est obligatoire."; return false; }
        if (string.IsNullOrWhiteSpace(poste)) { error = "Le poste est obligatoire."; return false; }
        if (DpDateEmbauche.SelectedDate == null) { error = "La date d'embauche est obligatoire."; return false; }

        employe.Nom = nom; employe.Prenom = prenom; employe.Email = email;
        employe.Telephone = string.IsNullOrWhiteSpace(tel) ? null : tel;
        employe.Poste = poste; employe.DateEmbauche = DpDateEmbauche.SelectedDate.Value.Date;
        employe.EstActif = ChkActif.IsChecked == true;
        return true;
    }

    private bool EnsureAdmin()
    {
        if (App.CurrentRoles.Contains("Admin") && App.CurrentUser != null) return true;
        ShowMessage("Action réservée à l'administrateur.", true);
        return false;
    }

    private bool SelectRow(int id)
    {
        if (GridEmployes.ItemsSource is not IEnumerable<EmployeRow> rows) return false;
        var row = rows.FirstOrDefault(r => r.Id == id);
        if (row == null) return false;
        GridEmployes.SelectedItem = row;
        GridEmployes.ScrollIntoView(row);
        return true;
    }

    /// <summary>Recharge puis sélectionne la ligne, même hors page/filtres actifs (voir TablesView).</summary>
    private async Task ReloadAndSelectRowAsync(int id)
    {
        await LoadEmployesAsync();
        if (SelectRow(id)) return;

        Pager.ResetPage();
        await LoadEmployesAsync();
        if (SelectRow(id)) return;

        TxtFiltreNom.Text = string.Empty; TxtFiltrePrenom.Text = string.Empty; TxtFiltreEmail.Text = string.Empty; TxtFiltrePoste.Text = string.Empty; CmbFiltreStatut.SelectedIndex = 0;
        Pager.ResetPage();
        while (true)
        {
            await LoadEmployesAsync();
            if (SelectRow(id)) return;
            if (Pager.CurrentPage >= Pager.TotalPages) return;
            Pager.GoToPage(Pager.CurrentPage + 1);
        }
    }

    private void ResetForm()
    {
        _selectedId = null; GridEmployes.SelectedItem = null;
        TxtNom.Text = string.Empty; TxtPrenom.Text = string.Empty; TxtEmail.Text = string.Empty; TxtTelephone.Text = string.Empty; TxtPoste.Text = string.Empty;
        DpDateEmbauche.SelectedDate = DateTime.Today; ChkActif.IsChecked = true;
        ChkCreerCompte.IsChecked = false; TxtMotDePasseInitial.Password = string.Empty; TxtNouveauMdp.Password = string.Empty; TxtAssocierEmail.Text = string.Empty;
        TxtCompteInfo.Text = "Aucun employé sélectionné.";
    }

    private void ShowMessage(string message, bool isError)
    {
        TxtMessage.Text = message;
        TxtMessage.Foreground = new SolidColorBrush(isError ? Color.FromRgb(181, 74, 74) : Color.FromRgb(46, 125, 91));
        TxtMessage.Visibility = Visibility.Visible;
    }
    private void HideMessage() { TxtMessage.Text = string.Empty; TxtMessage.Visibility = Visibility.Collapsed; }
    private void HideMessageIfReadOnly() { if (_isAdmin) HideMessage(); }

    private sealed class EmployeRow
    {
        public int Id { get; set; }
        public string Nom { get; set; } = string.Empty;
        public string Prenom { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string? Telephone { get; set; }
        public string Poste { get; set; } = string.Empty;
        public DateTime DateEmbauche { get; set; }
        public string DateEmbaucheAffiche { get; set; } = string.Empty;
        public bool EstActif { get; set; }
        public string StatutAffiche { get; set; } = string.Empty;
        public string? IdentityUserId { get; set; }
        public string CompteAffiche { get; set; } = string.Empty;
    }
}

