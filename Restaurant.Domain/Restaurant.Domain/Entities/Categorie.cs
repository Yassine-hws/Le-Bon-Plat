namespace Restaurant.Domain.Entities;

public class Categorie
{
    public int Id { get; set; }
    public string Nom { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool EstActive { get; set; } = true;

    public ICollection<Plat> Plats { get; set; } = new List<Plat>();
}
