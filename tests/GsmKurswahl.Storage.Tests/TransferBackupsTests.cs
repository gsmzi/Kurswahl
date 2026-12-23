using GsmKurswahl.AdministrationStorage;
using GsmKurswahl.Domain;
using GsmKurswahl.Tests;

namespace GsmKurswahl.Storage.Tests;

// Nutzerauftrag 23.12.2026: old automatic backups are thinned to one per month. Synthetic data only.
public sealed class TransferBackupsTests : IDisposable
{
    private static readonly DateTime Now = new(2027, 6, 15, 12, 0, 0);
    private readonly string root = Path.Combine(Path.GetTempPath(), "gsm-backups-" + Guid.NewGuid());
    private readonly string valid;
    private readonly SqliteAdministrationStore stock;
    private int Thin(int year = 2029) => TransferBackups.Thin(root, Now, stock, year);

    public TransferBackupsTests()
    {
        var workspace = new TeacherWorkspace(Path.Combine(root, "source")); workspace.Create(TestData.Catalog, "demo-beratung");
        valid = Path.Combine(root, "valid.gsm-transfer");
        stock = workspace.OpenActive(); WorkspaceTransfer.Export(workspace.Active!, stock, valid);
        Directory.CreateDirectory(TransferBackups.DirectoryOf(root));
    }
    public void Dispose() { stock.Dispose(); Directory.Delete(root, true); }

    private string Add(DateTime at, int year = 2029, bool readable = true)
    {
        var path = TransferBackups.NewPath(root, year, at);
        if (readable) File.Copy(valid, path); else File.WriteAllText(path, "defekt");
        return path;
    }
    private string[] Left() => [.. Directory.GetFiles(TransferBackups.DirectoryOf(root)).Order(StringComparer.Ordinal)];

    [Fact]
    public void KeepsEverythingRecentAndTheLastOfEachOlderMonth()
    {
        var recent = new[] { Add(Now.AddDays(-1)), Add(Now.AddDays(-1).AddHours(-2)), Add(Now.AddDays(-29)) };
        var march = Add(new(2027, 3, 28, 9, 0, 0)); Add(new(2027, 3, 5, 9, 0, 0)); Add(new(2027, 3, 28, 8, 59, 59));
        var april = Add(new(2027, 4, 2, 9, 0, 0));
        var lastYear = Add(new(2026, 3, 30, 9, 0, 0));
        Assert.Equal(2, Thin());
        Assert.Equal(new[] { march, april, lastYear }.Concat(recent).Order(StringComparer.Ordinal), Left());
        Assert.Equal(0, Thin());
        Assert.Equal(6, TransferBackups.Summary(root).Count);
        Assert.Equal(6 * new FileInfo(valid).Length, TransferBackups.Summary(root).Bytes);
    }

    [Fact]
    public void DamagedNewestBackupNeverCostsTheReadableOne()
    {
        Add(new(2027, 3, 28, 9, 0, 0), readable: false);
        var good = Add(new(2027, 3, 20, 9, 0, 0)); Add(new(2027, 3, 10, 9, 0, 0));
        Thin();
        Assert.Equal(good, Assert.Single(Left()));
    }

    [Fact]
    public void DeletesNothingWithoutAReadableBackupInThatMonth()
    {
        Add(new(2027, 3, 28, 9, 0, 0), readable: false); Add(new(2027, 3, 20, 9, 0, 0), readable: false);
        Add(new(2027, 3, 20, 9, 0, 0), year: 2030); Add(new(2027, 3, 10, 9, 0, 0), year: 2030); // content belongs to 2029
        Assert.Equal(0, Thin()); Assert.Equal(0, Thin(2030));
        Assert.Equal(4, Left().Length);
    }

    [Fact]
    public void LeavesFilesAloneThatWereNotWrittenAutomatically()
    {
        var folder = TransferBackups.DirectoryOf(root);
        foreach (var name in new[] { "Abitur-2029-20270310-090000.gsm-transfer", "Abitur-2029-vor-Netzwechsel-20270310-090000-abcdef - Kopie.gsm-transfer", "Abitur-2029-vor-Netzwechsel-20271399-090000-abcdef.gsm-transfer", "Notiz.txt" })
            File.Copy(valid, Path.Combine(folder, name));
        Add(new(2027, 3, 28, 9, 0, 0));
        Assert.Equal(0, Thin());
        Assert.Equal(5, Left().Length); Assert.Equal(1, TransferBackups.Summary(root).Count);
    }

    [Fact]
    public void BackupWithWorkThatTheStockLostIsNeverThinned()
    {
        // A later state was saved as backup because an old file replaced the stock by mistake.
        var later = WorkspaceTransfer.Import(valid, Path.Combine(root, "later")); var only = TransferBackups.NewPath(root, 2029, new(2027, 3, 5, 9, 0, 0));
        using (var store = later.OpenActive())
        {
            store.SaveStudent(new(SchemaVersions.StudentRecord, new(Guid.NewGuid(), "demo-001", "Demo Eins", "10a", 2029, DepartureStatus.Active, PriorEducation.Unknown), "", "", false, 1, "demo-beratung", Now, null), null);
            WorkspaceTransfer.Export(later.Active!, store, only);
        }
        var last = Add(new(2027, 3, 28, 9, 0, 0)); Add(new(2027, 3, 20, 9, 0, 0));
        Assert.Equal(1, Thin());
        Assert.Equal(new[] { only, last }.Order(StringComparer.Ordinal), Left());
        Assert.Equal(1, WorkspaceTransfer.OnlyInFile(only, stock).MasterData); Assert.True(WorkspaceTransfer.MissingInFile(stock, only).IsEmpty);
    }

    [Fact]
    public void MissingFolderIsFine()
    {
        var empty = Path.Combine(root, "leer");
        Assert.Equal(0, TransferBackups.Thin(empty, Now, stock, 2029)); Assert.Equal(new TransferBackupSummary(0, 0), TransferBackups.Summary(empty));
    }
}
