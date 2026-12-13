using Microsoft.EntityFrameworkCore;
using Microsoft.Win32;
using Restaurant.BackOffice.Services;
using Restaurant.Domain.Entities;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Restaurant.BackOffice.Views;

public partial class PlatsView : UserControl
{
    private int? _selectedId;
    private string? _pendingImageSourcePath; // absolute path selected but not yet copied
    private string? _existingImageRelativePath; // current stored relative path

    private static readonly string[] AllowedExtensions = [".jpg", ".jpeg", ".png", ".webp"];
    private const long MaxImageBytes = 2 * 1024 * 1024;

    public PlatsView()
    {
        InitializeComponent();
        Pager.PageChanged += async (_, _) => await LoadPlatsAsync();
        Loaded += async (_, _) => await InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        await LoadCategoriesAsync();
        await LoadPlatsAsync();
    }

    private async Task LoadCategoriesAsync()
    {
        try
        {
            using var db = AppDb.CreateContext();
            var categories = await db.Categories.AsNoTracking().OrderBy(c => c.Nom).ToListAsync();

            CmbCategorie.ItemsSource = categories;

            var filter = new List<CategoryFilterItem> { new() { Id = null, Label = "Toutes les catégories" } };
            filter.AddRange(categories.Select(c => new CategoryFilterItem { Id = c.Id, Label = c.Nom }));
            CmbFiltreCategorie.ItemsSource = filter;
            CmbFiltreCategorie.SelectedIndex = 0;
        }
        catch (Exception ex)
        {
            ShowMessage("Erreur lors du chargement des catégories : " + ex.Message, true);
        }
    }

    private async Task LoadPlatsAsync()
    {
        try
        {
            using var db = AppDb.CreateContext();
            var query = db.Plats.AsNoTracking().Include(p => p.Categorie).AsQueryable();

            var search = TxtRecherche.Text?.Trim();
            if (!string.IsNullOrWhiteSpace(search))
                query = query.Where(p => EF.Functions.Like(p.Nom, $"%{search}%"));

            if (CmbFiltreCategorie.SelectedValue is int catId)
                query = query.Where(p => p.CategorieId == catId);

            if (CmbFiltreDispo.SelectedItem is ComboBoxItem item)
            {
                var tag = item.Tag?.ToString();
                if (tag == "yes") query = query.Where(p => p.EstDisponible);
                else if (tag == "no") query = query.Where(p => !p.EstDisponible);
            }

            var total = await query.CountAsync();
            if (Pager.SetTotal(total)) { await LoadPlatsAsync(); return; }

            var rows = await query
                .OrderBy(p => p.Categorie.Nom).ThenBy(p => p.Nom).ThenBy(p => p.Id)
                .Select(p => new PlatRow
                {
                    Id = p.Id,
                    Nom = p.Nom,
                    CategorieId = p.CategorieId,
                    CategorieNom = p.Categorie.Nom,
                    Description = p.Description,
                    Prix = p.Prix,
                    PrixAffiche = p.Prix.ToString("0.00"),
                    EstDisponible = p.EstDisponible,
                    DisponibiliteAffiche = p.EstDisponible ? "Oui" : "Non",
                    ImageUrl = p.ImageUrl
                })
                .Skip(Pager.Skip).Take(Pager.PageSize)
                .ToListAsync();

            GridPlats.ItemsSource = rows;
            TxtCount.Text = $"({total} plat(s))";
        }
        catch (Exception ex)
        {
            ShowMessage("Erreur lors du chargement des plats : " + ex.Message, true);
        }
    }

    private async void Rechercher_Click(object sender, RoutedEventArgs e) { Pager.ResetPage(); await LoadPlatsAsync(); }
    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        Pager.ResetPage();
        await LoadCategoriesAsync();
        await LoadPlatsAsync();
    }
    private async void Reinitialiser_Click(object sender, RoutedEventArgs e)
    {
        TxtRecherche.Text = string.Empty;
        CmbFiltreCategorie.SelectedIndex = 0;
        CmbFiltreDispo.SelectedIndex = 0;
        Pager.ResetPage();
        await LoadPlatsAsync();
    }

    private void GridPlats_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (GridPlats.SelectedItem is not PlatRow row) return;
        _selectedId = row.Id;
        TxtNom.Text = row.Nom;
        CmbCategorie.SelectedValue = row.CategorieId;
        TxtDescription.Text = row.Description ?? string.Empty;
        TxtPrix.Text = row.Prix.ToString("0.00", CultureInfo.InvariantCulture);
        ChkDisponible.IsChecked = row.EstDisponible;
        _existingImageRelativePath = row.ImageUrl;
        _pendingImageSourcePath = null;
        TxtImageUrl.Text = row.ImageUrl ?? string.Empty;
        UpdatePreview(row.ImageUrl, null);
        HideMessage();
    }

    private void BrowseImage_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Sélectionner une image de plat",
            Filter = "Images (*.jpg;*.jpeg;*.png;*.webp)|*.jpg;*.jpeg;*.png;*.webp"
        };
        if (dlg.ShowDialog() != true) return;

        var ext = Path.GetExtension(dlg.FileName).ToLowerInvariant();
        if (!AllowedExtensions.Contains(ext))
        {
            ShowMessage("Format d'image non autorisé. Formats acceptés : JPG, JPEG, PNG, WEBP.", true);
            return;
        }

        var info = new FileInfo(dlg.FileName);
        if (!info.Exists)
        {
            ShowMessage("Le fichier sélectionné est introuvable.", true);
            return;
        }
        if (info.Length > MaxImageBytes)
        {
            ShowMessage("L'image est trop volumineuse (maximum 2 Mo).", true);
            return;
        }

        _pendingImageSourcePath = dlg.FileName;
        TxtImageUrl.Text = "(nouvelle image sélectionnée)";
        UpdatePreview(null, dlg.FileName);
        ShowMessage("Image sélectionnée. Elle sera copiée lors de l'enregistrement du plat.", false);
    }

    private async void Ajouter_Click(object sender, RoutedEventArgs e)
    {
        if (!TryReadForm(out var nom, out var description, out var categorieId, out var prix, out var disponible, out var error))
        {
            ShowMessage(error, true);
            return;
        }

        try
        {
            using var db = AppDb.CreateContext();
            var catExists = await db.Categories.AnyAsync(c => c.Id == categorieId);
            if (!catExists) { ShowMessage("La catégorie sélectionnée est introuvable.", true); return; }

            var duplicate = await db.Plats.AnyAsync(p => p.CategorieId == categorieId && p.Nom.ToLower() == nom.ToLower());
            if (duplicate) { ShowMessage("Un plat avec ce nom existe déjà dans cette catégorie.", true); return; }

            string? imageRelative = null;
            if (!string.IsNullOrWhiteSpace(_pendingImageSourcePath))
            {
                imageRelative = CopyImageToFrontOffice(_pendingImageSourcePath);
            }

            var plat = new Plat
            {
                Nom = nom,
                Description = description,
                CategorieId = categorieId,
                Prix = prix,
                EstDisponible = disponible,
                ImageUrl = imageRelative
            };

            db.Plats.Add(plat);
            await db.SaveChangesAsync();
            _pendingImageSourcePath = null;
            _existingImageRelativePath = plat.ImageUrl;

            await ReloadAndSelectRowAsync(plat.Id);
            ShowMessage($"Plat '{plat.Nom}' ajouté avec succès.", false);
        }
        catch (DbUpdateException)
        {
            ShowMessage("Impossible d'ajouter le plat. Vérifiez les données saisies.", true);
        }
        catch (Exception ex)
        {
            ShowMessage("Erreur lors de l'ajout : " + ex.Message, true);
        }
    }

    private async void Modifier_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedId == null) { ShowMessage("Veuillez sélectionner un plat à modifier.", true); return; }
        if (!TryReadForm(out var nom, out var description, out var categorieId, out var prix, out var disponible, out var error))
        {
            ShowMessage(error, true);
            return;
        }

        try
        {
            using var db = AppDb.CreateContext();
            var plat = await db.Plats.FirstOrDefaultAsync(p => p.Id == _selectedId.Value);
            if (plat == null) { ShowMessage("Plat introuvable. Actualisez la liste.", true); await LoadPlatsAsync(); return; }

            var catExists = await db.Categories.AnyAsync(c => c.Id == categorieId);
            if (!catExists) { ShowMessage("La catégorie sélectionnée est introuvable.", true); return; }

            var duplicate = await db.Plats.AnyAsync(p => p.CategorieId == categorieId && p.Nom.ToLower() == nom.ToLower() && p.Id != plat.Id);
            if (duplicate) { ShowMessage("Un autre plat avec ce nom existe déjà dans cette catégorie.", true); return; }

            if (!string.IsNullOrWhiteSpace(_pendingImageSourcePath))
            {
                plat.ImageUrl = CopyImageToFrontOffice(_pendingImageSourcePath);
            }

            plat.Nom = nom;
            plat.Description = description;
            plat.CategorieId = categorieId;
            plat.Prix = prix;
            plat.EstDisponible = disponible;

            await db.SaveChangesAsync();
            _pendingImageSourcePath = null;
            _existingImageRelativePath = plat.ImageUrl;

            await ReloadAndSelectRowAsync(plat.Id);
            ShowMessage($"Plat '{plat.Nom}' modifié avec succès.", false);
        }
        catch (DbUpdateException)
        {
            ShowMessage("Impossible de modifier le plat. Vérifiez les données saisies.", true);
        }
        catch (Exception ex)
        {
            ShowMessage("Erreur lors de la modification : " + ex.Message, true);
        }
    }

    private async void ToggleDisponibilite_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedId == null) { ShowMessage("Veuillez sélectionner un plat.", true); return; }
        try
        {
            using var db = AppDb.CreateContext();
            var plat = await db.Plats.FirstOrDefaultAsync(p => p.Id == _selectedId.Value);
            if (plat == null) { ShowMessage("Plat introuvable.", true); await LoadPlatsAsync(); return; }
            plat.EstDisponible = !plat.EstDisponible;
            await db.SaveChangesAsync();
            await ReloadAndSelectRowAsync(plat.Id);
            ShowMessage(plat.EstDisponible ? $"Plat '{plat.Nom}' activé (disponible)." : $"Plat '{plat.Nom}' désactivé (indisponible).", false);
        }
        catch (Exception ex) { ShowMessage("Erreur lors du changement de disponibilité : " + ex.Message, true); }
    }

    private async void Supprimer_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedId == null) { ShowMessage("Veuillez sélectionner un plat à supprimer.", true); return; }
        try
        {
            using var db = AppDb.CreateContext();
            var plat = await db.Plats.Include(p => p.DetailsCommande).FirstOrDefaultAsync(p => p.Id == _selectedId.Value);
            if (plat == null) { ShowMessage("Plat introuvable.", true); await LoadPlatsAsync(); return; }

            if (plat.DetailsCommande.Any())
            {
                ShowMessage("Suppression impossible : ce plat est lié à des commandes existantes. Désactivez-le plutôt pour conserver l'historique.", true);
                return;
            }

            var confirm = ConfirmDialog.Confirm(this, $"Confirmer la suppression du plat '{plat.Nom}' ?", danger: true);
            if (!confirm) return;

            db.Plats.Remove(plat);
            await db.SaveChangesAsync();
            ClearForm();
            await LoadPlatsAsync();
            ShowMessage($"Plat '{plat.Nom}' supprimé.", false);
        }
        catch (DbUpdateException)
        {
            ShowMessage("Suppression impossible : ce plat est lié à des données existantes. Désactivez-le plutôt.", true);
        }
        catch (Exception ex) { ShowMessage("Erreur lors de la suppression : " + ex.Message, true); }
    }

    private void Vider_Click(object sender, RoutedEventArgs e)
    {
        ClearForm();
        HideMessage();
    }

    private bool TryReadForm(out string nom, out string? description, out int categorieId, out decimal prix, out bool disponible, out string error)
    {
        nom = (TxtNom.Text ?? string.Empty).Trim();
        description = string.IsNullOrWhiteSpace(TxtDescription.Text) ? null : TxtDescription.Text.Trim();
        categorieId = CmbCategorie.SelectedValue is int id ? id : 0;
        disponible = ChkDisponible.IsChecked == true;
        prix = 0;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(nom)) { error = "Le nom du plat est obligatoire."; return false; }
        if (nom.Length > 150) { error = "Le nom ne doit pas dépasser 150 caractères."; return false; }
        if (description != null && description.Length > 1000) { error = "La description ne doit pas dépasser 1000 caractères."; return false; }
        if (categorieId <= 0) { error = "Veuillez sélectionner une catégorie."; return false; }

        var prixText = (TxtPrix.Text ?? string.Empty).Trim().Replace(',', '.');
        if (!decimal.TryParse(prixText, NumberStyles.Number, CultureInfo.InvariantCulture, out prix) || prix <= 0)
        {
            error = "Le prix doit être un nombre strictement positif.";
            return false;
        }
        if (prix > 99999999.99m) { error = "Le prix est trop élevé."; return false; }
        prix = Math.Round(prix, 2);

        return true;
    }

    private static string CopyImageToFrontOffice(string sourcePath)
    {
        var ext = Path.GetExtension(sourcePath).ToLowerInvariant();
        if (!AllowedExtensions.Contains(ext))
            throw new InvalidOperationException("Format d'image non autorisé.");

        var fileInfo = new FileInfo(sourcePath);
        if (fileInfo.Length > MaxImageBytes)
            throw new InvalidOperationException("L'image dépasse la taille maximale autorisée (2 Mo).");

        var targetDir = GetFrontOfficeImagesDir();
        Directory.CreateDirectory(targetDir);

        string fileName;
        string destPath;
        do
        {
            fileName = $"plat_{DateTime.UtcNow:yyyyMMddHHmmss}_{Guid.NewGuid():N}{ext}";
            destPath = Path.Combine(targetDir, fileName);
        } while (File.Exists(destPath));

        File.Copy(sourcePath, destPath, overwrite: false);
        return $"/images/plats/{fileName}"; // relative web path
    }

    private static string GetFrontOfficeImagesDir()
    {
        // Development layout: <repo>/Restaurant.Domain/Restaurant.BackOffice/bin/... -> go up to solution folder
        var baseDir = AppDomain.CurrentDomain.BaseDirectory;
        var candidate = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "Restaurant.FrontOffice", "wwwroot", "images", "plats"));
        // If that doesn't look like the repo (e.g. different deployment), fallback to a local app-data folder
        // but still keep web-relative path; for this project we prefer the repo FrontOffice wwwroot.
        return candidate;
    }

    private void UpdatePreview(string? relativePath, string? absolutePath)
    {
        try
        {
            string? pathToLoad = absolutePath;
            if (string.IsNullOrWhiteSpace(pathToLoad) && !string.IsNullOrWhiteSpace(relativePath))
            {
                pathToLoad = ResolveImagePath(relativePath);
            }

            if (!string.IsNullOrWhiteSpace(pathToLoad) && File.Exists(pathToLoad))
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.UriSource = new Uri(pathToLoad, UriKind.Absolute);
                bitmap.EndInit();
                ImgPreview.Source = bitmap;
                TxtNoImage.Visibility = Visibility.Collapsed;
                TxtImageInfo.Text = relativePath ?? pathToLoad;
                return;
            }
        }
        catch
        {
            // ignore preview errors
        }

        ImgPreview.Source = null;
        TxtNoImage.Visibility = Visibility.Visible;
        TxtImageInfo.Text = relativePath ?? string.Empty;
    }

    private static string? ResolveImagePath(string relativeWebPath)
    {
        // relativeWebPath like /images/plats/xxx.jpg
        var trimmed = relativeWebPath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
        var frontOfficeWwwroot = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "Restaurant.FrontOffice", "wwwroot"));
        var full = Path.GetFullPath(Path.Combine(frontOfficeWwwroot, trimmed));
        if (File.Exists(full)) return full;

        // fallback: maybe already absolute
        if (File.Exists(relativeWebPath)) return relativeWebPath;
        return full;
    }

    private bool SelectRowById(int id)
    {
        if (GridPlats.ItemsSource is not IEnumerable<PlatRow> rows) return false;
        var row = rows.FirstOrDefault(r => r.Id == id);
        if (row == null) return false;
        GridPlats.SelectedItem = row;
        GridPlats.ScrollIntoView(row);
        return true;
    }

    /// <summary>Recharge puis sélectionne la ligne, même hors page/filtres actifs (voir TablesView).</summary>
    private async Task ReloadAndSelectRowAsync(int id)
    {
        await LoadPlatsAsync();
        if (SelectRowById(id)) return;

        Pager.ResetPage();
        await LoadPlatsAsync();
        if (SelectRowById(id)) return;

        TxtRecherche.Text = string.Empty;
        CmbFiltreCategorie.SelectedIndex = 0;
        CmbFiltreDispo.SelectedIndex = 0;
        Pager.ResetPage();
        while (true)
        {
            await LoadPlatsAsync();
            if (SelectRowById(id)) return;
            if (Pager.CurrentPage >= Pager.TotalPages) return;
            Pager.GoToPage(Pager.CurrentPage + 1);
        }
    }

    private void ClearForm()
    {
        _selectedId = null;
        TxtNom.Text = string.Empty;
        TxtDescription.Text = string.Empty;
        TxtPrix.Text = string.Empty;
        CmbCategorie.SelectedIndex = -1;
        ChkDisponible.IsChecked = true;
        TxtImageUrl.Text = string.Empty;
        _pendingImageSourcePath = null;
        _existingImageRelativePath = null;
        GridPlats.SelectedItem = null;
        UpdatePreview(null, null);
    }

    private void ShowMessage(string message, bool isError)
    {
        TxtMessage.Text = message;
        TxtMessage.Foreground = new SolidColorBrush(isError ? Color.FromRgb(181, 74, 74) : Color.FromRgb(46, 125, 91));
        TxtMessage.Visibility = Visibility.Visible;
    }

    private void HideMessage() { TxtMessage.Text = string.Empty; TxtMessage.Visibility = Visibility.Collapsed; }

    private sealed class PlatRow
    {
        public int Id { get; set; }
        public string Nom { get; set; } = string.Empty;
        public int CategorieId { get; set; }
        public string CategorieNom { get; set; } = string.Empty;
        public string? Description { get; set; }
        public decimal Prix { get; set; }
        public string PrixAffiche { get; set; } = string.Empty;
        public bool EstDisponible { get; set; }
        public string DisponibiliteAffiche { get; set; } = string.Empty;
        public string? ImageUrl { get; set; }
    }

    private sealed class CategoryFilterItem { public int? Id { get; set; } public string Label { get; set; } = string.Empty; }
}
