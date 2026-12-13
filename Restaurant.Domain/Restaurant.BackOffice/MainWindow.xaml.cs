using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Restaurant.BackOffice.Views;

namespace Restaurant.BackOffice;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        var user = App.CurrentUser;
        TxtUser.Text = user != null ? $"{user.Prenom} {user.Nom}\n{user.Email} ({string.Join(", ", App.CurrentRoles)})" : "";
        BtnEmployes.Visibility = App.CurrentRoles.Contains("Admin") ? Visibility.Visible : Visibility.Collapsed;
        Navigate("Dashboard");
    }

    /// <summary>Navigation externe (pages internes comme Contact) vers un module de la sidebar.</summary>
    public void NavigateTo(string tag) => Navigate(tag);

    private void Nav_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag)
            Navigate(tag);
    }

    private void Logout_Click(object sender, RoutedEventArgs e)
    {
        App.CurrentUser = null;
        App.CurrentRoles = new List<string>();
        var login = new LoginWindow();
        login.Show();
        Close();
    }

    private void Navigate(string tag)
    {
        if (tag == "Employes" && !App.CurrentRoles.Contains("Admin"))
        {
            ConfirmDialog.Info(this, "Accès réservé à l'administrateur.", "Accès refusé", danger: true);
            return;
        }

        HighlightNav(tag);

        switch (tag)
        {
            case "Dashboard":
                PageTitle.Text = "Tableau de bord";
                PageSubtitle.Text = "Vue d'ensemble du restaurant";
                MainContent.Content = new DashboardView();
                break;
            case "Tables":
                PageTitle.Text = "Tables";
                PageSubtitle.Text = "Gérer les tables du restaurant";
                MainContent.Content = new TablesView();
                break;
            case "Reservations":
                PageTitle.Text = "Réservations";
                PageSubtitle.Text = "Gérer les réservations";
                MainContent.Content = new ReservationsView();
                break;
            case "Clients":
                PageTitle.Text = "Clients";
                PageSubtitle.Text = "Gérer les clients";
                MainContent.Content = new ClientsView();
                break;
            case "Categories":
                PageTitle.Text = "Catégories";
                PageSubtitle.Text = "Gérer les catégories de plats";
                MainContent.Content = new CategoriesView();
                break;
            case "Plats":
                PageTitle.Text = "Plats";
                PageSubtitle.Text = "Gérer les plats du menu";
                MainContent.Content = new PlatsView();
                break;
            case "Commandes":
                PageTitle.Text = "Commandes";
                PageSubtitle.Text = "Gérer les commandes";
                MainContent.Content = new CommandesView();
                break;
            case "Paiements":
                PageTitle.Text = "Paiements";
                PageSubtitle.Text = "Suivi des paiements";
                MainContent.Content = new PaiementsView();
                break;
            case "Employes":
                PageTitle.Text = "Employés";
                PageSubtitle.Text = "Gérer les employés et leurs comptes";
                MainContent.Content = new EmployesView();
                break;
            case "Contact":
                PageTitle.Text = "Messages de contact";
                PageSubtitle.Text = "Boîte de réception des messages du site web";
                MainContent.Content = new ContactView();
                break;
        }
    }

    /// <summary>État sélectionné de la sidebar : item actif en terracotta, texte blanc (icônes en currentColor via binding).</summary>
    private void HighlightNav(string tag)
    {
        if (BtnDashboard.Parent is not Panel panel) return;
        foreach (var button in panel.Children.OfType<Button>())
        {
            var actif = button.Tag as string == tag;
            button.Background = actif ? (Brush)FindResource("BrandBrush") : Brushes.Transparent;
            button.Foreground = actif ? Brushes.White : (Brush)FindResource("TextBrush");
        }
    }
}
