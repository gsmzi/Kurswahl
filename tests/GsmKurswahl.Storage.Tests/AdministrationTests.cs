using System.Security.Cryptography;
using GsmKurswahl.Application;
using GsmKurswahl.AdministrationStorage;
using GsmKurswahl.Domain;
using GsmKurswahl.Tests;
using Microsoft.Data.Sqlite;

namespace GsmKurswahl.Storage.Tests;

public sealed class AdministrationTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "gsm-admin-" + Guid.NewGuid());
    public AdministrationTests() => Directory.CreateDirectory(root);
    private string DbPath => Path.Combine(root, "admin.db");
    private StudentRecord Record(int number = 1) => new(SchemaVersions.StudentRecord,
        new(Guid.NewGuid(), $"demo-{number:000}", $"Demo Person {number}", "10-demo", 2029, DepartureStatus.Active, PriorEducation.Unknown),
        $"DEMO\\test{number}", Path.Combine(root, "home" + number), true, 1, "demo-beratung", DateTimeOffset.UtcNow, null);
    [Fact]
    public void RelativeReimportKeepsResolvedMappingAndOnlyReportsChangedPrerequisites()
    {
        using var store = SqliteAdministrationStore.CreateNew(DbPath);
        var current = Record() with { HomeDirectory = Path.Combine(root, "10a", "Muster.Demo"), Origin = new("demo.csv", "old", "map", DateTimeOffset.UtcNow, "demo-beratung") };
        store.SaveStudent(current, null);
        var incoming = current with { HomeDirectory = "10a/Muster.Demo", MappingConfirmed = false, Origin = current.Origin! with { ContentHash = "new" }, Student = current.Student with { Prerequisites = PriorEducation.Unknown with { InformaticsImp = Knowledge.Yes } } };
        Assert.Equal("Voraussetzungen", StudentImportService.Differences(current, incoming));
        Assert.True(StudentImportService.Confirm(store, incoming, 1, true));
        Assert.True(store.Students().Single().MappingConfirmed);
        Assert.Equal(current.HomeDirectory, store.Students().Single().HomeDirectory);
    }
    [Fact]
    public void DistributionRootResolvesExistingClassFoldersAndRejectsEscapeOrMissingTargets()
    {
        var target = Path.Combine(root, "10a", "Muster.Demo"); Directory.CreateDirectory(target);
        Assert.Equal(target, StudentDirectories.Resolve(root, "10a/Muster.Demo"));
        Assert.Equal(target, StudentDirectories.Resolve(root, target));
        Assert.Throws<ArgumentException>(() => StudentDirectories.Resolve(root, "../outside"));
        Assert.Throws<DirectoryNotFoundException>(() => StudentDirectories.Resolve(root, "10b/Missing.Demo"));
        Assert.False(Directory.Exists(Path.Combine(root, "10b")));
    }
    [Theory]
    [InlineData("Testa", "probe.testa", false)]
    [InlineData("Testa", "probe.testa2", true)]
    [InlineData("Testa Demo", "probe.testademo", true)]
    [InlineData("Testa Demo", "probe.testa", true)]
    [InlineData("Testa", "probe.testademo2", true)]
    public void DistributionSuggestsNameVariantsInTheImportedClass(string firstName, string folder, bool requiresReview)
    {
        var record = Record() with { MappingConfirmed = false, HomeDirectory = "10A/Probe." + firstName };
        record = record with { Student = record.Student with { ClassName = "10A", FirstName = firstName, LastName = "Probe" } };
        var path = Directory.CreateDirectory(Path.Combine(root, "10A", folder)).FullName;
        Directory.CreateDirectory(Path.Combine(root, "10B", "probe.testa"));

        var target = Assert.Single(StudentDirectories.PreviewDistribution(root, [record]));
        Assert.Equal(path, target.Path);
        Assert.Equal(requiresReview, target.RequiresReview);
    }
    [Fact]
    public void DistributionKeepsAmbiguousMissingAndSharedFoldersOpen()
    {
        var record = Record() with { MappingConfirmed = false, HomeDirectory = "10A/Probe.Testa" };
        record = record with { Student = record.Student with { ClassName = "10A", FirstName = "Testa", LastName = "Probe" } };
        var exact = Directory.CreateDirectory(Path.Combine(root, "10A", "Probe.Testa")).FullName;
        var numbered = Directory.CreateDirectory(Path.Combine(root, "10A", "probe.testa2")).FullName;
        var ambiguous = Assert.Single(StudentDirectories.PreviewDistribution(root, [record]));
        Assert.Null(ambiguous.Path);
        Assert.Contains("Mehrere passende Ordner", ambiguous.Detail);
        Assert.Contains("Probe.Testa", ambiguous.Detail);
        Assert.Contains("probe.testa2", ambiguous.Detail);

        var confirmed = record with { MappingConfirmed = true, HomeDirectory = numbered };
        Assert.Equal(numbered, Assert.Single(StudentDirectories.PreviewDistribution(root, [confirmed])).Path);
        var manual = record with { HomeDirectory = exact };
        Assert.Equal(exact, Assert.Single(StudentDirectories.PreviewDistribution(root, [manual])).Path);
        var explicitMissing = record with { HomeDirectory = "10A/probe.testademo" };
        Assert.Null(Assert.Single(StudentDirectories.PreviewDistribution(root, [explicitMissing])).Path);
        Assert.Contains("Grundverzeichnis nicht erreichbar", Assert.Single(StudentDirectories.PreviewDistribution(Path.Combine(root, "offline"), [record])).Detail);

        Directory.Delete(exact);
        var conflicting = Record(2) with { HomeDirectory = "10A/probe.testa2", MappingConfirmed = false };
        Assert.All(StudentDirectories.PreviewDistribution(root, [record, conflicting]), target =>
        {
            Assert.Null(target.Path);
            Assert.Contains("Ordner mehreren Personen zugeordnet", target.Detail);
        });
    }
    [Fact]
    public void UnchangedRowsInChangedImportFileKeepConfirmedMappingAndRevision()
    {
        using var store = SqliteAdministrationStore.CreateNew(DbPath);
        var current = Record() with { Origin = new("demo.csv", "old", "map", DateTimeOffset.UtcNow, "demo-beratung") };
        store.SaveStudent(current, null);
        var incoming = current with { Student = current.Student with { Id = Guid.NewGuid() }, MappingConfirmed = false, Origin = current.Origin! with { ContentHash = "new" } };
        Assert.False(StudentImportService.Confirm(store, incoming, 1, true));
        Assert.True(store.Students().Single().MappingConfirmed); Assert.Equal(1, store.Students().Single().Version);
    }
    [Fact]
    public void DashboardUsesCurrentPrerequisitesAndLatestDeliveryInsteadOfCountingOldSuccess()
    {
        using var store = SqliteAdministrationStore.CreateNew(DbPath); var record = Record(); store.SaveStudent(record, null);
        var session = new TeacherSession(store, TestData.Catalog, "demo-beratung");
        Assert.Equal(1, TeacherDashboardBuilder.Build(store, session).ProfilesToIssue);
        Directory.CreateDirectory(StudentFolderLayout.Data(record.HomeDirectory));
        var service = new ProfileDistribution(store);
        var profile = service.Issue(record);
        Assert.Equal(1, TeacherDashboardBuilder.Build(store, session).ProfilesToDeliver);
        Assert.Equal("verteilt", service.Distribute(record, profile).Status);
        Assert.Equal(1, TeacherDashboardBuilder.Build(store, session).Delivered);
        var nonProfileUpdate = record with { Version = 2, ChangedAt = DateTimeOffset.UtcNow.AddMinutes(1), Student = record.Student with { Departure = DepartureStatus.ExpectedDeparture } };
        store.SaveStudent(nonProfileUpdate, 1);
        Assert.Equal(1, TeacherDashboardBuilder.Build(store, session).Delivered);
        store.LogDistribution(new(Guid.NewGuid(), record.Student.ExternalStudentId, profile.Profile.ProfileRevision, DateTimeOffset.UtcNow, "Zugriff_verweigert", "Synthetischer Zustellfehler"));
        Assert.Equal(0, TeacherDashboardBuilder.Build(store, session).Delivered);
        Assert.Equal(1, TeacherDashboardBuilder.Build(store, session).ProfilesToDeliver);
        var corrected = nonProfileUpdate with { Version = 3, ChangedAt = DateTimeOffset.UtcNow, Student = record.Student with { Prerequisites = PriorEducation.Unknown with { InformaticsImp = Knowledge.Yes } } };
        store.SaveStudent(corrected, 2);
        Assert.Equal(1, TeacherDashboardBuilder.Build(store, session).ProfilesToIssue);
        Assert.Equal(0, TeacherDashboardBuilder.Build(store, session).Delivered);
    }
    [Fact]
    public void ConfirmedFoldersAreFoundAgainBelowARenamedBaseFolder()
    {
        StudentRecord Person(int n, string home, bool confirmed = true) => Record() with { HomeDirectory = home, MappingConfirmed = confirmed, WindowsUsername = "", Student = Record().Student with { Id = Guid.NewGuid(), ExternalStudentId = "demo-" + n, ClassName = "10a", LastName = "Person" + n, FirstName = "Demo" } };
        var before = Path.Combine(root, "alt"); var now = Path.Combine(root, "neu"); foreach (var folder in new[] { "Person1.Demo", "eigener Name", "Person3.Demo2" }) Directory.CreateDirectory(Path.Combine(now, "10a", folder));
        var targets = StudentDirectories.PreviewDistribution(now, [Person(1, Path.Combine(before, "10a", "Person1.Demo")), Person(2, Path.Combine(before, "10a", "eigener Name")), Person(3, Path.Combine(before, "10a", "Person3.Demo")), Person(4, Path.Combine(before, "10a", "Person4.Demo"))]);
        Assert.Equal([Path.Combine(now, "10a", "Person1.Demo"), Path.Combine(now, "10a", "eigener Name"), Path.Combine(now, "10a", "Person3.Demo2"), null], targets.Select(t => t.Path));
        Assert.Equal([false, false, true, false], targets.Select(t => t.RequiresReview)); Assert.Contains("Kein passender Schülerordner", targets[3].Detail); // same place, chosen by hand, only similar, gone
    }
    /// <summary>Whoever does what the message says (and nothing else) gets the program delivered the next time. The choice is never touched.</summary>
    [Theory, InlineData(true, false), InlineData(false, true), InlineData(true, true)]
    public void AdviceAboutChangedProgramFilesHelps(bool programChanged, bool launcherChanged)
    {
        using var store = SqliteAdministrationStore.CreateNew(DbPath); var record = Record(); store.SaveStudent(record, null);
        Directory.CreateDirectory(record.HomeDirectory); var program = Path.Combine(root, "publish"); Directory.CreateDirectory(program); SchoolDefaultsTests.SelfContainedStub(program); File.WriteAllText(Path.Combine(program, "GsmKurswahl.StudentApp.exe"), "neu");
        var service = new ProfileDistribution(store); Assert.Equal("verteilt", service.DeliverProgram(record, program).Status);
        var choice = Path.Combine(Directory.CreateDirectory(StudentFolderLayout.Data(record.HomeDirectory)).FullName, "aktuell.json"); File.WriteAllText(choice, "Wahl");
        if (programChanged) File.WriteAllText(Path.Combine(StudentFolderLayout.Program(record.HomeDirectory), "GsmKurswahl.StudentApp.exe"), "fremd");
        if (launcherChanged) File.WriteAllText(StudentFolderLayout.Launcher(record.HomeDirectory), "fremd");
        var failed = service.DeliverProgram(record, program); Assert.Equal("Programm_abweichend", failed.Status);
        var advice = System.Text.RegularExpressions.Regex.Matches(failed.Detail, "„([^“]+)“").Select(m => Path.Combine(record.HomeDirectory, m.Groups[1].Value)).ToArray();
        Assert.Equal((programChanged ? 1 : 0) + (launcherChanged ? 1 : 0), advice.Length);
        foreach (var path in advice) { if (Directory.Exists(path)) Directory.Delete(path, true); else { Assert.True(File.Exists(path), path); File.Delete(path); } }
        Assert.Equal("verteilt", service.DeliverProgram(record, program).Status); Assert.Equal("Wahl", File.ReadAllText(choice));
    }
    [Fact]
    public void PupilWithoutTheProgramIsNotSuppliedUntilALaterDistributionSucceeds()
    {
        using var store = SqliteAdministrationStore.CreateNew(DbPath); var record = Record(); store.SaveStudent(record, null); var session = new TeacherSession(store, TestData.Catalog, "demo-beratung");
        Directory.CreateDirectory(record.HomeDirectory); var program = Path.Combine(root, "publish"); Directory.CreateDirectory(program); SchoolDefaultsTests.SelfContainedStub(program); File.WriteAllText(Path.Combine(program, "GsmKurswahl.StudentApp.exe"), "neu");
        var foreign = Path.Combine(StudentFolderLayout.Program(record.HomeDirectory), "GsmKurswahl.StudentApp.exe"); Directory.CreateDirectory(Path.GetDirectoryName(foreign)!); File.WriteAllText(foreign, "fremd");
        var service = new ProfileDistribution(store); var issued = service.Issue(record);
        TeacherDashboard Summary() => TeacherDashboardBuilder.Build(store, session);
        Assert.Equal("verteilt", service.Distribute(record, issued).Status); Assert.Equal("Programm_abweichend", service.DeliverProgram(record, program).Status);
        Assert.Equal((0, 1), (Summary().Delivered, Summary().DeliveryPending)); Assert.StartsWith("Schülerprogramm: ", store.DistributionLog().Last().Detail);
        File.Delete(foreign);
        Assert.Equal("verteilt", service.Distribute(record, issued).Status); Assert.Equal("verteilt", service.DeliverProgram(record, program).Status);
        Assert.Equal((1, 0), (Summary().Delivered, Summary().DeliveryPending));
    }
    [Fact]
    public void ConfirmedLeaverBlocksNothingAndIsBackWhenTheMarkIsTakenAway()
    {
        using var store = SqliteAdministrationStore.CreateNew(DbPath); var record = Record(); store.SaveStudent(record, null); var session = new TeacherSession(store, TestData.Catalog, "demo-beratung");
        Directory.CreateDirectory(StudentFolderLayout.Data(record.HomeDirectory)); var service = new ProfileDistribution(store); service.Distribute(record, service.Issue(record));
        store.SetReselection(record.Student.ExternalStudentId, true, null, "demo: Kurs gestrichen");
        TeacherDashboard Summary() => TeacherDashboardBuilder.Build(store, session); void Mark(DepartureStatus status) { var now = store.Students().Single(); store.SaveStudent(now with { Version = now.Version + 1, Student = now.Student with { Departure = status } }, now.Version); }
        Assert.Equal((1, 1, 1), (Summary().Students, Summary().StillChoosing, Summary().Reselections));
        Mark(DepartureStatus.ConfirmedDeparture);
        var gone = Summary(); Assert.Equal((0, 0, 0, 0, 0, 1), (gone.Students, gone.StillChoosing, gone.MissingChoices, gone.Reselections, gone.DeliveryPending, gone.Leavers)); Assert.False(session.Overview().Single().RequiresReselection);
        Mark(DepartureStatus.Active);
        Assert.Equal((1, 1, 1, 0), (Summary().Students, Summary().StillChoosing, Summary().Reselections, Summary().Leavers));
    }
    [Fact]
    public void CorrectedPriorEducationNeedsNewFilesAsLongAsTheChoiceCanStillBeChanged()
    {
        using var store = SqliteAdministrationStore.CreateNew(DbPath); var record = Record(); store.SaveStudent(record, null); var session = new TeacherSession(store, TestData.Catalog, "demo-beratung");
        Directory.CreateDirectory(StudentFolderLayout.Data(record.HomeDirectory)); var service = new ProfileDistribution(store); service.Distribute(record, service.Issue(record));
        // Entered by the advisers, so nobody is „unfinished“; but the folder is there and the deadline is ahead.
        session.Save(TestData.Choice with { StudentId = record.Student.ExternalStudentId }, null, RevisionSource.TeacherEdit, "Synthetisch");
        store.SaveStudent(record with { Version = 2, Student = record.Student with { Prerequisites = record.Student.Prerequisites with { ContinuousBilingual = Knowledge.Yes } } }, 1);
        var open = TeacherDashboardBuilder.Build(store, session, choiceStillOpen: true); Assert.Equal((1, 1, true), (open.DeliveryPending, open.OpenFolders, open.AnyoneChoosing));
        var over = TeacherDashboardBuilder.Build(store, session); Assert.Equal((0, false), (over.DeliveryPending, over.AnyoneChoosing));
        var cleared = TeacherDashboardBuilder.Build(store, session, new HashSet<string> { record.Student.ExternalStudentId }, choiceStillOpen: true); Assert.Equal((0, 0, false), (cleared.DeliveryPending, cleared.OpenFolders, cleared.AnyoneChoosing));
    }
    [Fact]
    public void RejectedPupilChoiceIsAskedOnlyOnceAlsoAfterRestartAndUnderAnotherPath()
    {
        var record = Record(); var id = record.Student.ExternalStudentId; var file = Path.Combine(StudentFolderLayout.Data(record.HomeDirectory), "aktuell.json"); Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var pupils = TestData.Choice with { StudentId = id, Revision = 2 }; var bytes = GsmKurswahl.Storage.JsonDocuments.WriteChoice(pupils); File.WriteAllBytes(file, bytes);
        ImportOrigin Origin(string path) => new(path, StudentFolderCleanup.Token(bytes), "m3-choice-v1", DateTimeOffset.UtcNow, "");
        using (var store = SqliteAdministrationStore.CreateNew(DbPath))
        {
            store.SaveStudent(record, null); var session = new TeacherSession(store, TestData.Catalog, "demo-beratung");
            var preview = session.Preview(pupils, id, Origin(file)); Assert.Throws<InvalidOperationException>(() => session.Reject(preview, "")); // nothing of the advisers could stay
            session.Save(TestData.Choice with { StudentId = id }, null, RevisionSource.TeacherEdit, "Beratung"); preview = session.Preview(pupils, id, Origin(file)); Assert.NotEmpty(preview.Conflict);
            session.Reject(preview, "Telefonisch geklärt");
            var last = store.History(id).Last(); Assert.Equal(RevisionSource.TeacherEdit, last.Source); Assert.Empty(last.Changes); Assert.Contains("nicht übernommen", last.Reason); Assert.EndsWith("Telefonisch geklärt", last.Reason);
        }
        using (var store = new SqliteAdministrationStore(DbPath))
        {
            var session = new TeacherSession(store, TestData.Catalog, "demo-beratung");
            Assert.True(session.Preview(pupils, id, Origin(file)).Duplicate); Assert.True(session.Preview(pupils, id, Origin(file.Replace(root, "X:"))).Duplicate);
            Assert.NotEmpty(session.Preview(pupils with { Revision = 3 }, id, Origin(file) with { ContentHash = "neu" }).Conflict); // the pupil's next choice is asked about again
            Assert.NotEqual("nicht_eingesammelt", StudentFolderCleanup.Clean(store, store.Students().Single(), "demo-beratung").Status); Assert.Equal(bytes, store.CollectedFiles(id).Single(f => f.FileName == "aktuell.json").Content);
        }
    }
    [Fact]
    public void ReimportPreservesAdministrativeCorrectionsAndChoiceHistory()
    {
        using var store = SqliteAdministrationStore.CreateNew(DbPath);
        var imported = Record() with { Origin = new("demo.csv", "hash1", "mapping1", DateTimeOffset.UtcNow, "demo-beratung") };
        Assert.Throws<InvalidOperationException>(() => StudentImportService.Confirm(store, imported, null, false));
        Assert.True(StudentImportService.Confirm(store, imported, null, true));
        var current = store.Students().Single();
        store.SaveStudent(current with { Version = 2, Student = current.Student with { Prerequisites = PriorEducation.Unknown with { InformaticsImp = Knowledge.Yes } } }, 1);
        var session = new TeacherSession(store, TestData.Catalog, "demo-beratung");
        session.Save(TestData.Choice, null, RevisionSource.TeacherEdit, "Lehrerwahl");
        Assert.False(StudentImportService.Confirm(store, imported, 2, true));
        Assert.Equal(Knowledge.Yes, store.Students().Single().Student.Prerequisites.InformaticsImp);
        Assert.Single(store.History("demo-001"));
        Assert.True(StudentImportService.Confirm(store, imported with { Origin = imported.Origin! with { ContentHash = "hash2" } }, 2, true));
        Assert.Equal(3, store.Students().Single().Version); Assert.Single(store.History("demo-001"));
        Assert.False(store.Students().Single().MappingConfirmed);
    }
    [Fact]
    public void SingleWriterUnknownSchemaAndCorruptDatabaseAreRejected()
    {
        using (var store = SqliteAdministrationStore.CreateNew(DbPath))
            Assert.Throws<IOException>(() => new SqliteAdministrationStore(DbPath));
        using (var connection = new SqliteConnection($"Data Source={DbPath};Pooling=False"))
        { connection.Open(); using var command = connection.CreateCommand(); command.CommandText = "PRAGMA user_version=99"; command.ExecuteNonQuery(); }
        Assert.Throws<InvalidDataException>(() => new SqliteAdministrationStore(DbPath));
        File.WriteAllText(Path.Combine(root, "broken.db"), "synthetic broken database");
        Assert.Throws<SqliteException>(() => new SqliteAdministrationStore(Path.Combine(root, "broken.db")));
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LegacyUnaffectedCancellationPreservesPreviousCollectionDecision(bool teacherEdit)
    {
        using var store = SqliteAdministrationStore.CreateNew(DbPath);
        var record = Record();
        store.SaveStudent(record, null);
        var session = new TeacherSession(store, TestData.Catalog, "demo-beratung");
        var choice = TestData.Choice;
        var origin = new ImportOrigin("demo-home/aktuell.json", "hash1", "v1", DateTimeOffset.UtcNow, record.WindowsUsername);
        var first = session.Save(choice, null, RevisionSource.StudentSubmission, "Erste Übernahme", origin);
        var previous = teacherEdit ? session.Save(choice, first.Id, RevisionSource.TeacherEdit, "Bewusste Bestätigung") : first;
        var legacy = session.Save(choice with { OfferVersion = "demo-anderes-angebot" }, previous.Id,
            RevisionSource.OfferCancellation, "Anderes Angebot gestrichen");
        Assert.Empty(legacy.Changes);
        var preview = session.Preview(choice with { Revision = choice.Revision + 1 }, choice.StudentId, origin with { ContentHash = "hash2" });
        Assert.Equal(teacherEdit, preview.Conflict.Length > 0);
        Assert.Equal(legacy.Id, preview.ExpectedActive);
    }
    [Fact]
    public void CollectionPreservesTeacherChangesAndRestorationAppends()
    {
        using var store = SqliteAdministrationStore.CreateNew(DbPath); var record = Record(); store.SaveStudent(record, null);
        var session = new TeacherSession(store, TestData.Catalog, "demo-beratung");
        var origin = new ImportOrigin("demo-home/aktuell.json", "hash1", "v1", DateTimeOffset.UtcNow, record.WindowsUsername);
        var initial = session.Preview(TestData.Choice, record.Student.ExternalStudentId, origin);
        Assert.Throws<InvalidOperationException>(() => session.Confirm(initial, false, false, "Test"));
        session.Confirm(initial, true, false, "Erste Übernahme");
        var first = store.History("demo-001").Single();
        var edited = session.Save(first.Snapshot with { Selections = [TestData.Select(TestData.Offer())] }, first.Id, RevisionSource.TeacherEdit, "Synthetische Korrektur");
        var repeat = session.Preview(first.Snapshot, "demo-001", origin);
        Assert.True(repeat.Duplicate); session.Confirm(repeat, true, false, "Wiederholung"); Assert.Equal(2, store.History("demo-001").Length);
        var stale = session.Preview(first.Snapshot, "demo-001", origin with { ContentHash = "changed" });
        Assert.NotEmpty(stale.Conflict); Assert.Throws<InvalidOperationException>(() => session.Confirm(stale, true, false, "Altdatei"));
        var restored = session.Restore("demo-001", first.Id, edited.Id, "Bewusste Wiederherstellung");
        Assert.Equal(edited.Id, restored.PreviousRevisionId); Assert.Equal(3, store.History("demo-001").Length);
        Assert.Empty(restored.Snapshot.Selections); Assert.Single(restored.Changes);
        Assert.Throws<InvalidOperationException>(() => session.Save(first.Snapshot, first.Id, RevisionSource.TeacherEdit, "Veralteter Stand"));
        Assert.Throws<InvalidOperationException>(() => session.FollowUp("demo-001", false, null, "Nicht freigeben"));
    }
    [Fact]
    public void PrerequisiteCorrectionInvalidatesPreviewAndUsesProtectedData()
    {
        using var store = SqliteAdministrationStore.CreateNew(DbPath); var record = Record(); store.SaveStudent(record, null);
        var offer = TestData.Offer("INF-BF", "INF") with { Requirements = [Requirement.Informatics] };
        var catalog = TestData.Catalog with { Subjects = [new("INF", "Informatik")], Offers = [offer] };
        var choice = TestData.Choice with { Selections = [TestData.Select(offer)] };
        var session = new TeacherSession(store, catalog, "demo-beratung");
        var origin = new ImportOrigin("demo-home", "hash", "v1", DateTimeOffset.UtcNow, record.WindowsUsername);
        var preview = session.Preview(choice, "demo-001", origin);
        var corrected = record with { Version = 2, Student = record.Student with { Prerequisites = PriorEducation.Unknown with { InformaticsBridge = Knowledge.No, InformaticsImp = Knowledge.No } } };
        store.SaveStudent(corrected, 1);
        Assert.Throws<InvalidOperationException>(() => session.Confirm(preview, true, false, "Veraltet"));
        var updated = session.Preview(choice, "demo-001", origin);
        Assert.Contains(updated.Validation.Messages, m => m.Rule.Id == "PREREQUISITE-NO");
        session.Confirm(updated, true, false, "Mit Prüffehler übernommen");
        // Nutzerentscheidung 26.12.2026: a violation is corrected in step 6, it is no re-election by itself.
        var stored = session.Overview().Single();
        Assert.Equal(ReviewStatus.Invalid, stored.Validation!.Status); Assert.False(stored.RequiresReselection);
        Assert.Throws<InvalidOperationException>(() => store.SaveStudent(corrected, 1));
        Assert.Throws<InvalidOperationException>(() => store.SaveStudent(Record(2) with { WindowsUsername = record.WindowsUsername }, null));
    }
    [Fact]
    public void ProfilesRoundTripAndOldProfileCannotWinAgainstCorrection()
    {
        using var store = SqliteAdministrationStore.CreateNew(DbPath); var record = Record() with { WindowsUsername = "" }; store.SaveStudent(record, null); Directory.CreateDirectory(StudentFolderLayout.Data(record.HomeDirectory));
        var distribution = new ProfileDistribution(store);
        var issued = distribution.Issue(record);
        var reader = new ProfileReader();
        Assert.Equal("verteilt", distribution.Distribute(record, issued).Status);
        Assert.Equal(ProfileStatus.Verified, reader.Read(StudentFolderLayout.Data(record.HomeDirectory), "demo-001", 2029).Status);
        Assert.Equal("verteilt", distribution.Distribute(record, issued).Status); Assert.Empty(store.History("demo-001"));
        var corrected = record with { Version = 2, Student = record.Student with { Prerequisites = PriorEducation.Unknown with { InformaticsImp = Knowledge.Yes } } }; store.SaveStudent(corrected, 1);
        Assert.Equal("veraltet", distribution.Distribute(corrected, issued).Status);
        var newer = distribution.Issue(corrected); Assert.Equal(2, newer.Profile.ProfileRevision);
        var data = StudentFolderLayout.Data(record.HomeDirectory);
        File.WriteAllText(Path.Combine(data, "fachangebot.json"), "{");
        Assert.Equal("Profil_abweichend", distribution.Distribute(corrected, newer, TestData.WorkflowCatalog).Status);
        Assert.Equal(issued.ProfileBytes, File.ReadAllBytes(Path.Combine(data, "profil.json")));
        Assert.Equal("verteilt", distribution.Distribute(corrected, newer).Status);
        Assert.Equal(Knowledge.Yes, reader.Read(StudentFolderLayout.Data(record.HomeDirectory), "demo-001", 2029).Prerequisites.InformaticsImp);
        Assert.Equal("veraltet", distribution.Distribute(record, issued).Status);
    }
    [Fact]
    public void HundredProfilesContinueAfterOneLockedTargetWithoutChangingChoices()
    {
        using var store = SqliteAdministrationStore.CreateNew(DbPath);
        var distribution = new ProfileDistribution(store); var records = Enumerable.Range(1, 100).Select(Record).ToArray();
        foreach (var record in records) { store.SaveStudent(record, null); Directory.CreateDirectory(StudentFolderLayout.Data(record.HomeDirectory)); File.WriteAllText(Path.Combine(StudentFolderLayout.Data(record.HomeDirectory), "aktuell.json"), "synthetic unchanged choice"); }
        using var locked = new FileStream(Path.Combine(StudentFolderLayout.Data(records[49].HomeDirectory), ".profil.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var reports = records.Select(r => distribution.Distribute(r, distribution.Issue(r))).ToArray();
        Assert.Equal(99, reports.Count(r => r.Status == "verteilt")); Assert.Single(reports, r => r.Status == "Zugriff_verweigert");
        Assert.Equal(100, store.DistributionLog().Length);
        Assert.All(records, r => Assert.Equal("synthetic unchanged choice", File.ReadAllText(Path.Combine(StudentFolderLayout.Data(r.HomeDirectory), "aktuell.json"))));
    }
    [Fact]
    public void CorruptOrForeignProfileIsNotOverwritten()
    {
        using var store = SqliteAdministrationStore.CreateNew(DbPath); var record = Record(); store.SaveStudent(record, null); Directory.CreateDirectory(StudentFolderLayout.Data(record.HomeDirectory));
        var distribution = new ProfileDistribution(store); var issued = distribution.Issue(record);
        var path = Path.Combine(StudentFolderLayout.Data(record.HomeDirectory), "profil.json"); File.WriteAllText(path, "broken");
        Assert.Equal("Profil_abweichend", distribution.Distribute(record, issued).Status); Assert.Equal("broken", File.ReadAllText(path));
    }
    [Fact]
    public void ReligionCasesListChangesAndRequiredAssessmentsFromTeacherStock()
    {
        // AGVO §21 Abs.2 Nr.4/5; Nutzerentscheidung 10.11.2026: Oberstufenberatung plant Feststellungsprüfungen aus dem Lehrerbestand.
        TeacherState State(int number, string? grade10, Knowledge exam, string[] oral, params (string Subject, int[] Semesters)[] religion)
        {
            var record = Record(number);
            record = record with { Student = record.Student with { Prerequisites = PriorEducation.Unknown with { ReligionEthicsGrade10 = grade10, ReligionEthicsExamPermission = exam } } };
            var choice = TestData.Choice with { StudentId = record.Student.ExternalStudentId, PlannedOralSubjects = [.. oral],
                Selections = [.. religion.Select(r => new CourseSelection(r.Subject + "-BF", r.Subject, CourseType.Bf, CourseVariant.Normal, [.. r.Semesters]))] };
            var revision = new ChoiceRevision(Guid.NewGuid(), null, choice.StudentId, DateTimeOffset.UtcNow, "demo-beratung", ActorRole.Teacher,
                RevisionSource.TeacherEdit, "Demo", choice.OfferVersion, choice.RuleVersion, choice, [], null);
            return new(record, revision, null, false, null, "");
        }
        int[] four = [1, 2, 3, 4];
        var cases = ReligionCases.All([
            State(1, "KR", Knowledge.Unknown, ["BIO", "G"], ("KR", four)),                 // continues: no case
            State(2, "KR", Knowledge.Unknown, ["BIO", "G"], ("ETH", four)),                // change, no oral plan
            State(3, "KR", Knowledge.Unknown, ["ETH", "M"], ("ETH", four)),                // change with oral plan: assessment
            State(4, "ER", Knowledge.Yes, ["ETH", "M"], ("ETH", four)),                    // already confirmed
            State(5, "KR", Knowledge.Unknown, ["BIO", "G"], ("KR", [1, 2]), ("ETH", [3, 4])), // change during the course
            State(6, null, Knowledge.Unknown, ["ETH", "M"], ("ETH", four)),                // class 10 unknown: other review rule
            new TeacherState(Record(7), null, null, false, null, "")]);                    // no choice yet
        Assert.Equal(new[] { "demo-002", "demo-003", "demo-004", "demo-005" }, cases.Select(c => c.State.Record.Student.ExternalStudentId));
        Assert.Equal("ETH", Assert.Single(cases.Where(c => c.AssessmentSubject is not null)).AssessmentSubject);
        Assert.Equal("demo-003", cases.Single(c => c.AssessmentSubject is not null).State.Record.Student.ExternalStudentId);
        Assert.Contains("Feststellungsprüfung ETH", cases.Single(c => c.AssessmentSubject is not null).Note);
        var during = cases.Single(c => c.ChangeDuringCourse);
        Assert.Equal(new[] { "KR", "ETH" }, during.Chosen);
    }
    [Fact]
    public void SaveStudentRejectsInvalidPrerequisitesAndUndefinedDeparture()
    {
        using var store = SqliteAdministrationStore.CreateNew(DbPath);
        var valid = Record();
        Assert.Throws<ArgumentException>(() => store.SaveStudent(valid with { Student = valid.Student with { Departure = (DepartureStatus)99 } }, null));
        Assert.Throws<ArgumentException>(() => store.SaveStudent(valid with { Student = valid.Student with { Prerequisites = PriorEducation.Unknown with { SportExemptSemesters = [0] } } }, null));
        Assert.Throws<ArgumentException>(() => store.SaveStudent(valid with { Student = valid.Student with { Prerequisites = PriorEducation.Unknown with { SportExemptSemesters = [5] } } }, null));
        Assert.Throws<ArgumentException>(() => store.SaveStudent(valid with { Student = valid.Student with { Prerequisites = PriorEducation.Unknown with { SportExemptSemesters = [1, 1] } } }, null));
        Assert.Throws<ArgumentException>(() => store.SaveStudent(valid with { Student = valid.Student with { Prerequisites = PriorEducation.Unknown with { ReligionEthicsGrade10 = "FR" } } }, null));
        Assert.Throws<ArgumentException>(() => store.SaveStudent(valid with { Student = valid.Student with { Prerequisites = PriorEducation.Unknown with { ContinuedLanguages = ["E", " "] } } }, null));
        Assert.Throws<ArgumentException>(() => store.SaveStudent(valid with { Student = valid.Student with { Prerequisites = PriorEducation.Unknown with { ContinuedLanguages = ["E", "e"] } } }, null));

        var imported = valid with { Origin = new("demo.csv", "hash1", "mapping1", DateTimeOffset.UtcNow, "demo-beratung") };
        Assert.True(StudentImportService.Confirm(store, imported, null, true));
        Assert.False(StudentImportService.HasManualCorrections(store, store.Students().Single()));
        var current = store.Students().Single();
        store.SaveStudent(current with { Version = 2, Student = current.Student with { Prerequisites = PriorEducation.Unknown with { InformaticsImp = Knowledge.Yes } } }, 1);
        Assert.True(StudentImportService.HasManualCorrections(store, store.Students().Single()));
    }

    [Fact]
    public void PartialReimportPreservesManualEditsConfirmedDirectoryVariantAndDetectsUsernameProfileChange()
    {
        using var store = SqliteAdministrationStore.CreateNew(DbPath);
        var manualPrereq = new PriorEducation(Knowledge.No, Knowledge.Yes, Knowledge.No, Knowledge.No, "KR", [1, 2])
        {
            ContinuedLanguages = ["E", "F"],
            ReligionEthicsPermission = Knowledge.Yes,
            ReligionEthicsExamPermission = Knowledge.No,
            PermanentSportExemption = Knowledge.Yes
        };
        var homeDir = Path.Combine(root, "homes", "10a", "Muster.Anna2");
        var initial = new StudentRecord(SchemaVersions.StudentRecord,
            new(Guid.NewGuid(), "demo-001", "Muster, Anna", "10a", 2029, DepartureStatus.ExpectedDeparture, manualPrereq),
            "anna.muster", homeDir, true, 1, "Oberstufenberatung", DateTimeOffset.UtcNow, null);
        store.SaveStudent(initial, null);

        var distributor = new ProfileDistribution(store);
        var issued = distributor.Issue(initial);
        var asvCandidate = new StudentRecord(SchemaVersions.StudentRecord,
            new(Guid.NewGuid(), "demo-001", "Muster, Anna", "10a", 2029, DepartureStatus.Active,
                new PriorEducation(Knowledge.No, Knowledge.No, Knowledge.No, Knowledge.No, "KR", []) { ContinuedLanguages = ["E", "F", "SPA"] }),
            "", "10a/Muster.Anna", false, 1, "Oberstufenberatung", DateTimeOffset.UtcNow,
            new("asv.csv", "h1", "asv-gsm-kurswahl-v1", DateTimeOffset.UtcNow, "Oberstufenberatung"));
        Assert.Equal("Voraussetzungen", StudentImportService.Differences(initial, asvCandidate));
        Assert.True(StudentImportService.Confirm(store, asvCandidate, 1, true));
        var merged = store.Students().Single();
        Assert.True(merged.MappingConfirmed);
        Assert.Equal("anna.muster", merged.WindowsUsername);
        Assert.Equal(homeDir, merged.HomeDirectory);
        Assert.Equal(DepartureStatus.ExpectedDeparture, merged.Student.Departure);
        Assert.Equal([1, 2], merged.Student.Prerequisites.SportExemptSemesters);
        Assert.Equal(Knowledge.Yes, merged.Student.Prerequisites.ReligionEthicsPermission);
        Assert.Equal(Knowledge.No, merged.Student.Prerequisites.ReligionEthicsExamPermission);
        Assert.Equal(Knowledge.Yes, merged.Student.Prerequisites.PermanentSportExemption);
        Assert.Equal(["E", "F", "SPA"], merged.Student.Prerequisites.ContinuedLanguages.ToArray());

        var renamedUser = merged with { Version = 3, WindowsUsername = "anna.neu" };
        store.SaveStudent(renamedUser, 2);
        Assert.Equal("veraltet", distributor.Distribute(renamedUser, issued).Status);
        var summary = TeacherDashboardBuilder.Build(store, new TeacherSession(store, TestData.WorkflowCatalog, "Oberstufenberatung"));
        Assert.Equal(1, summary.ProfilesToIssue);
    }

    public void Dispose() => Directory.Delete(root, true);
}
