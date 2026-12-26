using System.Collections.Immutable;
using GsmKurswahl.Domain;
using GsmKurswahl.Rules;

namespace GsmKurswahl.Application;

public sealed record CollectionPreview(StudentRecord Student, CourseChoice Choice, ImportOrigin Origin,
    Guid? ExpectedActive, ValidationResult Validation, bool Duplicate, string Conflict);

public sealed class TeacherSession(IAdministrationStore store, OfferCatalog catalog, string actor)
{
    public OfferCatalog Catalog { get; } = catalog;
    public ImmutableArray<TeacherState> Overview()
    {
        var clearances = HintClearing.ByPerson((store as IHintClearanceStore)?.HintClearances() ?? []);
        return [.. store.Students()
        .OrderBy(r => r.Student.ClassName, StringComparer.CurrentCulture)
        .ThenBy(r => r.Student.SortName().Last, StringComparer.CurrentCulture)
        .ThenBy(r => r.Student.SortName().First, StringComparer.CurrentCulture)
        .ThenBy(r => r.Student.ExternalStudentId, StringComparer.Ordinal)
        .Select(record =>
    {
        var active = store.History(record.Student.ExternalStudentId).LastOrDefault();
        var judged = active is null ? null : HintClearing.Apply(Validate(active.Snapshot, record), active.Snapshot, record, Catalog, clearances[record.Student.ExternalStudentId]);
        var review = judged?.Validation;
        var followup = store.Reselection(record.Student.ExternalStudentId);
        // A violation alone is no re-election: it is corrected in step 6. Only a cancelled course or an adviser asks for one.
        // The mark itself stays stored for a confirmed leaver, so it is back if the person stays after all.
        return new TeacherState(record, active, review, followup.Required && !record.HasLeft(), followup.Deadline, followup.Note)
        { ClearedHints = judged?.Cleared ?? [] };
    })];
    }
    /// <summary>The working copy of the editor, judged like the stored choice including the hints settled for exactly this state.</summary>
    public HintClearing.Judgement Judge(CourseChoice choice, StudentRecord record) => HintClearing.Apply(Validate(choice, record), choice, record, Catalog,
        ((store as IHintClearanceStore)?.HintClearances() ?? []).Where(e => e.StudentId == record.Student.ExternalStudentId));
    public void SettleHint(TeacherState state, string hint, string reason)
    {
        if (string.IsNullOrWhiteSpace(actor)) throw new ArgumentException("Bearbeiter erforderlich.");
        if (state.Active is not { } active || store is not IHintClearanceStore clearances) throw new InvalidOperationException("Ohne gespeicherte Kurswahl gibt es nichts zu klären.");
        clearances.AppendHintClearances(HintClearing.Settle(Validate(active.Snapshot, state.Record), active.Snapshot, state.Record, Catalog, hint, reason, actor), active.Id, state.Record.Version);
    }
    public void ReopenHint(TeacherState state, HintClearance clearance)
    {
        if (state.Active is not { } active || store is not IHintClearanceStore clearances) throw new InvalidOperationException("Keine gespeicherte Kurswahl.");
        clearances.AppendHintClearances([clearance with { Id = Guid.NewGuid(), Cleared = false, Reason = "Wieder geöffnet", Actor = actor, At = DateTimeOffset.UtcNow }], active.Id, state.Record.Version);
    }
    // The protected stock is always judged by the current offer and rules. The versions stored with a revision
    // document its origin; an older label alone is no defect (otherwise every update would invalidate all choices).
    private ValidationResult Validate(CourseChoice choice, StudentRecord record) => new ChoiceValidator().Validate(
        choice with { OfferVersion = Catalog.Version, RuleVersion = ChoiceValidator.Version }, Catalog,
        new ProfileContext(ProfileStatus.Verified, record.Student.Prerequisites));
    public CollectionPreview Preview(CourseChoice choice, string studentId, ImportOrigin origin)
    {
        var record = store.Students().Single(s => s.Student.ExternalStudentId == studentId);
        if (!record.MappingConfirmed
            || (!string.IsNullOrWhiteSpace(record.WindowsUsername) && !string.IsNullOrWhiteSpace(origin.AuthenticatedAccount) && !string.Equals(origin.AuthenticatedAccount, record.WindowsUsername, StringComparison.OrdinalIgnoreCase))
            || choice.StudentId != studentId || choice.GraduationYear != record.Student.GraduationYear)
            throw new InvalidOperationException("Herkunft, bestätigte Ordnerzuordnung oder Jahrgang stimmt nicht überein.");
        var history = store.History(studentId);
        var active = history.LastOrDefault();
        // The same file under another path (drive letter or server name changed) is still the same choice.
        var duplicate = history.Any(r => r.ImportOrigin?.ContentHash == origin.ContentHash);
        var prior = history.LastOrDefault(r => r.Source == RevisionSource.StudentSubmission);
        // Older catalog cancellations also appended a revision for pupils whose offers were untouched.
        // Keep the real head for concurrency, but use the last substantive decision for conflict detection.
        var decision = history.LastOrDefault(r => r.Source != RevisionSource.OfferCancellation || !r.Changes.IsEmpty);
        var conflict = decision is null || duplicate ? "" : decision.Source != RevisionSource.StudentSubmission
            ? "Lehrerentscheidung vorhanden. Nur nach bewusster Konfliktentscheidung übernehmen."
            : prior is not null && (choice.DocumentId != prior.Snapshot.DocumentId || choice.Revision <= prior.Snapshot.Revision)
                ? "Abweichende Dokument-ID oder alte/gleiche Schülerrevision. Konfliktentscheidung erforderlich." : "";
        return new(record, choice, origin, active?.Id, Validate(choice, record), duplicate, conflict);
    }
    public void Confirm(CollectionPreview preview, bool confirmed, bool resolveConflict, string reason)
    {
        if (!confirmed) throw new InvalidOperationException("Import benötigt bestätigte Vorschau.");
        CheckUnchanged(preview);
        if (preview.Duplicate) return;
        if (preview.Conflict.Length > 0 && !resolveConflict) throw new InvalidOperationException(preview.Conflict);
        Save(preview.Choice, preview.ExpectedActive, RevisionSource.StudentSubmission, reason, preview.Origin);
    }
    /// <summary>
    /// The advisers' state stays although a different pupil's choice lies in the folder. Stored as a new state with the same
    /// content and the origin of the rejected file: the history shows the decision, and exactly this file is not asked about
    /// again, neither after a restart nor in the other network.
    /// </summary>
    public void Reject(CollectionPreview preview, string note)
    {
        CheckUnchanged(preview);
        if (store.History(preview.Choice.StudentId).LastOrDefault() is not { } active)
            throw new InvalidOperationException($"Für {preview.Student.Student.DisplayName} gibt es noch keine Wahl, die bleiben könnte. Bitte übernehmen Sie die Schülerwahl; ändern lässt sie sich danach unter „Kurswahlen bearbeiten“.");
        Save(active.Snapshot, active.Id, RevisionSource.TeacherEdit, $"Schülerwahl vom {preview.Choice.UpdatedAt.LocalDateTime:dd.MM.yyyy} nicht übernommen, der Stand der Beratung bleibt."
            + (string.IsNullOrWhiteSpace(note) ? "" : " " + note.Trim()), preview.Origin);
    }
    private void CheckUnchanged(CollectionPreview preview)
    {
        if (store.Students().Single(s => s.Student.ExternalStudentId == preview.Choice.StudentId).Version != preview.Student.Version)
            throw new InvalidOperationException("Stammdaten geändert; Vorschau erneuern.");
        if (store.History(preview.Choice.StudentId).LastOrDefault()?.Id != preview.ExpectedActive)
            throw new InvalidOperationException("Wahl geändert; Vorschau erneuern.");
    }
    public ChoiceRevision Save(CourseChoice choice, Guid? expectedActive, RevisionSource source, string reason, ImportOrigin? origin = null)
    {
        if (string.IsNullOrWhiteSpace(actor) || string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("Bearbeiter und Änderungsgrund erforderlich.");
        var record = store.Students().Single(s => s.Student.ExternalStudentId == choice.StudentId);
        if (record.Student.GraduationYear != choice.GraduationYear) throw new ArgumentException("Abiturjahrgang stimmt nicht überein.");
        var before = store.History(choice.StudentId).LastOrDefault();
        var changes = (before?.Snapshot.Selections ?? []).Select(s => s.OfferId).Union(choice.Selections.Select(s => s.OfferId))
            .Select(id => new SelectionChange(id, [.. (before?.Snapshot.Selections.SingleOrDefault(s => s.OfferId == id)?.Semesters ?? []).Order()], [.. (choice.Selections.SingleOrDefault(s => s.OfferId == id)?.Semesters ?? []).Order()]))
            .Where(c => !c.Before.SequenceEqual(c.After)).ToImmutableArray();
        var role = source == RevisionSource.StudentSubmission ? ActorRole.Student : ActorRole.Teacher;
        var revision = new ChoiceRevision(Guid.NewGuid(), expectedActive, choice.StudentId, DateTimeOffset.UtcNow, actor,
            role, source, reason, Catalog.Version, ChoiceValidator.Version, choice, changes, origin);
        store.Append(revision, expectedActive);
        return revision;
    }
    public ChoiceRevision Restore(string studentId, Guid revisionId, Guid expectedActive, string reason)
    {
        var previous = store.History(studentId).Single(r => r.Id == revisionId);
        return Save(previous.Snapshot with { OfferVersion = Catalog.Version, RuleVersion = ChoiceValidator.Version, UpdatedAt = DateTimeOffset.UtcNow }, expectedActive, RevisionSource.Restoration, reason);
    }
    public void FollowUp(string studentId, bool required, DateTimeOffset? deadline, string reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("Begründung erforderlich.");
        var state = Overview().Single(s => s.Record.Student.ExternalStudentId == studentId);
        if (!required && (state.Active is null || state.Validation?.Status == ReviewStatus.Invalid))
            throw new InvalidOperationException("Abschluss erst ohne Regelverletzung möglich; zuerst die Kurswahl korrigieren.");
        store.SetReselection(studentId, required, deadline, actor + ": " + reason);
    }
}
