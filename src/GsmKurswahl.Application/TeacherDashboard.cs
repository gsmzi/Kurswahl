using System.Text.Json;
using GsmKurswahl.Domain;

namespace GsmKurswahl.Application;

public sealed record TeacherDashboard(int Students, int UnconfirmedMappings, int ProfilesToIssue,
    int ProfilesToDeliver, int Delivered, int Choices, int Reselections, int Reviews, int Violations = 0)
{
    /// <summary>Auslandsschüler: ohne Wahlordner, ihre Wahl trägt die Beratung ein.</summary>
    public int Abroad { get; init; }
    /// <summary>Pupils whose files were delivered at least once, whatever changed in the offer afterwards.</summary>
    public int DeliveredOnce { get; init; }
    /// <summary>Pupils who still need (new) files so that they can choose. 0 as soon as nobody is choosing any more.</summary>
    public int DeliveryPending { get; init; }
    /// <summary>Pupils who can still choose themselves: no choice yet, folder not cleared, not abroad.</summary>
    public int StillChoosing { get; init; }
    /// <summary>Pupils who saved something but are not finished and can still go on themselves (folder not cleared).</summary>
    public int Unfinished { get; init; }
    /// <summary>Pupils with files in a folder that is not cleared yet.</summary>
    public int OpenFolders { get; init; }
    /// <summary>Everybody may be finished, but the time to choose is not over: whoever has a folder can still change the choice.</summary>
    public bool MayStillChange { get; init; }
    /// <summary>True while at least one pupil can still work on a choice of their own.</summary>
    public bool AnyoneChoosing => StillChoosing + Unfinished > 0 || MayStillChange;
    /// <summary>Pupils whose folder was finally collected and cleared.</summary>
    public int Collected { get; init; }
    /// <summary>Confirmed leavers. They are in no other figure: nobody waits for their choice.</summary>
    public int Leavers { get; init; }
    public int MissingChoices => Students - Choices;
}
public static class TeacherDashboardBuilder
{
    /// <param name="collectedStudents">IDs of finally collected pupils; Application does not know the archive itself.</param>
    /// <param name="choiceStillOpen">The time to choose is not over, e.g. before the deadline: a finished choice can still be changed.</param>
    public static TeacherDashboard Build(IAdministrationStore store, TeacherSession session, IReadOnlySet<string>? collectedStudents = null, bool choiceStillOpen = false)
    {
        var everyone = session.Overview().Where(s => s.Record.Student.GraduationYear == session.Catalog.GraduationYear).ToArray();
        var states = everyone.Where(s => !s.HasLeft).ToArray();
        var logs = store.DistributionLog();
        var catalogChangedAt = (store as IPlanningStore)?.PlanningCatalogChangedAt();
        var issue = 0; var deliver = 0; var delivered = 0;
        var once = logs.Where(l => l.Status == "verteilt").Select(l => l.StudentId).ToHashSet(StringComparer.Ordinal);
        bool Cleared(TeacherState s) => collectedStudents?.Contains(s.Record.Student.ExternalStudentId) == true;
        var choosing = states.Count(s => s.Active is null && !AbroadStudents.IsAbroad(s.Record) && !Cleared(s));
        var unfinished = states.Count(s => ChoiceOverview.IsUnfinishedByPupil(s) && !AbroadStudents.IsAbroad(s.Record) && !Cleared(s)
            && once.Contains(s.Record.Student.ExternalStudentId));
        var openFolders = states.Count(s => once.Contains(s.Record.Student.ExternalStudentId) && !AbroadStudents.IsAbroad(s.Record) && !Cleared(s));
        var mayStillChange = choiceStillOpen && openFolders > 0;
        var current = new HashSet<string>(StringComparer.Ordinal);
        foreach (var state in states.Where(s => s.Record.MappingConfirmed))
        {
            var r = state.Record; var profile = store.LatestProfile(r.Student.ExternalStudentId)?.Profile;
            if (profile is null || profile.GraduationYear != r.Student.GraduationYear
                || !string.Equals(profile.WindowsUsername, r.WindowsUsername, StringComparison.Ordinal)
                || JsonSerializer.Serialize(profile.Prerequisites, DocumentJson.Options) != JsonSerializer.Serialize(r.Student.Prerequisites, DocumentJson.Options))
            { issue++; continue; }
            var last = logs.LastOrDefault(l => l.StudentId == r.Student.ExternalStudentId && l.ProfileRevision == profile.ProfileRevision);
            var deliveredRecord = last is null ? null : store.StudentHistory(r.Student.ExternalStudentId).LastOrDefault(s => s.ChangedAt <= last.At);
            if (last is not null && last.Status == "verteilt" && last.At >= profile.IssuedAt
                && (catalogChangedAt is null || last.At >= catalogChangedAt)
                && deliveredRecord is { MappingConfirmed: true }
                && string.Equals(deliveredRecord.HomeDirectory, r.HomeDirectory, StringComparison.OrdinalIgnoreCase)) { delivered++; current.Add(r.Student.ExternalStudentId); }
            else deliver++;
        }
        return new(states.Length, states.Count(s => !s.Record.MappingConfirmed), issue, deliver, delivered,
            states.Count(s => s.Active is not null), states.Count(s => s.RequiresReselection), states.Count(s => s.Validation?.Status == ReviewStatus.NeedsReview),
            states.Count(s => s.Active is not null && s.Validation?.Status == ReviewStatus.Invalid))
        {
            Abroad = states.Count(s => AbroadStudents.IsAbroad(s.Record)),
            DeliveredOnce = states.Count(s => once.Contains(s.Record.Student.ExternalStudentId)),
            StillChoosing = choosing,
            Unfinished = unfinished,
            Collected = states.Count(Cleared),
            OpenFolders = openFolders,
            MayStillChange = mayStillChange,
            Leavers = everyone.Length - states.Length,
            // Once nobody can choose any more, a later change of the offer needs no new pupil files: follow-up choices
            // are entered by the advisers. A choice recorded by the advisers without any delivery needs no files either.
            DeliveryPending = choosing + unfinished == 0 && !mayStillChange ? 0 : states.Count(s => !AbroadStudents.IsAbroad(s.Record) && !Cleared(s)
                && !current.Contains(s.Record.Student.ExternalStudentId)
                && (s.Active is null || once.Contains(s.Record.Student.ExternalStudentId)))
        };
    }
}
