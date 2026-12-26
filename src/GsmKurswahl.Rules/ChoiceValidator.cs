using System.Collections.Immutable;
using GsmKurswahl.Domain;

namespace GsmKurswahl.Rules;

public sealed record Availability(bool CanSelect, ReviewStatus Status, string Explanation);

public sealed class ChoiceValidator
{
    public const string Version = "m2-2";
    public static readonly ImmutableArray<RuleDefinition> Definitions =
    [
        .. AcademicRules.Definitions,
        new("GSM-RELIGION-CONFESSION", "Kein Wechsel zwischen evangelischer und katholischer Religion gegenüber Klasse 10", "GSM-Nutzerfestlegungen 11.11.2026 und 09.12.2026", "ER/KR: Angebot, Belegung und Prüfungsplanung beider Programme", Version, ReviewStatus.Invalid),
        new("PROFILE-TRUST", "Vertrauenswürdiges Einzelprofil fehlt", "Pflichtenheft §5a", "Alle Schülerwahlen", Version, ReviewStatus.NeedsReview),
        new("OFFER-VERSION", "Jahrgang und Angebots-/Regelversion", "Pflichtenheft §§4,8", "Alle Wahlen", Version, ReviewStatus.Invalid),
        new("OFFER-SELECTION", "Angebot, Variante und Halbjahre", "Pflichtenheft §§4,8", "Jede Belegung", Version, ReviewStatus.Invalid),
        new("SUBJECT-DUPLICATE", "Keine doppelte Fachbelegung", "Pflichtenheft §6 Nr.1,7", "Alle Fächer/Varianten", Version, ReviewStatus.Invalid),
        new("PREREQUISITE-NO", "Persönliche Voraussetzung nicht erfüllt", "Pflichtenheft §§4,5; AGVO §13 Abs.1 Nr.3", "INF/I/bilingual/Sprachlaufbahn", Version, ReviewStatus.Invalid),
        new("PREREQUISITE-UNKNOWN", "Persönliche Voraussetzung ungeklärt", "Pflichtenheft §§5,5a; GSM-Nutzerfestlegung 11.11.2026", "INF/I/bilingual/Religionswahl", Version, ReviewStatus.NeedsReview),
        .. CatalogRules.Definitions,
        .. ChoiceWorkflow.Definitions
    ];

    public Availability GetAvailability(CourseOffer offer, ProfileContext profile, OfferCatalog? catalog = null)
    {
        var violation = CatalogRules.Check(offer).FirstOrDefault();
        if (violation is not null)
            return new(false, ReviewStatus.Invalid, $"{violation.Rule.Id}: {violation.Explanation} Bitte an die Oberstufenberatung wenden.");
        if (offer.Status is not (OfferStatus.Offered or OfferStatus.Established))
            return new(false, ReviewStatus.Invalid, "Dieses Angebot ist geplant oder nicht zustande gekommen und nicht freigegeben.");
        if (offer.SubjectId == "SP" && offer.Type == CourseType.Lf)
        {
            if (profile.Status != ProfileStatus.Verified)
                return new(false, ReviewStatus.NeedsReview, "LF Sport ist erst mit geprüften Schuldaten wählbar. Bitte an die Oberstufenberatung wenden.");
            if (AcademicRules.WithSportDefault(profile.Prerequisites) is not { PermanentSportExemption: Knowledge.No, SportExemptSemesters: { Length: 0 } })
                return new(false, ReviewStatus.NeedsReview, "LF Sport ist mit einer dauerhaften oder teilweisen Sportbefreiung nicht wählbar; Sonderfall mit Oberstufenberatung klären.");
        }
        if (AcademicRules.LanguageExcluded(offer.SubjectId, profile, catalog))
            return new(false, ReviewStatus.Invalid, $"Nicht in deiner bestätigten Sprachlaufbahn ({string.Join(", ", AcademicRules.Languages(profile, catalog))}). Kurse in einer Fremdsprache setzen Unterricht spätestens ab Klasse 8 voraus (AGVO § 13 Abs. 1 Nr. 3). Stimmt die Angabe nicht, bitte an die Oberstufenberatung wenden.");
        if (offer.SubjectId is "ER" or "KR")
        {
            if (ReligionSubjectUnknown(profile))
                return new(true, ReviewStatus.NeedsReview, "Religion/Ethik-Fach aus Klasse 10 ist unbekannt oder nicht bestätigt. Beide Religionsfächer und Ethik bleiben vorläufig wählbar; bitte mit der Oberstufenberatung klären.");
            // Nutzerentscheidung 09.12.2026: nach Ethik in Klasse 10 sind beide Religionsfächer wählbar
            // (AGVO § 11 Abs. 2, § 21 Abs. 2 Nr. 4; KOE 2026 Kap. 3.3/8.6.3). Hinweis über AGVO-RELIGION.
            if (profile.Prerequisites.ReligionEthicsGrade10 is "ER" or "KR" && profile.Prerequisites.ReligionEthicsGrade10 != offer.SubjectId)
                return new(false, ReviewStatus.Invalid, "Nach evangelischer Religion in Klasse 10 ist katholische Religion nicht wählbar und umgekehrt. Ethik bleibt wählbar. Stimmt die Profilangabe nicht, bitte an die Oberstufenberatung wenden.");
        }
        if (offer.Requirements.IsEmpty) return new(true, ReviewStatus.NeedsReview, "Vorläufig wählbar; fachliche Freigabe für den Jahrgang steht aus.");
        if (profile.Status != ProfileStatus.Verified)
            return new(false, ReviewStatus.NeedsReview, "Persönliche Voraussetzung ungeprüft. Bitte an die Oberstufenberatung wenden.");
        var states = offer.Requirements.Select(r => (Requirement: r, State: r switch
        {
            Requirement.ItalianProfile => profile.Prerequisites.ItalianProfile,
            Requirement.ContinuousBilingual => profile.Prerequisites.ContinuousBilingual,
            Requirement.Informatics => Either(profile.Prerequisites.InformaticsBridge, profile.Prerequisites.InformaticsImp),
            _ => Knowledge.Unknown
        })).ToArray();
        // Name the missing prerequisite: „nicht erfüllt“ alone gives nobody a hint what to check.
        if (states.FirstOrDefault(s => s.State == Knowledge.No) is { State: Knowledge.No } missing)
            return new(false, ReviewStatus.Invalid, $"Nur wählbar mit {RequirementName(missing.Requirement)}; laut Schuldaten nicht erfüllt. Stimmt die Angabe nicht, bitte an die Oberstufenberatung wenden.");
        if (states.Where(s => s.State == Knowledge.Unknown).Select(s => (Requirement?)s.Requirement).FirstOrDefault() is { } open)
            return new(false, ReviewStatus.NeedsReview, $"Nur wählbar mit {RequirementName(open)}; diese Angabe fehlt noch in den Schuldaten. Bitte mit der Oberstufenberatung klären.");
        return new(true, ReviewStatus.NeedsReview, "Vorbildung erfüllt; vollständige Rechtsprüfung steht aus.");
    }

    private static string RequirementName(Requirement requirement) => requirement switch
    {
        Requirement.ItalianProfile => "Italienisch als dritter Fremdsprache (Profilfach)",
        Requirement.ContinuousBilingual => "durchgehend besuchtem bilingualem Zug",
        Requirement.Informatics => "IMP oder dem Brückenkurs Informatik",
        _ => "einer besonderen Vorbildung"
    };
    private static bool ReligionSubjectUnknown(ProfileContext profile) => profile.Status != ProfileStatus.Verified
        || profile.Prerequisites.ReligionEthicsGrade10 is not ("ER" or "KR" or "ETH");

    public ValidationResult Validate(CourseChoice choice, OfferCatalog catalog, ProfileContext profile)
    {
        ModelGuard.Choice(choice);
        ModelGuard.Catalog(catalog);
        var messages = ImmutableArray.CreateBuilder<RuleMessage>();
        void Add(string id, string explanation, string remedy, string? subject = null, ImmutableArray<int> semesters = default) =>
            messages.Add(new(Definitions.Single(d => d.Id == id), subject is null ? [] : [subject], semesters.IsDefault ? [] : semesters, explanation, remedy));
        messages.AddRange(AcademicRules.Check(choice, catalog, profile));
        if (profile.Status != ProfileStatus.Verified)
            Add("PROFILE-TRUST", "Kein verifiziertes persönliches Profil; Profilstatus: " + profile.Status, "Oberstufenberatung kontaktieren. Entwurf bleibt vorläufig.");
        if (choice.GraduationYear != catalog.GraduationYear || choice.OfferVersion != catalog.Version || choice.RuleVersion != Version)
            Add("OFFER-VERSION", "Jahrgang, Angebotsversion oder Regelversion weicht ab.", "Vorhandenen Entwurf erhalten und Version durch Oberstufenberatung klären lassen.");
        foreach (var selection in choice.Selections)
        {
            var offer = catalog.Offers.SingleOrDefault(o => o.Id == selection.OfferId);
            ImmutableArray<RuleMessage> catalogViolations = offer is null ? [] : CatalogRules.Check(offer);
            foreach (var violation in catalogViolations) messages.Add(violation with { Semesters = selection.Semesters });
            if (offer is null || offer.SubjectId != selection.SubjectId || offer.Type != selection.Type || offer.Variant != selection.Variant
                || selection.Semesters.Any(s => !offer.Schedule.Any(h => h.Semester == s))
                || (offer.Type == CourseType.Lf && selection.Semesters.Length != 4)
                || (offer.Type == CourseType.Seminar && !selection.Semesters.Order().SequenceEqual(offer.Schedule.Select(h => h.Semester).Order())))
            {
                Add("OFFER-SELECTION", "Belegung passt nicht zum konfigurierten Angebot.", "Fach, Kursart, Variante und Halbjahre kontrollieren.", selection.SubjectId, selection.Semesters);
                continue;
            }
            if (!catalogViolations.IsEmpty) continue;
            var availability = GetAvailability(offer, profile, catalog);
            if (availability.CanSelect && offer.SubjectId is "ER" or "KR" && ReligionSubjectUnknown(profile))
                Add("PREREQUISITE-UNKNOWN", availability.Explanation, "Klasse-10-Fach durch die Oberstufenberatung bestätigen lassen.", selection.SubjectId, selection.Semesters);
            if (!availability.CanSelect)
                Add(offer.Status is not (OfferStatus.Offered or OfferStatus.Established) ? "OFFER-SELECTION"
                    : availability.Status != ReviewStatus.Invalid ? "PREREQUISITE-UNKNOWN"
                    : offer.SubjectId is "ER" or "KR" ? "GSM-RELIGION-CONFESSION" : "PREREQUISITE-NO",
                    availability.Explanation, "Angebot/Vorbildung mit der Oberstufenberatung klären.", selection.SubjectId, selection.Semesters);
        }
        var oralCandidates = ChoiceWorkflow.OralCandidates(choice, catalog, profile);
        if (choice.PlannedOralSubjects.Length != 2 || choice.PlannedOralSubjects.Any(s => !oralCandidates.Contains(s))
            || ChoiceWorkflow.OralError(choice, catalog, profile) is not null)
        {
            var switchedRelOral = choice.PlannedOralSubjects.FirstOrDefault(s => s is "ETH" or "ER" or "KR"
                && profile.Status == ProfileStatus.Verified && profile.Prerequisites.ReligionEthicsGrade10 is { } g10 && g10 != s
                && profile.Prerequisites.ReligionEthicsExamPermission == Knowledge.No);
            var explanation = switchedRelOral is not null
                ? $"{switchedRelOral} wurde in Klasse 10 nicht besucht ({profile.Prerequisites.ReligionEthicsGrade10}): Laut Oberstufenberatung ist es nicht als mündliches Prüfungsfach möglich (AGVO § 21 Abs. 2 Nr. 4/5)."
                : ChoiceWorkflow.OralError(choice, catalog, profile) ?? "Mündliche Prüfungsplanung passt nicht zu den Leistungsfächern, zum Angebot oder zu den persönlichen Voraussetzungen.";
            messages.Add(new(Definitions.Single(d => d.Id == "PLAN-ORAL"), choice.PlannedOralSubjects, [],
                explanation, "Zwei zulässige Basisfächer für die mündliche Prüfung planen."));
        }
        foreach (var duplicate in choice.Selections.GroupBy(s => s.SubjectId).Where(g => g.Count() > 1))
            Add("SUBJECT-DUPLICATE", "Dasselbe Fach wurde mehrfach als Kursart oder Variante gewählt.", "Eine eindeutige Fachbelegung wählen; Sonderfälle administrativ klären.", duplicate.Key);
        // Valid means: no rule objects and nothing is left to clarify. It is a formal check, not a release by the school.
        return new(messages.Any(m => m.Rule.Severity == ReviewStatus.Invalid) ? ReviewStatus.Invalid
            : messages.Count > 0 ? ReviewStatus.NeedsReview : ReviewStatus.Valid, messages.ToImmutable());
    }

    public static ImmutableArray<SemesterSummary> Summarize(CourseChoice choice, OfferCatalog catalog) =>
        Enumerable.Range(1, 4).Select(semester =>
        {
            var selected = choice.Selections.Where(s => s.Semesters.Contains(semester)).ToArray();
            return new SemesterSummary(semester, selected.Length, selected.Sum(s => catalog.Offers.FirstOrDefault(o => o.Id == s.OfferId)?.Schedule.FirstOrDefault(h => h.Semester == semester)?.WeeklyHours ?? 0));
        }).ToImmutableArray();

    private static Knowledge Either(Knowledge a, Knowledge b) => a == Knowledge.Yes || b == Knowledge.Yes
        ? Knowledge.Yes : a == Knowledge.No && b == Knowledge.No ? Knowledge.No : Knowledge.Unknown;
}
