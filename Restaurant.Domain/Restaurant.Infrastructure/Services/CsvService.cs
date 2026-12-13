using Microsoft.EntityFrameworkCore;
using Restaurant.Application.Interfaces;
using Restaurant.Domain.Entities;
using Restaurant.Domain.Enums;
using Restaurant.Infrastructure.Data;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Restaurant.Infrastructure.Services;

/// <summary>
/// Import/export CSV (séparateur ';', guillemets doubles pour échapper).
/// Validation stricte avant insertion : aucune ligne invalide n'atteint SQL Server.
/// Les réservations importées passent par <see cref="ReservationService"/>.
/// </summary>
public class CsvService : ICsvService
{
    private const int MaxLignes = 10000;
    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    private readonly RestaurantDbContext _db;
    private readonly IReservationService _reservationService;

    public CsvService(RestaurantDbContext db, IReservationService reservationService)
    {
        _db = db;
        _reservationService = reservationService;
    }

    // ---------- Export ----------

    public async Task<string> ExporterClientsAsync(CancellationToken ct = default)
    {
        var clients = await _db.Clients.AsNoTracking()
            .OrderBy(c => c.Nom).ThenBy(c => c.Prenom).ThenBy(c => c.Id)
            .ToListAsync(ct);

        var sb = new StringBuilder();
        sb.AppendLine("Nom;Prenom;Telephone;Email;EstActif;DateCreation");
        foreach (var c in clients)
        {
            sb.AppendLine(string.Join(";", new[]
            {
                Escape(c.Nom), Escape(c.Prenom), Escape(c.Telephone), Escape(c.Email),
                c.EstActif ? "Oui" : "Non",
                c.DateCreation.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
            }));
        }
        return sb.ToString();
    }

    public async Task<string> ExporterReservationsAsync(CancellationToken ct = default)
    {
        var reservations = await _db.Reservations.AsNoTracking()
            .Include(r => r.Client)
            .Include(r => r.TableRestaurant)
            .OrderBy(r => r.DateReservation).ThenBy(r => r.HeureDebut).ThenBy(r => r.Id)
            .ToListAsync(ct);

        var sb = new StringBuilder();
        sb.AppendLine("Id;EmailClient;NomClient;PrenomClient;NumeroTable;DateReservation;HeureDebut;HeureFin;NombrePersonnes;Statut;Notes");
        foreach (var r in reservations)
        {
            sb.AppendLine(string.Join(";", new[]
            {
                r.Id.ToString(CultureInfo.InvariantCulture),
                Escape(r.Client.Email), Escape(r.Client.Nom), Escape(r.Client.Prenom),
                Escape(r.TableRestaurant.Numero),
                r.DateReservation.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                r.HeureDebut.ToString(@"hh\:mm"),
                r.HeureFin.ToString(@"hh\:mm"),
                r.NombrePersonnes.ToString(CultureInfo.InvariantCulture),
                r.Statut.ToString(),
                Escape(r.Notes ?? string.Empty)
            }));
        }
        return sb.ToString();
    }

    // ---------- Import clients ----------

    public async Task<CsvImportResult> ImporterClientsAsync(string contenuCsv, CancellationToken ct = default)
    {
        var lignes = ParserCsv(contenuCsv);
        if (lignes.Count == 0)
            throw new InvalidOperationException("Le fichier CSV est vide.");

        var entete = NormaliserEntete(lignes[0]);
        ValiderEntete(entete, new[] { "nom", "prenom", "telephone", "email" }, "Nom;Prenom;Telephone;Email");

        var result = new CsvImportResult();
        var emailsFichier = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var emailsBase = await _db.Clients.AsNoTracking()
            .Select(c => c.Email).ToListAsync(ct);
        var emailsExistants = new HashSet<string>(emailsBase, StringComparer.OrdinalIgnoreCase);

        var aInserer = new List<Client>();

        for (int i = 1; i < lignes.Count; i++)
        {
            var numeroLigne = i + 1; // ligne 1 = en-tête
            var champs = lignes[i];
            if (champs.All(string.IsNullOrWhiteSpace)) continue;
            if (lignes.Count > MaxLignes + 1)
                throw new InvalidOperationException($"Le fichier dépasse la limite de {MaxLignes} lignes.");

            string Champ(int index) => index < champs.Count ? champs[index].Trim() : string.Empty;

            var nom = Champ(0);
            var prenom = Champ(1);
            var telephone = Champ(2);
            var email = Champ(3);
            var actifTexte = Champ(4);

            var erreur = ValiderClient(nom, prenom, telephone, email);
            if (erreur != null) { result.Erreurs.Add($"Ligne {numeroLigne} : {erreur}"); continue; }

            if (!emailsFichier.Add(email))
            {
                result.Erreurs.Add($"Ligne {numeroLigne} : email « {email} » en double dans le fichier.");
                continue;
            }
            if (emailsExistants.Contains(email))
            {
                result.Erreurs.Add($"Ligne {numeroLigne} : un client avec l'email « {email} » existe déjà en base.");
                continue;
            }

            bool estActif = true;
            if (!string.IsNullOrWhiteSpace(actifTexte) && !ParserBool(actifTexte, out estActif))
            {
                result.Erreurs.Add($"Ligne {numeroLigne} : valeur EstActif invalide (« {actifTexte} », attendu Oui/Non).");
                continue;
            }

            aInserer.Add(new Client
            {
                Nom = nom,
                Prenom = prenom,
                Telephone = telephone,
                Email = email,
                EstActif = estActif,
                DateCreation = DateTime.UtcNow
            });
        }

        if (aInserer.Count > 0)
        {
            await using var tx = await _db.Database.BeginTransactionAsync(ct);
            _db.Clients.AddRange(aInserer);
            try
            {
                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                result.Importes = aInserer.Count;
            }
            catch (DbUpdateException ex)
            {
                await tx.RollbackAsync(ct);
                foreach (var c in aInserer) _db.Entry(c).State = EntityState.Detached;
                throw new InvalidOperationException(
                    "Import annulé : une contrainte de base de données a été violée (doublon probable). Aucun client n'a été importé. Détail : " + ex.InnerException?.Message, ex);
            }
        }

        return result;
    }

    // ---------- Import réservations ----------

    public async Task<CsvImportResult> ImporterReservationsAsync(string contenuCsv, CancellationToken ct = default)
    {
        var lignes = ParserCsv(contenuCsv);
        if (lignes.Count == 0)
            throw new InvalidOperationException("Le fichier CSV est vide.");
        if (lignes.Count > MaxLignes + 1)
            throw new InvalidOperationException($"Le fichier dépasse la limite de {MaxLignes} lignes.");

        var entete = NormaliserEntete(lignes[0]);
        // Accepte le format d'export (avec Id;NomClient;PrenomClient...) ou le format minimal.
        bool formatExport = entete.Contains("id") && entete.Contains("numerotable");
        string[] attendus = formatExport
            ? new[] { "emailclient", "numerotable", "datereservation", "heuredebut", "heurefin", "nbrepersonnes" }
            : new[] { "emailclient", "numerotable", "datereservation", "heuredebut", "heurefin", "nombrepersonnes" };
        ValiderEntete(entete, attendus, "EmailClient;NumeroTable;DateReservation;HeureDebut;HeureFin;NombrePersonnes[;Statut[;Notes]]");

        int Idx(string nom) => entete.IndexOf(nom);
        int iEmail = Idx("emailclient"), iTable = Idx("numerotable"), iDate = Idx("datereservation");
        int iDebut = Idx("heuredebut"), iFin = Idx("heurefin");
        int iNb = Idx("nombrepersonnes") >= 0 ? Idx("nombrepersonnes") : Idx("nbrepersonnes");
        int iStatut = Idx("statut"), iNotes = Idx("notes");

        var result = new CsvImportResult();
        var clesFichier = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (int i = 1; i < lignes.Count; i++)
        {
            var numeroLigne = i + 1;
            var champs = lignes[i];
            if (champs.All(string.IsNullOrWhiteSpace)) continue;

            string Champ(int index) => index >= 0 && index < champs.Count ? champs[index].Trim() : string.Empty;

            var email = Champ(iEmail);
            var numeroTable = Champ(iTable);
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(numeroTable))
            {
                result.Erreurs.Add($"Ligne {numeroLigne} : email client et numéro de table obligatoires.");
                continue;
            }

            if (!DateTime.TryParseExact(Champ(iDate), new[] { "yyyy-MM-dd", "dd/MM/yyyy" }, Fr, DateTimeStyles.None, out var date))
            {
                result.Erreurs.Add($"Ligne {numeroLigne} : date invalide (« {Champ(iDate)} », format attendu yyyy-MM-dd).");
                continue;
            }
            if (!TimeSpan.TryParse(Champ(iDebut), out var heureDebut) && !TimeSpan.TryParseExact(Champ(iDebut), @"hh\:mm", Fr, out heureDebut))
            {
                result.Erreurs.Add($"Ligne {numeroLigne} : heure de début invalide (« {Champ(iDebut)} », format HH:mm).");
                continue;
            }
            if (!TimeSpan.TryParse(Champ(iFin), out var heureFin) && !TimeSpan.TryParseExact(Champ(iFin), @"hh\:mm", Fr, out heureFin))
            {
                result.Erreurs.Add($"Ligne {numeroLigne} : heure de fin invalide (« {Champ(iFin)} », format HH:mm).");
                continue;
            }
            if (!int.TryParse(Champ(iNb), out var nbPersonnes) || nbPersonnes <= 0)
            {
                result.Erreurs.Add($"Ligne {numeroLigne} : nombre de personnes invalide (« {Champ(iNb)} »).");
                continue;
            }
            if (heureFin <= heureDebut)
            {
                result.Erreurs.Add($"Ligne {numeroLigne} : l'heure de fin doit être après l'heure de début.");
                continue;
            }

            var statutTexte = Champ(iStatut);
            var statut = StatutReservation.EnAttente;
            if (!string.IsNullOrWhiteSpace(statutTexte) && !ParserStatut(statutTexte, out statut))
            {
                result.Erreurs.Add($"Ligne {numeroLigne} : statut invalide (« {statutTexte} »).");
                continue;
            }

            var cle = $"{email}|{numeroTable}|{date:yyyy-MM-dd}|{heureDebut:hh\\:mm}";
            if (!clesFichier.Add(cle))
            {
                result.Erreurs.Add($"Ligne {numeroLigne} : réservation en double dans le fichier (même client, table, date et heure).");
                continue;
            }

            var client = await _db.Clients.FirstOrDefaultAsync(c => c.Email.ToLower() == email.ToLower(), ct);
            if (client == null)
            {
                result.Erreurs.Add($"Ligne {numeroLigne} : aucun client avec l'email « {email} ». Importez d'abord les clients.");
                continue;
            }

            var table = await _db.TablesRestaurant.FirstOrDefaultAsync(t => t.Numero == numeroTable, ct);
            if (table == null)
            {
                result.Erreurs.Add($"Ligne {numeroLigne} : table « {numeroTable} » introuvable.");
                continue;
            }

            var reservation = new Reservation
            {
                ClientId = client.Id,
                TableRestaurantId = table.Id,
                DateReservation = date.Date,
                HeureDebut = heureDebut,
                HeureFin = heureFin,
                NombrePersonnes = nbPersonnes,
                Statut = statut,
                Notes = string.IsNullOrWhiteSpace(Champ(iNotes)) ? null : Champ(iNotes)
            };

            try
            {
                // Règles métier complètes : table active, capacité, anti-chevauchement (transaction).
                await _reservationService.CreerReservationAsync(reservation, ct);
                result.Importes++;
            }
            catch (Exception ex) when (ex is InvalidOperationException or DbUpdateException)
            {
                _db.Entry(reservation).State = EntityState.Detached;
                result.Erreurs.Add($"Ligne {numeroLigne} : {ex.Message}");
            }
        }

        return result;
    }

    // ---------- Helpers ----------

    private static string? ValiderClient(string nom, string prenom, string telephone, string email)
    {
        if (string.IsNullOrWhiteSpace(nom)) return "le nom est obligatoire.";
        if (string.IsNullOrWhiteSpace(prenom)) return "le prénom est obligatoire.";
        if (string.IsNullOrWhiteSpace(telephone)) return "le téléphone est obligatoire.";
        if (string.IsNullOrWhiteSpace(email)) return "l'email est obligatoire.";
        if (nom.Length > 100) return "le nom dépasse 100 caractères.";
        if (prenom.Length > 100) return "le prénom dépasse 100 caractères.";
        if (telephone.Length > 30) return "le téléphone dépasse 30 caractères.";
        if (email.Length > 200) return "l'email dépasse 200 caractères.";
        if (!Regex.IsMatch(email, @"^[^@\s]+@[^@\s]+\.[^@\s]+$")) return $"format d'email invalide (« {email} »).";
        if (!Regex.IsMatch(telephone, @"^[0-9+\-\s().]{6,30}$")) return $"format de téléphone invalide (« {telephone} »).";
        return null;
    }

    private static bool ParserBool(string texte, out bool valeur)
    {
        switch (texte.Trim().ToLowerInvariant())
        {
            case "oui": case "true": case "1": case "vrai": case "o": valeur = true; return true;
            case "non": case "false": case "0": case "faux": valeur = false; return true;
            default: valeur = true; return false;
        }
    }

    private static bool ParserStatut(string texte, out StatutReservation statut)
    {
        statut = StatutReservation.EnAttente;
        var t = SupprimerAccents(texte.Trim()).ToLowerInvariant().Replace(" ", "").Replace("-", "");
        return t switch
        {
            "enattente" => Trouve(StatutReservation.EnAttente, out statut),
            "confirmee" => Trouve(StatutReservation.Confirmee, out statut),
            "annulee" => Trouve(StatutReservation.Annulee, out statut),
            "terminee" => Trouve(StatutReservation.Terminee, out statut),
            "nonhonoree" => Trouve(StatutReservation.NonHonoree, out statut),
            _ => Enum.TryParse<StatutReservation>(texte.Trim(), ignoreCase: true, out statut)
        };

        static bool Trouve(StatutReservation s, out StatutReservation sortie) { sortie = s; return true; }
    }

    private static string SupprimerAccents(string texte)
    {
        var normalise = texte.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var c in normalise)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString();
    }

    private static List<string> NormaliserEntete(List<string> premiereLigne) =>
        premiereLigne.Select(h => SupprimerAccents(h.Trim().TrimStart('\uFEFF')).ToLowerInvariant()).ToList();

    private static void ValiderEntete(List<string> entete, string[] attendus, string formatAttendu)
    {
        foreach (var nom in attendus)
        {
            if (!entete.Contains(nom))
                throw new InvalidOperationException(
                    $"En-tête CSV invalide : colonne « {nom} » manquante. Format attendu : {formatAttendu}");
        }
    }

    private static string Escape(string valeur)
    {
        var propre = valeur.Replace("\r", " ").Replace("\n", " ");
        if (propre.Contains(';') || propre.Contains('"'))
            return "\"" + propre.Replace("\"", "\"\"") + "\"";
        return propre;
    }

    /// <summary>Analyseur CSV : séparateur ';', champs entre guillemets, "" pour un guillemet littéral.</summary>
    internal static List<List<string>> ParserCsv(string contenu)
    {
        var lignes = new List<List<string>>();
        if (string.IsNullOrWhiteSpace(contenu)) return lignes;

        var texte = contenu.TrimStart('\uFEFF');
        var ligne = new List<string>();
        var champ = new StringBuilder();
        bool dansGuillemets = false;

        void FinChamp() { ligne.Add(champ.ToString()); champ.Clear(); }
        void FinLigne() { FinChamp(); lignes.Add(ligne); ligne = new List<string>(); }

        for (int i = 0; i < texte.Length; i++)
        {
            var c = texte[i];
            if (dansGuillemets)
            {
                if (c == '"')
                {
                    if (i + 1 < texte.Length && texte[i + 1] == '"') { champ.Append('"'); i++; }
                    else dansGuillemets = false;
                }
                else champ.Append(c);
            }
            else if (c == '"') dansGuillemets = true;
            else if (c == ';') FinChamp();
            else if (c == '\r') { if (i + 1 < texte.Length && texte[i + 1] == '\n') i++; FinLigne(); }
            else if (c == '\n') FinLigne();
            else champ.Append(c);
        }

        if (champ.Length > 0 || ligne.Count > 0) FinLigne();
        return lignes;
    }
}

// Extension locale pour conserver la signature result.Ereurs.Add(...) lisible dans ce fichier.
internal static class CsvResultExtensions
{
    public static void EreursAdd(this CsvImportResult result, string message) => result.Erreurs.Add(message);
}
