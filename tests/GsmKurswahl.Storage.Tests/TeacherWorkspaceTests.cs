using System.Text.Json;
using GsmKurswahl.AdministrationStorage;
using GsmKurswahl.Domain;
using GsmKurswahl.Tests;

namespace GsmKurswahl.Storage.Tests;

public sealed class TeacherWorkspaceTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "gsm-workspace-" + Guid.NewGuid());
    [Fact]
    public void YearAndSetupResumeAndExplicitActivationSurviveRestart()
    {
        var workspace = new TeacherWorkspace(root); Assert.Null(workspace.Active);
        workspace.Create(TestData.Catalog, "demo-beratung");
        workspace.Update(workspace.Active! with { Step = YearSetupStep.Mapping, SubmissionDeadline = new DateOnly(2027, 3, 15) });
        var reopened = new TeacherWorkspace(root);
        Assert.Equal(YearSetupStep.Mapping, reopened.Active!.Step); Assert.Equal(new DateOnly(2027, 3, 15), reopened.Active.SubmissionDeadline);
        reopened.Create(TestData.Catalog with { GraduationYear = 2030, Version = "demo-2030-v1" }, "demo-beratung");
        reopened.Activate(2029);
        Assert.Equal(2029, new TeacherWorkspace(root).Active!.Catalog.GraduationYear);
        Assert.Equal(2, new TeacherWorkspace(root).Document.Years.Length);
        using var db = reopened.OpenActive(); Assert.Empty(db.Students());
    }
    [Fact]
    public void EmptyDatabaseCannotBeAttachedToTwoYears()
    {
        var workspace = new TeacherWorkspace(root);
        workspace.Create(TestData.Catalog, "demo-beratung");
        var database = workspace.Active!.DatabasePath;
        workspace.Create(TestData.Catalog with { GraduationYear = 2030 }, "demo-beratung");
        var alias = Path.Combine(root, ".", "Abitur-2029", "verwaltung.db");
        Assert.Throws<InvalidDataException>(() => workspace.Attach(TestData.Catalog with { GraduationYear = 2031 }, alias, "demo-beratung"));
        var reopened = new TeacherWorkspace(root);
        Assert.Equal(2, reopened.Document.Years.Length);
        Assert.Equal(2030, reopened.Active!.Catalog.GraduationYear);
        Assert.Single(reopened.Document.Years, y => y.DatabasePath == database);
    }

    [Fact]
    public void DuplicateDatabaseInExistingWorkspaceIsRejectedUnchanged()
    {
        var workspace = new TeacherWorkspace(root);
        workspace.Create(TestData.Catalog, "demo-beratung");
        var year = workspace.Active!;
        var duplicate = year with { Catalog = year.Catalog with { GraduationYear = 2030 } };
        var bytes = JsonSerializer.SerializeToUtf8Bytes(workspace.Document with { Years = [year, duplicate] }, DocumentJson.Options);
        var path = Path.Combine(root, "workspace.json");
        File.WriteAllBytes(path, bytes);
        Assert.Throws<InvalidDataException>(() => new TeacherWorkspace(root));
        Assert.Equal(bytes, File.ReadAllBytes(path));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StaleYearCreationLeavesNoOrphanAndCanBeRetried(bool transfer)
    {
        var stale = new TeacherWorkspace(root);
        new TeacherWorkspace(root).Create(TestData.Catalog, "demo-beratung");
        var catalog = TestData.Catalog with { GraduationYear = 2030 };
        var archive = Path.Combine(root, "demo.gsm-transfer");
        if (transfer)
        {
            var source = new TeacherWorkspace(Path.Combine(root, "source"));
            source.Create(catalog, "demo-beratung");
            using var store = source.OpenActive();
            WorkspaceTransfer.Export(source.Active!, store, archive);
        }
        void Add(TeacherWorkspace workspace)
        {
            if (transfer) WorkspaceTransfer.ImportInto(workspace, archive);
            else workspace.Create(catalog, "demo-beratung");
        }
        Assert.Throws<IOException>(() => Add(stale));
        Assert.False(File.Exists(Path.Combine(root, "Abitur-2030", "verwaltung.db")));
        Add(new TeacherWorkspace(root));
        Assert.Equal(2, new TeacherWorkspace(root).Document.Years.Length);
    }

    [Fact]
    public void RelativeLocationCannotBeSilentlyReplaced()
    {
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, "location.json");
        const string invalid = """{"schemaVersion":1,"directory":"relativ"}""";
        File.WriteAllText(path, invalid);
        var settings = new TeacherWorkspaceLocation(root);
        Assert.Throws<InvalidDataException>(() => settings.Load());
        Assert.Throws<InvalidDataException>(() => settings.Remember(root));
        Assert.Equal(invalid, File.ReadAllText(path));
    }

    [Fact]
    public void MissingRegisteredDatabaseIsNeverRecreated()
    {
        var workspace = new TeacherWorkspace(root); workspace.Create(TestData.Catalog, "demo-beratung");
        var database = workspace.Active!.DatabasePath; File.Delete(database);
        Assert.Throws<FileNotFoundException>(() => new TeacherWorkspace(root).OpenActive());
        Assert.False(File.Exists(database));
    }
    [Fact]
    public void TruncatedDatabaseCannotBeOpenedAttachedOrReinitialized()
    {
        var workspace = new TeacherWorkspace(root);
        workspace.Create(TestData.Catalog, "demo-beratung");
        var path = workspace.Active!.DatabasePath;
        File.WriteAllBytes(path, []);
        Assert.Throws<InvalidDataException>(() => workspace.OpenActive());
        var other = new TeacherWorkspace(Path.Combine(root, "other"));
        Assert.Throws<InvalidDataException>(() => other.Attach(TestData.Catalog, path, "demo-beratung"));
        Assert.Throws<IOException>(() => SqliteAdministrationStore.CreateNew(path));
        Assert.Empty(File.ReadAllBytes(path));
        Assert.Null(other.Active);
    }

    [Fact]
    public void OversizedWorkspaceUpdatePreservesPreviousFile()
    {
        var workspace = new TeacherWorkspace(root);
        workspace.Create(TestData.Catalog, "demo-beratung");
        var path = Path.Combine(root, "workspace.json");
        var before = File.ReadAllBytes(path);
        Assert.Throws<InvalidDataException>(() => workspace.Update(workspace.Active! with { Actor = new string('x', 4 * 1024 * 1024) }));
        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.Equal("demo-beratung", new TeacherWorkspace(root).Active!.Actor);
    }

    [Fact]
    public void StaleWorkspaceWriteIsRejectedAndCurrentStatePreserved()
    {
        var first = new TeacherWorkspace(root); first.Create(TestData.Catalog, "demo-beratung");
        var second = new TeacherWorkspace(root);
        first.Update(first.Active! with { Step = YearSetupStep.Import });
        Assert.Throws<IOException>(() => second.Update(second.Active! with { Step = YearSetupStep.Complete }));
        Assert.Equal(YearSetupStep.Import, new TeacherWorkspace(root).Active!.Step);
    }
    [Theory]
    [InlineData("broken")]
    [InlineData("{\"schemaVersion\":99,\"activeYear\":null,\"years\":[]}")]
    public void InvalidWorkspaceIsNotOverwritten(string text)
    {
        Directory.CreateDirectory(root); var path = Path.Combine(root, "workspace.json"); File.WriteAllText(path, text);
        Assert.ThrowsAny<Exception>(() => new TeacherWorkspace(root)); Assert.Equal(text, File.ReadAllText(path));
    }
    [Fact]
    public void ExistingDatabaseCanBeAttachedWithoutChangingItsRecords()
    {
        Directory.CreateDirectory(root); var path = Path.Combine(root, "previous.db");
        using (var db = SqliteAdministrationStore.CreateNew(path))
            db.SaveStudent(new(SchemaVersions.StudentRecord, new(Guid.NewGuid(), "demo-001", "Demo Eins", "10-demo", 2029, DepartureStatus.Active, PriorEducation.Unknown), "DEMO\\test1", "", false, 1, "demo-beratung", DateTimeOffset.UtcNow, null), null);
        var workspace = new TeacherWorkspace(Path.Combine(root, "managed"));
        Assert.Throws<InvalidDataException>(() => workspace.Attach(TestData.Catalog with { GraduationYear = 2030 }, path, "demo-beratung"));
        workspace.Attach(TestData.Catalog, path, "demo-beratung");
        using var attached = new TeacherWorkspace(Path.Combine(root, "managed")).OpenActive();
        Assert.Equal("Demo Eins", attached.Students().Single().Student.DisplayName);
    }
    [Fact]
    public void LocationIsRememberedButMissingTargetDoesNotFallBackToEmptyState()
    {
        var settings = new TeacherWorkspaceLocation(root); Assert.Equal(root, settings.Load());
        var other = Path.Combine(root, "other"); Directory.CreateDirectory(other); settings.Remember(other);
        Assert.Equal(other, new TeacherWorkspaceLocation(root).Load());
        Directory.Delete(other); Assert.Throws<DirectoryNotFoundException>(() => settings.Load());
    }
    [Fact]
    public void DevelopmentDatabaseBeforeVersion1IsRejectedUnchanged()
    {
        Directory.CreateDirectory(root); var path = Path.Combine(root, "alt.db");
        using (var raw = new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()))
        {
            raw.Open(); using var cmd = raw.CreateCommand();
            cmd.CommandText = "CREATE TABLE students (id TEXT NOT NULL, version INTEGER NOT NULL, body TEXT NOT NULL, PRIMARY KEY(id,version)); PRAGMA user_version = 4;";
            cmd.ExecuteNonQuery();
        }
        var before = File.ReadAllBytes(path);
        var error = Assert.Throws<InvalidDataException>(() => new SqliteAdministrationStore(path));
        Assert.Contains("vor Version 1.0", error.Message);
        Assert.Equal(before, File.ReadAllBytes(path));
    }
    [Fact]
    public void NewDatabaseCarriesFormatMarkerAndRollbackJournal()
    {
        Directory.CreateDirectory(root); var path = Path.Combine(root, "neu.db");
        using (SqliteAdministrationStore.CreateNew(path)) { }
        using var raw = new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        raw.Open();
        long Pragma(string sql) { using var cmd = raw.CreateCommand(); cmd.CommandText = sql; return Convert.ToInt64(cmd.ExecuteScalar()); }
        Assert.Equal(SqliteAdministrationStore.ApplicationId, Pragma("PRAGMA application_id"));
        Assert.Equal(SqliteAdministrationStore.CurrentSchema, Pragma("PRAGMA user_version"));
        using var journal = raw.CreateCommand(); journal.CommandText = "PRAGMA journal_mode";
        Assert.Equal("delete", journal.ExecuteScalar());
        Assert.Equal(0, Pragma("SELECT count(*) FROM sqlite_master WHERE name='transfer_receipts'"));
    }
    [Fact]
    public void DevelopmentWorkspaceBeforeVersion1IsRejectedUnchanged()
    {
        Directory.CreateDirectory(root); var path = Path.Combine(root, "workspace.json");
        const string text = "{\"schemaVersion\":2,\"activeYear\":null,\"years\":[]}";
        File.WriteAllText(path, text);
        var error = Assert.Throws<InvalidDataException>(() => new TeacherWorkspace(root));
        Assert.Contains("vor Version 1.0", error.Message);
        Assert.Equal(text, File.ReadAllText(path));
    }
    public void Dispose() { if (Directory.Exists(root)) Directory.Delete(root, true); }
}
