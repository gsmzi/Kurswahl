using GsmKurswahl.AdministrationStorage;
using GsmKurswahl.Domain;
using GsmKurswahl.Tests;

namespace GsmKurswahl.Storage.Tests;

// Nutzerauftrag 23.12.2026: a backup only helps if a broken or missing stock can really be replaced by it. Synthetic data only.
public sealed class StockRestoreTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "gsm-restore-" + Guid.NewGuid());
    private readonly TeacherWorkspace workspace;
    private readonly string backup;
    private string Database => workspace.Active!.DatabasePath;

    public StockRestoreTests()
    {
        workspace = new TeacherWorkspace(Path.Combine(root, "ws")); workspace.Create(TestData.Catalog, "demo-beratung");
        backup = Path.Combine(root, "sicherung.gsm-transfer");
        using var store = workspace.OpenActive();
        store.SaveStudent(new(SchemaVersions.StudentRecord, new(Guid.NewGuid(), "demo-001", "Demo Eins", "10a", 2029, DepartureStatus.Active, PriorEducation.Unknown), "", "", false, 1, "demo-beratung", DateTimeOffset.UtcNow, null), null);
        WorkspaceTransfer.Export(workspace.Active!, store, backup);
    }
    public void Dispose() => Directory.Delete(root, true);

    [Theory]
    [InlineData("kein SQLite")]
    [InlineData("leer")]
    [InlineData("abgeschnitten")]
    [InlineData("überschriebene Seiten")]
    [InlineData("fehlt")]
    public void BrokenOrMissingStockIsReplacedByTheBackup(string damage)
    {
        var bytes = File.ReadAllBytes(Database);
        switch (damage)
        {
            case "kein SQLite": File.WriteAllText(Database, "synthetische kaputte Datei"); break;
            case "leer": File.WriteAllBytes(Database, []); break;
            case "abgeschnitten": File.WriteAllBytes(Database, bytes[..(bytes.Length / 3)]); break;
            case "überschriebene Seiten": Array.Fill<byte>(bytes, 0xAB, 4096, 8 * 4096); File.WriteAllBytes(Database, bytes); break;
            default: File.Delete(Database); break;
        }
        var broken = File.Exists(Database) ? File.ReadAllBytes(Database) : null;
        WorkspaceTransfer.ImportInto(workspace, backup);
        using (var store = workspace.OpenActive()) Assert.Equal("demo-001", Assert.Single(store.Students()).Student.ExternalStudentId);
        // The broken file is kept unchanged: perhaps something can still be rescued from it.
        var kept = Directory.Exists(TransferBackups.DirectoryOf(workspace.Root)) ? Directory.GetFiles(TransferBackups.DirectoryOf(workspace.Root), "Abitur-2029-beschaedigt-*.db") : [];
        if (broken is null) Assert.Empty(kept); else Assert.Equal(broken, File.ReadAllBytes(Assert.Single(kept)));
        Assert.Equal(0, TransferBackups.Summary(workspace.Root).Count);
    }

    [Fact]
    public void JournalOfTheLostDatabaseIsNeverAppliedToTheRestoredOne()
    {
        File.Delete(Database); File.WriteAllText(Database + "-journal", "synthetischer Rest");
        WorkspaceTransfer.ImportInto(workspace, backup);
        Assert.False(File.Exists(Database + "-journal")); Assert.Single(Directory.GetFiles(TransferBackups.DirectoryOf(workspace.Root), "*.db-journal"));
        using var store = workspace.OpenActive(); Assert.Single(store.Students());
    }

    [Fact]
    public void IntactOrUsedStockIsNotTreatedAsDamaged()
    {
        Assert.False(SqliteAdministrationStore.IsDamaged(Database));
        using (var raw = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={Database};Pooling=False")) { raw.Open(); using var command = raw.CreateCommand(); command.CommandText = "PRAGMA user_version=99"; command.ExecuteNonQuery(); }
        Assert.False(SqliteAdministrationStore.IsDamaged(Database)); // written by a newer program: rejected, but never replaced as broken
        Assert.Throws<InvalidDataException>(() => WorkspaceTransfer.ImportInto(workspace, backup));
        File.WriteAllText(Database, "synthetische kaputte Datei");
        using (new FileStream(Database + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            Assert.Throws<IOException>(() => WorkspaceTransfer.ImportInto(workspace, backup));
        Assert.Equal("synthetische kaputte Datei", File.ReadAllText(Database));
    }
}
