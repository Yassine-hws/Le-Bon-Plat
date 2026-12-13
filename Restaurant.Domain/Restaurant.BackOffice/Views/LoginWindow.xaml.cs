using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Infrastructure.Identity;
using System.Windows;

namespace Restaurant.BackOffice.Views;

public partial class LoginWindow : Window
{
    public LoginWindow()
    {
        InitializeComponent();
    }

    private async void Login_Click(object sender, RoutedEventArgs e)
    {
        TxtError.Visibility = Visibility.Collapsed;
        var email = TxtEmail.Text?.Trim() ?? "";
        var password = TxtPassword.Password ?? "";

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            ShowError("Veuillez saisir l'email et le mot de passe.");
            return;
        }

        try
        {
            using var scope = App.Services.CreateScope();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await userManager.FindByEmailAsync(email);
            if (user == null || !user.EstActif)
            {
                ShowError("Identifiants invalides ou compte désactivé.");
                return;
            }

            var ok = await userManager.CheckPasswordAsync(user, password);
            if (!ok)
            {
                ShowError("Identifiants invalides.");
                return;
            }

            if (user.MustChangePassword)
            {
                ShowError("Premier accès : définissez d'abord votre propre mot de passe sur le site web (Front-office), page de connexion, avant d'ouvrir le Back-office.");
                return;
            }

            var roles = await userManager.GetRolesAsync(user);
            if (!roles.Contains("Admin") && !roles.Contains("Employe"))
            {
                ShowError("Accès réservé aux administrateurs et employés.");
                return;
            }

            App.CurrentUser = user;
            App.CurrentRoles = roles.ToList();

            var main = new MainWindow();
            main.Show();
            Close();
        }
        catch (Exception ex)
        {
            ShowError("Erreur de connexion : " + ex.Message);
        }
    }

    private void ShowError(string msg)
    {
        TxtError.Text = msg;
        TxtError.Visibility = Visibility.Visible;
    }
}
