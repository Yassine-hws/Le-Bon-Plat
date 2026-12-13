using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Restaurant.Domain.Entities;
using Restaurant.FrontOffice.ViewModels;
using Restaurant.Infrastructure.Data;
using Restaurant.Infrastructure.Identity;

namespace Restaurant.FrontOffice.Controllers;

public class CompteController : Controller
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly RestaurantDbContext _db;

    public CompteController(UserManager<ApplicationUser> userManager, SignInManager<ApplicationUser> signInManager, RestaurantDbContext db)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _db = db;
    }

    [HttpGet]
    public IActionResult Inscription() => View(new InscriptionViewModel());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Inscription(InscriptionViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var existing = await _userManager.FindByEmailAsync(model.Email);
        if (existing != null)
        {
            ModelState.AddModelError(string.Empty, "Un compte existe déjà avec cet email.");
            return View(model);
        }

        var user = new ApplicationUser
        {
            UserName = model.Email,
            Email = model.Email,
            Nom = model.Nom,
            Prenom = model.Prenom,
            EmailConfirmed = true,
            EstActif = true
        };

        var result = await _userManager.CreateAsync(user, model.MotDePasse);
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors) ModelState.AddModelError(string.Empty, e.Description);
            return View(model);
        }

        await _userManager.AddToRoleAsync(user, "Client");

        var client = await _db.Clients.FirstOrDefaultAsync(c => c.Email == model.Email);
        if (client == null)
        {
            client = new Client
            {
                IdentityUserId = user.Id,
                Nom = model.Nom,
                Prenom = model.Prenom,
                Email = model.Email,
                Telephone = model.Telephone
            };
            _db.Clients.Add(client);
        }
        else
        {
            client.IdentityUserId = user.Id;
            client.Nom = model.Nom;
            client.Prenom = model.Prenom;
            client.Telephone = model.Telephone;
        }
        await _db.SaveChangesAsync();

        await _signInManager.SignInAsync(user, isPersistent: false);
        return RedirectToAction("Index", "Home");
    }

    [HttpGet]
    public IActionResult Connexion(string? returnUrl = null)
    {
        return View(new ConnexionViewModel { ReturnUrl = returnUrl });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Connexion(ConnexionViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var user = await _userManager.FindByEmailAsync(model.Email);
        if (user == null || !user.EstActif)
        {
            ModelState.AddModelError(string.Empty, "Identifiants invalides ou compte désactivé.");
            return View(model);
        }

        var result = await _signInManager.PasswordSignInAsync(user, model.MotDePasse, model.SeSouvenir, lockoutOnFailure: false);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, "Identifiants invalides.");
            return View(model);
        }

        // Premier accès avec un mot de passe fourni par l'admin : changement obligatoire.
        if (user.MustChangePassword)
            return RedirectToAction(nameof(ChangerMotDePasse));

        if (!string.IsNullOrEmpty(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
            return Redirect(model.ReturnUrl);
        return RedirectToAction("Index", "Home");
    }

    [HttpGet]
    [Authorize]
    public IActionResult ChangerMotDePasse() => View(new ChangerMotDePasseViewModel());

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize]
    public async Task<IActionResult> ChangerMotDePasse(ChangerMotDePasseViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Challenge();

        var result = await _userManager.ChangePasswordAsync(user, model.AncienMotDePasse, model.NouveauMotDePasse);
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors) ModelState.AddModelError(string.Empty, e.Description);
            return View(model);
        }

        user.MustChangePassword = false;
        await _userManager.UpdateAsync(user);
        await _signInManager.RefreshSignInAsync(user);
        TempData["Succes"] = "Mot de passe modifié avec succès.";
        return RedirectToAction("Index", "Home");
    }

    [HttpGet]
    [Authorize]
    public async Task<IActionResult> MonCompte()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Challenge();

        // Lecture seule : téléphone et nombre de réservations viennent du Client lié
        // (même recherche que l'espace réservations). Aucune modification de profil
        // n'existe dans l'application : rien n'est inventé ici.
        var client = await _db.Clients.FirstOrDefaultAsync(c => c.IdentityUserId == user.Id || c.Email == user.Email);
        var nombreReservations = client == null
            ? 0
            : await _db.Reservations.CountAsync(r => r.ClientId == client.Id);

        var messagesEnvoyes = string.IsNullOrWhiteSpace(user.Email)
            ? new List<MessageContact>()
            : await _db.MessagesContact
                .Where(m => m.Email == user.Email)
                .OrderByDescending(m => m.DateReception).ThenByDescending(m => m.Id)
                .Take(20)
                .ToListAsync();

        return View(new MonCompteViewModel
        {
            Nom = user.Nom,
            Prenom = user.Prenom,
            Email = user.Email ?? string.Empty,
            Telephone = client?.Telephone,
            MustChangePassword = user.MustChangePassword,
            NombreReservations = nombreReservations,
            Roles = await _userManager.GetRolesAsync(user),
            MessagesEnvoyes = messagesEnvoyes
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize]
    public async Task<IActionResult> Deconnexion()
    {
        await _signInManager.SignOutAsync();
        return RedirectToAction("Index", "Home");
    }

    [HttpGet]
    public IActionResult AccesRefuse() => View();
}
