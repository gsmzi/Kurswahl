using System.Text.Json;
using GsmKurswahl.Domain;
using GsmKurswahl.Rules;

namespace GsmKurswahl.Application.Tests;

public sealed class DocumentGuidanceTests
{
    private static OfferCatalog LoadDemoCatalog()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "samples", "fachangebot-demo.json");
        if (!File.Exists(path))
            path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "samples", "fachangebot-demo.json"));
        return JsonSerializer.Deserialize<OfferCatalog>(File.ReadAllBytes(path), DocumentJson.Options)!;
    }

    private static StudentRecord Student(PriorEducation prerequisites) => new(
        SchemaVersions.StudentRecord,
        new(Guid.NewGuid(), "demo-012", "Testperson012, Demo", "10a", 2029, DepartureStatus.Active, prerequisites),
        "", "", true, 1, "demo-beratung", DateTimeOffset.UtcNow, null);

    private static void AssertJargonFree(string text)
    {
        foreach (var token in new[] { "PLAN-", "AGVO-", "GSM-", "CATALOG-", "PROFILE-", "GEO:", "GK:", "BIO/CH/PH", "BK / MU", "ETH / ER / KR", "needs_review", "profile_invalid" })
            Assert.DoesNotContain(token, text, StringComparison.Ordinal);
    }

    [Fact]
    public void CancelledGeographyLfProducesClearStepsAndAvoidsRedundantCourseCount()
    {
        var baseCatalog = LoadDemoCatalog();
        var catalog = baseCatalog with
        {
            Offers = [.. baseCatalog.Offers.Select(o => o.Id == "GEO-LF" ? o with { Status = OfferStatus.Cancelled } : o)]
        };
        var prereq = new PriorEducation(Knowledge.No, Knowledge.No, Knowledge.No, Knowledge.No, "ETH", [])
        {
            ContinuedLanguages = ["E", "F"],
            ReligionEthicsPermission = Knowledge.Yes,
            PermanentSportExemption = Knowledge.No
        };
        var student = Student(prereq);
        // Remaining after GEO-LF cancellation: D-LF, M-LF (2 LFs = 8 courses) + 32 other courses (>= 30).
        // Oral subjects: E + BIO -> Aufgabenfeld 2 (gesellschaftswissenschaftlich) is uncovered without GEO-LF.
        var remaining = new CourseChoice(2, Guid.NewGuid(), "demo-012", 2029, catalog.Version, ChoiceValidator.Version, 2,
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, SubmissionStatus.Draft, ElectionPhase.Preliminary,
            [
                new("D-LF", "D", CourseType.Lf, CourseVariant.Normal, [1, 2, 3, 4]),
                new("M-LF", "M", CourseType.Lf, CourseVariant.Normal, [1, 2, 3, 4]),
                new("E-BF", "E", CourseType.Bf, CourseVariant.Normal, [1, 2, 3, 4]),
                new("BIO-BF", "BIO", CourseType.Bf, CourseVariant.Normal, [1, 2, 3, 4]),
                new("CH-BF", "CH", CourseType.Bf, CourseVariant.Normal, [1, 2, 3, 4]),
                new("G-BF", "G", CourseType.Bf, CourseVariant.Normal, [1, 2, 3, 4]),
                new("GK-BF", "GK", CourseType.Bf, CourseVariant.Normal, [1, 2]),
                new("BK-BF", "BK", CourseType.Bf, CourseVariant.Normal, [1, 2, 3, 4]),
                new("ETH-BF", "ETH", CourseType.Bf, CourseVariant.Normal, [1, 2, 3, 4]),
                new("SP-BF", "SP", CourseType.Bf, CourseVariant.Normal, [1, 2, 3, 4]),
                new("PSY-WF", "PSY", CourseType.Elective, CourseVariant.Normal, [1, 2]),
                new("SIA-SK", "SIA", CourseType.Seminar, CourseVariant.Normal, [1, 2])
            ],
            ["E", "BIO"]);

        var guidance = DocumentGuidance.BuildReselection(student, remaining, catalog, ["GEO-LF"]);

        Assert.Null(guidance.SummaryNote);
        Assert.Contains(guidance.Steps, s => s.Heading == "Neues Leistungsfach (HJ 1–4)" && s.Options is not null && s.Options.Contains("Wählbare Leistungsfächer:"));
        Assert.Contains(guidance.Steps, s => s.Heading == "Pflichtfach Geographie (HJ 3 und 4)" && s.Text.Contains("nicht mehr dein Leistungsfach"));
        Assert.Contains(guidance.Steps, s => s.Heading == "Prüfungsfächer (Abitur)" && s.Options is not null && s.Options.Contains("gesellschaftswissenschaftliches Aufgabenfeld"));
        Assert.DoesNotContain(guidance.Steps, s => s.Heading.Contains("Mindestzahl 42"));
        foreach (var step in guidance.Steps)
        {
            AssertJargonFree(step.Heading);
            AssertJargonFree(step.Text);
            if (step.Options is not null) AssertJargonFree(step.Options);
        }
    }

    [Fact]
    public void CancelledBilingualBioLfWithOneCoreLfRequiresCoreLfAndExcludesRestrictedOptions()
    {
        var baseCatalog = LoadDemoCatalog();
        var catalog = baseCatalog with
        {
            Offers = [.. baseCatalog.Offers.Select(o => o.Id == "BIO-LF-BILI" ? o with { Status = OfferStatus.Cancelled } : o)]
        };
        var prereq = new PriorEducation(Knowledge.No, Knowledge.No, Knowledge.No, Knowledge.Yes, "ETH", [])
        {
            ContinuedLanguages = ["E", "F"], // L, I, INF are NOT allowed for this student
            ReligionEthicsPermission = Knowledge.Yes,
            PermanentSportExemption = Knowledge.No
        };
        var student = Student(prereq);
        // Remaining LFs: M (core) + W (non-core). BIO-LF-BILI cancelled -> 1 core LF needed.
        // Also no other science chosen yet, so Naturwissenschaft (HJ 1-4) task is open.
        var remaining = new CourseChoice(2, Guid.NewGuid(), "demo-012", 2029, catalog.Version, ChoiceValidator.Version, 2,
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, SubmissionStatus.Draft, ElectionPhase.Preliminary,
            [
                new("M-LF", "M", CourseType.Lf, CourseVariant.Normal, [1, 2, 3, 4]),
                new("W-LF", "W", CourseType.Lf, CourseVariant.Normal, [1, 2, 3, 4]),
                new("D-BF", "D", CourseType.Bf, CourseVariant.Normal, [1, 2, 3, 4]),
                new("E-BF", "E", CourseType.Bf, CourseVariant.Normal, [1, 2, 3, 4]),
                new("F-BF", "F", CourseType.Bf, CourseVariant.Normal, [1, 2, 3, 4]),
                new("G-BF", "G", CourseType.Bf, CourseVariant.Normal, [1, 2, 3, 4]),
                new("GK-BF", "GK", CourseType.Bf, CourseVariant.Normal, [1]),
                new("GEO-BF", "GEO", CourseType.Bf, CourseVariant.Normal, [3]),
                new("BK-BF", "BK", CourseType.Bf, CourseVariant.Normal, [1, 2, 3, 4]),
                new("ETH-BF", "ETH", CourseType.Bf, CourseVariant.Normal, [1, 2, 3, 4]),
                new("SP-BF", "SP", CourseType.Bf, CourseVariant.Normal, [1, 2, 3, 4])
            ],
            ["D", "E"]);

        var guidance = DocumentGuidance.BuildReselection(student, remaining, catalog, ["BIO-LF-BILI"]);

        var lfStep = Assert.Single(guidance.Steps, s => s.Heading == "Neues Leistungsfach (HJ 1–4)");
        Assert.Contains("Kernfächern", lfStep.Text);
        Assert.NotNull(lfStep.Options);
        Assert.Contains("Biologie", lfStep.Options);
        Assert.DoesNotContain("Latein", lfStep.Options);
        Assert.DoesNotContain("Italienisch", lfStep.Options);
        Assert.DoesNotContain("Geschichte", lfStep.Options);
        Assert.Contains(guidance.Steps, s => s.Heading == "Naturwissenschaft (HJ 1–4)");
        foreach (var step in guidance.Steps)
        {
            AssertJargonFree(step.Heading);
            AssertJargonFree(step.Text);
            if (step.Options is not null) AssertJargonFree(step.Options);
        }
    }

    [Fact]
    public void CancelledElectiveHandlesBothValidRemainingChoiceAndExactShortfall()
    {
        var baseCatalog = LoadDemoCatalog();
        var catalog = baseCatalog with
        {
            Offers = [.. baseCatalog.Offers.Select(o => o.Id == "PSY-WF" ? o with { Status = OfferStatus.Cancelled } : o)]
        };
        var prereq = new PriorEducation(Knowledge.No, Knowledge.No, Knowledge.No, Knowledge.No, "ETH", [])
        {
            ContinuedLanguages = ["E", "F"],
            ReligionEthicsPermission = Knowledge.Yes,
            PermanentSportExemption = Knowledge.No
        };
        var student = Student(prereq);
        CourseSelection[] baseSelections =
        [
            new("D-LF", "D", CourseType.Lf, CourseVariant.Normal, [1, 2, 3, 4]),
            new("M-LF", "M", CourseType.Lf, CourseVariant.Normal, [1, 2, 3, 4]),
            new("E-LF", "E", CourseType.Lf, CourseVariant.Normal, [1, 2, 3, 4]),
            new("BIO-BF", "BIO", CourseType.Bf, CourseVariant.Normal, [1, 2, 3, 4]),
            new("CH-BF", "CH", CourseType.Bf, CourseVariant.Normal, [1, 2, 3, 4]),
            new("G-BF", "G", CourseType.Bf, CourseVariant.Normal, [1, 2, 3, 4]),
            new("GK-BF", "GK", CourseType.Bf, CourseVariant.Normal, [1, 2]),
            new("GEO-BF", "GEO", CourseType.Bf, CourseVariant.Normal, [3, 4]),
            new("BK-BF", "BK", CourseType.Bf, CourseVariant.Normal, [1, 2, 3, 4]),
            new("ETH-BF", "ETH", CourseType.Bf, CourseVariant.Normal, [1, 2, 3, 4]),
            new("SP-BF", "SP", CourseType.Bf, CourseVariant.Normal, [1, 2, 3, 4])
        ];
        // 3a: still 42 courses (includes F-BF)
        var validChoice = new CourseChoice(2, Guid.NewGuid(), "demo-012", 2029, catalog.Version, ChoiceValidator.Version, 2,
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, SubmissionStatus.Draft, ElectionPhase.Preliminary,
            [.. baseSelections, new("F-BF", "F", CourseType.Bf, CourseVariant.Normal, [1, 2, 3, 4])],
            ["BIO", "G"]);
        var stillValid = DocumentGuidance.BuildReselection(student, validChoice, catalog, ["PSY-WF"]);
        Assert.Empty(stillValid.Steps);
        Assert.NotNull(stillValid.SummaryNote);
        Assert.Contains("weiterhin alle Pflichtbedingungen", stillValid.SummaryNote);

        // 3b: drops to 40 courses (12 LF + 28 other)
        var shortChoice = validChoice with { Selections = [.. baseSelections] };
        var withShortfall = DocumentGuidance.BuildReselection(student, shortChoice, catalog, ["PSY-WF"]);
        var extraStep = Assert.Single(withShortfall.Steps);
        Assert.Equal("Zusätzliche Kurse (Mindestzahl 42)", extraStep.Heading);
        Assert.Contains("fehlen noch 2 weitere Halbjahreskurse", extraStep.Text);
        Assert.NotNull(extraStep.Options);
        AssertJargonFree(extraStep.Text);
        AssertJargonFree(extraStep.Options);
    }

    [Fact]
    public void ManualFollowUpWithMissingHistoryAvoidsRedundantExtraCourseStep()
    {
        var catalog = LoadDemoCatalog();
        var prereq = new PriorEducation(Knowledge.No, Knowledge.No, Knowledge.No, Knowledge.No, "ETH", [])
        {
            ContinuedLanguages = ["E", "F"],
            ReligionEthicsPermission = Knowledge.Yes,
            PermanentSportExemption = Knowledge.No
        };
        var student = Student(prereq);
        // 12 LF + 26 other = 38, missing G (4 semesters) -> projectedOther = 30, so only Pfichtfach Geschichte should appear.
        var choice = new CourseChoice(2, Guid.NewGuid(), "demo-012", 2029, catalog.Version, ChoiceValidator.Version, 2,
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, SubmissionStatus.Draft, ElectionPhase.Preliminary,
            [
                new("D-LF", "D", CourseType.Lf, CourseVariant.Normal, [1, 2, 3, 4]),
                new("M-LF", "M", CourseType.Lf, CourseVariant.Normal, [1, 2, 3, 4]),
                new("E-LF", "E", CourseType.Lf, CourseVariant.Normal, [1, 2, 3, 4]),
                new("BIO-BF", "BIO", CourseType.Bf, CourseVariant.Normal, [1, 2, 3, 4]),
                new("CH-BF", "CH", CourseType.Bf, CourseVariant.Normal, [1, 2, 3, 4]),
                new("GK-BF", "GK", CourseType.Bf, CourseVariant.Normal, [1, 2, 3, 4]),
                new("GEO-BF", "GEO", CourseType.Bf, CourseVariant.Normal, [3, 4]),
                new("BK-BF", "BK", CourseType.Bf, CourseVariant.Normal, [1, 2, 3, 4]),
                new("ETH-BF", "ETH", CourseType.Bf, CourseVariant.Normal, [1, 2, 3, 4]),
                new("SP-BF", "SP", CourseType.Bf, CourseVariant.Normal, [1, 2, 3, 4])
            ],
            ["BIO", "GK"]);

        var guidance = DocumentGuidance.BuildReselection(student, choice, catalog, []);
        var step = Assert.Single(guidance.Steps);
        Assert.Equal("Pflichtfach Geschichte (HJ 1–4)", step.Heading);
        AssertJargonFree(step.Heading);
        AssertJargonFree(step.Text);
    }

    [Fact]
    public void SheetNeverSaysEverythingIsFulfilledWhileARuleIsViolated()
    {
        // The persons of the demo year with every possible oral plan, also as bilingual pupils with biology as an extra basic
        // course in either variant; every course that can be cancelled is cancelled once.
        var catalog = LoadDemoCatalog(); var violated = 0; var fulfilled = 0; var oralOnly = 0;
        foreach (var row in DemoCohort.Create(catalog))
        {
            var variants = new List<(StudentRecord Student, CourseChoice Choice)> { (row.Record, row.Choice) };
            if (!row.Choice.Selections.Any(s => s.SubjectId == "BIO" && s.Type == CourseType.Lf))
                foreach (var variant in new[] { CourseVariant.Bilingual, CourseVariant.Normal })
                    variants.Add((row.Record with { Student = row.Record.Student with { Prerequisites = row.Record.Student.Prerequisites with { ContinuousBilingual = Knowledge.Yes } } },
                        row.Choice with { Selections = [.. row.Choice.Selections.Where(s => s.SubjectId is not ("BIO" or "CH")), new(variant == CourseVariant.Bilingual ? "BIO-BF-BILI" : "BIO-BF", "BIO", CourseType.Bf, variant, [1, 2, 3, 4]), new("CH-BF", "CH", CourseType.Bf, CourseVariant.Normal, [1, 2, 3, 4])] }));
            foreach (var (student, choice) in variants)
            {
                var profile = new ProfileContext(ProfileStatus.Verified, student.Student.Prerequisites);
                foreach (var oral in AcademicRules.ExamOptions(choice, catalog, profile))
                foreach (var cancelled in choice.Selections.Select(s => catalog.Offers.Single(o => o.Id == s.OfferId)).Where(PlanningPresentation.CanCancel))
                {
                    var offer = catalog with { Offers = [.. catalog.Offers.Select(o => o.Id == cancelled.Id ? o with { Status = OfferStatus.Cancelled } : o)] };
                    var remaining = choice with { PlannedOralSubjects = [oral.First, oral.Second], Selections = [.. choice.Selections.Where(s => s.OfferId != cancelled.Id)] };
                    var validation = new ChoiceValidator().Validate(remaining with { OfferVersion = offer.Version, RuleVersion = ChoiceValidator.Version }, offer, profile);
                    var guidance = DocumentGuidance.BuildReselection(student, remaining, offer, [cancelled.Id]);
                    if (validation.Status != ReviewStatus.Invalid) { fulfilled++; Assert.Empty(guidance.Steps); Assert.Contains("erfüllt weiterhin alle Pflichtbedingungen", guidance.SummaryNote); continue; }
                    violated++; Assert.NotEmpty(guidance.Steps); Assert.Null(guidance.SummaryNote);
                    // A missing compulsory subject is named, not only something else.
                    foreach (var subject in validation.Messages.Where(m => m.Rule.Id == "AGVO-REQUIRED" && m.SubjectIds.Length == 1).Select(m => offer.Subjects.Single(s => s.Id == m.SubjectIds[0]).Name))
                        Assert.Contains(guidance.Steps, s => (s.Heading + s.Text + s.Options).Contains(subject) || s.Heading.StartsWith("Prüfungsfächer"));
                    if (guidance.Steps.FirstOrDefault(s => s.Heading == "Mündliches Prüfungsfach Biologie") is { } step)
                    {
                        oralOnly++; Assert.Contains(cancelled.Id == "BIO-BF" ? "Biologie weiter möglich als: Biologie (Basisfach bilingual, HJ 1–4)" : "Biologie weiter möglich als: Biologie (Basisfach, HJ 1–4)", step.Options);
                        AssertJargonFree(step.Heading); AssertJargonFree(step.Text); AssertJargonFree(step.Options!);
                    }
                }
            }
        }
        Assert.True(violated > 500 && fulfilled > 50 && oralOnly > 50, $"{violated} verletzt, {fulfilled} erfüllt, {oralOnly} nur mündlich");
    }

    [Fact]
    public void FormatControlSheetMessagesStripsRuleIdsAndTechnicalTokens()
    {
        var catalog = LoadDemoCatalog();
        var ruleTrust = ChoiceValidator.Definitions.Single(d => d.Id == "PROFILE-TRUST");
        var ruleOral = ChoiceValidator.Definitions.Single(d => d.Id == "PLAN-ORAL");
        var ruleReq = ChoiceValidator.Definitions.Single(d => d.Id == "AGVO-REQUIRED");
        var ruleHours = ChoiceValidator.Definitions.Single(d => d.Id == "PLAN-HOURS");
        var ruleExam = ChoiceValidator.Definitions.Single(d => d.Id == "AGVO-EXAM");
        var validation = new ValidationResult(ReviewStatus.Invalid,
        [
            new(ruleTrust, [], [], "Kein verifiziertes persönliches Profil; Profilstatus: Missing", "Klärung"),
            new(ruleOral, [], [], "PLAN-ORAL: Deutsch, Mathematik und alle drei Aufgabenfelder müssen abgedeckt sein.", "Planen"),
            new(ruleExam, [], [], "Die belegten Kurse ergeben keine mögliche mündliche Zweierkombination für Deutsch, Mathematik und alle Aufgabenfelder.", "Planen"),
            new(ruleReq, ["GEO"], [3, 4], "GEO: Pflichtbelegung fehlt.", "Belegen"),
            new(ruleHours, [], [], "Durchschnitt 31 Wochenstunden; Planungsrichtwert 32, kein automatischer Rechtsverstoß.", "Prüfen")
        ]);

        var formatted = DocumentGuidance.FormatControlSheetMessages(validation, catalog);

        Assert.Equal(2, formatted.Violations.Length); // PLAN-ORAL + GEO; AGVO-EXAM deduplicated
        Assert.Single(formatted.Hints); // PROFILE-TRUST suppressed, PLAN-HOURS kept
        foreach (var text in formatted.Violations.Concat(formatted.Hints))
            AssertJargonFree(text);
        Assert.Contains(formatted.Violations, v => v.StartsWith("Geographie:", StringComparison.Ordinal));
        Assert.Contains(formatted.Hints, h => h.Contains("Planungsrichtwert sind 32 Wochenstunden", StringComparison.Ordinal));
    }

    [Fact]
    public void SingleOralSubjectMissingFourSemestersNamesExactSubjectNotGenericPair()
    {
        var catalog = LoadDemoCatalog();
        var ruleReq = ChoiceValidator.Definitions.Single(d => d.Id == "AGVO-REQUIRED");
        var validation = new ValidationResult(ReviewStatus.Invalid,
        [
            new(ruleReq, ["ETH"], [3, 4], "ETH: Durchgehende Belegung erforderlich.", "Belegen"),
            new(ruleReq, ["ETH", "ER", "KR"], [1, 2, 3, 4], "Religion/Ethik: Durchgehende Belegung erforderlich.", "Belegen")
        ]);
        var formatted = DocumentGuidance.FormatControlSheetMessages(validation, catalog);
        Assert.Contains(formatted.Violations, v => v.StartsWith("Ethik:", StringComparison.Ordinal));
        Assert.Contains(formatted.Violations, v => v.StartsWith("Religion oder Ethik:", StringComparison.Ordinal));
    }
}
