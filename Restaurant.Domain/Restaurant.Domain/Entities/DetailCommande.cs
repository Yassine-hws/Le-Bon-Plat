namespace Restaurant.Domain.Entities;

public class DetailCommande
{
    public int Id { get; set; }
    public int CommandeId { get; set; }
    public int PlatId { get; set; }
    public int Quantite { get; set; }
    public decimal PrixUnitaire { get; set; }
    public decimal SousTotal { get; set; }

    public Commande Commande { get; set; } = null!;
    public Plat Plat { get; set; } = null!;
}
