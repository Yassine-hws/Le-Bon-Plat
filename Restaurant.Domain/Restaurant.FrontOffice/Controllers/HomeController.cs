using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Restaurant.Domain.Entities;
using Restaurant.FrontOffice.ViewModels;
using Restaurant.Infrastructure.Data;

namespace Restaurant.FrontOffice.Controllers;

public class HomeController : Controller
{
    private readonly RestaurantDbContext _db;
    private readonly ILogger<HomeController> _logger;

    public HomeController(RestaurantDbContext db, ILogger<HomeController> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<IActionResult> Index()
    {
        // « Plats populaires » de la page d'accueil : plats disponibles depuis la base,
        // ceux disposant d'une photographie d'abord (mise en avant visuelle), puis ordre
        // stable catégorie/nom. Aucune donnée fictive : tout vient de la base.
        var platsPopulaires = await _db.Plats
            .Include(p => p.Categorie)
            .Where(p => p.EstDisponible && p.Categorie.EstActive)
            .OrderByDescending(p => p.ImageUrl != null && p.ImageUrl != string.Empty)
            .ThenBy(p => p.Categorie.Nom)
            .ThenBy(p => p.Nom)
            .ThenBy(p => p.Id)
            .Take(4)
            .ToListAsync();

        // Hero et section « À propos » : photographies dédiées dans wwwroot/images (voir la vue).
        ViewBag.Categories = await _db.Categories
            .Where(c => c.EstActive)
            .OrderBy(c => c.Nom)
            .ThenBy(c => c.Id)
            .Take(4)
            .ToListAsync();

        return View(platsPopulaires);
    }

    [HttpGet]
    public IActionResult Contact()
    {
        return View(new ContactViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Contact(ContactViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        // Le message est enregistré en base : il apparaît dans la boîte de
        // réception du back-office (module Contact), sans adresse affichée.
        try
        {
            _db.MessagesContact.Add(new MessageContact
            {
                Nom = model.Nom.Trim(),
                Email = model.Email.Trim(),
                Telephone = string.IsNullOrWhiteSpace(model.Telephone) ? null : model.Telephone.Trim(),
                Sujet = model.Sujet.Trim(),
                Message = model.Message.Trim(),
                DateReception = DateTime.Now,
                EstLu = false
            });
            await _db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Echec enregistrement du message de contact de {Email}", model.Email);
            TempData["Erreur"] = "Votre message n'a pas pu être envoyé pour le moment. Réessayez plus tard.";
            return RedirectToAction(nameof(Contact));
        }

        TempData["Succes"] = "Votre message a bien été envoyé. Nous vous répondrons dans les meilleurs délais.";
        return RedirectToAction(nameof(Contact));
    }

    public IActionResult Error() => View();
}
