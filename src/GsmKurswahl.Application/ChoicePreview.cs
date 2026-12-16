using System.Collections.Immutable;
using GsmKurswahl.Domain;
using GsmKurswahl.Rules;

namespace GsmKurswahl.Application;

/// <summary>
/// Effects of one change in the pupil program before it is made: changed courses, courses that become (no longer)
/// required, possible oral exam subjects, course count and weekly hours. Computed from the rule functions for the
/// current and the resulting choice; no rule of its own. Mirrored in web/Kurswahltest (parity test).
/// </summary>
public sealed record ChoicePreview(ImmutableArray<string> Changes, ImmutableArray<string> NowRequired, ImmutableArray<string> NoLongerRequired,
    ImmutableArray<string> OralBefore, ImmutableArray<string> OralAfter, int CoursesBefore, int CoursesAfter,
    ImmutableArray<int> HoursBefore, ImmutableArray<int> HoursAfter)
{
    public static ChoicePreview Compare(CourseChoice before, CourseChoice after, OfferCatalog catalog, ProfileContext profile)
    {
        string Name(string id) => catalog.Subjects.FirstOrDefault(s => s.Id == id)?.Name ?? id;
        var requiredBefore = ChoiceWorkflow.Required(before, profile).ToDictionary(r => r.SubjectId, r => r.Semesters);
        var requiredAfter = ChoiceWorkflow.Required(after, profile).ToDictionary(r => r.SubjectId, r => r.Semesters);
        var now = requiredAfter.Where(r => !requiredBefore.TryGetValue(r.Key, out var had) || r.Value.Except(had).Any())
            .Select(r => $"{Name(r.Key)} {StudentReview.Semesters(r.Value)}");
        var no = requiredBefore.Keys.Where(k => !requiredAfter.ContainsKey(k)).Select(Name);
        return new(ChoiceChanges.Describe(before, after, catalog, id => OfferTitle(catalog, id)), [.. now], [.. no],
            [.. ChoiceWorkflow.OralCandidates(before, catalog, profile).Select(Name)], [.. ChoiceWorkflow.OralCandidates(after, catalog, profile).Select(Name)],
            ChoiceWorkflow.CoursesForMinimum(before, profile), ChoiceWorkflow.CoursesForMinimum(after, profile),
            [.. ChoiceValidator.Summarize(before, catalog).Select(s => s.WeeklyHours)], [.. ChoiceValidator.Summarize(after, catalog).Select(s => s.WeeklyHours)]);
    }

    public bool OralChanged => !OralBefore.SequenceEqual(OralAfter);

    /// <summary>More than the chosen course itself changes (shown before an LF change takes effect).</summary>
    public bool HasSideEffects => Changes.Length > 1 || !NowRequired.IsEmpty || !NoLongerRequired.IsEmpty || OralChanged;

    /// <summary>„Halbjahreskurse: 40 → 42 · Wochenstunden je HJ: 31 / 31 / 29 / 29 → 33 / 33 / 29 / 29“.</summary>
    public string Totals => $"Halbjahreskurse: {CoursesBefore} → {CoursesAfter} · Wochenstunden je HJ: {string.Join(" / ", HoursBefore)} → {string.Join(" / ", HoursAfter)}";

    public ImmutableArray<string> Lines =>
    [
        .. Changes,
        .. NowRequired.Select(r => $"Zusätzlich als Pflichtkurs nötig: {r}."),
        .. NoLongerRequired.Select(r => $"Nicht mehr als Pflichtkurs nötig: {r}."),
        .. OralAfter.Except(OralBefore).ToArray() is { Length: > 0 } added ? [$"Neu als mündliches Prüfungsfach möglich: {string.Join(", ", added)}."] : Array.Empty<string>(),
        .. OralBefore.Except(OralAfter).ToArray() is { Length: > 0 } removed ? [$"Nicht mehr als mündliches Prüfungsfach möglich: {string.Join(", ", removed)}."] : Array.Empty<string>(),
        Totals
    ];

    /// <summary>Plain course name for pupils („Geschichte BF“, „Psychologie Wahlfach“).</summary>
    public static string OfferTitle(OfferCatalog catalog, string offerId)
    {
        if (catalog.Offers.FirstOrDefault(o => o.Id == offerId) is not { } offer) return offerId;
        var name = catalog.Subjects.FirstOrDefault(s => s.Id == offer.SubjectId)?.Name ?? offer.SubjectId;
        return name + " " + offer.Type switch { CourseType.Lf => "LF", CourseType.Bf => "BF", CourseType.Elective => "Wahlfach", _ => "Seminarkurs" }
            + (offer.Variant == CourseVariant.Bilingual ? " bilingual" : "");
    }
}
