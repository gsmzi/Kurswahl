using System.IO.Compression;
using System.Text.Json;
using GsmKurswahl.AdministrationStorage;
using GsmKurswahl.Application;
using GsmKurswahl.Domain;
using GsmKurswahl.Tests;

namespace GsmKurswahl.Storage.Tests;

public sealed class WorkspaceTransferTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "gsm-transfer-test-" + Guid.NewGuid());
    public void Dispose() { if (Directory.Exists(root)) Directory.Delete(root, true); }
    private string SeedExport()
    {
        var workspace = new TeacherWorkspace(Path.Combine(root, "source")); workspace.Create(TestData.WorkflowCatalog, "demo-transfer");
        workspace.Update(workspace.Active! with { Step = YearSetupStep.Complete });
        using var store = workspace.OpenActive();
        store.SaveStudent(new(SchemaVersions.StudentRecord, new(Guid.NewGuid(), "demo-001", "Demo Transfer", "10a", 2029, DepartureStatus.Active, PriorEducation.Unknown), "", "", false, 1, "demo-transfer", DateTimeOffset.UtcNow, null), null);
        var session = new TeacherSession(store, TestData.WorkflowCatalog, "demo-transfer");
        session.Save(TestData.Choice, null, RevisionSource.TeacherEdit, "Demo Ursprung");
        store.SavePlanningDocument(CoursePlanning.Capture(store, TestData.WorkflowCatalog, "demo-transfer", "Demo Stand", true));
        store.SetReselection("demo-001", true, null, "Demo Nachwahl");
        var file = Path.Combine(root, "transfer.gsm-transfer"); WorkspaceTransfer.Export(workspace.Active!, store, file); return file;
    }
    [Fact]
    public void RoundTripPreservesHistoryAndPlansWithoutOverwritingOldWorkspace()
    {
        var file = SeedExport(); var target = WorkspaceTransfer.Import(file, Path.Combine(root, "target"));
        Assert.Equal(YearSetupStep.Complete, target.Active!.Step);
        using (var store = target.OpenActive())
        {
            var history = store.History("demo-001"); Assert.Single(history); Assert.Single(store.PlanningDocuments());
            Assert.Equal("Demo Nachwahl", store.Reselection("demo-001").Note);
            new TeacherSession(store, target.Active.Catalog, "demo-target").Save(history[0].Snapshot, history[0].Id, RevisionSource.TeacherEdit, "Demo Rückweg");
            WorkspaceTransfer.Export(target.Active, store, Path.Combine(root, "return.gsm-transfer"));
        }
        var returned = WorkspaceTransfer.Import(Path.Combine(root, "return.gsm-transfer"), Path.Combine(root, "returned"));
        using var result = returned.OpenActive(); Assert.Equal(2, result.History("demo-001").Length);
        using var original = new TeacherWorkspace(Path.Combine(root, "source")).OpenActive(); Assert.Single(original.History("demo-001"));
        Assert.Throws<IOException>(() => WorkspaceTransfer.Import(file, target.Root));
        Assert.Throws<IOException>(() => WorkspaceTransfer.Export(target.Active, result, file));
    }
    [Fact]
    public void OversizedManifestDoesNotPublishUnreadableTransfer()
    {
        var workspace = new TeacherWorkspace(root);
        workspace.Create(TestData.Catalog, "demo-beratung");
        using var store = workspace.OpenActive();
        var path = Path.Combine(root, "export.gsm-transfer");
        var year = workspace.Active! with { Actor = new string('x', 4 * 1024 * 1024) };
        Assert.Throws<InvalidDataException>(() => WorkspaceTransfer.Export(year, store, path));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void ChangedPreviewAndUnexpectedArchiveEntriesAreRejected()
    {
        var file = SeedExport(); var manifest = WorkspaceTransfer.Inspect(file);
        Assert.Throws<IOException>(() => WorkspaceTransfer.Import(file, Path.Combine(root, "changed"), manifest with { CreatedAt = manifest.CreatedAt.AddMinutes(-1) }));
        using (var zip = ZipFile.Open(file, ZipArchiveMode.Update)) zip.CreateEntry("../unexpected.txt");
        Assert.Throws<InvalidDataException>(() => WorkspaceTransfer.Import(file, Path.Combine(root, "unexpected")));
        Assert.False(Directory.Exists(Path.Combine(root, "unexpected")));
    }
    [Fact]
    public void CorruptDatabaseAndUnknownVersionAreRejectedBeforeImport()
    {
        var file = SeedExport();
        using (var zip = ZipFile.Open(file, ZipArchiveMode.Update))
        {
            zip.GetEntry("verwaltung.db")!.Delete(); using var stream = zip.CreateEntry("verwaltung.db").Open(); stream.Write([1, 2, 3]);
        }
        Assert.Throws<InvalidDataException>(() => WorkspaceTransfer.Import(file, Path.Combine(root, "invalid")));
        Assert.False(Directory.Exists(Path.Combine(root, "invalid")));
        using (var zip = ZipFile.Open(file, ZipArchiveMode.Update))
        {
            var entry = zip.GetEntry("transfer.json")!; TransferManifest value;
            using (var stream = entry.Open()) value = JsonSerializer.Deserialize<TransferManifest>(stream, DocumentJson.Options)!;
            entry.Delete(); using var output = zip.CreateEntry("transfer.json").Open(); JsonSerializer.Serialize(output, value with { SchemaVersion = 99 }, DocumentJson.Options);
        }
        Assert.Throws<InvalidDataException>(() => WorkspaceTransfer.Inspect(file));
    }

    [Fact]
    public void ImportIntoUpdatesExistingYearWithBackupAndPreservesOtherYears()
    {
        var targetRoot = Path.Combine(root, "admin-multi");
        var workspace = new TeacherWorkspace(targetRoot);
        workspace.Create(TestData.WorkflowCatalog, "Oberstufenberatung");
        using (var store2029 = workspace.OpenActive())
        {
            store2029.SaveStudent(new(SchemaVersions.StudentRecord, new(Guid.NewGuid(), "demo-001", "Muster, Anna", "10a", 2029, DepartureStatus.Active, PriorEducation.Unknown),
                "", "", true, 1, "Oberstufenberatung", DateTimeOffset.UtcNow, null), null);
            new TeacherSession(store2029, workspace.Active!.Catalog, "Oberstufenberatung").Save(TestData.Choice, null, RevisionSource.TeacherEdit, "Stand vor Netzwechsel");
        }
        var catalog2030 = TestData.WorkflowCatalog with { GraduationYear = 2030, Version = "gsm-2030-v1" };
        workspace.Create(catalog2030, "Oberstufenberatung");
        using (var store2030 = workspace.OpenActive())
        {
            store2030.SaveStudent(new(SchemaVersions.StudentRecord, new(Guid.NewGuid(), "demo-2030", "Beispiel, Max", "9a", 2030, DepartureStatus.Active, PriorEducation.Unknown),
                "", "", true, 1, "Oberstufenberatung", DateTimeOffset.UtcNow, null), null);
        }

        // Export 2029 into a temporary pedagogical copy, add a revision, and re-import via ImportInto.
        workspace.Activate(2029);
        var transferOut = Path.Combine(root, "out-2029.gsm-transfer");
        using (var s29 = workspace.OpenActive()) WorkspaceTransfer.Export(workspace.Active!, s29, transferOut);

        var pedWorkspace = WorkspaceTransfer.Import(transferOut, Path.Combine(root, "ped"));
        var transferBack = Path.Combine(root, "back-2029.gsm-transfer");
        using (var pedStore = pedWorkspace.OpenActive())
        {
            var prev = pedStore.History("demo-001").Single();
            new TeacherSession(pedStore, pedWorkspace.Active!.Catalog, "Oberstufenberatung").Save(prev.Snapshot, prev.Id, RevisionSource.StudentSubmission, "Rückkehr aus pädagogischem Netz");
            WorkspaceTransfer.Export(pedWorkspace.Active, pedStore, transferBack);
        }

        WorkspaceTransfer.ImportInto(workspace, transferBack);
        Assert.Equal(2029, workspace.Active!.Catalog.GraduationYear);
        Assert.Equal([2029, 2030], workspace.Document.Years.Select(y => y.Catalog.GraduationYear).Order().ToArray());
        using (var updated2029 = workspace.OpenActive())
            Assert.Equal(2, updated2029.History("demo-001").Length);
        workspace.Activate(2030);
        using (var preserved2030 = workspace.OpenActive())
            Assert.Equal("demo-2030", Assert.Single(preserved2030.Students()).Student.ExternalStudentId);
        var backups = Directory.GetFiles(Path.Combine(targetRoot, "Sicherungen"), "*.gsm-transfer");
        Assert.Single(backups);

        // New graduation year (2031) via ImportInto is added alongside existing years.
        var freshRoot = Path.Combine(root, "fresh-2031");
        var freshWs = new TeacherWorkspace(freshRoot);
        freshWs.Create(TestData.WorkflowCatalog with { GraduationYear = 2031, Version = "gsm-2031-v1" }, "Oberstufenberatung");
        var transfer2031 = Path.Combine(root, "year-2031.gsm-transfer");
        using (var s31 = freshWs.OpenActive()) WorkspaceTransfer.Export(freshWs.Active!, s31, transfer2031);
        WorkspaceTransfer.ImportInto(workspace, transfer2031);
        Assert.Equal([2029, 2030, 2031], workspace.Document.Years.Select(y => y.Catalog.GraduationYear).Order().ToArray());
    }
}
