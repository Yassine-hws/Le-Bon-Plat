namespace Restaurant.Application.Interfaces;

/// <summary>Résultat d'une importation CSV : lignes importées + erreurs détaillées (français, par ligne).</summary>
public class CsvImportResult
{
    public int Importes { get; set; }
    public List<string> Erreurs { get; } = new();
    public int TotalLignes => Importes + Erreurs.Count;
}

public interface ICsvService
{
    /// <summary>Exporte tous les clients (séparateur ';', compatible Excel FR).</summary>
    Task<string> ExporterClientsAsync(CancellationToken ct = default);

    /// <summary>Exporte toutes les réservations.</summary>
    Task<string> ExporterReservationsAsync(CancellationToken ct = default);

    /// <summary>
    /// Importe des clients depuis un contenu CSV. Les lignes invalides ou
    /// doublons (base ou fichier) sont ignorées et rapportées ; aucune
    /// donnée invalide n'est insérée.
    /// Colonnes attendues : Nom;Prenom;Telephone;Email[;EstActif]
    /// </summary>
    Task<CsvImportResult> ImporterClientsAsync(string contenuCsv, CancellationToken ct = default);

    /// <summary>
    /// Importe des réservations via les règles métier (table active,
    /// capacité, anti-chevauchement). Colonnes attendues :
    /// EmailClient;NumeroTable;DateReservation;HeureDebut;HeureFin;NombrePersonnes[;Statut[;Notes]]
    /// </summary>
    Task<CsvImportResult> ImporterReservationsAsync(string contenuCsv, CancellationToken ct = default);
}
