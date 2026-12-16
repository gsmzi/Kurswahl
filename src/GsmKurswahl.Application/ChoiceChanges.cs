using System.Collections.Immutable;
using GsmKurswahl.Domain;

namespace GsmKurswahl.Application;

/// <summary>
/// Differences between a stored choice and a working copy, in words for the teacher's editor and as a proposal for
/// the change reason. Pure comparison of selections and oral planning; no rule of its own.
/// </summary>
public static class ChoiceChanges
{
    public static ImmutableArray<string> Describe(CourseChoice stored, CourseChoice working, OfferCatalog catalog, Func<string, string>? offerTitle = null)
    {
        var before = stored.Selections.ToDictionary(s => s.OfferId, s => s.Semesters.Distinct().Order().ToArray(), StringComparer.Ordinal);
        var after = working.Selections.ToDictionary(s => s.OfferId, s => s.Semesters.Distinct().Order().ToArray(), StringComparer.Ordinal);
        string Title(string offerId) => offerTitle is not null ? offerTitle(offerId)
            : catalog.Offers.FirstOrDefault(o => o.Id == offerId) is { } offer ? ChoiceOverview.OfferTitle(catalog, offer) : offerId;
        var lines = new List<(string Title, string Text)>();
        foreach (var id in before.Keys.Union(after.Keys))
        {
            var had = before.GetValueOrDefault(id) ?? [];
            var has = after.GetValueOrDefault(id) ?? [];
            if (had.SequenceEqual(has)) continue;
            var title = Title(id);
            if (had.Length == 0) lines.Add((title, $"{title} hinzugefügt ({Semesters(has)})"));
            else if (has.Length == 0) lines.Add((title, $"{title} entfernt"));
            else
            {
                var added = has.Except(had).ToArray(); var removed = had.Except(has).ToArray();
                var parts = new List<string>();
                if (added.Length > 0) parts.Add(Semesters(added) + " hinzugefügt");
                if (removed.Length > 0) parts.Add(Semesters(removed) + " entfernt");
                lines.Add((title, $"{title}: {string.Join(", ", parts)}"));
            }
        }
        var result = lines.OrderBy(l => l.Title, StringComparer.CurrentCulture).Select(l => l.Text).ToList();
        if (!stored.PlannedOralSubjects.Order(StringComparer.Ordinal).SequenceEqual(working.PlannedOralSubjects.Order(StringComparer.Ordinal)))
        {
            string Name(string id) => catalog.Subjects.FirstOrDefault(s => s.Id == id)?.Name ?? id;
            var oral = working.PlannedOralSubjects.IsEmpty ? "keine" : string.Join(" und ", working.PlannedOralSubjects.Select(Name));
            result.Add($"Mündliche Prüfungsfächer: {oral}");
        }
        return [.. result];
    }

    /// <summary>Proposal for the mandatory change reason; empty when nothing changed.</summary>
    public static string ReasonProposal(CourseChoice stored, CourseChoice working, OfferCatalog catalog) =>
        string.Join("; ", Describe(stored, working, catalog));

    private static string Semesters(IReadOnlyCollection<int> semesters)
    {
        var ordered = semesters.Order().ToArray();
        if (ordered.Length == 1) return "HJ " + ordered[0];
        if (ordered[^1] - ordered[0] == ordered.Length - 1) return $"HJ {ordered[0]}–{ordered[^1]}";
        return "HJ " + string.Join(", ", ordered);
    }
}
