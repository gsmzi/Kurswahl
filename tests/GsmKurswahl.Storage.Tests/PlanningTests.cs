using System.Collections.Immutable;
using System.Text.Json;
using GsmKurswahl.AdministrationStorage;
using GsmKurswahl.Application;
using GsmKurswahl.Domain;
using GsmKurswahl.Tests;

namespace GsmKurswahl.Storage.Tests;

public sealed class PlanningTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "gsm-planning-" + Guid.NewGuid());
    private string Database => Path.Combine(root, "verwaltung.db");
    public void Dispose() { if (Directory.Exists(root)) Directory.Delete(root, true); }
    private static OfferCatalog Catalog => TestData.WorkflowCatalog with
    {
        Offers = TestData.WorkflowCatalog.Offers.Add(TestData.Offer("BIO-LF-BILI", "BIO", CourseType.Lf) with { Variant = CourseVariant.Bilingual, Requirements = [Requirement.ContinuousBilingual] })
    };
    private static void Seed(SqliteAdministrationStore store)
    {
        for (var i = 1; i <= 3; i++)
        {
            var id = $"demo-{i:000}";
            var record = new StudentRecord(SchemaVersions.StudentRecord, new(Guid.NewGuid(), id, "Demo " + i, "10a", 2029,
                i == 1 ? DepartureStatus.Active : i == 2 ? DepartureStatus.ExpectedDeparture : DepartureStatus.ConfirmedDeparture,
                PriorEducation.Unknown with { ContinuousBilingual = Knowledge.Yes }), "", "", false, 1, "demo-beratung", DateTimeOffset.UtcNow, null);
            store.SaveStudent(record, null);
            var choice = TestData.Choice with { StudentId = id, Selections = [TestData.Select(Catalog.Offers.Single(o => o.Id == (i == 1 ? "BIO-LF-BILI" : "BIO-LF"))), TestData.Select(Catalog.Offers.Single(o => o.Id == "M-LF"))] };
            new TeacherSession(store, Catalog, "demo-beratung").Save(choice, null, RevisionSource.StudentSubmission, "Demo-Abgabe");
        }
    }
    private static PlanningDocument Capture(SqliteAdministrationStore store, bool include = true) => CoursePlanning.Capture(store, Catalog, "demo-beratung", "Demo Planung", include);
    [Fact]
    public void ScenarioDoesNotWriteAndCancelsOnlyExactVariant()
    {
        using var store = SqliteAdministrationStore.CreateNew(Database); Seed(store);
        var before = JsonSerializer.Serialize(store.History("demo-001"), DocumentJson.Options);
        var preview = CoursePlanning.PreviewCancellation(Capture(store), ["BIO-LF-BILI"]);
        Assert.Single(preview.Changes.Where(c => !c.RemovedOffers.IsEmpty));
        Assert.DoesNotContain(preview.Changes.Single(c => c.StudentId == "demo-001").Choice.Selections, s => s.OfferId == "BIO-LF-BILI");
        Assert.Contains(preview.Changes.Single(c => c.StudentId == "demo-002").Choice.Selections, s => s.OfferId == "BIO-LF");
        Assert.Equal(before, JsonSerializer.Serialize(store.History("demo-001"), DocumentJson.Options));
    }
    [Fact]
    public void SheetNamesEveryCancelledCourseUntilTheReselectionIsCompleted()
    {
        using var store = SqliteAdministrationStore.CreateNew(Database); Seed(store); const string id = "demo-002"; var catalog = Catalog;
        TeacherState State() => new TeacherSession(store, catalog, "demo-beratung").Overview().Single(s => s.Record.Student.ExternalStudentId == id);
        string[] Open() => [.. CancelledCourses.Open(store.History(id), catalog, State().RequiresReselection, store.ReselectionCompletedAt(id))];
        void Cancel(string offer) { var preview = CoursePlanning.PreviewCancellation(CoursePlanning.Capture(store, catalog, "demo-beratung", "Demo", true), [offer]); CoursePlanning.Confirm(store, preview, "demo-beratung", "", true); catalog = preview.Catalog; }
        void Edit(params string[] add) { var last = store.History(id).Last(); new TeacherSession(store, catalog, "demo-beratung").Save(last.Snapshot with { Revision = last.Snapshot.Revision + 1, Selections = [.. last.Snapshot.Selections, .. add.Select(o => TestData.Select(catalog.Offers.Single(x => x.Id == o)))] }, last.Id, RevisionSource.TeacherEdit, "Synthetisch"); }
        Assert.Empty(Open());
        Cancel("BIO-LF"); Assert.Equal(["BIO-LF"], Open());
        Cancel("M-LF"); Assert.Equal(["BIO-LF", "M-LF"], Open()); // two cancellations one after the other
        Cancel("BIO-LF-BILI"); Assert.Equal(["BIO-LF", "M-LF"], Open()); // concerns somebody else
        Edit("G-BF"); Assert.Equal(["BIO-LF", "M-LF"], Open()); // an interim state does not hide them
        store.SetReselection(id, false, null, "demo: abgeschlossen"); Assert.Empty(Open());
        Cancel("G-BF"); Assert.Equal(["G-BF"], Open()); // a later round starts anew
    }
    [Fact]
    public void DepartureFilterOnlyChangesPlanningNumbersAndGroupEstimate()
    {
        using var store = SqliteAdministrationStore.CreateNew(Database); Seed(store);
        var all = CoursePlanning.Analyze(Capture(store), 1);
        var active = CoursePlanning.Analyze(Capture(store, false), 24);
        Assert.Equal(3, all.All); Assert.Equal(2, all.Relevant); Assert.Equal(1, active.Relevant);
        Assert.Equal(2, all.Demand.Single(d => d.OfferId == "M-LF" && d.Semester == 1).EstimatedGroups);
        Assert.Equal(1, active.Demand.Single(d => d.OfferId == "M-LF" && d.Semester == 1).EstimatedGroups);
        Assert.Equal(3, store.Students().Length);
        Assert.Equal(2, all.Combinations.Length); Assert.NotEmpty(all.Overlaps);
        Assert.Equal(JsonSerializer.Serialize(active), JsonSerializer.Serialize(CoursePlanning.Analyze(Capture(store, false), 24)));
    }
    [Fact]
    public void MathematicsExtensionHasSeparateDemandAndOverlapsInItsBookedSemesters()
    {
        using var store = SqliteAdministrationStore.CreateNew(Database);
        Seed(store);
        var snapshot = Capture(store);
        var vkm = TestData.Offer("VKM-BF", "VKM") with { Schedule = [new(1, 2), new(2, 2), new(3, 2), new(4, 2)] };
        var revision = snapshot.Choices.Single(c => c.StudentId == "demo-001");
        var analysis = CoursePlanning.Analyze(snapshot with
        {
            Catalog = snapshot.Catalog with { Subjects = snapshot.Catalog.Subjects.Add(new("VKM", "Vertiefungskurs Mathematik")), Offers = snapshot.Catalog.Offers.Add(vkm) },
            Choices = snapshot.Choices.Replace(revision, revision with
            {
                Snapshot = revision.Snapshot with { Selections = revision.Snapshot.Selections.Add(TestData.Select(vkm) with { Semesters = [1, 2] }) }
            })
        });
        Assert.Equal([1, 1, 0, 0], analysis.Demand.Where(d => d.OfferId == "VKM-BF").Select(d => d.Relevant));
        Assert.Equal([1, 2], analysis.Overlaps.Where(o => o.FirstOffer == "M-LF" && o.SecondOffer == "VKM-BF").Select(o => o.Semester));
    }

    [Fact]
    public void ConfirmationIsAtomicVersionedAndSurvivesReopen()
    {
        Guid snapshotId;
        using (var store = SqliteAdministrationStore.CreateNew(Database))
        {
            Seed(store); var basis = Capture(store); snapshotId = basis.Id;
            var preview = CoursePlanning.PreviewCancellation(basis, ["BIO-LF-BILI"]);
            Assert.Throws<ArgumentException>(() => CoursePlanning.Confirm(store, preview, "demo-beratung", "Demo Streichung", false));
            CoursePlanning.Confirm(store, preview, "demo-beratung", "", true);
            Assert.Equal("Angebote gestrichen: BIO-LF-BILI", store.History("demo-001")[1].Reason);
            Assert.Equal(2, store.History("demo-001").Length);
            Assert.Equal(RevisionSource.StudentSubmission, store.History("demo-001")[0].Source);
            Assert.Equal(RevisionSource.OfferCancellation, store.History("demo-001")[1].Source);
            Assert.True(store.Reselection("demo-001").Required);
            Assert.False(store.Reselection("demo-002").Required);
            Assert.Equal(preview.Catalog.Version, store.History("demo-001").Last().Snapshot.OfferVersion);
            foreach (var id in new[] { "demo-002", "demo-003" })
                Assert.Equal(RevisionSource.StudentSubmission, Assert.Single(store.History(id)).Source);
            Assert.Throws<InvalidOperationException>(() => CoursePlanning.Confirm(store, preview, "demo-beratung", "Doppelt", true));
        }
        using var reopened = new SqliteAdministrationStore(Database);
        Assert.Equal(OfferStatus.Cancelled, reopened.ActivePlanningCatalog()!.Offers.Single(o => o.Id == "BIO-LF-BILI").Status);
        Assert.Equal(snapshotId, reopened.PlanningDocuments().Single().Id);
        Assert.Contains(reopened.PlanningDocuments().Single().Choices.Single(c => c.StudentId == "demo-001").Snapshot.Selections, s => s.OfferId == "BIO-LF-BILI");
    }
    [Theory]
    [InlineData("student")]
    [InlineData("choice")]
    [InlineData("followup")]
    public void StalePreviewRejectsEntireBatch(string changed)
    {
        using var store = SqliteAdministrationStore.CreateNew(Database); Seed(store);
        var preview = CoursePlanning.PreviewCancellation(Capture(store), ["BIO-LF-BILI"]);
        var record = store.Students().Last();
        if (changed == "student") store.SaveStudent(record with { Version = 2, ChangedAt = DateTimeOffset.UtcNow }, 1);
        if (changed == "choice") new TeacherSession(store, Catalog, "demo-beratung").Restore(record.Student.ExternalStudentId, store.History(record.Student.ExternalStudentId).Last().Id, store.History(record.Student.ExternalStudentId).Last().Id, "Demo Änderung");
        if (changed == "followup") store.SetReselection(record.Student.ExternalStudentId, true, null, "Neue Frist");
        Assert.Throws<InvalidOperationException>(() => CoursePlanning.Confirm(store, preview, "demo-beratung", "Demo", true));
        Assert.Single(store.History("demo-001")); Assert.Null(store.ActivePlanningCatalog()); Assert.Empty(store.PlanningDocuments());
    }
    [Fact]
    public void MidTransactionFailureRollsBackAllRevisionsAndSnapshot()
    {
        using var store = SqliteAdministrationStore.CreateNew(Database); Seed(store);
        var preview = CoursePlanning.PreviewCancellation(Capture(store), ["M-LF"]);
        var revisions = preview.Changes.Select(c => new ChoiceRevision(Guid.NewGuid(), c.ExpectedActive, c.StudentId, DateTimeOffset.UtcNow,
            "demo", ActorRole.Teacher, RevisionSource.OfferCancellation, "Test", preview.Catalog.Version, "m2-2", c.Choice, [], null)).ToImmutableArray();
        revisions = revisions.SetItem(1, revisions[1] with { PreviousRevisionId = Guid.NewGuid() });
        Assert.Throws<InvalidOperationException>(() => store.CommitCancellation(preview, "demo", "Test", revisions, []));
        Assert.Single(store.History("demo-001")); Assert.Empty(store.PlanningDocuments()); Assert.Null(store.ActivePlanningCatalog());
    }
    [Fact]
    public void SnapshotsAreImmutableAndUnknownSchemaIsRejected()
    {
        using var store = SqliteAdministrationStore.CreateNew(Database); Seed(store);
        var snapshot = Capture(store); store.SavePlanningDocument(snapshot);
        Assert.ThrowsAny<Exception>(() => store.SavePlanningDocument(snapshot with { Name = "Überschreiben" }));
        Assert.Throws<InvalidDataException>(() => store.SavePlanningDocument(snapshot with { Id = Guid.NewGuid(), SchemaVersion = 99 }));
        Assert.Equal(snapshot.Name, store.PlanningDocuments().Single().Name);
    }
    [Fact]
    public void SavedScenarioKeepsActiveChoicesAndOfferRestorationPreservesHistory()
    {
        using var store = SqliteAdministrationStore.CreateNew(Database); Seed(store);
        var basis = Capture(store) with { TargetGroupSize = 17 };
        var preview = CoursePlanning.PreviewCancellation(basis, ["BIO-LF-BILI"]);
        store.SavePlanningDocument(basis);
        var scenario = CoursePlanning.Scenario(preview, "Demo Szenario"); store.SavePlanningDocument(scenario);
        Assert.True(store.PlanningDocuments().Last().IsScenario);
        Assert.Equal(17, store.PlanningDocuments().Last().TargetGroupSize);
        Assert.NotEqual(basis.Choices[0].Id, scenario.Choices[0].Id);
        Assert.Single(store.History("demo-001")); Assert.Null(store.ActivePlanningCatalog());
        CoursePlanning.Confirm(store, preview, "demo-beratung", "Demo Streichung", true);
        var current = CoursePlanning.Capture(store, preview.Catalog, "demo-beratung", "Nach Streichung", true);
        var restore = CoursePlanning.PreviewOfferRestoration(current, basis);
        CoursePlanning.Confirm(store, restore, "demo-beratung", "Demo Rücknahme Angebot", true);
        Assert.Equal(OfferStatus.Offered, store.ActivePlanningCatalog()!.Offers.Single(o => o.Id == "BIO-LF-BILI").Status);
        Assert.Equal(2, store.History("demo-001").Length);
        Assert.Equal(RevisionSource.OfferCancellation, store.History("demo-001").Last().Source);
        Assert.True(store.Reselection("demo-001").Required);
    }
    [Fact]
    public void CatalogChangeRequiresRedeliveryEvenWithSamePrerequisites()
    {
        using var store = SqliteAdministrationStore.CreateNew(Database); Seed(store);
        var record = store.Students().First();
        record = record with { Version = 2, ChangedAt = DateTimeOffset.UtcNow, HomeDirectory = Path.Combine(root, "demo-home"), MappingConfirmed = true };
        Directory.CreateDirectory(record.HomeDirectory); store.SaveStudent(record, 1);
        var distributor = new ProfileDistribution(store); var issued = distributor.Issue(record);
        Assert.Equal("verteilt", distributor.Distribute(record, issued, Catalog).Status);
        Assert.Equal(1, TeacherDashboardBuilder.Build(store, new TeacherSession(store, Catalog, "demo")).Delivered);
        var annotated = CatalogConfiguration.Annotate(Catalog, "M-LF", CooperationSchool.Ewg, true);
        store.SaveCourseAnnotations(Catalog, annotated, "demo");
        Assert.Equal(1, TeacherDashboardBuilder.Build(store, new TeacherSession(store, annotated, "demo")).ProfilesToDeliver);
        Assert.Equal("verteilt", distributor.Distribute(record, issued, annotated).Status);
        var preview = CoursePlanning.PreviewCancellation(CoursePlanning.Capture(store, annotated, "demo", "Test", true), ["BIO-LF-BILI"]);
        CoursePlanning.Confirm(store, preview, "demo", "Demo Streichung", true);
        Assert.Equal(0, TeacherDashboardBuilder.Build(store, new TeacherSession(store, preview.Catalog, "demo")).Delivered);
        Assert.Equal("verteilt", distributor.Distribute(record, issued, preview.Catalog).Status);
        Assert.Equal(1, TeacherDashboardBuilder.Build(store, new TeacherSession(store, preview.Catalog, "demo")).Delivered);
    }
    [Fact]
    public void ElectiveCancellationKeepsValidChoiceWithoutReselectionAndPrioritizesValidReplacements()
    {
        var fullCatalog = GsmKurswahl.Storage.JsonDocuments.ReadCatalog(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "../../../../../samples/fachangebot-demo.json")));
        fullCatalog = fullCatalog with { Offers = [.. fullCatalog.Offers.Select(o => o.Id == "I-BF" ? o with { Status = OfferStatus.Offered } : o)] };
        using var store = SqliteAdministrationStore.CreateNew(Database);
        var cohort = DemoCohort.Create(fullCatalog);
        // Pick one student with PSY-WF (extra 2 courses above 42) and one with BIO-LF-BILI.
        var psyStudent = cohort.First(c => c.Choice.Selections.Any(s => s.OfferId == "PSY-WF") && c.Choice.Selections.Sum(s => s.Semesters.Length) >= 44);
        var biliStudent = cohort.First(c => c.Choice.Selections.Any(s => s.OfferId == "BIO-LF-BILI") && c.Record.Student.ExternalStudentId != psyStudent.Record.Student.ExternalStudentId);
        var restrictedPrereq = biliStudent.Record.Student.Prerequisites with { ItalianProfile = Knowledge.Yes, ContinuedLanguages = ["E"] };
        store.SaveStudent(psyStudent.Record, null);
        store.SaveStudent(biliStudent.Record with { Student = biliStudent.Record.Student with { Prerequisites = restrictedPrereq } }, null);
        var session = new TeacherSession(store, fullCatalog, "demo-beratung");
        session.Save(psyStudent.Choice, null, RevisionSource.StudentSubmission, "Demo Abgabe PSY");
        session.Save(biliStudent.Choice, null, RevisionSource.StudentSubmission, "Demo Abgabe BILI");

        var basis = CoursePlanning.Capture(store, fullCatalog, "demo-beratung", "Basis", true);
        var preview = CoursePlanning.PreviewCancellation(basis, ["PSY-WF", "BIO-LF-BILI"]);
        var psyChange = preview.Changes.Single(c => c.StudentId == psyStudent.Record.Student.ExternalStudentId);
        var biliChange = preview.Changes.Single(c => c.StudentId == biliStudent.Record.Student.ExternalStudentId);
        Assert.NotEqual(ReviewStatus.Invalid, psyChange.Validation.Status);
        Assert.Equal(ReviewStatus.Invalid, biliChange.Validation.Status);
        Assert.Equal("BIO-LF", biliChange.ReplacementOffers.First());
        Assert.DoesNotContain("I-BF", biliChange.ReplacementOffers);

        CoursePlanning.Confirm(store, preview, "demo-beratung", "PSY-WF und BIO-LF-BILI gestrichen", true);
        Assert.False(store.Reselection(psyStudent.Record.Student.ExternalStudentId).Required);
        Assert.Contains("nach Streichung weiterhin", store.Reselection(psyStudent.Record.Student.ExternalStudentId).Note);
        Assert.True(store.Reselection(biliStudent.Record.Student.ExternalStudentId).Required);
        Assert.Contains("Nachwahl erforderlich", store.Reselection(biliStudent.Record.Student.ExternalStudentId).Note);
    }

    [Fact]
    public void RestorationPreviewDoesNotMarkUnrelatedOffersAndReplacementsExcludeConflictsAndSportExempt()
    {
        var fullCatalog = GsmKurswahl.Storage.JsonDocuments.ReadCatalog(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "../../../../../samples/fachangebot-demo.json")));
        using var store = SqliteAdministrationStore.CreateNew(Database);
        var cohort = DemoCohort.Create(fullCatalog);
        var first = cohort.First();
        var exemptPrereq = first.Record.Student.Prerequisites with { SportExemptSemesters = [1, 2, 3, 4], PermanentSportExemption = Knowledge.Yes };
        var studentRecord = first.Record with { Student = first.Record.Student with { Prerequisites = exemptPrereq } };
        var selections = first.Choice.Selections.Where(s => s.SubjectId is not ("ETH" or "ER" or "KR" or "SP"))
            .Append(new CourseSelection("ETH-BF", "ETH", CourseType.Bf, CourseVariant.Normal, [1, 2, 3, 4])).ToImmutableArray();
        var choice = first.Choice with { Selections = selections };
        store.SaveStudent(studentRecord, null);
        new TeacherSession(store, fullCatalog, "Oberstufenberatung").Save(choice, null, RevisionSource.StudentSubmission, "Abgabe");

        var basis = CoursePlanning.Capture(store, fullCatalog, "Oberstufenberatung", "Basis", true);
        var cancel = CoursePlanning.PreviewCancellation(basis, ["GEO-BF"]);
        var change = Assert.Single(cancel.Changes);
        Assert.DoesNotContain("ER-BF", change.ReplacementOffers);
        Assert.DoesNotContain("KR-BF", change.ReplacementOffers);
        Assert.DoesNotContain("SP-BF", change.ReplacementOffers);

        var restoredBasis = CoursePlanning.Capture(store, cancel.Catalog, "Oberstufenberatung", "Wiederherstellung", true);
        var restoration = CoursePlanning.PreviewOfferRestoration(restoredBasis, basis);
        Assert.All(restoration.Catalog.Offers, o => Assert.Equal(OfferStatus.Offered, o.Status));
        Assert.Empty(restoration.CancelledOffers);
        Assert.All(restoration.Changes, c => Assert.Empty(c.RemovedOffers));
    }
}
