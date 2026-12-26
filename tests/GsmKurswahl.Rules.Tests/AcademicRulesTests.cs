using System.Collections.Immutable;
using GsmKurswahl.Domain;
using GsmKurswahl.Tests;

namespace GsmKurswahl.Rules.Tests;

// Pflichtenheft §6; AGVO §§12/13/17/21. These are structural checks, not legal release.
public class AcademicRulesTests
{
    [Theory]
    [InlineData(36, false)]
    [InlineData(37, false)]
    [InlineData(38, true)]
    public void UpperHoursWarningUsesStrictSemesterThreshold(int hours, bool warning)
    {
        // Nutzerfestlegung 29.10.2026: Hinweis, keine automatische Ablehnung.
        var offers = new[] { "D", "M", "E", "G" }.Select(s => TestData.Offer(s + "-BF", s)
            with { Schedule = [new(1, 9), new(2, 9), new(3, 9), new(4, 9)] }).ToList();
        if (hours > 36) offers.Add(TestData.Offer("BIO-BF", "BIO") with { Schedule = [new(1, hours - 36), new(3, hours - 36)] });
        var catalog = TestData.WorkflowCatalog with { Offers = [.. offers] };
        var choice = TestData.Choice with { Selections = [.. offers.Select(TestData.Select)] };
        var messages = Check(choice, catalog: catalog).Messages.Where(m => m.Rule.Id == "GSM-HOURS-UPPER").ToArray();
        Assert.Equal(warning, messages.Length > 0);
        if (warning)
        {
            Assert.Equal(new[] { 1, 3 }, messages[0].Semesters);
            Assert.Equal(ReviewStatus.NeedsReview, messages[0].Rule.Severity);
            Assert.Contains("38 Wochenstunden", messages[0].Explanation);
        }
    }

    [Theory]
    [InlineData("ETH", "KR", true)]
    [InlineData("ETH", "ER", true)]
    [InlineData("KR", "ER", true)]
    [InlineData("ETH", "KR", false)]
    [InlineData("ETH", "ER", false)]
    [InlineData("KR", "ER", false)]
    public void ReligionSubjectsCannotOverlapButSequentialChangeIsNotParallel(string first, string second, bool overlap)
    {
        // Nutzerfestlegung 29.10.2026; Pflichtenheft §6 Nr.9.
        var c = Complete with { Selections = [.. Complete.Selections.Where(s => s.SubjectId != "ETH"),
            new(first + "-BF", first, CourseType.Bf, CourseVariant.Normal, [1, 2]),
            new(second + "-BF", second, CourseType.Bf, CourseVariant.Normal, overlap ? [1, 2] : [3, 4])] };
        var before = c.Selections;
        var messages = AcademicRules.Check(c, TestData.WorkflowCatalog, Profile);
        Assert.Equal(overlap, messages.Any(m => m.Rule.Id == "GSM-RELIGION-EXCLUSIVE"));
        if (overlap)
        {
            var message = Assert.Single(messages.Where(m => m.Rule.Id == "GSM-RELIGION-EXCLUSIVE"));
            Assert.Equal(new[] { 1, 2 }, message.Semesters);
            Assert.Equal(ReviewStatus.Invalid, message.Rule.Severity);
            Assert.Contains(first, message.SubjectIds); Assert.Contains(second, message.SubjectIds);
        }
        Assert.Equal(before, c.Selections);
    }

    [Fact]
    public void MutuallyExclusiveReligionSubjectsAreNeverAnOralPair()
    {
        var catalog = TestData.WorkflowCatalog with { Subjects = TestData.WorkflowCatalog.Subjects.Add(new("KR", "KR")),
            Offers = TestData.WorkflowCatalog.Offers.Add(TestData.Offer("KR-BF", "KR")) };
        var c = Choice("D-LF", "M-LF", "W-LF", "ETH-BF") with { PlannedOralSubjects = ["ETH", "KR"] };
        c = c with { Selections = c.Selections.Add(TestData.Select(catalog.Offers.Single(o => o.Id == "KR-BF"))) };
        Assert.Contains("GSM-RELIGION-EXCLUSIVE", ChoiceWorkflow.OralError(c, catalog, Profile));
        Assert.DoesNotContain(AcademicRules.ExamOptions(c, catalog, Profile), o => AcademicRules.MutuallyExclusiveSubjects(o.First, o.Second));
    }

    // Nutzerentscheidung 26.12.2026: the ASV list carries no sport exemption; without an entry nobody counts as exempt.
    [Fact]
    public void WithoutAnEntryNobodyIsExemptFromSport()
    {
        ProfileContext With(System.Collections.Immutable.ImmutableArray<int>? semesters, Knowledge permanent, ProfileStatus status = ProfileStatus.Verified) =>
            new(status, Profile.Prerequisites with { SportExemptSemesters = semesters, PermanentSportExemption = permanent });
        var lf = TestData.Offer("SP-LF", "SP") with { Type = CourseType.Lf };
        bool Selectable(ProfileContext p) => new ChoiceValidator().GetAvailability(lf, p, TestData.WorkflowCatalog).CanSelect;
        var missing = With(null, Knowledge.Unknown);
        Assert.DoesNotContain(Check(Complete, missing).Messages, m => m.Rule.Id == "AGVO-SPORT"); Assert.True(Selectable(missing));
        // Entered as permanent, but without semesters: this stays open, and LF Sport stays blocked.
        var open = With(null, Knowledge.Yes);
        Assert.Contains("ohne Angabe der befreiten Halbjahre", Check(Complete, open).Messages.Single(m => m.Rule.Id == "AGVO-SPORT").Explanation); Assert.False(Selectable(open));
        // An entered exemption works as before, and without a trusted profile nothing is assumed.
        Assert.Contains(Check(Complete, With([3, 4], Knowledge.Unknown)).Messages, m => m.Rule.Id == "AGVO-SPORT-REPLACEMENT"); Assert.False(Selectable(With([3, 4], Knowledge.Unknown)));
        Assert.Contains(Check(Complete, ProfileContext.Missing).Messages, m => m.Rule.Id == "AGVO-SPORT"); Assert.False(Selectable(ProfileContext.Missing));
    }

    private static ProfileContext Profile => new(ProfileStatus.Verified, PriorEducation.Unknown with
    {
        InformaticsImp = Knowledge.Yes, SportExemptSemesters = [], PermanentSportExemption = Knowledge.No,
        ReligionEthicsPermission = Knowledge.Yes, ReligionEthicsExamPermission = Knowledge.Yes
    });
    private static CourseChoice Choice(params string[] ids) => TestData.Choice with
    { Selections = [.. ids.Select(id => TestData.Select(TestData.WorkflowCatalog.Offers.Single(o => o.Id == id)))] };
    private static ValidationResult Check(CourseChoice c, ProfileContext? p = null, OfferCatalog? catalog = null) =>
        new ChoiceValidator().Validate(c, catalog ?? TestData.WorkflowCatalog, p ?? Profile);
    private static CourseChoice Complete => Choice("D-LF", "M-LF", "E-LF", "BIO-BF", "CH-BF", "G-BF", "BK-BF", "ETH-BF", "SP-BF", "GK-BF", "GEO-BF")
        with { PlannedOralSubjects = ["BIO", "G"] };

    // Nutzerentscheidung 10.11.2026: keine pauschalen Freigabehinweise mehr; eine vollständige Wahl mit geklärtem Profil ist formal gültig.
    [Fact] public void CompleteStructuralChoiceWithClarifiedProfileHasNoViolation()
    {
        var result = Check(Complete);
        Assert.DoesNotContain(result.Messages, m => m.Rule.Severity == ReviewStatus.Invalid);
        Assert.DoesNotContain(result.Messages, m => m.Rule.Id is "M2-RELEASE" or "AGVO-CREDIT" or "AGVO-ELECTION");
        Assert.Equal(result.Messages.IsEmpty ? ReviewStatus.Valid : ReviewStatus.NeedsReview, result.Status);
        Assert.Equal(ReviewStatus.NeedsReview, Check(Complete, ProfileContext.Missing).Status);
        Assert.NotEmpty(AcademicRules.ExamOptions(Complete, TestData.WorkflowCatalog, Profile));
    }
    [Fact] public void MissingOralSelectionIsReportedAsInvalidPlanOral() =>
        Assert.Contains(Check(Complete with { PlannedOralSubjects = [] }).Messages, m => m.Rule.Id == "PLAN-ORAL");
    [Fact] public void AtLeastTwoCoreLfAreRequired()
    {
        var c = Choice("D-LF", "W-LF");
        Assert.Contains(Check(c).Messages, m => m.Rule.Id == "AGVO-LF");
    }
    [Fact] public void MinimumNeedsThirtyNonLfCourses() =>
        Assert.Contains(Check(Choice("D-LF", "M-LF", "E-LF")).Messages, m => m.Rule.Id == "AGVO-COURSES");
    [Fact] public void MissingHistoryIsIdentifiedBySubjectAndSemesters()
    {
        var c = Complete with { Selections = [.. Complete.Selections.Where(s => s.SubjectId != "G")] };
        var message = Assert.Single(Check(c).Messages.Where(m => m.Rule.Id == "AGVO-REQUIRED" && m.SubjectIds.Contains("G")));
        Assert.Equal(new[] { 1, 2, 3, 4 }, message.Semesters);
    }
    [Theory] [InlineData(false)] [InlineData(true)]
    public void EconomicsChangesGkAndGeoRequirements(bool economics)
    {
        var c = economics ? Choice("E-LF", "BIO-LF", "W-LF", "D-BF", "M-BF") : Choice("D-LF", "M-LF", "E-LF");
        var required = ChoiceWorkflow.Required(c);
        Assert.Equal(economics ? new[] { 1 } : [1, 2], required.Single(r => r.SubjectId == "GK").Semesters);
        Assert.Equal(economics ? new[] { 3 } : [3, 4], required.Single(r => r.SubjectId == "GEO").Semesters);
        Assert.Equal(new[] { 1, 2, 3, 4 }, ChoiceWorkflow.OralSemesters(c, "GK"));
    }

    [Theory]
    [InlineData(false, "GK")]
    [InlineData(true, "GK")]
    [InlineData(false, "GEO")]
    [InlineData(true, "GEO")]
    [InlineData(false, "BK")]
    [InlineData(true, "BK")]
    public void AllSemesterSubsetsRespectSchoolYearsAndExactEconomicsException(bool economics, string subject)
    {
        // Pflichtenheft §§4,6 Nr.12; AGVO §10; Nutzerpräzisierung 28.10.2026.
        for (var mask = 1; mask < 16; mask++)
        {
            var semesters = Enumerable.Range(1, 4).Where(h => (mask & (1 << (h - 1))) != 0).ToImmutableArray();
            var c = economics ? Choice("D-LF", "M-LF", "W-LF") : Choice("D-LF", "M-LF", "E-LF");
            c = c with { Selections = c.Selections.Add(new(subject + "-BF", subject, CourseType.Bf, CourseVariant.Normal, semesters)) };
            var requiresFirstPair = !(economics && subject == "GK");
            var requiresSecondPair = !(economics && subject == "GEO");
            var invalid = (requiresFirstPair && semesters.Contains(1) != semesters.Contains(2))
                || (requiresSecondPair && semesters.Contains(3) != semesters.Contains(4));
            var issues = Check(c).Messages.Where(m => m.Rule.Id == "AGVO-SEMESTERS" && m.SubjectIds.Contains(subject)).ToArray();
            Assert.Equal(invalid, issues.Length > 0);
            if (invalid)
            {
                Assert.Equal(ReviewStatus.Invalid, issues[0].Rule.Severity);
                Assert.Equal(semesters.ToArray(), issues[0].Semesters.ToArray());
            }
        }
    }

    [Theory]
    [InlineData(new[] { 1 }, false)]
    [InlineData(new[] { 1, 2 }, false)]
    [InlineData(new[] { 1, 3, 4 }, true)]
    [InlineData(new[] { 1, 2, 3, 4 }, false)]
    public void GsmRejectsGkGapWithEconomicsWithoutRewritingChoice(int[] semesters, bool invalid)
    {
        var c = Choice("D-LF", "M-LF", "W-LF", "GK-BF");
        c = c with { Selections = [.. c.Selections.Select(s => s.SubjectId == "GK" ? s with { Semesters = [.. semesters] } : s)] };
        var before = System.Text.Json.JsonSerializer.Serialize(c, DocumentJson.Options);
        var issues = Check(c).Messages.Where(m => m.Rule.Id == "GSM-GK-CONTINUITY").ToArray();
        Assert.Equal(invalid, issues.Length > 0);
        if (invalid)
        {
            Assert.Equal(ReviewStatus.Invalid, Assert.Single(issues).Rule.Severity);
            Assert.Contains("GK", issues[0].SubjectIds);
            Assert.DoesNotContain(AcademicRules.ExamOptions(c, TestData.WorkflowCatalog, Profile), e => e.First == "GK" || e.Second == "GK");
        }
        Assert.Equal(before, System.Text.Json.JsonSerializer.Serialize(c, DocumentJson.Options));
    }

    [Fact]
    public void InvalidGkSelectionIsReportedWithoutChangingImportedChoice()
    {
        var c = Choice("D-LF", "M-LF", "W-LF", "GK-BF");
        c = c with { Selections = [.. c.Selections.Select(s => s.SubjectId == "GK" ? s with { Semesters = [1, 4] } : s)] };
        var before = System.Text.Json.JsonSerializer.Serialize(c, DocumentJson.Options);
        Assert.Contains(Check(c).Messages, m => m.Rule.Id == "AGVO-SEMESTERS" && m.SubjectIds.Contains("GK"));
        Assert.Equal(before, System.Text.Json.JsonSerializer.Serialize(c, DocumentJson.Options));
    }
    [Fact] public void InformaticsReplacesOnlySecondScience()
    {
        var inf = TestData.Offer("INF-BF", "INF") with { Requirements = [Requirement.Informatics] };
        var catalog = TestData.WorkflowCatalog with { Subjects = TestData.WorkflowCatalog.Subjects.Add(new("INF", "Informatik")), Offers = TestData.WorkflowCatalog.Offers.Add(inf) };
        var c = Complete with { Selections = [.. Complete.Selections.Where(s => s.SubjectId != "CH"), TestData.Select(inf)] };
        Assert.DoesNotContain(Check(c, catalog: catalog).Messages, m => m.Rule.Id == "AGVO-LANGUAGE-SCIENCE");
        c = c with { Selections = [.. c.Selections.Where(s => s.SubjectId != "BIO")] };
        Assert.Contains(Check(c, catalog: catalog).Messages, m => m.Rule.Id == "AGVO-LANGUAGE-SCIENCE");
    }
    [Fact] public void ItalianProfileDoesNotProveContinuedLanguage()
    {
        var italian = TestData.Offer("I-BF", "I") with { Requirements = [Requirement.ItalianProfile] };
        var catalog = TestData.WorkflowCatalog with { Subjects = TestData.WorkflowCatalog.Subjects.Add(new("I", "Italienisch")), Offers = TestData.WorkflowCatalog.Offers.Add(italian) };
        var c = Complete with { Selections = [.. Complete.Selections.Where(s => s.SubjectId != "CH"), TestData.Select(italian)] };
        var p = Profile with { Prerequisites = Profile.Prerequisites with { ItalianProfile = Knowledge.Yes } };
        Assert.Contains(Check(c, p, catalog).Messages, m => m.Rule.Id == "AGVO-LANGUAGE-REVIEW");
        p = p with { Prerequisites = p.Prerequisites with { ContinuedLanguages = ["E", "I"] } };
        Assert.DoesNotContain(Check(c, p, catalog).Messages, m => m.Rule.Id == "AGVO-LANGUAGE-SCIENCE");
        Assert.Contains(ChoiceWorkflow.Tasks(c, catalog, p), t => t.Id == "PLAN-AREA-BREADTH" && t.IsSatisfied);
    }
    [Fact]
    public void OralPlanningDoesNotConsumeSportReplacementSemesters()
    {
        var choice = Choice("D-LF", "M-LF", "W-LF", "E-BF", "BIO-BF", "CH-BF", "G-BF", "BK-BF", "ETH-BF", "GK-BF", "GEO-BF");
        choice = choice with { Selections = [.. choice.Selections.Select(s => s.SubjectId switch
        {
            "GK" => s with { Semesters = [1, 2, 3, 4] },
            "GEO" => s with { Semesters = [3, 4] },
            _ => s
        })] };
        var profile = Profile with { Prerequisites = Profile.Prerequisites with { SportExemptSemesters = [1, 2, 3, 4] } };
        foreach (var oral in new[] { "G", "GK" })
            Assert.Equal(4, AcademicRules.MaximumSportReplacementCourses(choice with { PlannedOralSubjects = ["E", oral] }, profile, TestData.WorkflowCatalog));
    }

    [Fact]
    public void LowerCaseLanguagesInAnExistingProfileRemainSelectable()
    {
        var profile = Profile with { Prerequisites = Profile.Prerequisites with { ContinuedLanguages = ["e", "f", "l"] } };
        Assert.Equal(new[] { "E", "F", "L" }, AcademicRules.Languages(profile));
        Assert.False(AcademicRules.LanguageExcluded("F", profile));
    }

    [Fact] public void SportReplacementRemainsRequiredAtFortyTwoAndSiaCannotReplaceIt()
    {
        var sia = TestData.Offer("SIA-SK", "SIA", CourseType.Seminar) with { Schedule = [new(1, 3), new(2, 3)] };
        var catalog = TestData.WorkflowCatalog with { Subjects = TestData.WorkflowCatalog.Subjects.Add(new("SIA", "SIA")), Offers = TestData.WorkflowCatalog.Offers.Add(sia) };
        var c = Complete with { PlannedOralSubjects = ["GK", "ETH"], Selections = [.. Complete.Selections.Select(s => s.SubjectId == "SP"
            ? s with { Semesters = [3, 4] } : s), TestData.Select(sia)] };
        Assert.Equal(42, c.Selections.Sum(s => s.Semesters.Length));
        var p = Profile with { Prerequisites = Profile.Prerequisites with { SportExemptSemesters = [1, 2] } };
        Assert.Contains(Check(c, p, catalog).Messages, m => m.Rule.Id == "AGVO-SPORT-REPLACEMENT");
        var psy = TestData.Offer("PSY-WF", "PSY", CourseType.Elective) with { Schedule = [new(1, 2), new(2, 2)] };
        catalog = catalog with { Subjects = catalog.Subjects.Add(new("PSY", "Psychologie")), Offers = catalog.Offers.Add(psy) };
        c = c with { Selections = c.Selections.Add(TestData.Select(psy)) };
        Assert.DoesNotContain(Check(c, p, catalog).Messages, m => m.Rule.Id == "AGVO-SPORT-REPLACEMENT");
    }
    [Fact] public void LiteratureTheatreIsOralCandidateWithoutTaskField()
    {
        // AGVO §9 Abs.3 (Wahlbereich), §10 Abs.2 Nr.3 (zweistündig), §21 Abs.2 Nr.7; Nutzerfreigabe 09.12.2026.
        var lut = TestData.Offer("LUT-BF", "LUT") with { Schedule = [new(1, 2), new(2, 2), new(3, 2), new(4, 2)] };
        Assert.Empty(CatalogRules.Check(lut));
        var catalog = TestData.WorkflowCatalog with
        {
            Subjects = TestData.WorkflowCatalog.Subjects.Add(new("LUT", "Literatur und Theater")),
            Offers = TestData.WorkflowCatalog.Offers.Add(lut)
        };
        Assert.Equal(0, AcademicRules.Field("LUT", Profile, catalog));
        Assert.Contains("LUT", ChoiceWorkflow.OralCandidates(Complete, catalog, Profile));

        // LF D/M/E decken Feld 1 und 3; LuT deckt kein Aufgabenfeld ab, das gesellschaftswissenschaftliche Feld fehlt mit BIO.
        var withLut = Complete with { Selections = Complete.Selections.Add(TestData.Select(lut)) };
        Assert.Null(ChoiceWorkflow.OralError(withLut with { PlannedOralSubjects = ["LUT", "G"] }, catalog, Profile));
        Assert.NotNull(ChoiceWorkflow.OralError(withLut with { PlannedOralSubjects = ["LUT", "BIO"] }, catalog, Profile));
        var options = AcademicRules.ExamOptions(withLut, catalog, Profile);
        Assert.Contains(options, o => (o.First, o.Second) is ("G", "LUT") or ("LUT", "G"));
        Assert.DoesNotContain(options, o => (o.First, o.Second) is ("BIO", "LUT") or ("LUT", "BIO"));

        // LuT ersetzt die Belegpflicht Bildende Kunst oder Musik nicht (AGVO §13 Abs.1 Nr.4).
        var withoutArt = withLut with { Selections = [.. withLut.Selections.Where(s => s.SubjectId != "BK")] };
        Assert.Contains(Check(withoutArt, Profile, catalog).Messages, m => m.Rule.Id == "AGVO-REQUIRED" && m.SubjectIds.Contains("BK"));
    }
    [Theory]
    [InlineData(CourseType.Lf)]
    [InlineData(CourseType.Bf)]
    public void MathematicsExtensionIsIndependentOfRegularMathematics(CourseType mathematicsType)
    {
        // AGVO §§ 9, 10, 13, 17 und 21: Wahlbereich, Pflichtbelegung und Prüfungsanrechnung.
        var vkm = TestData.Offer("VKM-BF", "VKM") with { Schedule = [new(1, 2), new(2, 2), new(3, 2), new(4, 2)] };
        Assert.Empty(CatalogRules.Check(vkm));
        Assert.True(new ChoiceValidator().GetAvailability(vkm, ProfileContext.Missing).CanSelect);
        var catalog = TestData.WorkflowCatalog with
        {
            Subjects = TestData.WorkflowCatalog.Subjects.Add(new("VKM", "Vertiefungskurs Mathematik")),
            Offers = TestData.WorkflowCatalog.Offers.Add(vkm)
        };
        var baseline = mathematicsType == CourseType.Lf ? Complete
            : Complete with { Selections = [.. Complete.Selections.Where(s => s.SubjectId is not ("M" or "BIO")),
                TestData.Select(catalog.Offers.Single(o => o.Id == "M-BF")),
                TestData.Select(catalog.Offers.Single(o => o.Id == "BIO-LF"))] };
        var extended = baseline with { Selections = baseline.Selections.Add(TestData.Select(vkm)) };
        Assert.DoesNotContain(Check(extended, Profile, catalog).Messages, m => m.Rule.Id is "SUBJECT-DUPLICATE" or "OFFER-SELECTION" or "CATALOG-VKM");
        Assert.Equal(ChoiceWorkflow.CountedCourses(baseline) + 4, ChoiceWorkflow.CountedCourses(extended));
        var previousHours = ChoiceValidator.Summarize(baseline, catalog);
        Assert.All(ChoiceValidator.Summarize(extended, catalog), semester =>
            Assert.Equal((previousHours[semester.Semester - 1].CourseCount + 1, previousHours[semester.Semester - 1].WeeklyHours + 2),
                (semester.CourseCount, semester.WeeklyHours)));
        Assert.DoesNotContain("VKM", AcademicRules.ScienceSubjects(catalog));
        Assert.Equal(0, AcademicRules.Field("VKM", Profile, catalog));
        var missing = extended with { Selections = [.. extended.Selections.Where(s => s.SubjectId is not ("M" or "BIO" or "CH"))] };
        var missingMessages = Check(missing, Profile, catalog).Messages;
        Assert.Contains(missingMessages, m => m.Rule.Id == "AGVO-REQUIRED" && m.SubjectIds.Contains("M"));
        Assert.Contains(missingMessages, m => m.Rule.Id == "AGVO-LANGUAGE-SCIENCE");

        Assert.Contains("VKM", ChoiceWorkflow.OralCandidates(extended, catalog, Profile));
        var oral = mathematicsType == CourseType.Lf ? new[] { "VKM", "G" } : new[] { "VKM", "M" };
        Assert.Equal(AcademicRules.MinimumCredits(extended, [oral[1]], Profile, catalog) + 4,
            AcademicRules.MinimumCredits(extended, oral, Profile, catalog));
        var options = AcademicRules.ExamOptions(extended, catalog, Profile);
        if (mathematicsType == CourseType.Lf)
        {
            Assert.Contains(options, o => o.First == "G" && o.Second == "VKM");
            Assert.DoesNotContain(options, o => o.First == "BIO" && o.Second == "VKM");
        }
        else
            Assert.DoesNotContain(options, o => o.First == "VKM" || o.Second == "VKM");
        var firstYear = extended with { Selections = baseline.Selections.Add(TestData.Select(vkm) with { Semesters = [1, 2] }) };
        Assert.DoesNotContain(AcademicRules.ExamOptions(firstYear, catalog, Profile), o => o.First == "VKM" || o.Second == "VKM");
        Assert.DoesNotContain(Check(firstYear, Profile, catalog).Messages, m => m.Rule.Id == "GSM-VKM-CONTINUITY");
        Assert.DoesNotContain(Check(extended, Profile, catalog).Messages, m => m.Rule.Id == "GSM-VKM-CONTINUITY");
        var secondYearOnly = extended with { Selections = baseline.Selections.Add(TestData.Select(vkm) with { Semesters = [3, 4] }) };
        Assert.Contains(Check(secondYearOnly, Profile, catalog).Messages, m => m.Rule.Id == "GSM-VKM-CONTINUITY" && m.Rule.Severity == ReviewStatus.Invalid);
        var firstYearOffer = catalog with { Offers = catalog.Offers.Replace(vkm, vkm with { Schedule = [new(1, 2), new(2, 2)] }) };
        Assert.DoesNotContain("VKM", ChoiceWorkflow.OralCandidates(baseline, firstYearOffer, Profile));
    }

    [Fact] public void SportExemptionBlocksSportAsOralCandidateAndAllowsNoSingleSemesterReplacement()
    {
        // Nutzerfestlegung 29.10.2026: at course selection replacement courses are complete school years.
        var p = Profile with { Prerequisites = Profile.Prerequisites with { SportExemptSemesters = [1] } };
        Assert.DoesNotContain("SP", ChoiceWorkflow.OralCandidates(Complete, TestData.WorkflowCatalog, p));
        var sportReduced = Complete with { Selections = [.. Complete.Selections.Select(s => s.SubjectId == "SP" ? s with { Semesters = [2, 3, 4] } : s)] };
        Assert.DoesNotContain(Check(sportReduced, p).Messages, m => m.Rule.Id == "AGVO-SEMESTERS");
        var oneSingle = sportReduced with { Selections = sportReduced.Selections.Add(new("MU-BF", "MU", CourseType.Bf, CourseVariant.Normal, [1])) };
        Assert.Contains(Check(oneSingle, p).Messages, m => m.Rule.Id == "AGVO-SEMESTERS" && m.SubjectIds.Contains("MU"));
        var fullYear = sportReduced with { Selections = sportReduced.Selections.Add(new("MU-BF", "MU", CourseType.Bf, CourseVariant.Normal, [1, 2])) };
        Assert.DoesNotContain(Check(fullYear, p).Messages, m => m.Rule.Id == "AGVO-SEMESTERS");
        var mu = TestData.WorkflowCatalog.Offers.Single(o => o.Id == "MU-BF");
        Assert.Equal(new[] { "1,2", "3,4" }, AcademicRules.SemesterSelectionUnits(sportReduced, mu, p).Select(u => string.Join(",", u)));
    }
    private static OfferCatalog ReligionCatalog => TestData.WorkflowCatalog with
    {
        Subjects = [.. TestData.WorkflowCatalog.Subjects, new("KR", "Katholische Religion"), new("ER", "Evangelische Religion")],
        Offers = [.. TestData.WorkflowCatalog.Offers, TestData.Offer("KR-BF", "KR"), TestData.Offer("ER-BF", "ER")]
    };

    [Fact] public void ReligionEthicsSwitchIsAHintAndOralPlanNeedsAssessment()
    {
        // AGVO §21 Abs.2 Nr.4/5; Nutzerfestlegung 10.11.2026: Wechsel gegenüber Klasse 10 ist ein Hinweis, kein Fehler.
        var catalog = ReligionCatalog;
        var p = Profile with { Prerequisites = Profile.Prerequisites with { ReligionEthicsGrade10 = "KR", ReligionEthicsExamPermission = Knowledge.Unknown } };
        var candidates = ChoiceWorkflow.OralCandidates(Complete, catalog, p);
        Assert.Contains("KR", candidates);
        Assert.Contains("ETH", candidates);
        var result = Check(Complete, p, catalog);
        var relMsg = Assert.Single(result.Messages.Where(m => m.Rule.Id == "AGVO-RELIGION"));
        Assert.Equal(ReviewStatus.NeedsReview, relMsg.Rule.Severity);
        Assert.Contains("Die Abmeldung vom Religionsunterricht muss beantragt werden.", relMsg.Explanation);
        Assert.Contains("Für eine mündliche Prüfung in Ethik ist eine Feststellungsprüfung notwendig.", relMsg.Explanation);
        Assert.Null(AcademicRules.AssessmentSubject(Complete, p));
        Assert.Equal(new[] { "ETH" }, AcademicRules.ReligionChange(Complete, p));
        // Planning ETH orally is no rule violation; the assessment is reported for planning.
        var withEthOral = Complete with { PlannedOralSubjects = ["ETH", "BIO"] };
        var oralResult = Check(withEthOral, p, catalog);
        Assert.DoesNotContain(oralResult.Messages, m => m.Rule.Id == "PLAN-ORAL");
        Assert.Equal(ReviewStatus.NeedsReview, oralResult.Status);
        Assert.Equal("ETH", AcademicRules.AssessmentSubject(withEthOral, p));
        Assert.Contains("Feststellungsprüfung findet zu Beginn des 1. Halbjahres", oralResult.Messages.Single(m => m.Rule.Id == "AGVO-RELIGION").Explanation);
        // An explicit refusal in the teacher stock still blocks the oral plan; a confirmation needs no assessment.
        var refused = p with { Prerequisites = p.Prerequisites with { ReligionEthicsExamPermission = Knowledge.No } };
        Assert.Contains(Check(withEthOral, refused, catalog).Messages, m => m.Rule.Id == "PLAN-ORAL" && m.Rule.Severity == ReviewStatus.Invalid);
        Assert.Null(AcademicRules.AssessmentSubject(withEthOral, refused));
        Assert.Null(AcademicRules.AssessmentSubject(withEthOral, p with { Prerequisites = p.Prerequisites with { ReligionEthicsExamPermission = Knowledge.Yes } }));
    }

    [Fact] public void ChangeFromReligionToEthicsDuringCourseFulfilsObligationWithHint()
    {
        // AGVO §13 Abs.1 Nr.7, Abs.4; KOE 2026 Kap. 3.3: Abmeldung zum Schuljahr ist zulässig, aber ohne mündliche Prüfung.
        var catalog = ReligionCatalog;
        var p = Profile with { Prerequisites = Profile.Prerequisites with { ReligionEthicsGrade10 = "KR", ReligionEthicsExamPermission = Knowledge.Unknown } };
        var c = Complete with { Selections = [.. Complete.Selections.Where(s => s.SubjectId != "ETH"),
            new("KR-BF", "KR", CourseType.Bf, CourseVariant.Normal, [1, 2]), new("ETH-BF", "ETH", CourseType.Bf, CourseVariant.Normal, [3, 4])] };
        var result = Check(c, p, catalog);
        Assert.DoesNotContain(result.Messages, m => m.Rule.Id == "AGVO-REQUIRED");
        var hint = Assert.Single(result.Messages.Where(m => m.Rule.Id == "AGVO-RELIGION"));
        Assert.Contains("weder Religion noch Ethik", hint.Explanation);
        Assert.DoesNotContain(AcademicRules.ExamOptions(c, catalog, p), o => o.First is "KR" or "ETH" || o.Second is "KR" or "ETH");
        // A gap stays a violation.
        var gap = c with { Selections = [.. c.Selections.Where(s => s.SubjectId != "ETH")] };
        Assert.Contains(Check(gap, p, catalog).Messages, m => m.Rule.Id == "AGVO-REQUIRED" && m.SubjectIds.Contains("ETH") && m.Semesters.SequenceEqual(new[] { 3, 4 }));
    }

    [Fact] public void PlannedOralEnglishMustBeAttendedForFourSemesters()
    {
        // AGVO §21 Abs.2 Nr.2: Prüfungsfächer werden vier Halbjahre durchgängig besucht (Befund 10.11.2026: E war ausgenommen).
        var catalog = TestData.WorkflowCatalog with
        {
            Subjects = [.. TestData.WorkflowCatalog.Subjects, new("F", "Französisch")],
            Offers = [.. TestData.WorkflowCatalog.Offers, TestData.Offer("F-BF", "F"), TestData.Offer("F-LF", "F", CourseType.Lf)]
        };

        var c = Complete with { Selections = [.. Complete.Selections.Where(s => s.SubjectId != "E"), TestData.Select(catalog.Offers.Single(o => o.Id == "F-LF")),
            new("MU-BF", "MU", CourseType.Bf, CourseVariant.Normal, [1, 2])], PlannedOralSubjects = ["E", "G"] };
        Assert.Contains(Check(c, catalog: catalog).Messages, m => m.Rule.Id == "AGVO-REQUIRED" && m.SubjectIds.Contains("E"));
        var attended = c with { Selections = [.. c.Selections, TestData.Select(catalog.Offers.Single(o => o.Id == "E-BF"))] };
        Assert.DoesNotContain(Check(attended, catalog: catalog).Messages, m => m.Rule.Id == "AGVO-REQUIRED");
    }

    [Fact] public void ConfirmedLanguageCareerDecidesFrenchAndLatin()
    {
        // AGVO §13 Abs.1 Nr.3; KOE 2026 Kap. 3.1: Fremdsprachenkurse setzen Unterricht spätestens ab Klasse 8 voraus.
        var catalog = TestData.WorkflowCatalog with
        {
            Subjects = [.. TestData.WorkflowCatalog.Subjects, new("F", "Französisch"), new("L", "Latein")],
            Offers = [.. TestData.WorkflowCatalog.Offers, TestData.Offer("F-BF", "F"), TestData.Offer("L-BF", "L")]
        };
        var french = catalog.Offers.Single(o => o.Id == "F-BF");
        var c = Complete with { Selections = [.. Complete.Selections.Where(s => s.SubjectId != "CH"), TestData.Select(french)] };
        var latin = Profile with { Prerequisites = Profile.Prerequisites with { ContinuedLanguages = ["E", "L"] } };
        Assert.Equal(new[] { "E", "L" }, AcademicRules.Languages(latin, catalog));
        Assert.False(new ChoiceValidator().GetAvailability(french, latin).CanSelect);
        var result = Check(c, latin, catalog);
        Assert.Contains(result.Messages, m => m.Rule.Id == "PREREQUISITE-NO" && m.SubjectIds.Contains("F"));
        Assert.Contains(result.Messages, m => m.Rule.Id == "AGVO-LANGUAGE-SCIENCE");
        var frenchCareer = Profile with { Prerequisites = Profile.Prerequisites with { ContinuedLanguages = ["E", "F"] } };
        var ok = Check(c, frenchCareer, catalog);
        Assert.DoesNotContain(ok.Messages, m => m.Rule.Id is "PREREQUISITE-NO" or "AGVO-LANGUAGE-SCIENCE" or "AGVO-LANGUAGE-REVIEW");
        // Without a confirmed career French stays selectable, but is reported for clarification instead of silently accepted.
        var unknown = Check(c, Profile, catalog);
        Assert.True(new ChoiceValidator().GetAvailability(french, Profile).CanSelect);
        Assert.DoesNotContain(unknown.Messages, m => m.Rule.Id is "PREREQUISITE-NO" or "AGVO-LANGUAGE-SCIENCE");
        Assert.Contains(unknown.Messages, m => m.Rule.Id == "AGVO-LANGUAGE-REVIEW" && m.SubjectIds.Contains("F"));
    }

    [Theory]
    [InlineData("KR")]
    [InlineData("ER")]
    [InlineData("ETH")]
    public void ContinuedGradeTenSubjectNeedsNoAdditionalBlanketPermission(string subject)
    {
        // Pflichtenheft §6 Nr.9; Nutzerpräzisierung 28.10.2026: Fortführung ist kein Wechsel.
        var offer = TestData.Offer(subject + "-BF", subject);
        var catalog = TestData.WorkflowCatalog with
        {
            Subjects = [.. TestData.WorkflowCatalog.Subjects.Where(s => s.Id != subject), new(subject, subject)],
            Offers = [.. TestData.WorkflowCatalog.Offers.Where(o => o.Id != offer.Id), offer]
        };
        var c = Complete with { Selections = [.. Complete.Selections.Where(s => s.SubjectId != "ETH"), TestData.Select(offer)] };
        var p = Profile with { Prerequisites = Profile.Prerequisites with
        { ReligionEthicsGrade10 = subject, ReligionEthicsPermission = Knowledge.Unknown, ReligionEthicsExamPermission = Knowledge.Unknown } };
        Assert.DoesNotContain(Check(c, p, catalog).Messages, m => m.Rule.Id == "AGVO-RELIGION");
        Assert.Contains(Check(c, p with { Prerequisites = p.Prerequisites with { ReligionEthicsPermission = Knowledge.No } }, catalog).Messages,
            m => m.Rule.Id == "AGVO-RELIGION");
        Assert.Contains(Check(c, ProfileContext.Missing, catalog).Messages, m => m.Rule.Id == "AGVO-RELIGION");
    }
    [Fact] public void IncompleteBreadthSelectionDoesNotUnderstateMinimumCredits()
    {
        var incomplete = Choice("D-LF", "M-LF", "E-LF", "G-BF", "GK-BF", "GEO-BF", "BK-BF");
        // 12 LF + 4 G + 4 GK (oral) + 2 GEO + 2 BK = 24, plus 4 first science + 4 breadth (2nd language/science) = 32 minimum credits.
        Assert.Equal(32, AcademicRules.MinimumCredits(incomplete, ["G", "GK"], Profile));
    }
    [Fact] public void SportLfRequiresConfirmedAbsenceOfExemption()
    {
        var offer = TestData.Offer("SP-LF", "SP", CourseType.Lf);
        Assert.False(new ChoiceValidator().GetAvailability(offer, ProfileContext.Missing).CanSelect);
        Assert.True(new ChoiceValidator().GetAvailability(offer, Profile).CanSelect);
        Assert.False(new ChoiceValidator().GetAvailability(offer, Profile with { Prerequisites = Profile.Prerequisites with { PermanentSportExemption = Knowledge.Yes } }).CanSelect);
    }
    [Fact] public void ReligionExamDenialDoesNotBanEthicsBf()
    {
        var p = Profile with { Prerequisites = Profile.Prerequisites with { ReligionEthicsExamPermission = Knowledge.No } };
        Assert.True(new ChoiceValidator().GetAvailability(TestData.Offer("ETH-BF", "ETH"), p).CanSelect);
        Assert.DoesNotContain("ETH", ChoiceWorkflow.OralCandidates(Complete, TestData.WorkflowCatalog, p));
    }
    [Fact] public void SingleSemesterAndUnknownSportRemainDistinctCases()
    {
        var c = Complete with { Selections = [.. Complete.Selections.Select(s => s.SubjectId == "BK" ? s with { Semesters = [1] } : s)] };
        Assert.Contains(Check(c).Messages, m => m.Rule.Id == "AGVO-SEMESTERS");
        Assert.Contains(Check(c, ProfileContext.Missing).Messages, m => m.Rule.Id == "AGVO-SPORT" && m.Rule.Severity == ReviewStatus.NeedsReview);
    }
    [Fact] public void ExamsExcludeGeoAndDoNotDoubleCountLf()
    {
        var options = AcademicRules.ExamOptions(Complete, TestData.WorkflowCatalog, Profile);
        Assert.All(options, e => { Assert.NotEqual("GEO", e.First); Assert.NotEqual("GEO", e.Second); Assert.True(e.MinimumCredits <= 40); });
        Assert.Equal(30, AcademicRules.MinimumCredits(Complete, ["BIO", "G"], Profile));
    }
    [Fact] public void MissingExamCombinationAndPlanningHintsAreReported()
    {
        var result = Check(Choice("D-LF", "M-LF", "E-LF"));
        foreach (var id in new[] { "AGVO-EXAM", "PLAN-HOURS" })
            Assert.Contains(result.Messages, m => m.Rule.Id == id);
    }
    [Fact] public void ExistingOralPlanDoesNotDistortAlternativeMinimumCredits()
    {
        var oldPlan = Complete with { PlannedOralSubjects = ["GK", "ETH"] };
        Assert.Equal(AcademicRules.MinimumCredits(Complete, ["BIO", "G"], Profile),
            AcademicRules.MinimumCredits(oldPlan, ["BIO", "G"], Profile));
    }

    [Fact]
    public void ZeroLanguagesWithUnknownInformaticsIsErrorNotReview()
    {
        var chLf = TestData.Offer("CH-LF", "CH", CourseType.Lf);
        var phBf = TestData.Offer("PH-BF", "PH");
        var catalog = TestData.WorkflowCatalog with
        {
            Subjects = [.. TestData.WorkflowCatalog.Subjects.Where(s => s.Id is not ("CH" or "PH")),
                new("CH", "Chemie"), new("PH", "Physik")],
            Offers = [.. TestData.WorkflowCatalog.Offers.Where(o => o.Id is not ("CH-LF" or "PH-BF")), chLf, phBf]
        };
        var choice = TestData.Choice with
        {
            Selections =
            [
                TestData.Select(catalog.Offers.Single(o => o.Id == "D-LF")),
                TestData.Select(catalog.Offers.Single(o => o.Id == "M-LF")),
                TestData.Select(chLf),
                TestData.Select(catalog.Offers.Single(o => o.Id == "G-BF")),
                TestData.Select(catalog.Offers.Single(o => o.Id == "GK-BF")),
                new("GEO-BF", "GEO", CourseType.Bf, CourseVariant.Normal, [3, 4]),
                TestData.Select(catalog.Offers.Single(o => o.Id == "BK-BF")),
                TestData.Select(catalog.Offers.Single(o => o.Id == "ETH-BF")),
                TestData.Select(catalog.Offers.Single(o => o.Id == "BIO-BF")),
                TestData.Select(phBf),
                TestData.Select(catalog.Offers.Single(o => o.Id == "SP-BF"))
            ]
        };
        var profile = new ProfileContext(ProfileStatus.Verified, new PriorEducation(Knowledge.No, Knowledge.Unknown, Knowledge.Unknown, Knowledge.No, "ETH", [])
        {
            ContinuedLanguages = [],
            ReligionEthicsPermission = Knowledge.Yes,
            ReligionEthicsExamPermission = Knowledge.Yes,
            PermanentSportExemption = Knowledge.No
        });
        var result = Check(choice, profile, catalog);
        Assert.Equal(ReviewStatus.Invalid, result.Status);
        Assert.Contains(result.Messages, m => m.Rule.Id == "AGVO-LANGUAGE-SCIENCE" && m.Rule.Severity == ReviewStatus.Invalid);
        Assert.DoesNotContain(result.Messages, m => m.Rule.Id == "AGVO-LANGUAGE-REVIEW");
    }

    [Fact]
    public void ReligionSwitchAndSportExemptionDoNotOvercountOrCollideWithChemistry()
    {
        var kr = TestData.Offer("KR-BF", "KR");
        var ch = TestData.Offer("CH-BF", "CH");
        var ph = TestData.Offer("PH-BF", "PH");
        var fBf = TestData.Offer("F-BF", "F");
        var catalog = TestData.WorkflowCatalog with
        {
            Subjects = [.. TestData.WorkflowCatalog.Subjects.Where(s => s.Id is not ("KR" or "CH" or "PH" or "F")),
                new("KR", "Katholische Religionslehre"), new("CH", "Chemie"), new("PH", "Physik"), new("F", "Französisch")],
            Offers = [.. TestData.WorkflowCatalog.Offers.Where(o => o.Id is not ("KR-BF" or "CH-BF" or "PH-BF" or "F-BF")), kr, ch, ph, fBf]
        };
        var baseProfile = Profile with
        {
            Prerequisites = Profile.Prerequisites with
            {
                ContinuedLanguages = ["E", "F"],
                ReligionEthicsGrade10 = "KR",
                ReligionEthicsPermission = Knowledge.Yes,
                ReligionEthicsExamPermission = Knowledge.Yes,
                SportExemptSemesters = [1, 2, 3, 4],
                PermanentSportExemption = Knowledge.Yes
            }
        };
        var midCourse = TestData.Choice with
        {
            PlannedOralSubjects = ["G", "GK"],
            Selections =
            [
                TestData.Select(catalog.Offers.Single(o => o.Id == "D-LF")),
                TestData.Select(catalog.Offers.Single(o => o.Id == "M-LF")),
                TestData.Select(catalog.Offers.Single(o => o.Id == "E-LF")),
                TestData.Select(catalog.Offers.Single(o => o.Id == "G-BF")),
                TestData.Select(catalog.Offers.Single(o => o.Id == "GK-BF")),
                new("GEO-BF", "GEO", CourseType.Bf, CourseVariant.Normal, [3, 4]),
                TestData.Select(catalog.Offers.Single(o => o.Id == "BK-BF")),
                TestData.Select(catalog.Offers.Single(o => o.Id == "BIO-BF")),
                TestData.Select(ch),
                TestData.Select(ph),
                TestData.Select(fBf),
                new("KR-BF", "KR", CourseType.Bf, CourseVariant.Normal, [1, 2]),
                new("ETH-BF", "ETH", CourseType.Bf, CourseVariant.Normal, [3, 4])
            ]
        };
        var midResult = Check(midCourse, baseProfile, catalog);
        Assert.DoesNotContain(midResult.Messages, m => m.Rule.Severity == ReviewStatus.Invalid);
        Assert.DoesNotContain(midResult.Messages, m => m.Rule.Id == "GSM-SPORT-REPLACEMENT");
        Assert.DoesNotContain(midResult.Messages, m => m.Rule.Id == "AGVO-LANGUAGE-REVIEW");

        var fullSwitch = midCourse with
        {
            Selections =
            [
                TestData.Select(catalog.Offers.Single(o => o.Id == "D-LF")),
                TestData.Select(catalog.Offers.Single(o => o.Id == "M-LF")),
                TestData.Select(catalog.Offers.Single(o => o.Id == "E-LF")),
                TestData.Select(catalog.Offers.Single(o => o.Id == "G-BF")),
                TestData.Select(catalog.Offers.Single(o => o.Id == "GK-BF")),
                new("GEO-BF", "GEO", CourseType.Bf, CourseVariant.Normal, [3, 4]),
                TestData.Select(catalog.Offers.Single(o => o.Id == "BK-BF")),
                TestData.Select(catalog.Offers.Single(o => o.Id == "BIO-BF")),
                TestData.Select(ch),
                TestData.Select(ph),
                TestData.Select(catalog.Offers.Single(o => o.Id == "ETH-BF")),
                TestData.Select(catalog.Offers.Single(o => o.Id == "SP-BF"))
            ]
        };
        var nonExemptProfile = baseProfile with
        {
            Prerequisites = baseProfile.Prerequisites with
            {
                SportExemptSemesters = [],
                PermanentSportExemption = Knowledge.No
            }
        };
        var fullResult = Check(fullSwitch, nonExemptProfile, catalog);
        Assert.DoesNotContain(fullResult.Messages, m => m.Rule.Id == "AGVO-RELIGION");
        Assert.DoesNotContain(fullResult.Messages, m => m.Rule.Severity == ReviewStatus.Invalid);
        Assert.True(fullResult.Messages.All(m => m.Rule.Id == "PLAN-HOURS"));
    }

    [Fact]
    public void SelectedSportInExemptSemesterEmitsNeedsReviewAndExcludesFromMinimum()
    {
        var seminar = TestData.Offer("SIA-SK", "SIA", CourseType.Seminar) with { Schedule = [new(1, 2), new(2, 2)] };
        var catalog = TestData.WorkflowCatalog with
        {
            Subjects = TestData.WorkflowCatalog.Subjects.Add(new("SIA", "Seminarkurs")),
            Offers = TestData.WorkflowCatalog.Offers.Add(seminar)
        };
        var profile = Profile with
        {
            Prerequisites = Profile.Prerequisites with { SportExemptSemesters = [1, 2], PermanentSportExemption = Knowledge.Yes }
        };
        var choice = Complete with { Selections = [.. Complete.Selections, new("SIA-SK", "SIA", CourseType.Seminar, CourseVariant.Normal, [1, 2])] };
        var result = Check(choice, profile, catalog);
        Assert.Contains(result.Messages, m => m.Rule.Id == "AGVO-SPORT" && m.Rule.Severity == ReviewStatus.NeedsReview);
        Assert.Equal(ChoiceWorkflow.CountedCourses(choice) - 4, ChoiceWorkflow.CoursesForMinimum(choice, profile));
    }
}

