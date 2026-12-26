using System.Collections.Immutable;
using GsmKurswahl.Domain;
using GsmKurswahl.Rules;

namespace GsmKurswahl.Application;

// One line of the permanent plan overview. OpenTaskId/missing rows are placeholders, never selections.
public sealed record PlanRow(string Label, string? OfferId, CourseType? Type, CourseVariant Variant,
    ImmutableArray<int> Semesters, bool IsAutomatic, bool IsOral, ReviewStatus? Issue, bool IsOpen, int Step, string? IssueText = null);

// Read-only view of one personal prerequisite. Values come only from the trusted profile, never from the choice file.
public sealed record LfOfferGroup(string Heading, ImmutableArray<CourseOffer> Offers);
public sealed record PrerequisiteInfo(string Id, string Label, string Value, string Effect, bool IsVerified);

public sealed class StudentSession
{
    private readonly IChoiceStore store;
    private readonly ChoiceValidator validator = new();
    private string? contentToken;
    // Basic courses removed by choosing the subject as LF in this session, for restoring when the LF is given up.
    private sealed record DisplacedBasic(CourseSelection Basic, bool WasOral);
    private readonly Dictionary<string, DisplacedBasic> displacedBasics = [];
    private string? lfChangeSubject;
    private bool previewing;
    public OfferCatalog Catalog { get; }
    public ProfileContext Profile { get; private set; }
    public bool AllowSelfServicePrerequisites { get; }
    public int FirstStep => AllowSelfServicePrerequisites ? 0 : 1;
    public CourseChoice Choice { get; private set; }
    public bool IsDirty { get; private set; }
    public bool IsBusy { get; private set; }
    public bool LoadFailed { get; private set; }
    public bool HasSavedFile => contentToken is not null;
    public string Message { get; private set; } = "Neue Wahl – vorläufig, noch nicht gespeichert.";
    public ValidationResult Validation => validator.Validate(Choice, Catalog, Profile);
    public ImmutableArray<SemesterSummary> Summary => ChoiceValidator.Summarize(Choice, Catalog);
    public event Action? Changed;
    public const int LastStep = 5;
    public int Step { get; private set; } = 1;
    public string? StepError => Step == 1 ? ChoiceWorkflow.LfError(Choice, Catalog, Profile)
        : Step == 2 ? ChoiceWorkflow.OralError(Choice, Catalog, Profile) : null;
    public ImmutableArray<string> OralCandidates => ChoiceWorkflow.OralCandidates(Choice, Catalog, Profile);
    public ImmutableArray<string> ForcedOral => ChoiceWorkflow.ForcedOral(Choice);
    public ImmutableArray<string> UsefulOralCandidates => ChoiceWorkflow.UsefulOralCandidates(Choice, Catalog, Profile);
    public ImmutableArray<string> PlanningNotes => ChoiceWorkflow.Remaining(Choice, Catalog, Profile);
    public ImmutableArray<ChoiceTask> Tasks => ChoiceWorkflow.Tasks(Choice, Catalog, Profile);
    /// <summary>„Das musst du noch tun“ of the overview, worded for pupils (<see cref="StudentReview"/>).</summary>
    public ImmutableArray<ReviewTodo> ReviewTodos => StudentReview.Todos(Choice, Catalog, Profile, Validation, Tasks);
    public ImmutableArray<string> ReviewClarifications => StudentReview.Clarifications(Catalog, Validation, !ReviewTodos.IsEmpty);
    public int CountedCourses => ChoiceWorkflow.CountedCourses(Choice);
    public ImmutableArray<ExamOption> ExamOptions => AcademicRules.ExamOptions(Choice, Catalog, Profile);
    public string AutomaticMessage { get; private set; } = "";
    public string LfChangeMessage { get; private set; } = "";

    public string ProfileStatusText => Profile.Status switch
    {
        ProfileStatus.Verified => $"Profil geprüft · Revision {Profile.Revision} · Stand {Profile.IssuedAt:dd.MM.yyyy HH:mm} · {Profile.Detail}",
        ProfileStatus.ProfileInvalid => "Profil ungültig (profile_invalid) – bitte an die Oberstufenberatung wenden. " + Profile.Detail,
        _ => "Kein geprüftes persönliches Profil – alle Angaben ungeprüft (needs_review). " + Profile.Detail
    };

    public ImmutableArray<PrerequisiteInfo> Prerequisites
    {
        get
        {
            var verified = Profile.Status == ProfileStatus.Verified;
            var p = verified ? AcademicRules.WithSportDefault(Profile.Prerequisites) : Profile.Prerequisites;
            string Value(Knowledge k) => !verified ? "ungeprüft" : k switch { Knowledge.Yes => "ja", Knowledge.No => "nein", _ => "ungeprüft" };
            string Offers(Requirement requirement, string fallback)
            {
                var names = Catalog.Offers.Where(o => o.Requirements.Contains(requirement))
                    .Select(o => SubjectName(o.SubjectId) + (o.Type == CourseType.Lf ? " LF" : "") + (o.Variant == CourseVariant.Bilingual ? " bilingual" : ""))
                    .Distinct().ToArray();
                return names.Length == 0 ? fallback : "Nötig für: " + string.Join(", ", names) + ".";
            }
            return
            [
                new("INF", "Informatik: Brückenkurs Klasse 10 / IMP",
                    $"{Value(p.InformaticsBridge)} / {Value(p.InformaticsImp)}", Offers(Requirement.Informatics, "Im Angebot nicht vorhanden."), verified),
                new("I", "Italienisch als dritte Fremdsprache (Profil)",
                    verified ? $"{Value(p.ItalianProfile)}" + (p.ContinuedLanguages.IsEmpty ? "" : $" · bestätigte Sprachlaufbahn: {string.Join(", ", p.ContinuedLanguages)}") : "ungeprüft",
                    Offers(Requirement.ItalianProfile, "Im Angebot nicht vorhanden."), verified),
                new("BILI", "Durchgängig bilingualer Bildungsgang", Value(p.ContinuousBilingual), Offers(Requirement.ContinuousBilingual, "Im Angebot nicht vorhanden."), verified),
                new("REL", "Religion/Ethik in Klasse 10",
                    verified && p.ReligionEthicsGrade10 is { } subject ? $"{SubjectName(subject)} (Belegung/Prüfung: {Value(p.ReligionEthicsPermission)} / {Value(p.ReligionEthicsExamPermission)})" : "ungeprüft",
                    "Bestimmt die angebotene Religion (nach Ethik beide Religionsfächer). Bei unbekannten oder ungeprüften Angaben sind beide Religionsfächer vorläufig wählbar; bitte mit der Oberstufenberatung klären. Ethik bleibt wählbar; bei Wechsel kann für die mündliche Prüfung eine Feststellungsprüfung nötig sein.", verified),
                new("SP", "Sportbefreiung",
                    verified && p.SportExemptSemesters is { } semesters ? (semesters.IsEmpty ? "keine" : "HJ " + string.Join(", ", semesters)) + $" (dauerhaft: {Value(p.PermanentSportExemption)})" : "ungeprüft",
                    "Bei Befreiung sind Ersatzkurse nötig und Sport entfällt als LF/mündliches Prüfungsfach; Prüfung durch die Oberstufenberatung.", verified)
            ];
        }
    }

    /// <summary>
    /// Nobody counts as exempt from sports without an entry. Whoever is exempt has to say so before going on, because
    /// replacement courses are needed then. Empty with an entered exemption and in the test version, which asks for it.
    /// </summary>
    public string SportExemptionNote => !AllowSelfServicePrerequisites && Profile.Status == ProfileStatus.Verified
        && AcademicRules.WithSportDefault(Profile.Prerequisites) is { PermanentSportExemption: Knowledge.No, SportExemptSemesters: { Length: 0 } }
            ? "Bist du vom Sport befreit? Dann melde dich bitte bei der Oberstufenberatung, bevor du weiterwählst. Du brauchst dann andere Kurse als Ersatz." : "";

    public string SubjectName(string subjectId) => Catalog.Subjects.FirstOrDefault(s => s.Id == subjectId)?.Name ?? subjectId;

    public void PreviousStep()
    {
        if (IsBusy || Step <= FirstStep) return;
        Step--; Changed?.Invoke();
    }

    /// <summary>
    /// Where a loaded choice continues: the first step with something left to do, the overview for a finished choice.
    /// Only reads. A step whose transition would still change the choice (required courses) is never skipped.
    /// </summary>
    private int ResumeStep()
    {
        if (AllowSelfServicePrerequisites || Choice.Selections.IsEmpty || ChoiceWorkflow.LfError(Choice, Catalog, Profile) is not null) return FirstStep;
        var open = Tasks.Where(t => !t.IsSatisfied).Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
        // Two variants of a required subject are a question of step 3, no transition of step 2 enters one of them.
        if (ChoiceWorkflow.OralError(Choice, Catalog, Profile) is not null || ForcedOral.Any(s => !Choice.PlannedOralSubjects.Contains(s))
            || ChoiceWorkflow.Required(Choice, Profile).Any(r => !open.Contains("PLAN-VARIANT-" + r.SubjectId)
                && !Choice.Selections.Any(s => s.SubjectId == r.SubjectId && r.Semesters.All(s.Semesters.Contains)))) return 2;
        if (open.Count > 0) return 3;
        return ChoiceWorkflow.CoursesForMinimum(Choice, Profile) < ChoiceWorkflow.MinimumCourses ? 4 : LastStep;
    }

    // Only completed steps can be revisited directly; moving forward always runs NextStep's checks.
    public void GoToStep(int step)
    {
        if (IsBusy || step < FirstStep || step >= Step) return;
        Step = step; Changed?.Invoke();
    }

    public ImmutableArray<int> LockedSemesters(string offerId)
    {
        var selection = Choice.Selections.FirstOrDefault(s => s.OfferId == offerId);
        if (selection is null) return [];
        if (Catalog.Offers.FirstOrDefault(o => o.Id == offerId) is not { } offer || !Availability(offer).CanSelect) return [];
        if (selection.Type == CourseType.Lf) return selection.Semesters;
        var locked = ChoiceWorkflow.Required(Choice, Profile).Where(r => r.SubjectId == selection.SubjectId).SelectMany(r => r.Semesters);
        var task = Tasks.FirstOrDefault(t => t.ChosenOfferIds.Contains(offerId));
        if (task is not null) locked = locked.Concat(task.Semesters);
        return [.. locked.Distinct().Order()];
    }

    public bool IsRequiredSubject(string subjectId) => ChoiceWorkflow.Required(Choice, Profile).Any(r => r.SubjectId == subjectId);

    public ImmutableArray<ImmutableArray<int>> SemesterSelectionUnits(string offerId) =>
        AcademicRules.SemesterSelectionUnits(Choice, Catalog.Offers.Single(o => o.Id == offerId), Profile);

    public ImmutableArray<CourseOffer> LfOffers => [.. Catalog.Offers.Where(o => o.Type == CourseType.Lf && Availability(o).CanSelect)];

    // Anzeige-Reihenfolge aller Fächerlisten (Nutzerwunsch 09.12.2026): Deutsch, Mathematik, dann alphabetisch
    // nach Fachname; bei gleichem Fach LF vor BF/Wahlfach/Seminar und normal vor bilingual.
    private static readonly StringComparer GermanOrder = StringComparer.Create(new System.Globalization.CultureInfo("de-DE"), ignoreCase: true);
    private static int SubjectRank(string subjectId) => subjectId switch { "D" => 0, "M" => 1, _ => 2 };
    public ImmutableArray<string> OrderSubjects(IEnumerable<string> subjectIds) =>
        [.. subjectIds.OrderBy(SubjectRank).ThenBy(SubjectName, GermanOrder).ThenBy(id => id, StringComparer.Ordinal)];
    public ImmutableArray<CourseOffer> OrderOffers(IEnumerable<CourseOffer> offers) =>
        [.. offers.OrderBy(o => SubjectRank(o.SubjectId)).ThenBy(o => SubjectName(o.SubjectId), GermanOrder)
            .ThenBy(o => o.Type).ThenBy(o => o.Variant).ThenBy(o => o.Id, StringComparer.Ordinal)];
    public ImmutableArray<ExamOption> OrderedExamOptions =>
        [.. ExamOptions.Select(e => OrderSubjects([e.First, e.Second]) is var pair ? e with { First = pair[0], Second = pair[1] } : e)
            .OrderBy(e => SubjectRank(e.First)).ThenBy(e => SubjectName(e.First), GermanOrder)
            .ThenBy(e => SubjectRank(e.Second)).ThenBy(e => SubjectName(e.Second), GermanOrder)];

    public const string CoreLfHeading = "Deutsch, Mathematik, fortgeführte Fremdsprachen und Naturwissenschaften";
    public const string OtherLfHeading = "Gesellschaftswissenschaften, Kunst, Musik und Sport";

    // Darstellung der LF-Wahl (Nutzerwunsch 09.12.2026): oben D, M, dann alphabetisch; unten die
    // Gesellschaftswissenschaften alphabetisch, dann BK, MU, SP. Keine farbliche Hervorhebung.
    public ImmutableArray<LfOfferGroup> LfOfferGroups()
    {
        var chosen = Choice.Selections.Where(s => s.Type == CourseType.Lf).Select(s => s.OfferId).ToHashSet();
        var offers = LfOffers.Concat(Catalog.Offers.Where(o => o.Type == CourseType.Lf && chosen.Contains(o.Id))).DistinctBy(o => o.Id).ToArray();
        int Rank(CourseOffer o, bool core) => core
            ? o.SubjectId switch { "D" => 0, "M" => 1, _ => 2 }
            : AcademicRules.Field(o.SubjectId, Profile, Catalog) == 2 ? 0 : o.SubjectId switch { "BK" => 1, "MU" => 2, "SP" => 3, _ => 4 };
        ImmutableArray<CourseOffer> Sorted(bool core) => [.. offers
            .Where(o => ChoiceWorkflow.IsCoreLfSubject(o.SubjectId, Catalog, Profile) == core)
            .OrderBy(o => Rank(o, core)).ThenBy(o => SubjectName(o.SubjectId), GermanOrder).ThenBy(o => o.Variant)];
        return [.. new[] { new LfOfferGroup(CoreLfHeading, Sorted(true)), new LfOfferGroup(OtherLfHeading, Sorted(false)) }.Where(g => !g.Offers.IsEmpty)];
    }

    public ImmutableArray<CourseOffer> ExtraOffers => [.. Catalog.Offers.Where(o => o.Type != CourseType.Lf && Availability(o).CanSelect
        && !Choice.Selections.Any(s => (s.SubjectId == o.SubjectId && Catalog.Offers.FirstOrDefault(x => x.Id == s.OfferId) is { } existing && Availability(existing).CanSelect)
            || AcademicRules.MutuallyExclusiveSubjects(s.SubjectId, o.SubjectId)))];

    public ImmutableArray<CourseOffer> RestrictedOffers(bool lf) => [.. Catalog.Offers.Where(o => (o.Type == CourseType.Lf) == lf
        && !Availability(o).CanSelect && !Choice.Selections.Any(s => s.OfferId == o.Id))];

    // All options of a task that are already selected for the whole task period, not only the one counted for it.
    public ImmutableArray<string> SelectedTaskOptions(ChoiceTask task) =>
        [.. task.OptionOfferIds.Union(task.ChosenOfferIds).Where(id => Choice.Selections.Any(s => s.OfferId == id && task.Semesters.All(s.Semesters.Contains)))];

    // A single answer is only replaced while it is the one visible answer. With several matching or
    // required courses nothing is removed implicitly; the student adds or removes courses explicitly.
    // A variant switch within the same required subject (e.g. BIO normal <-> bilingual) stays selectable.
    public bool ReplacesTaskAnswer(ChoiceTask task)
    {
        var selected = SelectedTaskOptions(task);
        if (!task.IsExclusive || selected.Length > 1) return false;
        if (selected.Length == 0) return true;
        var selectedOffer = Catalog.Offers.Single(o => o.Id == selected[0]);
        return !IsRequiredSubject(selectedOffer.SubjectId)
            || task.OptionOfferIds.Any(id => id != selected[0] && Catalog.Offers.Single(o => o.Id == id).SubjectId == selectedOffer.SubjectId);
    }

    public void ChooseTaskOption(string taskId, string offerId, bool selected)
    {
        if (IsBusy) throw new InvalidOperationException("Dateivorgang läuft; bitte warten.");
        var task = Tasks.Single(t => t.Id == taskId);
        var offer = Catalog.Offers.Single(o => o.Id == offerId);
        if (!selected)
        {
            if (IsRequiredSubject(offer.SubjectId)) throw new InvalidOperationException("Dieses Fach ist durch deine Prüfungsplanung oder als Pflichtfach gesetzt.");
            SetSelection(offerId, []);
            return;
        }
        if (!task.OptionOfferIds.Contains(offerId)) throw new InvalidOperationException("Dieses Angebot passt nicht zu dieser Frage.");
        var existing = Choice.Selections.FirstOrDefault(s => s.OfferId == offerId)?.Semesters ?? [];
        // Already answers the task: choosing it again must not remove anything else.
        if (task.Semesters.All(existing.Contains)) return;
        var snapshot = Choice;
        try
        {
            var sameSubjectVariant = Choice.Selections.FirstOrDefault(s => s.OfferId != offerId && s.SubjectId == offer.SubjectId
                && s.Type == CourseType.Bf && offer.Type == CourseType.Bf);
            if (ReplacesTaskAnswer(task))
                foreach (var previous in SelectedTaskOptions(task).Where(id => id != offerId)) SetSelection(previous, []);
            else if (!task.IsExclusive && task.ChosenOfferIds.Length >= task.Choose && sameSubjectVariant is null)
                throw new InvalidOperationException("Zuerst eine gewählte Option abwählen oder weitere Kurse in Schritt 4 ergänzen.");
            if (sameSubjectVariant is not null && Choice.Selections.Any(s => s.OfferId == sameSubjectVariant.OfferId))
            {
                existing = [.. existing.Union(sameSubjectVariant.Semesters)];
                SetSelection(sameSubjectVariant.OfferId, []);
            }
            SetSelection(offerId, existing.Union(task.Semesters));
            if (task.Rule.Id == "PLAN-REQUIRED")
            {
                ApplyRequired();
                Changed?.Invoke();
            }
        }
        catch (InvalidOperationException)
        {
            // Never leave a half-replaced answer behind.
            if (Choice != snapshot) { Choice = snapshot; Changed?.Invoke(); }
            throw;
        }
    }

    public ImmutableArray<PlanRow> Plan
    {
        get
        {
            var tasks = Tasks;
            var required = ChoiceWorkflow.Required(Choice, Profile);
            var messages = Validation.Messages;
            (ReviewStatus? Status, string? Text) Issue(string subject)
            {
                var relevant = messages.Where(m => m.SubjectIds.Contains(subject)).ToArray();
                var status = relevant.Any(m => m.Rule.Severity == ReviewStatus.Invalid) ? ReviewStatus.Invalid
                    : relevant.Length > 0 ? ReviewStatus.NeedsReview : (ReviewStatus?)null;
                var text = relevant.Length == 0 ? null : string.Join("\n\n", relevant.Select(m => $"{m.Rule.Id}: {m.Explanation}\n{m.Remedy}"));
                return (status, text);
            }
            int Order(CourseSelection s) => s.Type == CourseType.Lf ? 0
                : required.Any(r => r.SubjectId == s.SubjectId) ? 1 : tasks.Any(t => t.ChosenOfferIds.Contains(s.OfferId)) ? 2 : 3;
            var rows = Choice.Selections.OrderBy(Order).ThenBy(s => Catalog.Offers.ToList().FindIndex(o => o.Id == s.OfferId))
                .Select(s =>
                {
                    var issue = Issue(s.SubjectId);
                    return new PlanRow(SubjectName(s.SubjectId), s.OfferId, s.Type, s.Variant, s.Semesters,
                        Order(s) == 1, Choice.PlannedOralSubjects.Contains(s.SubjectId), issue.Status, false,
                        Order(s) switch { 0 => 1, 3 => 4, _ => 3 }, issue.Text);
                }).ToList();
            if (Step >= 3)
                rows.AddRange(required.Where(r => !Choice.Selections.Any(s => s.SubjectId == r.SubjectId) && !tasks.Any(t => t.Id == "PLAN-VARIANT-" + r.SubjectId))
                    .Select(r => new PlanRow(SubjectName(r.SubjectId) + " – Angebot klären", null, null, CourseVariant.Normal, r.Semesters, true, false, ReviewStatus.NeedsReview, true, 3,
                        $"PLAN-REQUIRED: {SubjectName(r.SubjectId)} benötigt HJ {string.Join(", ", r.Semesters)}; kein eindeutiges verfügbares BF im Angebot.")));
            rows.AddRange(tasks.Where(t => !t.IsSatisfied).Select(t => new PlanRow(t.Title, null, null, CourseVariant.Normal, t.Semesters, false, false, null, true, 3, t.Hint)));
            return [.. rows];
        }
    }

    public void NextStep()
    {
        if (IsBusy) throw new InvalidOperationException("Dateivorgang läuft; bitte warten.");
        if (Step == 0)
        {
            Step = 1;
            Changed?.Invoke();
            return;
        }
        if (StepError is { } error) throw new InvalidOperationException(error);
        if (Step == 1)
        {
            var forced = ForcedOral;
            var oral = forced.Concat(Choice.PlannedOralSubjects.Where(s => OralCandidates.Contains(s))).Distinct().Take(2).ToImmutableArray();
            if (oral.Length != Choice.PlannedOralSubjects.Length || oral.Any(s => !Choice.PlannedOralSubjects.Contains(s)))
            {
                Choice = Choice with { PlannedOralSubjects = oral, UpdatedAt = NowUtc() };
                IsDirty = true;
            }
        }
        if (Step == 2) { ApplyRequired(); LfChangeMessage = ""; lfChangeSubject = null; }
        Step = Math.Min(LastStep, Step + 1);
        if (IsDirty) Message = "Ungespeicherte Änderungen – vorläufig, nicht eingereicht.";
        Changed?.Invoke();
    }

    public void SetOral(string subject, bool selected)
    {
        if (IsBusy || Step != 2) throw new InvalidOperationException("Mündliche Planung ist in Schritt 2 möglich.");
        if (!selected && ForcedOral.Contains(subject)) throw new InvalidOperationException("Deutsch/Mathematik ist ohne entsprechendes LF mündlich erforderlich.");
        var oral = Choice.PlannedOralSubjects.Remove(subject);
        if (selected)
        {
            if (!OralCandidates.Contains(subject)) throw new InvalidOperationException("Fach ist für diese Planung nicht verfügbar.");
            if (oral.Length == 2) throw new InvalidOperationException("Zuerst ein mündliches Fach abwählen.");
            oral = oral.Add(subject);
        }
        Choice = Choice with { PlannedOralSubjects = oral, UpdatedAt = NowUtc() };
        IsDirty = true;
        Message = "Ungespeicherte Änderungen – vorläufig, nicht eingereicht.";
        Changed?.Invoke();
    }

    private void ApplyRequired()
    {
        var selections = Choice.Selections;
        var notes = new List<string>();
        foreach (var required in ChoiceWorkflow.Required(Choice, Profile))
        {
            var existing = selections.FirstOrDefault(s => s.SubjectId == required.SubjectId);
            var offers = Catalog.Offers.Where(o => o.SubjectId == required.SubjectId && o.Type == CourseType.Bf
                && Availability(o).CanSelect && required.Semesters.All(h => o.Schedule.Any(s => s.Semester == h))).ToArray();
            var offer = existing is null ? (offers.Length == 1 ? offers[0] : null) : offers.FirstOrDefault(o => o.Id == existing.OfferId);
            // Normal and bilingual are both available: the open decision „Kursvariante wählen“ asks for it, nothing to clarify.
            if (existing is null && offers.Length > 1) continue;
            if (offer is null) { notes.Add($"{SubjectName(required.SubjectId)} ({required.SubjectId}): needs_review – kein eindeutiges verfügbares BF; vorhandene Wahl bleibt erhalten."); continue; }
            var semesters = (existing?.Semesters ?? []).Union(required.Semesters).Order().ToImmutableArray();
            var replaced = selections.Where(s => AcademicRules.MutuallyExclusiveSubjects(s.SubjectId, required.SubjectId)
                && s.Semesters.Intersect(semesters).Any()).ToArray();
            foreach (var previous in replaced)
                notes.Add($"{SubjectName(previous.SubjectId)} wurde durch {SubjectName(required.SubjectId)} ersetzt, weil du es mündlich planst. Religion und Ethik können nicht gleichzeitig belegt werden.");
            selections = selections.Except(replaced).ToImmutableArray();
            if (existing is not null && existing.Semesters.SequenceEqual(semesters)) continue;
            selections = selections.Where(s => s.OfferId != offer.Id).ToImmutableArray()
                .Add(new(offer.Id, offer.SubjectId, offer.Type, offer.Variant, semesters));
        }
        if (!selections.SequenceEqual(Choice.Selections))
        {
            Choice = Choice with { Selections = selections, UpdatedAt = NowUtc() };
            IsDirty = true;
        }
        // Successful additions are visible in the plan; only problems need words.
        AutomaticMessage = string.Join("\n", notes);
    }

    public StudentSession(OfferCatalog catalog, string studentId, IChoiceStore store, ProfileContext? profile = null,
        bool allowSelfServicePrerequisites = false)
    {
        ModelGuard.Catalog(catalog);
        if (string.IsNullOrWhiteSpace(studentId))
            throw new ArgumentException("Schüler-ID fehlt.");
        Catalog = catalog;
        AllowSelfServicePrerequisites = allowSelfServicePrerequisites;
        Step = FirstStep;
        Profile = profile ?? (allowSelfServicePrerequisites
            ? CreateDefaultTestProfile()
            : ProfileContext.Missing);
        this.store = store;
        var now = DateTimeOffset.UtcNow;
        Choice = new(2, Guid.NewGuid(), studentId, catalog.GraduationYear, catalog.Version, ChoiceValidator.Version,
            1, now, now, SubmissionStatus.Draft, ElectionPhase.Preliminary, [], []);
    }

    public void SetTestPrerequisites(PriorEducation prerequisites)
    {
        if (!AllowSelfServicePrerequisites)
            throw new InvalidOperationException("Vorbildungsangaben können nur in der Testversion geändert werden.");
        if (IsBusy)
            throw new InvalidOperationException("Dateivorgang läuft; bitte warten.");
        ModelGuard.PriorEducation(prerequisites);
        Profile = new ProfileContext(ProfileStatus.Verified, prerequisites)
        {
            Revision = (Profile.Revision ?? 0) + 1,
            IssuedAt = DateTimeOffset.UtcNow,
            Detail = "Unverbindliche Selbstauskunft (Testversion für zu Hause – keine schulische Bestätigung)"
        };
        if (prerequisites.SportExemptSemesters is { Length: > 0 } exempt)
            Choice = Choice with { Selections = [.. Choice.Selections.Select(s => s.SubjectId == "SP" && s.Type == CourseType.Bf
                ? s with { Semesters = [.. s.Semesters.Except(exempt)] } : s).Where(s => !s.Semesters.IsEmpty)] };
        IsDirty = true;
        Changed?.Invoke();
    }

    private static ProfileContext CreateDefaultTestProfile() =>
        new(ProfileStatus.Verified, new PriorEducation(
            Knowledge.No, Knowledge.No, Knowledge.No, Knowledge.No, "ETH", [])
        {
            ContinuedLanguages = ["E", "F"],
            ReligionEthicsPermission = Knowledge.Yes,
            ReligionEthicsExamPermission = Knowledge.Unknown,
            PermanentSportExemption = Knowledge.No
        })
        {
            Revision = 1,
            IssuedAt = DateTimeOffset.UtcNow,
            Detail = "Unverbindliche Selbstauskunft (Testversion für zu Hause)"
        };

    public Availability Availability(CourseOffer offer) => validator.GetAvailability(offer, Profile, Catalog);

    public void SetSelection(string offerId, IEnumerable<int> semesters)
    {
        if (IsBusy) throw new InvalidOperationException("Dateivorgang läuft; bitte warten.");
        var offer = Catalog.Offers.Single(o => o.Id == offerId);
        var selected = semesters.Order().ToImmutableArray();
        var proposed = Choice with { Selections = [.. Choice.Selections.Where(s => s.OfferId != offerId),
            new CourseSelection(offer.Id, offer.SubjectId, offer.Type, offer.Variant, selected)] };
        if (offer.SubjectId == "GK" && AcademicRules.HasGkContinuityGap(proposed))
            throw new InvalidOperationException(AcademicRules.GkContinuityExplanation);
        if (offer.SubjectId == "VKM" && AcademicRules.HasVkmContinuationWithoutFirstYear(selected))
            throw new InvalidOperationException(AcademicRules.VkmContinuityExplanation);
        if (!selected.IsEmpty)
        {
            var availability = Availability(offer);
            if (!availability.CanSelect) throw new InvalidOperationException(availability.Explanation);
            if (selected.Distinct().Count() != selected.Length || selected.Any(s => !offer.Schedule.Any(h => h.Semester == s)))
                throw new InvalidOperationException("Halbjahr wird für dieses Angebot nicht angeboten.");
            if (offer.Type == CourseType.Lf && selected.Length != 4)
                throw new InvalidOperationException("Leistungsfächer werden für alle vier Halbjahre gewählt.");
            if (offer.Type == CourseType.Lf && Choice.Selections.Count(s => s.Type == CourseType.Lf && s.OfferId != offerId) >= 3)
                throw new InvalidOperationException("Es sind bereits drei Leistungsfächer gewählt. Zum Tauschen zuerst ein Leistungsfach abwählen.");
            if (offer.Type == CourseType.Seminar && !selected.SequenceEqual(offer.Schedule.Select(h => h.Semester).Order()))
                throw new InvalidOperationException("Seminarkurse werden über alle angebotenen Halbjahre gewählt.");
            if (Choice.Selections.Any(s => AcademicRules.MutuallyExclusiveSubjects(s.SubjectId, offer.SubjectId)
                && s.Semesters.Intersect(selected).Any()))
                throw new InvalidOperationException("Religion und Ethik sowie verschiedene Religionsfächer können nicht gleichzeitig belegt werden. Wechsle das Fach im Schritt Pflichtbereiche; ein mündlich geplantes Fach zuerst in Prüfungsfächer ändern.");
            if (Choice.Selections.Any(s => s.OfferId != offerId && s.SubjectId == offer.SubjectId
                && !(offer.Type == CourseType.Lf && s.Type == CourseType.Bf)
                && Catalog.Offers.FirstOrDefault(o => o.Id == s.OfferId) is { } existingOffer && Availability(existingOffer).CanSelect))
                throw new InvalidOperationException("Dieses Fach ist bereits gewählt. Vor einem Wechsel die bisherige Kursart/Variante abwählen.");
        }
        var replacedUnavailable = !selected.IsEmpty
            ? Choice.Selections.FirstOrDefault(s => s.OfferId != offerId && s.SubjectId == offer.SubjectId
                && !(offer.Type == CourseType.Lf && s.Type == CourseType.Bf)
                && (Catalog.Offers.FirstOrDefault(o => o.Id == s.OfferId) is not { } existingOffer || !Availability(existingOffer).CanSelect)) : null;
        var replacedBasic = !selected.IsEmpty && offer.Type == CourseType.Lf
            ? Choice.Selections.FirstOrDefault(s => s.SubjectId == offer.SubjectId && s.Type == CourseType.Bf) : null;
        var replacesBasic = replacedBasic is not null;
        // Giving up an LF again restores the basic course it had replaced, if that is still possible.
        var removesLf = selected.IsEmpty && offer.Type == CourseType.Lf && Choice.Selections.Any(s => s.OfferId == offerId);
        DisplacedBasic? restored = null;
        if (removesLf && displacedBasics.Remove(offer.SubjectId, out var displaced)
            && Catalog.Offers.FirstOrDefault(o => o.Id == displaced.Basic.OfferId) is { } basicOffer && Availability(basicOffer).CanSelect
            && !Choice.Selections.Any(s => s.OfferId != offerId && (s.SubjectId == offer.SubjectId
                || (AcademicRules.MutuallyExclusiveSubjects(s.SubjectId, offer.SubjectId) && s.Semesters.Intersect(displaced.Basic.Semesters).Any()))))
            restored = displaced;
        var selections = Choice.Selections.Where(s => s.OfferId != offerId
            && s.OfferId != replacedUnavailable?.OfferId
            && !(replacesBasic && s.SubjectId == offer.SubjectId && s.Type == CourseType.Bf)).ToImmutableArray();
        if (!selected.IsEmpty) selections = selections.Add(new(offer.Id, offer.SubjectId, offer.Type, offer.Variant, selected));
        if (restored is not null) selections = selections.Add(restored.Basic);
        var oral = !selected.IsEmpty && offer.Type == CourseType.Lf
            ? Choice.PlannedOralSubjects.Remove(offer.SubjectId)
            : Choice.PlannedOralSubjects;
        if (restored is { WasOral: true } && oral.Length < 2 && !oral.Contains(offer.SubjectId)) oral = oral.Add(offer.SubjectId);
        if (replacedBasic is not null) displacedBasics[offer.SubjectId] = new(replacedBasic, Choice.PlannedOralSubjects.Contains(offer.SubjectId));
        else if (!selected.IsEmpty && offer.Type != CourseType.Lf) displacedBasics.Remove(offer.SubjectId);
        Choice = Choice with { Selections = selections, PlannedOralSubjects = oral, UpdatedAt = NowUtc() };
        if (replacesBasic)
        {
            LfChangeMessage = $"{SubjectName(offer.SubjectId)} ist jetzt Leistungsfach. Die bisherige Basisfachbelegung wurde automatisch entfernt. Bitte die Prüfungsfächer und die weiteren Schritte erneut durchgehen.";
            lfChangeSubject = offer.SubjectId;
        }
        else if (restored is not null)
        {
            LfChangeMessage = $"{SubjectName(offer.SubjectId)} ist kein Leistungsfach mehr. Die vorherige Basisfachbelegung (HJ {string.Join(", ", restored.Basic.Semesters)}) wurde wiederhergestellt"
                + (oral.Contains(offer.SubjectId) && restored.WasOral ? ", ebenso die mündliche Planung" : "") + ". Bitte die Prüfungsfächer und die weiteren Schritte erneut durchgehen.";
            lfChangeSubject = offer.SubjectId;
        }
        else if (removesLf && lfChangeSubject == offer.SubjectId) { LfChangeMessage = ""; lfChangeSubject = null; }
        IsDirty = true;
        Message = "Ungespeicherte Änderungen – vorläufig, nicht eingereicht.";
        if (!previewing) Changed?.Invoke();
    }

    /// <summary>
    /// What <see cref="SetSelection"/> would change, without changing anything: the selection runs on the real code path
    /// and the session is restored afterwards. Null when the selection would be refused.
    /// </summary>
    public ChoicePreview? Preview(string offerId, IEnumerable<int> semesters)
    {
        var before = Choice; var displaced = new Dictionary<string, DisplacedBasic>(displacedBasics);
        var (message, lfMessage, lfSubject, dirty) = (Message, LfChangeMessage, lfChangeSubject, IsDirty);
        previewing = true;
        try
        {
            SetSelection(offerId, semesters);
            return ChoicePreview.Compare(before, Choice, Catalog, Profile);
        }
        catch (InvalidOperationException) { return null; }
        finally
        {
            Choice = before; displacedBasics.Clear();
            foreach (var entry in displaced) displacedBasics[entry.Key] = entry.Value;
            (Message, LfChangeMessage, lfChangeSubject, IsDirty) = (message, lfMessage, lfSubject, dirty);
            previewing = false;
        }
    }

    public async Task LoadAsync(bool discardChanges = false, CancellationToken cancellationToken = default)
    {
        if (IsBusy) return;
        if (IsDirty && !discardChanges) throw new InvalidOperationException("Ungespeicherte Änderungen: Verwerfen muss bestätigt werden.");
        IsBusy = true; Changed?.Invoke();
        try
        {
            var loaded = await store.LoadAsync(cancellationToken);
            if (loaded is null || loaded.FromBackup && (contentToken is not null || IsDirty))
            {
                if (contentToken is not null || IsDirty)
                {
                    // Keep the open draft. Without a token the next save may only create the file, never replace one.
                    // The revision goes on counting, otherwise the collected older state would look newer.
                    if (contentToken is not null) Choice = Choice with { Revision = Choice.Revision + 1 };
                    contentToken = null;
                    IsDirty = true;
                    Message = "Gespeicherte Datei nicht gefunden. Deine Wahl bleibt geöffnet und wird beim nächsten Speichern neu angelegt.";
                }
                else Message = "Du hast noch nichts gespeichert und beginnst neu.";
            }
            else
            {
                var candidate = loaded.Choice;
                ModelGuard.Choice(candidate);
                if (candidate.StudentId != Choice.StudentId || candidate.GraduationYear != Catalog.GraduationYear
                    || candidate.SubmissionStatus != SubmissionStatus.Draft || candidate.Phase != ElectionPhase.Preliminary)
                    throw new InvalidOperationException("Datei gehört zu einer anderen Schüler-ID, einem anderen Jahrgang oder ist kein unterstützter Vorwahlentwurf. Bestand bleibt erhalten.");
                var upgraded = loaded.UpgradedFromSchema is not null;
                var versionUpdated = upgraded || candidate.OfferVersion != Catalog.Version || candidate.RuleVersion != ChoiceValidator.Version;
                // Preserve even now-invalid selections; never silently discard unknown or restricted offers.
                Choice = versionUpdated ? candidate with { OfferVersion = Catalog.Version, RuleVersion = ChoiceValidator.Version } : candidate;
                Step = ResumeStep();
                AutomaticMessage = "";
                LfChangeMessage = "";
                lfChangeSubject = null;
                displacedBasics.Clear();
                contentToken = loaded.ContentToken;
                IsDirty = versionUpdated || loaded.FromBackup;
                if (loaded.FromBackup)
                {
                    // The lost file was one revision ahead and may already be collected: the next save has to be newer than it.
                    contentToken = null;
                    Choice = Choice with { Revision = Choice.Revision + 2 };
                }
                Message = loaded.FromBackup
                    ? "Deine Wahldatei fehlte. Die letzte Sicherung ist geladen: Bitte prüfe deine Wahl und klicke auf „Speichern“."
                    : upgraded
                    ? $"Deine gespeicherte Wahl ist geladen (älteres Dateiformat, Version {loaded.UpgradedFromSchema}). Beim nächsten Speichern wird das aktuelle Format geschrieben; die bisherige Datei bleibt als Sicherung erhalten."
                    : versionUpdated
                    ? "Deine gespeicherte Wahl ist geladen. Seitdem wurden das Fachangebot oder die Prüfregeln geändert: Bitte prüfe deine Wahl und speichere sie."
                    : "Deine gespeicherte Wahl ist geladen. Du kannst dort weitermachen, wo du aufgehört hast.";
            }
            LoadFailed = false;
        }
        catch
        {
            LoadFailed = true;
            Message = "Laden fehlgeschlagen. Zum Schutz deiner Datei ist das Speichern gesperrt, bis das Laden klappt.";
            throw;
        }
        finally { IsBusy = false; Changed?.Invoke(); }
    }

    private DateTimeOffset NowUtc()
    {
        var now = DateTimeOffset.UtcNow;
        return Choice is { CreatedAt: var created } && now < created ? created : now;
    }

    public async Task SaveAsync(CancellationToken cancellationToken = default)
    {
        if (IsBusy) return;
        if (LoadFailed) throw new InvalidOperationException("Zuerst den Ladefehler klären; vorhandene Datei wird geschützt.");
        if (!IsDirty && contentToken is not null) return;
        IsBusy = true; Changed?.Invoke();
        try
        {
            var candidate = Choice with { Revision = contentToken is null ? Choice.Revision : Choice.Revision + 1, UpdatedAt = NowUtc() };
            var saved = await store.SaveAsync(candidate, contentToken, cancellationToken);
            Choice = saved.Choice; contentToken = saved.ContentToken; IsDirty = false;
            Message = "Gespeichert – vorläufig, nicht eingereicht.";
        }
        catch { Message = "Speichern fehlgeschlagen. Deine Änderungen bleiben geöffnet."; throw; }
        finally { IsBusy = false; Changed?.Invoke(); }
    }
}
