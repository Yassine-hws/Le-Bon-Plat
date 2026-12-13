using Microsoft.EntityFrameworkCore;
using Restaurant.BackOffice.Services;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

namespace Restaurant.BackOffice.Views;

/// <summary>
/// Boîte de réception des messages envoyés depuis le formulaire de contact
/// public du site (table MessagesContact). Lecture, réponse par email,
/// marquage lu/non-lu et suppression — aucune autre donnée n'est modifiée.
/// </summary>
public partial class ContactView : UserControl
{
    private int? _selectedId;
    private MessageRow? _selectedRow;
    private bool _chargement;

    public ContactView()
    {
        InitializeComponent();
        Loaded += async (_, _) => await LoadMessagesAsync();
    }

    private async Task LoadMessagesAsync(int? preserveId = null)
    {
        try
        {
            using var db = AppDb.CreateContext();
            var query = db.MessagesContact.AsNoTracking().AsQueryable();

            var recherche = TxtRecherche.Text?.Trim();
            if (!string.IsNullOrWhiteSpace(recherche))
            {
                var pattern = $"%{recherche}%";
                query = query.Where(m =>
                    EF.Functions.Like(m.Nom, pattern) ||
                    EF.Functions.Like(m.Email, pattern) ||
                    EF.Functions.Like(m.Sujet, pattern) ||
                    EF.Functions.Like(m.Message, pattern));
            }

            var rows = await query
                .OrderByDescending(m => m.DateReception).ThenByDescending(m => m.Id)
                .Select(m => new MessageRow
                {
                    Id = m.Id,
                    DateReception = m.DateReception,
                    DateAffiche = m.DateReception.ToString("dd/MM/yyyy HH:mm"),
                    Nom = m.Nom,
                    Email = m.Email,
                    Telephone = m.Telephone,
                    Sujet = m.Sujet,
                    Message = m.Message,
                    Reponse = m.Reponse
                })
                .ToListAsync();

            _chargement = true;
            try
            {
                GridMessages.ItemsSource = rows;
                if (preserveId.HasValue)
                {
                    var row = rows.FirstOrDefault(r => r.Id == preserveId.Value);
                    if (row != null)
                    {
                        GridMessages.SelectedItem = row;
                    }
                }
            }
            finally
            {
                _chargement = false;
            }

            TxtCount.Text = $"({rows.Count} message(s))";
            TxtEmpty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            ShowInfo("Erreur lors du chargement des messages : " + ex.Message);
        }
    }

    private void GridMessages_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_chargement) return;
        if (GridMessages.SelectedItem is not MessageRow row)
        {
            _selectedId = null;
            _selectedRow = null;
            TxtDetailTitre.Text = "Aucun message sélectionné";
            TxtContactInfo.Text = "Sélectionnez un message dans la liste pour lire son contenu.";
            TxtMessageDetail.Text = string.Empty;
            TxtReponse.Text = string.Empty;
            SetButtonsEnabled(false);
            return;
        }

        _selectedId = row.Id;
        _selectedRow = row;
        TxtDetailTitre.Text = row.Sujet;
        TxtContactInfo.Text = string.IsNullOrWhiteSpace(row.Telephone)
            ? $"{row.Nom} — {row.Email} — reçu le {row.DateAffiche}"
            : $"{row.Nom} — {row.Email} — {row.Telephone} — reçu le {row.DateAffiche}";
        TxtMessageDetail.Text = row.Message;
        TxtReponse.Text = row.Reponse ?? string.Empty;
        BtnAppeler.Visibility = string.IsNullOrWhiteSpace(row.Telephone) ? Visibility.Collapsed : Visibility.Visible;
        SetButtonsEnabled(true);
    }

    private void SetButtonsEnabled(bool enabled)
    {
        BtnRepondre.IsEnabled = enabled;
        BtnAppeler.IsEnabled = enabled;
        BtnEnregistrerReponse.IsEnabled = enabled;
        BtnSupprimer.IsEnabled = enabled;
    }

    private async void Rechercher_Click(object sender, RoutedEventArgs e) => await LoadMessagesAsync(_selectedId);

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await LoadMessagesAsync(_selectedId);

    private async void Reinitialiser_Click(object sender, RoutedEventArgs e)
    {
        TxtRecherche.Text = string.Empty;
        await LoadMessagesAsync(_selectedId);
    }

    private void Repondre_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedRow == null) return;
        TxtMessage.Text = string.Empty;
        try
        {
            var sujet = Uri.EscapeDataString("Re: " + _selectedRow.Sujet);
            Process.Start(new ProcessStartInfo($"mailto:{_selectedRow.Email}?subject={sujet}") { UseShellExecute = true });
        }
        catch (Exception)
        {
            TxtMessage.Text = $"Impossible d’ouvrir la messagerie : écrivez à {_selectedRow.Email} depuis votre outil habituel.";
        }
    }

    private void Appeler_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedRow == null || string.IsNullOrWhiteSpace(_selectedRow.Telephone)) return;
        TxtMessage.Text = string.Empty;
        try
        {
            Process.Start(new ProcessStartInfo($"tel:{_selectedRow.Telephone}") { UseShellExecute = true });
        }
        catch (Exception)
        {
            TxtMessage.Text = $"Composez le numéro {_selectedRow.Telephone} depuis votre téléphone.";
        }
    }

    private async void EnregistrerReponse_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedId == null) return;
        try
        {
            using var db = AppDb.CreateContext();
            var message = await db.MessagesContact.FirstOrDefaultAsync(m => m.Id == _selectedId.Value);
            if (message == null) return;
            var texte = TxtReponse.Text?.Trim();
            message.Reponse = string.IsNullOrWhiteSpace(texte) ? null : texte;
            message.DateReponse = string.IsNullOrWhiteSpace(texte) ? null : DateTime.Now;
            await db.SaveChangesAsync();
            await LoadMessagesAsync(preserveId: _selectedId);
            ShowInfo(string.IsNullOrWhiteSpace(texte)
                ? "Réponse effacée."
                : "Réponse enregistrée : le client la verra dans son compte.");
        }
        catch (Exception ex)
        {
            ShowInfo("Erreur lors de l’enregistrement de la réponse : " + ex.Message);
        }
    }

    private async void Supprimer_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedId == null || _selectedRow == null) return;
        var confirm = ConfirmDialog.Confirm(this,
            $"Supprimer définitivement le message de {_selectedRow.Nom} (« {_selectedRow.Sujet} ») ?",
            "Confirmation de suppression", danger: true);
        if (!confirm) return;

        try
        {
            using var db = AppDb.CreateContext();
            var message = await db.MessagesContact.FirstOrDefaultAsync(m => m.Id == _selectedId.Value);
            if (message == null)
            {
                await LoadMessagesAsync();
                return;
            }
            db.MessagesContact.Remove(message);
            await db.SaveChangesAsync();

            _selectedId = null;
            _selectedRow = null;
            TxtDetailTitre.Text = "Aucun message sélectionné";
            TxtContactInfo.Text = "Sélectionnez un message dans la liste pour lire son contenu.";
            TxtMessageDetail.Text = string.Empty;
            TxtReponse.Text = string.Empty;
            SetButtonsEnabled(false);
            await LoadMessagesAsync();
            ShowInfo("Message supprimé.");
        }
        catch (Exception ex)
        {
            ShowInfo("Erreur lors de la suppression : " + ex.Message);
        }
    }

    private void ShowInfo(string text) => TxtMessage.Text = text;

    private sealed class MessageRow
    {
        public int Id { get; set; }
        public DateTime DateReception { get; set; }
        public string DateAffiche { get; set; } = string.Empty;
        public string Nom { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string? Telephone { get; set; }
        public string Sujet { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public string? Reponse { get; set; }
    }
}
