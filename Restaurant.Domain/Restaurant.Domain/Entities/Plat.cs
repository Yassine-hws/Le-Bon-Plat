namespace Restaurant.Domain.Entities;

public class Plat
{
    public int Id { get; set; }
    public int CategorieId { get; set; }
    public string Nom { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal Prix { get; set; }
    public string? ImageUrl { get; set; }
    public bool EstDisponible { get; set; } = true;

    public Categorie Categorie { get; set; } = null!;
    public ICollection<DetailCommande> DetailsCommande { get; set; } = new List<DetailCommande>();
}
