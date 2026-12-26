using GsmKurswahl.Domain;
using GsmKurswahl.Rules;
using GsmKurswahl.Tests;

namespace GsmKurswahl.Application.Tests;

public class WorkflowTests
{
    [Theory]
    [InlineData("ER", "KR")]
    [InlineData("KR", "ER")]
    public async Task ReligionFromLoadedDraftCannotBypassProfileAndCanBeReplaced(string grade10, string other)
    {
        var catalog = TestData.WorkflowCatalog with
        {
            Subjects = [.. TestData.WorkflowCatalog.Subjects, new("ER", "Evangelische Religion"), new("KR", "Katholische Religion")],
            Offers = [.. TestData.WorkflowCatalog.Offers, TestData.Offer("ER-BF", "ER"), TestData.Offer("KR-BF", "KR")]
        };
        var profile = new ProfileContext(ProfileStatus.Verified, PriorEducation.Unknown with { ReligionEthicsGrade10 = grade10 });
        var store = new MemoryStore();
        var choice = TestData.Choice with { Selections = [TestData.Select(catalog.Offers.Single(o => o.SubjectId == other))] };
        await store.SaveAsync(choice, null);
        var session = new StudentSession(catalog, choice.StudentId, store, profile);
        await session.LoadAsync();
        Assert.Equal(choice.Selections, session.Choice.Selections);
        Assert.Contains(session.Validation.Messages, m => m.Rule.Id == "GSM-RELIGION-CONFESSION");
        Assert.DoesNotContain(session.ExtraOffers, o => o.SubjectId == other);
        Assert.Throws<InvalidOperationException>(() => session.SetSelection(other + "-BF", [1, 2, 3, 4]));
        Assert.Throws<InvalidOperationException>(() => session.ChooseTaskOption("PLAN-AREA-RELIGION", other + "-BF", true));
        session.ChooseTaskOption("PLAN-AREA-RELIGION", grade10 + "-BF", true);
        Assert.DoesNotContain(session.Choice.Selections, s => s.SubjectId == other);
        Assert.Contains(session.Choice.Selections, s => s.SubjectId == grade10);
        session.ChooseTaskOption("PLAN-AREA-RELIGION", "ETH-BF", true);
        Assert.Contains(session.Choice.Selections, s => s.SubjectId == "ETH");
    }

    [Fact]
    public void ReligionSelectionCannotBeAddedAsExtraAndOralChangeReplacesPreviousCourse()
    {
        var catalog = TestData.WorkflowCatalog with { Subjects = TestData.WorkflowCatalog.Subjects.Add(new("KR", "KR")),
            Offers = TestData.WorkflowCatalog.Offers.Add(TestData.Offer("KR-BF", "KR")) };
        var profile = new ProfileContext(ProfileStatus.Verified, PriorEducation.Unknown with
            { ReligionEthicsGrade10 = "KR", ReligionEthicsExamPermission = Knowledge.Yes });
        var session = new StudentSession(catalog, "demo-001", new MemoryStore(), profile);
        foreach (var subject in new[] { "D", "M", "W" }) session.SetSelection(subject + "-LF", [1, 2, 3, 4]);
        session.NextStep(); session.SetOral("G", true); session.SetOral("KR", true); session.NextStep();
        Assert.DoesNotContain(session.ExtraOffers, o => o.SubjectId == "ETH");
        var before = session.Choice;
        Assert.Throws<InvalidOperationException>(() => session.SetSelection("ETH-BF", [1, 2, 3, 4]));
        Assert.Equal(before, session.Choice);
        session.GoToStep(2); session.SetOral("KR", false); session.SetOral("ETH", true); session.NextStep();
        Assert.DoesNotContain(session.Choice.Selections, s => s.SubjectId == "KR");
        Assert.Contains(session.Choice.Selections, s => s.SubjectId == "ETH");
        Assert.Contains("wurde durch", session.AutomaticMessage);
        Assert.DoesNotContain(session.Validation.Messages, m => m.Rule.Id == "GSM-RELIGION-EXCLUSIVE");
    }

    // Bilingual pupils have two offers for Biology: they decide themselves, the advisers have nothing to clarify.
    [Fact]
    public async Task SeveralVariantsOfARequiredSubjectAreAnOpenDecisionAndNoHint()
    {
        var bili = TestData.Offer("BIO-BF-BILI", "BIO") with { Variant = CourseVariant.Bilingual, Requirements = [Requirement.ContinuousBilingual] };
        var catalog = TestData.WorkflowCatalog with { Offers = TestData.WorkflowCatalog.Offers.Add(bili) };
        var store = new MemoryStore(); var profile = new ProfileContext(ProfileStatus.Verified, PriorEducation.Unknown with { ContinuousBilingual = Knowledge.Yes });
        var session = new StudentSession(catalog, "demo-001", store, profile);
        foreach (var subject in new[] { "D", "M", "E" }) session.SetSelection(subject + "-LF", [1, 2, 3, 4]);
        session.NextStep(); session.SetOral("G", true); session.SetOral("BIO", true); session.NextStep();
        Assert.False(session.Tasks.Single(t => t.Id == "PLAN-VARIANT-BIO").IsSatisfied);
        Assert.DoesNotContain("BIO", session.AutomaticMessage); Assert.DoesNotContain(session.Plan, r => r.Label.Contains("Angebot klären"));
        // Closed at this question and opened again: right back at it, not one step before.
        await session.SaveAsync(); var again = new StudentSession(catalog, "demo-001", store, profile); await again.LoadAsync(); Assert.Equal((3, 3), (session.Step, again.Step));
        session.ChooseTaskOption("PLAN-VARIANT-BIO", "BIO-BF-BILI", true);
        Assert.Contains(session.Choice.Selections, s => s.OfferId == "BIO-BF-BILI");
    }

    [Fact]
    public void PermanentExemptionWithoutSemestersNeitherEntersNorLocksSport()
    {
        StudentSession Session(PriorEducation prior)
        {
            var session = new StudentSession(TestData.WorkflowCatalog, "demo-001", new MemoryStore(), new ProfileContext(ProfileStatus.Verified, prior));
            foreach (var subject in new[] { "D", "M", "E" }) session.SetSelection(subject + "-LF", [1, 2, 3, 4]);
            session.NextStep(); session.SetOral("G", true); session.SetOral("CH", true); session.NextStep(); return session;
        }
        var open = Session(PriorEducation.Unknown with { PermanentSportExemption = Knowledge.Yes });
        Assert.DoesNotContain(open.Choice.Selections, s => s.SubjectId == "SP"); Assert.DoesNotContain(open.ReviewTodos, t => t.Text.Contains("Sport")); Assert.Contains(open.ReviewClarifications, t => t.Contains("in welchen Halbjahren du vom Sport befreit bist"));
        open.SetSelection("SP-BF", [1, 2]); Assert.Empty(open.LockedSemesters("SP-BF")); open.SetSelection("SP-BF", []); // possible, but up to the pupil and the advisers
        Assert.Equal([1, 2], Session(PriorEducation.Unknown with { PermanentSportExemption = Knowledge.Yes, SportExemptSemesters = [3, 4] }).Choice.Selections.Single(s => s.SubjectId == "SP").Semesters.ToArray());
        Assert.Equal([1, 2, 3, 4], Session(PriorEducation.Unknown).Choice.Selections.Single(s => s.SubjectId == "SP").Semesters.ToArray());
    }

    private static StudentSession Create(params string[] subjects)
    {
        var session = new StudentSession(TestData.WorkflowCatalog, "demo-001", new MemoryStore());
        foreach (var subject in subjects) session.SetSelection(subject + "-LF", [1, 2, 3, 4]);
        return session;
    }

    [Theory]
    [InlineData("D", "M", "E", true)]
    [InlineData("E", "BIO", "W", true)]
    [InlineData("E", "BIO", "CH", false)]
    [InlineData("D", "W", "W", false)]
    public void LfStepChecksCountCoreAndPossibleExamCombination(string a, string b, string c, bool canContinue)
    {
        // Pflichtenheft §6 Nr.1,11: necessary planning conditions, never admission.
        var session = Create(a, b, c);
        Assert.Equal(canContinue, session.StepError is null);
        if (!canContinue) Assert.Throws<InvalidOperationException>(session.NextStep);
    }

    [Fact]
    public async Task ForcedGermanMathAndEconomicsRequiredSemestersSurviveSaveLoad()
    {
        // Pflichtenheft §4, §6 Nr.8,11.
        var store = new MemoryStore();
        var session = new StudentSession(TestData.WorkflowCatalog, "demo-001", store);
        foreach (var s in new[] { "E", "BIO", "W" }) session.SetSelection(s + "-LF", [1, 2, 3, 4]);
        session.NextStep();
        Assert.Equal(new[] { "D", "M" }, session.Choice.PlannedOralSubjects);
        Assert.Throws<InvalidOperationException>(() => session.SetOral("D", false));
        session.NextStep();
        Assert.Equal(3, session.Step);
        Assert.Equal(new[] { 1 }, session.Choice.Selections.Single(s => s.SubjectId == "GK").Semesters);
        Assert.Equal(new[] { 3 }, session.Choice.Selections.Single(s => s.SubjectId == "GEO").Semesters);
        Assert.DoesNotContain(session.Choice.Selections, s => s.OfferId == "E-BF");
        Assert.DoesNotContain(session.Choice.Selections, s => s.SubjectId is "BK" or "MU" or "ETH");
        await session.SaveAsync();
        var loaded = new StudentSession(TestData.WorkflowCatalog, "demo-001", store);
        await loaded.LoadAsync();
        Assert.Equal(new[] { "D", "M" }, loaded.Choice.PlannedOralSubjects);
        Assert.Equal(3, loaded.Step); // continues at the open decisions, not at the beginning
        Assert.Equal(ReviewStatus.Invalid, loaded.Validation.Status);
    }

    [Fact]
    public void OralCombinationMustCoverFieldsAndGkAddsFourSemesters()
    {
        var session = Create("D", "M", "E");
        session.NextStep();
        Assert.DoesNotContain("GEO", session.OralCandidates);
        Assert.DoesNotContain("D", session.OralCandidates);
        session.SetOral("BIO", true); session.SetOral("CH", true);
        Assert.NotNull(session.StepError);
        session.SetOral("CH", false); session.SetOral("GK", true);
        Assert.Null(session.StepError);
        session.NextStep();
        Assert.Equal(new[] { 1, 2, 3, 4 }, session.Choice.Selections.Single(s => s.SubjectId == "GK").Semesters);
        Assert.Equal(new[] { 3, 4 }, session.Choice.Selections.Single(s => s.SubjectId == "GEO").Semesters);
    }

    [Fact]
    public void BacktrackingPreservesExtraCoursesAndRecomputesRequirements()
    {
        var session = Create("E", "BIO", "W");
        session.NextStep(); session.NextStep(); session.NextStep();
        session.SetSelection("GK-BF", [1, 2, 3, 4]);
        session.PreviousStep(); session.PreviousStep(); session.PreviousStep();
        session.SetSelection("W-LF", []); session.SetSelection("CH-LF", [1, 2, 3, 4]);
        Assert.NotNull(session.StepError);
        session.SetSelection("CH-LF", []); session.SetSelection("W-LF", [1, 2, 3, 4]);
        session.NextStep(); session.NextStep();
        Assert.Equal(new[] { 1, 2, 3, 4 }, session.Choice.Selections.Single(s => s.SubjectId == "GK").Semesters);
        Assert.Equal(1, session.Choice.Selections.Count(s => s.SubjectId == "GK"));
    }

    [Fact]
    public void MissingRequiredOfferIsReportedAndNeverFabricated()
    {
        var catalog = TestData.WorkflowCatalog;
        var session = new StudentSession(catalog with { Offers = [.. catalog.Offers.Where(o => o.SubjectId != "SP")] }, "demo-001", new MemoryStore());
        foreach (var s in new[] { "E", "BIO", "W" }) session.SetSelection(s + "-LF", [1, 2, 3, 4]);
        session.NextStep(); session.NextStep();
        Assert.Contains("(SP): needs_review", session.AutomaticMessage);
        Assert.DoesNotContain(session.Choice.Selections, s => s.SubjectId == "SP");
    }

    [Fact]
    public void AreaTasksAskOnlyOpenDecisionsAndSingleChoiceReplacesPreviousAnswer()
    {
        // Pflichtenheft §6 Nr.3,4: PLAN-AREA-* planning questions, never admission.
        var session = Create("E", "BIO", "W");
        session.NextStep(); session.NextStep();
        var tasks = session.Tasks.ToDictionary(t => t.Id);
        Assert.All(tasks.Values.Where(t => t.Id is "PLAN-AREA-ART" or "PLAN-AREA-RELIGION" or "PLAN-AREA-BREADTH"), t => Assert.False(t.IsSatisfied));
        Assert.True(tasks["PLAN-AREA-LANGUAGE"].IsSatisfied);
        Assert.True(tasks["PLAN-AREA-SCIENCE"].IsSatisfied);
        Assert.Equal(0, tasks["PLAN-AREA-SCIENCE"].Choose);
        Assert.Equal(new[] { "BIO" }, tasks["PLAN-AREA-SCIENCE"].FulfilledBySubjects);
        Assert.DoesNotContain("BIO-BF", tasks["PLAN-AREA-SCIENCE"].OptionOfferIds);
        Assert.Equal(new[] { "BK-BF", "MU-BF" }, tasks["PLAN-AREA-ART"].OptionOfferIds);
        session.ChooseTaskOption("PLAN-AREA-ART", "BK-BF", true);
        Assert.True(session.Tasks.Single(t => t.Id == "PLAN-AREA-ART").IsSatisfied);
        session.ChooseTaskOption("PLAN-AREA-ART", "MU-BF", true);
        Assert.DoesNotContain(session.Choice.Selections, s => s.SubjectId == "BK");
        Assert.Equal(new[] { 1, 2, 3, 4 }, session.Choice.Selections.Single(s => s.SubjectId == "MU").Semesters);
        Assert.Throws<InvalidOperationException>(() => session.ChooseTaskOption("PLAN-AREA-ART", "CH-BF", true));
        Assert.Contains(session.PlanningNotes, n => n.StartsWith("PLAN-AREA-RELIGION"));
        Assert.DoesNotContain(session.PlanningNotes, n => n.StartsWith("PLAN-AREA-ART"));
    }

    [Fact]
    public void FirstScienceAndBreadthAreSeparateAndKeepRequiredOralScience()
    {
        var session = Create("D", "M", "E");
        session.NextStep();
        session.SetOral("BIO", true); session.SetOral("GK", true);
        session.NextStep();
        var science = session.Tasks.Single(t => t.Id == "PLAN-AREA-SCIENCE");
        Assert.Equal(1, science.Choose);
        Assert.Equal(0, science.Open);
        Assert.Contains("BIO-BF", science.ChosenOfferIds);
        Assert.Throws<InvalidOperationException>(() => session.ChooseTaskOption("PLAN-AREA-SCIENCE", "BIO-BF", false));
        session.ChooseTaskOption("PLAN-AREA-BREADTH", "CH-BF", true);
        Assert.True(session.Tasks.Single(t => t.Id == "PLAN-AREA-SCIENCE").IsSatisfied);
        Assert.Contains(session.Choice.Selections, s => s.SubjectId == "BIO");
        Assert.Equal(new[] { 1, 2, 3, 4 }, session.LockedSemesters("BIO-BF"));
    }

    [Fact]
    public void SingleScienceChoiceNeverRemovesARequiredCourse()
    {
        var catalog = TestData.WorkflowCatalog;
        var session = new StudentSession(catalog with { Offers = catalog.Offers.Add(TestData.Offer("PH-BF", "PH")), Subjects = catalog.Subjects.Add(new("PH", "PH")) }, "demo-001", new MemoryStore());
        foreach (var subject in new[] { "D", "M", "CH" }) session.SetSelection(subject + "-LF", [1, 2, 3, 4]);
        session.NextStep();
        session.SetOral("BIO", true); session.SetOral("G", true);
        session.NextStep();
        var science = session.Tasks.Single(t => t.Id == "PLAN-AREA-BREADTH");
        Assert.True(science.IsExclusive);
        Assert.True(science.IsSatisfied);
        session.ChooseTaskOption("PLAN-AREA-BREADTH", "PH-BF", true);
        Assert.Contains(session.Choice.Selections, s => s.SubjectId == "BIO");
        Assert.Contains(session.Choice.Selections, s => s.SubjectId == "PH");
    }

    [Fact]
    public void RestrictedInformaticsIsListedWithReasonButNeverOffered()
    {
        // Pflichtenheft §6 Nr.4,5: INF only with verified profile and only as second science.
        var catalog = TestData.WorkflowCatalog;
        var inf = TestData.Offer("INF-BF", "INF") with { Requirements = [Requirement.Informatics] };
        var session = new StudentSession(catalog with { Offers = catalog.Offers.Add(inf), Subjects = catalog.Subjects.Add(new("INF", "Informatik")) }, "demo-001", new MemoryStore());
        var science = session.Tasks.Single(t => t.Id == "PLAN-AREA-BREADTH");
        Assert.DoesNotContain("INF-BF", science.OptionOfferIds);
        Assert.Contains(science.Restricted, r => r.OfferId == "INF-BF" && r.Explanation.Contains("ungeprüft"));
        Assert.Contains(session.RestrictedOffers(lf: false), o => o.Id == "INF-BF");
        Assert.DoesNotContain(session.ExtraOffers, o => o.Id == "INF-BF");
    }

    [Fact]
    public void UsefulOralCandidatesHideSubjectsThatCannotCompleteACombination()
    {
        var session = Create("D", "M", "E");
        session.NextStep();
        Assert.Contains("BIO", session.UsefulOralCandidates);
        session.SetOral("BIO", true);
        Assert.Contains("G", session.UsefulOralCandidates);
        Assert.DoesNotContain("CH", session.UsefulOralCandidates);
        session.SetOral("G", true);
        Assert.Empty(session.UsefulOralCandidates);
    }

    [Fact]
    public void PlanShowsAutomaticOralAndOpenRowsAndCountsTowardsMinimum()
    {
        var session = Create("E", "BIO", "W");
        session.NextStep(); session.NextStep();
        var plan = session.Plan;
        Assert.Equal(new[] { "E", "BIO", "W" }, plan.Take(3).Select(r => r.OfferId![..r.OfferId!.IndexOf('-')]));
        Assert.True(plan.Single(r => r.OfferId == "D-BF").IsAutomatic);
        Assert.True(plan.Single(r => r.OfferId == "D-BF").IsOral);
        Assert.Equal(new[] { 1 }, plan.Single(r => r.OfferId == "GK-BF").Semesters);
        Assert.Equal(3, plan.Count(r => r.IsOpen));
        Assert.Equal(session.Choice.Selections.Sum(s => s.Semesters.Length), session.CountedCourses);
        Assert.Contains(session.PlanningNotes, n => n.StartsWith("PLAN-MIN-COURSES"));
        Assert.DoesNotContain(session.ExtraOffers, o => o.SubjectId is "D" or "BIO");
        session.NextStep(); session.NextStep();
        Assert.Equal(StudentSession.LastStep, session.Step);
        session.GoToStep(1);
        Assert.Equal(1, session.Step);
        session.GoToStep(4);
        Assert.Equal(1, session.Step);
    }

    [Fact]
    public void PrerequisitesAreListedUnverifiedWithAffectedOffers()
    {
        // Pflichtenheft §5, §5a, §7: shown from the profile only; without a signed profile everything stays unverified.
        var catalog = TestData.WorkflowCatalog;
        var inf = TestData.Offer("INF-BF", "INF") with { Requirements = [Requirement.Informatics] };
        var session = new StudentSession(catalog with { Offers = catalog.Offers.Add(inf), Subjects = catalog.Subjects.Add(new("INF", "Informatik")) }, "demo-001", new MemoryStore());
        var items = session.Prerequisites.ToDictionary(p => p.Id);
        Assert.Equal(new[] { "INF", "I", "BILI", "REL", "SP" }, session.Prerequisites.Select(p => p.Id));
        Assert.All(items.Values, p => Assert.False(p.IsVerified));
        Assert.Equal("ungeprüft / ungeprüft", items["INF"].Value);
        Assert.Contains("Informatik", items["INF"].Effect);
        Assert.Equal("Im Angebot nicht vorhanden.", items["I"].Effect);
        Assert.Equal("ungeprüft", items["REL"].Value);
        Assert.Contains("needs_review", session.ProfileStatusText);
    }

    [Fact]
    public void ExtraCoursesBeyondTaskNeedRemainUnlockedAndRemovable()
    {
        var catalog = TestData.WorkflowCatalog;
        var session = new StudentSession(catalog with { Offers = catalog.Offers.Add(TestData.Offer("PH-BF", "PH")), Subjects = catalog.Subjects.Add(new("PH", "PH")) }, "demo-001", new MemoryStore());
        foreach (var subject in new[] { "D", "BIO", "CH" }) session.SetSelection(subject + "-LF", [1, 2, 3, 4]);
        session.NextStep();
        session.SetOral("G", true);
        session.NextStep();
        session.ChooseTaskOption("PLAN-AREA-ART", "MU-BF", true);
        session.NextStep();
        session.SetSelection("BK-BF", [1, 2, 3, 4]);
        session.SetSelection("PH-BF", [1, 2, 3, 4]);
        Assert.Equal(new[] { 1, 2, 3, 4 }, session.LockedSemesters("MU-BF"));
        Assert.Empty(session.LockedSemesters("BK-BF"));
        Assert.Empty(session.LockedSemesters("PH-BF"));
    }

    [Fact]
    public void PromotingOralSubjectToLfRemovesItFromPlannedOralSubjects()
    {
        var session = Create("D", "M", "E");
        session.NextStep();
        session.SetOral("BIO", true); session.SetOral("G", true);
        session.NextStep();
        session.GoToStep(1);
        session.SetSelection("E-LF", []);
        session.SetSelection("BIO-LF", [1, 2, 3, 4]);
        Assert.DoesNotContain("BIO", session.Choice.PlannedOralSubjects);
        Assert.False(session.Plan.Single(r => r.OfferId == "BIO-LF").IsOral);
        Assert.DoesNotContain(session.Choice.Selections, s => s.OfferId == "BIO-BF");
    }

    [Fact]
    public async Task ReopenedChoiceContinuesWhereSomethingIsMissing()
    {
        // Nutzerauftrag 22.12.2026: a finished choice opens in the overview; reading never changes the stored choice.
        var store = new MemoryStore();
        var session = new StudentSession(TestData.WorkflowCatalog, "demo-001", store);
        async Task<int> Reopened()
        {
            await session.SaveAsync();
            var again = new StudentSession(TestData.WorkflowCatalog, "demo-001", store); await again.LoadAsync();
            Assert.False(again.IsDirty); Assert.Equal(session.Choice.Selections, again.Choice.Selections);
            return again.Step;
        }
        session.SetSelection("D-LF", [1, 2, 3, 4]); Assert.Equal(1, await Reopened());
        foreach (var subject in new[] { "M", "W" }) session.SetSelection(subject + "-LF", [1, 2, 3, 4]);
        Assert.Equal(2, await Reopened());
        session.NextStep(); session.SetOral("E", true); session.SetOral("BIO", true);
        Assert.Equal(2, await Reopened()); // required courses are only added by the transition to step 3
        session.NextStep(); Assert.Equal(3, await Reopened());
        session.ChooseTaskOption("PLAN-AREA-ART", "BK-BF", true);
        session.ChooseTaskOption("PLAN-AREA-RELIGION", "ETH-BF", true);
        session.ChooseTaskOption("PLAN-AREA-BREADTH", "CH-BF", true);
        session.NextStep();
        if (ChoiceWorkflow.CoursesForMinimum(session.Choice, session.Profile) < ChoiceWorkflow.MinimumCourses) Assert.Equal(4, await Reopened());
        foreach (var offer in session.ExtraOffers.ToArray())
        {
            if (ChoiceWorkflow.CoursesForMinimum(session.Choice, session.Profile) >= ChoiceWorkflow.MinimumCourses) break;
            try { session.SetSelection(offer.Id, offer.Schedule.Select(h => h.Semester)); } catch (InvalidOperationException) { }
        }
        Assert.True(ChoiceWorkflow.CoursesForMinimum(session.Choice, session.Profile) >= ChoiceWorkflow.MinimumCourses);
        Assert.Equal(StudentSession.LastStep, await Reopened());
    }

    [Fact]
    public async Task CompletedChoiceCanChangeEnglishBasicToLfAndRevisitAllSteps()
    {
        // Pflichtenheft §7; Nutzerentscheidung 28.10.2026: automatic BF removal on LF changes.
        var store = new MemoryStore();
        var session = new StudentSession(TestData.WorkflowCatalog, "demo-001", store);
        foreach (var subject in new[] { "D", "M", "W" }) session.SetSelection(subject + "-LF", [1, 2, 3, 4]);
        session.NextStep();
        session.SetOral("E", true); session.SetOral("BIO", true);
        session.NextStep();
        session.ChooseTaskOption("PLAN-AREA-ART", "BK-BF", true);
        session.ChooseTaskOption("PLAN-AREA-RELIGION", "ETH-BF", true);
        session.ChooseTaskOption("PLAN-AREA-BREADTH", "CH-BF", true);
        session.NextStep(); session.NextStep();
        Assert.Equal(5, session.Step);
        var preserved = session.Choice.Selections.Where(s => s.SubjectId is "BIO" or "CH" or "BK" or "ETH").ToArray();
        session.GoToStep(1);
        session.SetSelection("W-LF", []);
        session.SetSelection("E-LF", [1, 2, 3, 4]);
        Assert.Null(session.StepError);
        Assert.DoesNotContain(session.Choice.Selections, s => s.OfferId == "E-BF");
        Assert.DoesNotContain("E", session.Choice.PlannedOralSubjects);
        session.NextStep();
        Assert.NotNull(session.StepError);
        Assert.Throws<InvalidOperationException>(session.NextStep);
        session.SetOral("G", true);
        session.NextStep();
        Assert.Empty(session.LfChangeMessage);
        Assert.Equal(new[] { 1, 2 }, session.Choice.Selections.Single(s => s.SubjectId == "GK").Semesters);
        Assert.Equal(new[] { 3, 4 }, session.Choice.Selections.Single(s => s.SubjectId == "GEO").Semesters);
        Assert.All(preserved, s => Assert.Contains(s, session.Choice.Selections));
        session.NextStep(); session.NextStep();
        await session.SaveAsync();
        var loaded = new StudentSession(TestData.WorkflowCatalog, "demo-001", store);
        await loaded.LoadAsync();
        Assert.Equal(session.Choice, loaded.Choice);
        Assert.DoesNotContain(loaded.Validation.Messages, m => m.Rule.Id is "SUBJECT-DUPLICATE" or "AGVO-SEMESTERS");
        Assert.DoesNotContain(loaded.Validation.Messages, m => m.Rule.Id is "M2-RELEASE" or "AGVO-CREDIT" or "AGVO-ELECTION");
    }

    private sealed class MemoryStore : IChoiceStore
    {
        private StoredChoice? stored;
        public Task<StoredChoice?> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(stored);
        public Task<StoredChoice> SaveAsync(CourseChoice choice, string? expectedToken, CancellationToken cancellationToken = default)
        {
            stored = new(choice, "synthetic-token"); return Task.FromResult(stored);
        }
    }
}
