using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Restaurant.Application.Interfaces;
using Restaurant.Domain.Entities;
using Restaurant.Domain.Enums;
using Restaurant.FrontOffice.ViewModels;
using Restaurant.Infrastructure.Data;
using Restaurant.Infrastructure.Identity;

namespace Restaurant.FrontOffice.Controllers;

[Authorize(Roles = "Client")]
public class ReservationsController : Controller
{
    private readonly RestaurantDbContext _db;
    private readonly IReservationService _reservationService;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IPdfService _pdfService;
    private readonly IEmailService _emailService;
    private readonly IConfiguration _config;
    private readonly ILogger<ReservationsController> _logger;

    public ReservationsController(RestaurantDbContext db, IReservationService reservationService, UserManager<ApplicationUser> userManager, IPdfService pdfService, IEmailService emailService, IConfiguration config, ILogger<ReservationsController> logger)
    {
        _db = db;
        _reservationService = reservationService;
        _userManager = userManager;
        _pdfService = pdfService;
        _emailService = emailService;
        _config = config;
        _logger = logger;
    }

    [HttpGet]
    public IActionResult Creer()
    {
        return View(new ReservationCreateViewModel { DateReservation = DateTime.Today.AddDays(1), HeureDebut = "19:00", NombrePersonnes = 2 });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Rechercher(ReservationCreateViewModel model)
    {
        if (model.DateReservation.Date < DateTime.Today)
            ModelState.AddModelError(nameof(model.DateReservation), "La date doit être aujourd'hui ou ultérieure.");
        if (!TimeSpan.TryParse(model.HeureDebut, out var heureDebut))
            ModelState.AddModelError(nameof(model.HeureDebut), "Heure invalide.");

        if (!ModelState.IsValid) return View("Creer", model);

        var duree = int.TryParse(_config["Reservation:DureeMinutes"], out var d) ? d : 120;
        var heureFin = heureDebut.Add(TimeSpan.FromMinutes(duree));

        model.TablesDisponibles = (await _reservationService.GetTablesDisponiblesAsync(model.DateReservation, heureDebut, heureFin, model.NombrePersonnes)).ToList();
        model.RechercheEffectuee = true;
        if (model.TablesDisponibles.Count == 0)
            model.MessageErreur = "Aucune table disponible pour ces critères. Essayez un autre horaire ou un autre nombre de personnes.";
        return View("Creer", model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Confirmer(ReservationCreateViewModel model)
    {
        if (!TimeSpan.TryParse(model.HeureDebut, out var heureDebut))
            ModelState.AddModelError(nameof(model.HeureDebut), "Heure invalide.");
        if (model.TableRestaurantId == null)
            ModelState.AddModelError(nameof(model.TableRestaurantId), "Veuillez sélectionner une table.");
        if (model.DateReservation.Date < DateTime.Today)
            ModelState.AddModelError(nameof(model.DateReservation), "La date doit être aujourd'hui ou ultérieure.");

        if (!ModelState.IsValid)
        {
            model.RechercheEffectuee = false;
            return View("Creer", model);
        }

        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Challenge();

        var client = await _db.Clients.FirstOrDefaultAsync(c => c.IdentityUserId == user.Id || c.Email == user.Email);
        if (client == null)
        {
            client = new Client { IdentityUserId = user.Id, Nom = user.Nom, Prenom = user.Prenom, Email = user.Email ?? "", Telephone = "" };
            _db.Clients.Add(client);
            await _db.SaveChangesAsync();
        }
        else if (string.IsNullOrEmpty(client.IdentityUserId))
        {
            client.IdentityUserId = user.Id;
            await _db.SaveChangesAsync();
        }

        var duree = int.TryParse(_config["Reservation:DureeMinutes"], out var d) ? d : 120;
        var heureFin = heureDebut.Add(TimeSpan.FromMinutes(duree));

        var reservation = new Reservation
        {
            ClientId = client.Id,
            TableRestaurantId = model.TableRestaurantId!.Value,
            DateReservation = model.DateReservation.Date,
            HeureDebut = heureDebut,
            HeureFin = heureFin,
            NombrePersonnes = model.NombrePersonnes,
            Statut = StatutReservation.EnAttente,
            Notes = model.Notes
        };

        try
        {
            await _reservationService.CreerReservationAsync(reservation);
        }
        catch (InvalidOperationException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            model.TablesDisponibles = (await _reservationService.GetTablesDisponiblesAsync(model.DateReservation, heureDebut, heureFin, model.NombrePersonnes)).ToList();
            model.RechercheEffectuee = true;
            return View("Creer", model);
        }

        try
        {
            if (!string.IsNullOrWhiteSpace(client.Email))
            {
                var corps = $"<p>Bonjour {client.Prenom},</p><p>Votre demande de réservation #{reservation.Id} a été enregistrée pour le {reservation.DateReservation:dd/MM/yyyy} à {reservation.HeureDebut:hh\\:mm}.</p><p>Statut : En attente de confirmation.</p><p>RestaurantManager</p>";
                await _emailService.EnvoyerAsync(client.Email, "Confirmation de demande de réservation", corps);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Echec envoi email réservation {Id}", reservation.Id);
        }

        TempData["Succes"] = $"Votre réservation #{reservation.Id} a été enregistrée et est en attente de confirmation.";
        return RedirectToAction(nameof(MesReservations));
    }

    [HttpGet]
    public async Task<IActionResult> MesReservations(StatutReservation? statut, int page = 1, int pageSize = 20)
    {
        pageSize = pageSize is 10 or 20 or 50 ? pageSize : 20;
        page = Math.Max(1, page);

        var (client, err) = await GetCurrentClientAsync();
        if (err != null) return err;
        if (client == null) return View(new List<Reservation>());

        var query = _db.Reservations
            .Include(r => r.TableRestaurant)
            .Where(r => r.ClientId == client.Id);
        if (statut.HasValue) query = query.Where(r => r.Statut == statut.Value);

        var total = await query.CountAsync();
        var totalPages = total == 0 ? 1 : (int)Math.Ceiling(total / (double)pageSize);
        if (page > totalPages) page = totalPages;

        var reservations = await query
            .OrderByDescending(r => r.DateReservation).ThenByDescending(r => r.HeureDebut).ThenByDescending(r => r.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .ToListAsync();

        ViewBag.Statut = statut;
        ViewBag.Page = page;
        ViewBag.PageSize = pageSize;
        ViewBag.TotalCount = total;
        ViewBag.TotalPages = totalPages;
        return View(reservations);
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id)
    {
        var (reservation, error) = await GetOwnedReservationAsync(id);
        if (error != null) return error;
        return View(reservation!);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Annuler(int id)
    {
        var (reservation, error) = await GetOwnedReservationAsync(id);
        if (error != null) return error;

        if (reservation!.Statut == StatutReservation.Annulee || reservation.Statut == StatutReservation.Terminee)
        {
            TempData["Erreur"] = "Cette réservation ne peut pas être annulée.";
            return RedirectToAction(nameof(MesReservations));
        }

        try
        {
            // Passe par le service : transitions de statut validées centralement.
            await _reservationService.ChangerStatutAsync(id, StatutReservation.Annulee);
        }
        catch (InvalidOperationException ex)
        {
            TempData["Erreur"] = ex.Message;
            return RedirectToAction(nameof(MesReservations));
        }

        try
        {
            var user = await _userManager.GetUserAsync(User);
            if (!string.IsNullOrWhiteSpace(user?.Email))
                await _emailService.EnvoyerAsync(user.Email!, "Annulation de réservation", $"<p>Votre réservation #{reservation.Id} a été annulée.</p>");
        }
        catch (Exception ex) { _logger.LogWarning(ex, "Echec email annulation {Id}", reservation.Id); }

        TempData["Succes"] = "Réservation annulée.";
        return RedirectToAction(nameof(MesReservations));
    }

    [HttpGet]
    public async Task<IActionResult> TelechargerPdf(int id)
    {
        var (reservation, error) = await GetOwnedReservationAsync(id);
        if (error != null) return error;
        reservation = await _db.Reservations.Include(r => r.Client).Include(r => r.TableRestaurant).FirstAsync(r => r.Id == id);
        var pdf = _pdfService.GenererBonReservation(reservation);
        return File(pdf, "application/pdf", $"reservation-{reservation.Id}.pdf");
    }

    private async Task<(Client? client, IActionResult? error)> GetCurrentClientAsync()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return (null, Challenge());
        var client = await _db.Clients.FirstOrDefaultAsync(c => c.IdentityUserId == user.Id || c.Email == user.Email);
        return (client, null);
    }

    private async Task<(Reservation? reservation, IActionResult? error)> GetOwnedReservationAsync(int id)
    {
        var (client, err) = await GetCurrentClientAsync();
        if (err != null) return (null, err);
        if (client == null) return (null, Forbid());
        var reservation = await _db.Reservations.Include(r => r.TableRestaurant).Include(r => r.Client).FirstOrDefaultAsync(r => r.Id == id);
        if (reservation == null) return (null, NotFound());
        if (reservation.ClientId != client.Id) return (null, Forbid());
        return (reservation, null);
    }
}
