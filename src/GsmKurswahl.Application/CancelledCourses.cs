using System.Collections.Immutable;
using GsmKurswahl.Domain;

namespace GsmKurswahl.Application;

/// <summary>
/// The cancelled courses a person has not reacted to yet. They stand on the reselection sheet, however many cancellations
/// there were one after the other and whether or not somebody saved an interim state meanwhile.
/// </summary>
public static class CancelledCourses
{
    /// <param name="reselectionOpen">Then everything since the last completed reselection counts; otherwise what came after the last change by a person.</param>
    /// <param name="completedAt">When the last reselection of this person was completed.</param>
    public static ImmutableArray<string> Open(IReadOnlyList<ChoiceRevision> history, OfferCatalog catalog, bool reselectionOpen, DateTimeOffset? completedAt)
    {
        if (history.Count == 0) return [];
        var chosen = history[^1].Snapshot.Selections.Select(s => s.OfferId).ToHashSet(StringComparer.Ordinal);
        bool NotOffered(string id) => catalog.Offers.Any(o => o.Id == id && o.Status is not (OfferStatus.Offered or OfferStatus.Established));
        IEnumerable<string> Removed(ChoiceRevision r) => r.Source is RevisionSource.OfferCancellation or RevisionSource.Restoration
            ? r.Changes.Where(c => c.Before.Length > 0 && c.After.Length == 0 && NotOffered(c.OfferId)).Select(c => c.OfferId) : [];
        var relevant = reselectionOpen ? history.Where(r => completedAt is null || r.ChangedAt > completedAt)
            : history.Reverse().TakeWhile(r => r.Source == RevisionSource.OfferCancellation || Removed(r).Any()).Reverse();
        return [.. relevant.SelectMany(Removed).Distinct().Where(id => !chosen.Contains(id))];
    }
}
