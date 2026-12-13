using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Restaurant.Infrastructure.Data;

namespace Restaurant.FrontOffice.Controllers;

public class MenuController : Controller
{
    private readonly RestaurantDbContext _db;
    public MenuController(RestaurantDbContext db) { _db = db; }

    public async Task<IActionResult> Index(int? categorieId, string? recherche, int page = 1, int pageSize = 20)
    {
        pageSize = pageSize is 10 or 20 or 50 ? pageSize : 20;
        page = Math.Max(1, page);

        var categories = await _db.Categories.Where(c => c.EstActive).OrderBy(c => c.Nom).ThenBy(c => c.Id).ToListAsync();
        var platsQuery = _db.Plats.Include(p => p.Categorie).Where(p => p.EstDisponible && p.Categorie.EstActive);
        if (categorieId.HasValue) platsQuery = platsQuery.Where(p => p.CategorieId == categorieId.Value);
        if (!string.IsNullOrWhiteSpace(recherche))
        {
            var pattern = $"%{recherche.Trim()}%";
            platsQuery = platsQuery.Where(p => EF.Functions.Like(p.Nom, pattern) || EF.Functions.Like(p.Description, pattern));
        }

        var total = await platsQuery.CountAsync();
        var totalPages = total == 0 ? 1 : (int)Math.Ceiling(total / (double)pageSize);
        if (page > totalPages) page = totalPages;

        var plats = await platsQuery.OrderBy(p => p.Categorie.Nom).ThenBy(p => p.Nom).ThenBy(p => p.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();

        ViewBag.Categories = categories;
        ViewBag.CategorieId = categorieId;
        ViewBag.Recherche = recherche;
        ViewBag.Page = page;
        ViewBag.PageSize = pageSize;
        ViewBag.TotalCount = total;
        ViewBag.TotalPages = totalPages;
        return View(plats);
    }

    public async Task<IActionResult> Details(int id)
    {
        var plat = await _db.Plats.Include(p => p.Categorie).FirstOrDefaultAsync(p => p.Id == id && p.EstDisponible);
        if (plat == null) return NotFound();
        return View(plat);
    }
}
