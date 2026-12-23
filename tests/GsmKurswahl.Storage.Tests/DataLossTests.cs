using GsmKurswahl.AdministrationStorage;
using GsmKurswahl.Application;
using GsmKurswahl.Domain;
using GsmKurswahl.Tests;

namespace GsmKurswahl.Storage.Tests;

// Nutzerauftrag 23.12.2026: search for ways to lose a choice. Every test reproduces a gap that existed before. Synthetic data only.
public sealed class DataLossTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "gsm-loss-" + Guid.NewGuid());
    private string File1 => Path.Combine(root, "aktuell.json");
    public DataLossTests() => Directory.CreateDirectory(root);
    public void Dispose() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(root, true); }

    [Fact]
    public async Task InterruptedReplaceIsFinishedInsteadOfLosingTheNewFile()
    {
        var store = new JsonChoiceStore(File1); var first = await store.SaveAsync(TestData.Choice, null);
        // State in the middle of ReplaceFile: the old file is already the backup, the new one not yet in place.
        File.Move(File1, File1 + ".bak"); var temporary = File1 + ".x.tmp"; File.WriteAllBytes(temporary, JsonDocuments.WriteChoice(first.Choice with { Revision = 2 }));
        new AtomicFileCommitter().Commit(temporary, File1, exists: true);
        Assert.Equal(2, JsonDocuments.ReadChoice(File.ReadAllBytes(File1)).Revision); Assert.True(File.Exists(File1 + ".bak"));
    }

    [Fact]
    public async Task LostChoiceFileComesBackFromItsBackupAndTheNextSaveIsNewerThanEveryCollectedState()
    {
        var store = new JsonChoiceStore(File1); var one = await store.SaveAsync(TestData.Choice, null);
        var two = await store.SaveAsync(one.Choice with { Revision = one.Choice.Revision + 1 }, one.ContentToken);
        File.Delete(File1); // the backup holds the first save
        var loaded = await store.LoadAsync(); Assert.True(loaded!.FromBackup); Assert.Equal(one.ContentToken, loaded.ContentToken);

        var session = new StudentSession(TestData.Catalog, TestData.Choice.StudentId, store); await session.LoadAsync();
        Assert.Equal(TestData.Choice.Selections.Length, session.Choice.Selections.Length);
        Assert.Contains("letzte Sicherung", session.Message); Assert.True(session.IsDirty);
        await session.SaveAsync();
        var saved = await store.LoadAsync(); Assert.False(saved!.FromBackup); Assert.True(saved.Choice.Revision > two.Choice.Revision);
        Assert.Equal(one.Choice.DocumentId, saved.Choice.DocumentId);
    }

    [Fact]
    public async Task OpenDraftIsNotReplacedByTheOlderBackup()
    {
        var store = new JsonChoiceStore(File1); var session = new StudentSession(TestData.WorkflowCatalog, "demo-001", store);
        session.SetSelection("D-LF", [1, 2, 3, 4]); await session.SaveAsync(); session.SetSelection("M-LF", [1, 2, 3, 4]); await session.SaveAsync();
        File.Delete(File1); await session.LoadAsync();
        Assert.Equal(2, session.Choice.Selections.Length); Assert.True(session.IsDirty);
        await session.SaveAsync(); Assert.Equal(2, (await store.LoadAsync())!.Choice.Selections.Length);
    }

    private (SqliteAdministrationStore Store, StudentRecord Record) Pupil()
    {
        var home = Path.Combine(root, "home"); Directory.CreateDirectory(home);
        var store = SqliteAdministrationStore.CreateNew(Path.Combine(root, "verwaltung.db"));
        var record = new StudentRecord(SchemaVersions.StudentRecord, new(Guid.NewGuid(), "demo-001", "Demo Eins", "10a", 2029, DepartureStatus.Active, PriorEducation.Unknown), "", home, true, 1, "demo-beratung", DateTimeOffset.UtcNow, null);
        store.SaveStudent(record, null); return (store, record);
    }

    [Fact]
    public void FolderWithOnlyAnUnknownBackupIsNotCleared()
    {
        var (store, record) = Pupil(); using var _ = store;
        var service = new ProfileDistribution(store); Assert.Equal("verteilt", service.Distribute(record, service.Issue(record), TestData.Catalog).Status);
        var backup = Path.Combine(StudentFolderLayout.Data(record.HomeDirectory), "aktuell.json.bak"); File.WriteAllBytes(backup, JsonDocuments.WriteChoice(TestData.Choice));
        Assert.Equal("nicht_eingesammelt", StudentFolderCleanup.Clean(store, record, "demo-beratung", new HashSet<string>()).Status);
        Assert.True(File.Exists(backup)); Assert.Empty(store.CollectedStudentIds());
    }

    [Fact]
    public void WhoeverGetsNewFilesAfterClearingCountsAsChoosingAgain()
    {
        var (store, record) = Pupil(); using var _ = store; var service = new ProfileDistribution(store);
        service.Distribute(record, service.Issue(record), TestData.Catalog);
        Assert.Equal("geräumt", StudentFolderCleanup.Clean(store, record, "demo-beratung", new HashSet<string>()).Status);
        Assert.Contains("demo-001", store.CollectedStudentIds());
        Assert.Equal("verteilt", service.Distribute(record, service.Issue(record), TestData.Catalog).Status);
        Assert.Empty(store.CollectedStudentIds());
    }

    [Fact]
    public void ComparisonNamesExactlyWhatAnOlderFileLacksAndIgnoresDeletedPersons()
    {
        var workspace = new TeacherWorkspace(Path.Combine(root, "ws")); workspace.Create(TestData.WorkflowCatalog, "demo-beratung"); var file = Path.Combine(root, "alt.gsm-transfer");
        using var store = workspace.OpenActive();
        StudentRecord Record(string id) => new(SchemaVersions.StudentRecord, new(Guid.NewGuid(), id, "Demo " + id, "10a", 2029, DepartureStatus.Active, PriorEducation.Unknown), "", "", false, 1, "demo-beratung", DateTimeOffset.UtcNow, null);
        store.SaveStudent(Record("demo-001"), null); store.SaveStudent(Record("demo-002"), null);
        WorkspaceTransfer.Export(workspace.Active!, store, file);
        Assert.True(WorkspaceTransfer.MissingInFile(store, file).IsEmpty);
        var revision = new TeacherSession(store, workspace.Active!.Catalog, "demo-beratung").Save(TestData.Choice, null, RevisionSource.TeacherEdit, "Demo"); store.SetReselection("demo-001", true, null, "Demo");
        var gap = WorkspaceTransfer.MissingInFile(store, file);
        Assert.Equal((1, 0, 1), (gap.Choices, gap.MasterData, gap.Other)); Assert.Equal(revision.ChangedAt, gap.LatestChoice);
        store.DeleteStudent("demo-002", store.Students().Single(s => s.Student.ExternalStudentId == "demo-002").Student.Id, "demo-beratung", "Schulwechsel");
        Assert.True(WorkspaceTransfer.OnlyInFile(file, store).IsEmpty); // deleted on purpose is not lost
    }

    [Fact]
    public void MissingIndexBesideAnExistingStockIsRecognizedAndRestoredFromItsBackup()
    {
        var folder = Path.Combine(root, "index"); Assert.False(TeacherWorkspace.IndexMissing(folder));
        var workspace = new TeacherWorkspace(folder); workspace.Create(TestData.Catalog, "demo-beratung"); workspace.Update(workspace.Active! with { Step = YearSetupStep.Complete });
        Assert.False(TeacherWorkspace.IndexMissing(folder));
        File.Delete(Path.Combine(folder, "workspace.json")); Assert.True(TeacherWorkspace.IndexMissing(folder));
        TeacherWorkspace.RestoreIndex(folder); Assert.Equal(2029, new TeacherWorkspace(folder).Active!.Catalog.GraduationYear);
        Assert.Throws<IOException>(() => TeacherWorkspace.RestoreIndex(folder)); // never over an existing file
    }
}
