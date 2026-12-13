using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Restaurant.Application.Interfaces;
using Restaurant.Domain.Entities;
using Restaurant.Domain.Enums;
using System.Reflection;

namespace Restaurant.Infrastructure.Services;

/// <summary>
/// Génération du bon de réservation en A4 premium (fond crème, identité
/// « Le Bon Plat ») : en-tête avec logo, trois colonnes d'informations,
/// bloc détail encadré, QR code de vérification inchangé et pied de page
/// discret. Aucune donnée n'est inventée : seuls les champs réellement
/// présents sur la réservation sont affichés.
/// </summary>
public class PdfService : IPdfService
{
    // Palette alignée sur le logo et le Front-office
    private const string Encre = "#30221B";
    private const string Terracotta = "#C66B43";
    private const string TerracottaFonce = "#AD5735";
    private const string Muted = "#806C5D";
    private const string LigneClaire = "#E9D5C1";
    private const string Papier = "#FFF7ED";

    private static readonly byte[] LogoBytes = ChargerLogo();

    private readonly IQrCodeService _qr;
    public PdfService(IQrCodeService qr) { _qr = qr; }

    public byte[] GenererBonReservation(Reservation reservation)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        var qrBytes = _qr.GenererQrCode($"RESERVATION:{reservation.CodeVerification}");
        var emission = DateTime.Now;
        var nomComplet = $"{reservation.Client?.Prenom} {reservation.Client?.Nom}".Trim();
        var tableLibelle = reservation.TableRestaurant == null
            ? "-"
            : string.IsNullOrWhiteSpace(reservation.TableRestaurant.Zone)
                ? reservation.TableRestaurant.Numero
                : $"{reservation.TableRestaurant.Numero} — {reservation.TableRestaurant.Zone}";

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Margin(36);
                page.Size(PageSizes.A4);
                page.PageColor(Papier);
                page.DefaultTextStyle(x => x.FontSize(11).FontColor(Encre));

                page.Header().Column(col =>
                {
                    col.Spacing(10);
                    col.Item().Row(row =>
                    {
                        row.RelativeItem(3).Column(gauche =>
                        {
                            gauche.Item().Text("BON DE RÉSERVATION")
                                .FontSize(28).Bold().FontColor(TerracottaFonce);
                            gauche.Item().PaddingTop(4).Text("Le Bon Plat")
                                .FontSize(13).FontColor(Muted);
                        });
                        row.RelativeItem(1).AlignRight().Column(droite =>
                        {
                            if (LogoBytes.Length > 0)
                                droite.Item().AlignRight().Width(118).Image(LogoBytes);
                        });
                    });
                    col.Item().LineHorizontal(1.2f).LineColor(Terracotta);
                });

                page.Content().PaddingTop(26).Column(col =>
                {
                    col.Spacing(34);

                    // --- Trois colonnes d'informations ---
                    col.Item().Row(row =>
                    {
                        row.RelativeItem(1).Column(c =>
                        {
                            SectionLabel(c, "Informations client");
                            c.Item().Text(string.IsNullOrWhiteSpace(nomComplet) ? "-" : nomComplet).SemiBold();
                            if (!string.IsNullOrWhiteSpace(reservation.Client?.Email))
                                c.Item().Text(reservation.Client.Email).FontColor(Muted);
                            if (!string.IsNullOrWhiteSpace(reservation.Client?.Telephone))
                                c.Item().Text(reservation.Client.Telephone).FontColor(Muted);
                        });
                        row.ConstantItem(16);
                        row.RelativeItem(1).Column(c =>
                        {
                            SectionLabel(c, "Informations réservation");
                            c.Item().Text($"N° {reservation.Id}").SemiBold();
                            c.Item().Text($"Date : {reservation.DateReservation:dd/MM/yyyy}").FontColor(Muted);
                            c.Item().Text($"Heure de début : {reservation.HeureDebut:hh\\:mm}").FontColor(Muted);
                            c.Item().Text($"Heure de fin : {reservation.HeureFin:hh\\:mm}").FontColor(Muted);
                        });
                        row.ConstantItem(16);
                        row.RelativeItem(1).Column(c =>
                        {
                            SectionLabel(c, "Informations restaurant");
                            c.Item().Text($"Table : {tableLibelle}").SemiBold();
                            c.Item().Text($"{reservation.NombrePersonnes} personne(s)").FontColor(Muted);
                            c.Item().Text($"Émis le {emission:dd/MM/yyyy}").FontColor(Muted);
                            c.Item().Text($"Statut : {LibelleStatut(reservation.Statut)}").FontColor(Muted);
                        });
                    });

                    // --- Bloc principal : détails de la réservation ---
                    col.Item().Column(bloc =>
                    {
                        bloc.Item().LineHorizontal(1).LineColor(Terracotta);
                        bloc.Item().PaddingTop(10).Row(row =>
                        {
                            DetailValeur(row, "Réservation", $"RES-{reservation.Id}");
                            DetailValeur(row, "Date", $"{reservation.DateReservation:dd/MM/yyyy}");
                            DetailValeur(row, "Horaire", $"{reservation.HeureDebut:hh\\:mm} – {reservation.HeureFin:hh\\:mm}");
                            DetailValeur(row, "Table", tableLibelle);
                            DetailValeur(row, "Personnes", reservation.NombrePersonnes.ToString());
                        });
                        if (!string.IsNullOrWhiteSpace(reservation.Notes))
                        {
                            bloc.Item().PaddingTop(8).Text($"Note : {reservation.Notes}")
                                .FontSize(10).Italic().FontColor(Muted);
                        }
                        bloc.Item().PaddingTop(10).LineHorizontal(1).LineColor(Terracotta);
                    });

                    // --- QR code de vérification ---
                    col.Item().AlignCenter().Column(qr =>
                    {
                        qr.Item().AlignCenter().Text("CODE DE VÉRIFICATION")
                            .FontSize(10).SemiBold().FontColor(TerracottaFonce);
                        qr.Item().PaddingTop(8).AlignCenter().Width(150).Height(150).Image(qrBytes);
                        qr.Item().PaddingTop(8).AlignCenter().Text("Présentez ce code à votre arrivée au restaurant.")
                            .FontSize(10).FontColor(Muted);
                        qr.Item().AlignCenter().Text($"Réf. RES-{reservation.Id}")
                            .FontSize(10).SemiBold().FontColor(Encre);
                    });

                    // --- Confirmation : statut et date d'émission ---
                    col.Item().PaddingTop(6).Column(gauche =>
                    {
                        gauche.Item().Text($"Statut : {LibelleStatut(reservation.Statut)}").SemiBold();
                        gauche.Item().Text($"Émis le {emission:dd/MM/yyyy à HH:mm}").FontColor(Muted).FontSize(10);
                    });
                });

                page.Footer().Column(col =>
                {
                    col.Item().LineHorizontal(0.8f).LineColor(LigneClaire);
                    col.Item().PaddingTop(8).AlignCenter().Text("Merci d'avoir choisi Le Bon Plat")
                        .FontSize(11).Italic().FontColor(TerracottaFonce);
                    col.Item().AlignCenter().Text($"Bon de réservation RES-{reservation.Id} — émis le {emission:dd/MM/yyyy à HH:mm}")
                        .FontSize(8.5f).FontColor(Muted);
                });
            });
        });

        return doc.GeneratePdf();
    }

    private static void SectionLabel(ColumnDescriptor col, string titre)
    {
        col.Item().PaddingBottom(6).Text(titre.ToUpperInvariant())
            .FontSize(9).SemiBold().FontColor(TerracottaFonce);
    }

    private static void DetailValeur(RowDescriptor row, string label, string valeur)
    {
        row.RelativeItem(1).Column(c =>
        {
            c.Item().Text(label.ToUpperInvariant()).FontSize(8.5f).FontColor(Muted);
            c.Item().PaddingTop(3).Text(valeur).FontSize(12).SemiBold().FontColor(Encre);
        });
    }

    private static string LibelleStatut(StatutReservation statut) => statut switch
    {
        StatutReservation.EnAttente => "En attente de confirmation",
        StatutReservation.Confirmee => "Confirmée",
        StatutReservation.Annulee => "Annulée",
        StatutReservation.Terminee => "Terminée",
        StatutReservation.NonHonoree => "Non honorée",
        _ => statut.ToString()
    };

    private static byte[] ChargerLogo()
    {
        try
        {
            var assembly = Assembly.GetExecutingAssembly();
            using var stream = assembly.GetManifestResourceStream("Restaurant.Infrastructure.Resources.logo.png");
            if (stream == null) return Array.Empty<byte>();
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            return ms.ToArray();
        }
        catch
        {
            return Array.Empty<byte>();
        }
    }
}
