using System.Collections.Immutable;
using GsmKurswahl.Domain;
using GsmKurswahl.Rules;

namespace GsmKurswahl.Application;

public sealed record GlossaryEntry(string Term, string Meaning);

/// <summary>
/// Short explanations for pupils, used by the pupil program and the printed leaflet. Mirrored in web/Kurswahltest
/// (parity test). The subjects of the task fields come from the same function the exam check uses.
/// </summary>
public static class PupilGuide
{
    private static readonly (int Field, string Name)[] Fields =
        [(1, "Sprachen und Kunst"), (2, "Gesellschaft"), (3, "Mathematik und Naturwissenschaften")];

    public static ImmutableArray<GlossaryEntry> Glossary(OfferCatalog catalog) =>
    [
        new("LF – Leistungsfach", "Fünf Stunden pro Woche in allen vier Halbjahren. Du wählst drei; darin schreibst du später das schriftliche Abitur."),
        new("BF – Basisfach", "Alle übrigen Fächer, meist zwei oder drei Stunden pro Woche."),
        new("HJ – Halbjahr", "Die Kursstufe hat vier Halbjahre: HJ 1 und 2 in Klasse 11, HJ 3 und 4 in Klasse 12."),
        new("Kurs", "Ein Fach in einem Halbjahr. Ein Fach in allen vier Halbjahren zählt also als vier Kurse. Du brauchst mindestens 42."),
        new("Mündliche Prüfungsfächer", "Im Abitur kommen zwei mündliche Prüfungen dazu. Hier planst du sie nur; verbindlich legst du sie erst in der Kursstufe fest."),
        new("Aufgabenfelder", "Deine fünf Prüfungsfächer müssen Deutsch, Mathematik und alle drei Gruppen abdecken: " + string.Join("; ", Fields.Select(f => f.Name + " (" + FieldSubjects(catalog, f.Field) + ")")) + ". Fächer außerhalb der Gruppen, z. B. Sport, decken kein Aufgabenfeld ab.")
    ];

    /// <summary>Foreign languages are named as a group: which of them count for a person depends on the language history.</summary>
    private static string FieldSubjects(OfferCatalog catalog, int field)
    {
        var languages = new[] { "E", "F", "L", "I", "GR", "SPA" };
        var offered = catalog.Offers.Where(o => o.Status is OfferStatus.Offered or OfferStatus.Established).Select(o => o.SubjectId).ToHashSet(StringComparer.Ordinal);
        var names = catalog.Subjects.Where(s => offered.Contains(s.Id) && !languages.Contains(s.Id) && AcademicRules.Field(s.Id, ProfileContext.Missing, catalog) == field).Select(s => s.Name).ToList();
        if (field == 1) names.Insert(Math.Min(1, names.Count), "Fremdsprachen");
        return string.Join(", ", names);
    }
}
