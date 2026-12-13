using Microsoft.EntityFrameworkCore;
using Restaurant.BackOffice.Services;
using Restaurant.Domain.Enums;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace Restaurant.BackOffice.Views;

public partial class DashboardView : UserControl
{
    public DashboardView()
    {
        InitializeComponent();
        Loaded += async (_, _) => await LoadAsync();
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await LoadAsync();

    private async Task LoadAsync()
    {
        try
        {
            using var db = AppDb.CreateContext();
            var today = DateTime.Today;
            var resaJour = await db.Reservations.CountAsync(r => r.DateReservation.Date == today && r.Statut != StatutReservation.Annulee);
            var enAttente = await db.Reservations.CountAsync(r => r.Statut == StatutReservation.EnAttente);
            var clients = await db.Clients.CountAsync();
            var ca = await db.Paiements.Where(p => p.Statut == StatutPaiement.Paye).SumAsync(p => (decimal?)p.Montant) ?? 0m;

            TxtDate.Text = DateTime.Now.ToString("dddd dd MMMM yyyy", CultureInfo.GetCultureInfo("fr-FR"));
            TxtResaJour.Text = resaJour.ToString();
            TxtEnAttente.Text = enAttente.ToString();
            TxtClients.Text = clients.ToString();
            TxtCA.Text = ca.ToString("0.00") + " DH";

            var rows = await db.Reservations
                .Include(r => r.Client)
                .Include(r => r.TableRestaurant)
                .Where(r => r.DateReservation.Date >= today)
                .OrderBy(r => r.DateReservation).ThenBy(r => r.HeureDebut)
                .Take(20)
                .Select(r => new
                {
                    r.Id,
                    r.DateReservation,
                    Heure = r.HeureDebut.ToString(@"hh\:mm") + " - " + r.HeureFin.ToString(@"hh\:mm"),
                    ClientNom = r.Client.Prenom + " " + r.Client.Nom,
                    TableNumero = r.TableRestaurant.Numero,
                    r.NombrePersonnes,
                    Statut = r.Statut.ToString()
                })
                .ToListAsync();
            GridReservations.ItemsSource = rows;
            TxtEmpty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            ConfirmDialog.Info(this, "Erreur lors du chargement du tableau de bord : " + ex.Message, "Erreur", danger: true);
        }
    }
}
