using System.Collections.Immutable;
using GsmKurswahl.Domain;
using GsmKurswahl.Rules;

namespace GsmKurswahl.Application;

/// <summary>
/// Auslandsschüler (Nutzerentscheidung 14.12.2026): Personen, deren Klasse den Begriff „Ausland“ enthält. Sie waren
/// im Vorjahr in Klasse 10 und haben dort bereits gewählt; der aktuelle ASV-Export liefert für sie nur den Namen.
/// Ihre Klasse-10-Angaben werden deshalb von Hand nachgetragen oder – sobald der Vorjahrgang im Programm geführt
/// wird – aus dem Vorjahr übernommen. Unbekannte Importwerte überschreiben bei ihnen keine bekannten Angaben.
/// </summary>
public static class AbroadStudents
{
    public const string ClassMarker = "Ausland";

    public static bool IsAbroad(string? className) =>
        className?.Contains(ClassMarker, StringComparison.OrdinalIgnoreCase) == true;

    public static bool IsAbroad(StudentRecord record) => IsAbroad(record.Student.ClassName);

    /// <summary>Fills every unknown field of <paramref name="target"/> from <paramref name="source"/>; known values of the target win.</summary>
    public static PriorEducation FillUnknown(PriorEducation target, PriorEducation source)
    {
        static Knowledge Pick(Knowledge t, Knowledge s) => t == Knowledge.Unknown ? s : t;
        return new PriorEducation(
            Pick(target.ItalianProfile, source.ItalianProfile),
            Pick(target.InformaticsBridge, source.InformaticsBridge),
            Pick(target.InformaticsImp, source.InformaticsImp),
            Pick(target.ContinuousBilingual, source.ContinuousBilingual),
            string.IsNullOrEmpty(target.ReligionEthicsGrade10) ? source.ReligionEthicsGrade10 : target.ReligionEthicsGrade10,
            target.SportExemptSemesters ?? source.SportExemptSemesters)
        {
            ContinuedLanguages = target.ContinuedLanguages.IsDefaultOrEmpty ? source.ContinuedLanguages : target.ContinuedLanguages,
            ReligionEthicsPermission = Pick(target.ReligionEthicsPermission, source.ReligionEthicsPermission),
            ReligionEthicsExamPermission = Pick(target.ReligionEthicsExamPermission, source.ReligionEthicsExamPermission),
            PermanentSportExemption = Pick(target.PermanentSportExemption, source.PermanentSportExemption)
        };
    }

    /// <summary>Human-readable list of the prerequisite fields that differ (German labels).</summary>
    public static ImmutableArray<string> ChangedFields(PriorEducation before, PriorEducation after)
    {
        var fields = ImmutableArray.CreateBuilder<string>();
        if (before.ItalianProfile != after.ItalianProfile) fields.Add("Italienisch-Profil");
        if (before.InformaticsImp != after.InformaticsImp) fields.Add("IMP");
        if (before.InformaticsBridge != after.InformaticsBridge) fields.Add("Brückenkurs");
        if (before.ContinuousBilingual != after.ContinuousBilingual) fields.Add("bilingual");
        if (before.ReligionEthicsGrade10 != after.ReligionEthicsGrade10) fields.Add("Religion/Ethik Kl. 10");
        if (!before.ContinuedLanguages.SequenceEqual(after.ContinuedLanguages)) fields.Add("Sprachen");
        if (!(before.SportExemptSemesters ?? [-1]).SequenceEqual(after.SportExemptSemesters ?? [-1])) fields.Add("Sportbefreiung");
        if (before.PermanentSportExemption != after.PermanentSportExemption) fields.Add("dauerhafte Sportbefreiung");
        if (before.ReligionEthicsPermission != after.ReligionEthicsPermission) fields.Add("Religion/Ethik-Freigabe");
        if (before.ReligionEthicsExamPermission != after.ReligionEthicsExamPermission) fields.Add("Religion/Ethik-Prüfungsfreigabe");
        return fields.ToImmutable();
    }

    /// <summary>Profile choice of class 10 as a single value (ASV „Profil“): Italian, IMP or another profile.</summary>
    public enum Grade10Profile { Unknown, Italian, Imp, Other }

    public static Grade10Profile ProfileOf(PriorEducation p) =>
        (p.ItalianProfile, p.InformaticsImp) switch
        {
            (Knowledge.Yes, _) => Grade10Profile.Italian,
            (_, Knowledge.Yes) => Grade10Profile.Imp,
            (Knowledge.No, Knowledge.No) => Grade10Profile.Other,
            _ => Grade10Profile.Unknown
        };

    /// <summary>Sets Italian/IMP from a single profile choice (a pupil has exactly one profile subject).</summary>
    public static PriorEducation WithProfile(PriorEducation p, Grade10Profile profile) => profile switch
    {
        Grade10Profile.Italian => p with { ItalianProfile = Knowledge.Yes, InformaticsImp = Knowledge.No },
        Grade10Profile.Imp => p with { ItalianProfile = Knowledge.No, InformaticsImp = Knowledge.Yes },
        Grade10Profile.Other => p with { ItalianProfile = Knowledge.No, InformaticsImp = Knowledge.No },
        _ => p with { ItalianProfile = Knowledge.Unknown, InformaticsImp = Knowledge.Unknown }
    };

    /// <summary>Saves corrected class-10 data of one person as a new teacher version of the record.</summary>
    public static StudentRecord SavePrerequisites(IAdministrationStore store, StudentRecord record, PriorEducation prerequisites, string actor)
    {
        if (string.IsNullOrWhiteSpace(actor)) throw new ArgumentException("Bearbeiter erforderlich.");
        var updated = record with
        {
            Student = record.Student with { Prerequisites = prerequisites },
            Version = record.Version + 1, Actor = actor, ChangedAt = DateTimeOffset.UtcNow
        };
        store.SaveStudent(updated, record.Version);
        return updated;
    }

    /// <summary>One abroad pupil found with the same school ID in the previous graduation year.</summary>
    public sealed record PriorYearMatch(StudentRecord Current, StudentRecord Previous, PriorEducation Merged,
        ImmutableArray<string> FilledFields, ChoiceRevision? PreviousChoice, bool CurrentHasChoice)
    {
        public bool TakesChoice => PreviousChoice is not null && !CurrentHasChoice;
        public bool HasChanges => FilledFields.Length > 0 || TakesChoice;
    }

    /// <summary>
    /// Matches abroad pupils of the current year with the previous graduation year by school ID only (no name
    /// matching: equal names are conflicts, never silent assignments). Nothing is written here.
    /// </summary>
    public static ImmutableArray<PriorYearMatch> PreviewPriorYear(IAdministrationStore current, int graduationYear, IAdministrationStore previous)
    {
        var previousById = previous.Students().Where(s => s.Student.GraduationYear < graduationYear)
            .GroupBy(s => s.Student.ExternalStudentId, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.Single(), StringComparer.OrdinalIgnoreCase);
        var matches = ImmutableArray.CreateBuilder<PriorYearMatch>();
        foreach (var record in current.Students().Where(s => s.Student.GraduationYear == graduationYear && IsAbroad(s)))
        {
            if (!previousById.TryGetValue(record.Student.ExternalStudentId, out var old)) continue;
            var merged = FillUnknown(record.Student.Prerequisites, old.Student.Prerequisites);
            var choice = previous.History(old.Student.ExternalStudentId).LastOrDefault();
            var hasChoice = current.History(record.Student.ExternalStudentId).Length > 0;
            matches.Add(new(record, old, merged, ChangedFields(record.Student.Prerequisites, merged), choice, hasChoice));
        }
        return matches.ToImmutable();
    }

    /// <summary>
    /// Carries a choice of the previous year over into the current offer: only offers that can be chosen this year (neither
    /// cancelled nor left out in step 1) with the same subject, course type and variant, and only semesters the offer still
    /// schedules. Everything else is reported.
    /// </summary>
    public static (CourseChoice Choice, ImmutableArray<string> Dropped) CarryOverChoice(CourseChoice previous, OfferCatalog catalog, DateTimeOffset now)
    {
        var dropped = ImmutableArray.CreateBuilder<string>();
        var selections = ImmutableArray.CreateBuilder<CourseSelection>();
        foreach (var selection in previous.Selections)
        {
            var offer = catalog.Offers.SingleOrDefault(o => o.Id == selection.OfferId);
            if (offer is null || offer.SubjectId != selection.SubjectId || offer.Type != selection.Type || offer.Variant != selection.Variant || offer.Status is not (OfferStatus.Offered or OfferStatus.Established))
            { dropped.Add(selection.OfferId); continue; }
            var scheduled = offer.Schedule.Select(s => s.Semester).ToHashSet();
            var semesters = selection.Semesters.Where(scheduled.Contains).Order().ToImmutableArray();
            if (semesters.Length != selection.Semesters.Length) dropped.Add(selection.OfferId + " HJ " + string.Join(",", selection.Semesters.Where(s => !scheduled.Contains(s))));
            if (semesters.Length > 0) selections.Add(selection with { Semesters = semesters });
        }
        var subjects = catalog.Subjects.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        var oral = previous.PlannedOralSubjects.Where(subjects.Contains).ToImmutableArray();
        dropped.AddRange(previous.PlannedOralSubjects.Where(s => !subjects.Contains(s)).Select(s => "mündlich " + s));
        var choice = new CourseChoice(SchemaVersions.Choice, Guid.NewGuid(), previous.StudentId, catalog.GraduationYear, catalog.Version,
            ChoiceValidator.Version, 1, now, now, SubmissionStatus.Draft, ElectionPhase.Preliminary, selections.ToImmutable(), oral);
        return (choice, dropped.ToImmutable());
    }

    public sealed record PriorYearResult(int UpdatedRecords, int CarriedChoices, ImmutableArray<string> Notes);

    /// <summary>
    /// Applies a confirmed preview: fills unknown class-10 data and, where the current year has no choice yet, stores
    /// the previous choice as a teacher revision. Each step checks the previewed version again (no silent overwrite).
    /// </summary>
    public static PriorYearResult ApplyPriorYear(IAdministrationStore store, OfferCatalog catalog, IReadOnlyList<PriorYearMatch> matches, string actor, bool confirmed)
    {
        if (!confirmed) throw new InvalidOperationException("Übernahme aus dem Vorjahr benötigt eine bestätigte Vorschau.");
        if (string.IsNullOrWhiteSpace(actor)) throw new ArgumentException("Bearbeiter erforderlich.");
        var session = new TeacherSession(store, catalog, actor);
        int updated = 0, carried = 0; var notes = ImmutableArray.CreateBuilder<string>();
        foreach (var match in matches.Where(m => m.HasChanges))
        {
            var id = match.Current.Student.ExternalStudentId;
            var now = store.Students().SingleOrDefault(s => s.Student.ExternalStudentId == id);
            if (now is null || now.Version != match.Current.Version) { notes.Add(match.Current.Student.DisplayName + ": Stammdaten inzwischen geändert; Vorschau erneuern."); continue; }
            if (match.FilledFields.Length > 0)
            {
                SavePrerequisites(store, now, match.Merged, actor);
                updated++;
            }
            if (match.TakesChoice)
            {
                if (store.History(id).Length > 0) { notes.Add(match.Current.Student.DisplayName + ": inzwischen Kurswahl vorhanden; Vorjahreswahl nicht übernommen."); continue; }
                var (choice, dropped) = CarryOverChoice(match.PreviousChoice!.Snapshot, catalog, DateTimeOffset.UtcNow);
                session.Save(choice, null, RevisionSource.TeacherEdit,
                    $"Kurswahl aus Abitur {match.Previous.Student.GraduationYear} übernommen (Auslandsaufenthalt); Änderungswünsche noch abfragen");
                carried++;
                if (dropped.Length > 0) notes.Add(match.Current.Student.DisplayName + ": dieses Jahr nicht im Angebot – " + string.Join(", ", dropped));
            }
        }
        return new(updated, carried, notes.ToImmutable());
    }
}
