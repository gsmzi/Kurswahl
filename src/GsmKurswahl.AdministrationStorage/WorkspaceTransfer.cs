using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using GsmKurswahl.Domain;
using Microsoft.Data.Sqlite;

namespace GsmKurswahl.AdministrationStorage;

public sealed record TransferManifest(int SchemaVersion, DateTimeOffset CreatedAt, TeacherYear Year, string DatabaseHash);

/// <summary>One active year, including all SQLite history. Never copies student home directories.</summary>
public static class WorkspaceTransfer
{
    private const int MaximumManifestBytes = 4 * 1024 * 1024;
    private const long MaximumDatabaseBytes = 512L * 1024 * 1024;

    public static void Export(TeacherYear year, SqliteAdministrationStore store, string destination)
    {
        var temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var database = Path.Combine(Path.GetTempPath(), "gsm-transfer-" + Guid.NewGuid() + ".db");
        try
        {
            store.BackupTo(database);
            using var backup = File.OpenRead(database);
            if (backup.Length > MaximumDatabaseBytes) throw new InvalidDataException("Verwaltungsdatenbank zu groß für die Transportdatei.");
            var manifest = new TransferManifest(TeacherWorkspace.CurrentSchema, DateTimeOffset.UtcNow, year with { DatabasePath = "verwaltung.db" }, Convert.ToHexString(SHA256.HashData(backup)));
            backup.Position = 0;
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                using (var zip = new ZipArchive(file, ZipArchiveMode.Create, true))
                {
                    using (var entry = zip.CreateEntry("transfer.json").Open()) JsonSerializer.Serialize(entry, manifest, DocumentJson.Options);
                    using (var entry = zip.CreateEntry("verwaltung.db").Open()) backup.CopyTo(entry);
                }
                file.Flush(true);
            }
            _ = Inspect(temporary);
            File.Move(temporary, destination, false);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); File.Delete(database); }
    }

    private static (TransferManifest Manifest, byte[] Database) Read(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        if (zip.Entries.Count != 2 || zip.Entries.Count(e => e.FullName == "transfer.json") != 1 || zip.Entries.Count(e => e.FullName == "verwaltung.db") != 1)
            throw new InvalidDataException("Transportdatei muss genau Manifest und Verwaltungsdatenbank enthalten.");
        byte[] Entry(string name, long limit)
        {
            var entry = zip.GetEntry(name)!;
            if (entry.Length > limit) throw new InvalidDataException("Transportdatei zu groß.");
            using var stream = entry.Open(); var bytes = new byte[checked((int)entry.Length)]; stream.ReadExactly(bytes); return bytes;
        }
        var manifest = JsonSerializer.Deserialize<TransferManifest>(TeacherWorkspace.RequireCurrent(Entry("transfer.json", MaximumManifestBytes), "Transportdatei"), DocumentJson.Options)
            ?? throw new InvalidDataException("Leere Transportdatei.");
        if (manifest.SchemaVersion != TeacherWorkspace.CurrentSchema || manifest.Year is null || manifest.Year.DatabasePath != "verwaltung.db" || !Enum.IsDefined(manifest.Year.Step)
            || string.IsNullOrWhiteSpace(manifest.Year.Actor))
            throw new InvalidDataException("Unbekannte Transportversion oder ungültiger Inhalt.");
        ModelGuard.Catalog(manifest.Year.Catalog);
        var database = Entry("verwaltung.db", MaximumDatabaseBytes);
        if (Convert.ToHexString(SHA256.HashData(database)) != manifest.DatabaseHash) throw new InvalidDataException("Transportdatei beschädigt (Prüfsumme).");
        return (manifest, database);
    }
    public static TransferManifest Inspect(string path) => Read(path).Manifest;

    /// <summary>What the given stock contains and this transfer file does not, i.e. what replacing it by the file would take away.</summary>
    public static StockGap MissingInFile(SqliteAdministrationStore stock, string path) => WithDatabase(path, file => stock.MissingIn(file));
    /// <summary>The other way round: what only this file contains.</summary>
    public static StockGap OnlyInFile(string path, SqliteAdministrationStore stock) => WithDatabase(path, file => file.MissingIn(stock));
    private static T WithDatabase<T>(string path, Func<SqliteAdministrationStore, T> read)
    {
        var temporary = Path.Combine(Path.GetTempPath(), "gsm-transfer-compare-" + Guid.NewGuid() + ".db");
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None)) output.Write(Read(path).Database);
            using var store = new SqliteAdministrationStore(temporary);
            return read(store);
        }
        finally
        {
            foreach (var candidate in new[] { temporary, temporary + ".lock", temporary + "-journal" })
                if (File.Exists(candidate)) File.Delete(candidate);
        }
    }

    // Always import to a fresh folder. Old workspaces are preserved, never merged or overwritten.
    public static TeacherWorkspace Import(string path, string newRoot, TransferManifest? expected = null)
    {
        var (manifest, bytes) = ReadAndVerify(path, expected);
        var workspace = new TeacherWorkspace(newRoot);
        if (Directory.Exists(newRoot)) throw new IOException("Für die Übernahme ist ein neues Verzeichnis erforderlich.");
        Directory.CreateDirectory(newRoot);
        var database = Path.Combine(newRoot, "verwaltung.db");
        using (var output = new FileStream(database, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { output.Write(bytes); output.Flush(true); }
        using (var check = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = database, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString()))
        {
            check.Open(); SqliteAdministrationStore.Check(check);
        }
        // Attach validates DB schema and graduation year before registering it.
        workspace.Attach(manifest.Year.Catalog, database, manifest.Year.Actor);
        // The program folder is a local path of the exporting computer and must be chosen again here.
        workspace.Update(manifest.Year with { DatabasePath = Path.GetFullPath(database), StudentProgramDirectory = "" });
        return workspace;
    }

    public static TeacherYear ImportInto(TeacherWorkspace workspace, string path, TransferManifest? expected = null, Action? releaseOpenStore = null)
    {
        var (manifest, bytes) = ReadAndVerify(path, expected);
        var tempCheck = Path.Combine(Path.GetTempPath(), "gsm-transfer-check-" + Guid.NewGuid() + ".db");
        try
        {
            using (var output = new FileStream(tempCheck, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { output.Write(bytes); output.Flush(true); }
            using (var check = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = tempCheck, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString()))
            {
                check.Open(); SqliteAdministrationStore.Check(check);
            }
            using (var checkStore = new SqliteAdministrationStore(tempCheck))
            {
                if (checkStore.Students().Any(s => s.Student.GraduationYear != manifest.Year.Catalog.GraduationYear))
                    throw new InvalidDataException("Die Transportdatei enthält Schülerinnen oder Schüler eines anderen Abiturjahrgangs.");
            }
        }
        finally
        {
            foreach (var candidate in new[] { tempCheck, tempCheck + ".lock", tempCheck + "-journal" })
                if (File.Exists(candidate)) File.Delete(candidate);
        }

        var existing = workspace.Document.Years.FirstOrDefault(y => y.Catalog.GraduationYear == manifest.Year.Catalog.GraduationYear);
        if (existing is null)
        {
            var database = Path.GetFullPath(Path.Combine(workspace.Root, $"Abitur-{manifest.Year.Catalog.GraduationYear}", "verwaltung.db"));
            if (File.Exists(database)) throw new IOException($"Datenbankdatei „{database}“ existiert bereits außerhalb der Arbeitsmappe.");
            Directory.CreateDirectory(Path.GetDirectoryName(database)!);
            var tempDb = database + "." + Guid.NewGuid().ToString("N") + ".tmp";
            var updated = manifest.Year with { DatabasePath = database, StudentProgramDirectory = "" };
            try
            {
                using (var output = new FileStream(tempDb, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { output.Write(bytes); output.Flush(true); }
                workspace.AddYear(updated, () => AdministrationFileIO.RetryOnTransientShare(() => File.Move(tempDb, database, overwrite: false)));
            }
            finally { if (File.Exists(tempDb)) try { File.Delete(tempDb); } catch { } }
            return updated;
        }

        var targetDb = Path.GetFullPath(existing.DatabasePath);
        Directory.CreateDirectory(Path.GetDirectoryName(targetDb)!);
        if (workspace.Active?.Catalog.GraduationYear == existing.Catalog.GraduationYear)
            releaseOpenStore?.Invoke();

        // A broken stock cannot be exported any more, and exactly then the backup is needed: keep the file as it is.
        if (!File.Exists(targetDb) || SqliteAdministrationStore.IsDamaged(targetDb))
            TransferBackups.KeepDamaged(workspace.Root, targetDb, existing.Catalog.GraduationYear, DateTime.Now);
        else
        {
            Directory.CreateDirectory(TransferBackups.DirectoryOf(workspace.Root));
            var backupPath = TransferBackups.NewPath(workspace.Root, existing.Catalog.GraduationYear, DateTime.Now);
            using var currentStore = new SqliteAdministrationStore(targetDb);
            Export(existing, currentStore, backupPath);
        }

        var tempTarget = targetDb + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var replaced = false;
        try
        {
            using (var output = new FileStream(tempTarget, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { output.Write(bytes); output.Flush(true); }
            AdministrationFileIO.ReplaceWithRetry(tempTarget, targetDb, targetDb + ".bak");
            replaced = true;
        }
        finally { if (!replaced && File.Exists(tempTarget)) try { File.Delete(tempTarget); } catch { } }

        var nextYear = manifest.Year with { DatabasePath = targetDb, StudentProgramDirectory = existing.StudentProgramDirectory };
        workspace.Update(nextYear);
        workspace.Activate(nextYear.Catalog.GraduationYear);
        return nextYear;
    }

    internal static class AdministrationFileIO
    {
        internal static void ReplaceWithRetry(string tempPath, string targetPath, string? backupPath = null) =>
            AdministrationFile.Replace(tempPath, targetPath, backupPath);

        internal static void RetryOnTransientShare(Action action) => AdministrationFile.RetryOnTransientShare(action);
    }

    private static (TransferManifest Manifest, byte[] Database) ReadAndVerify(string path, TransferManifest? expected)
    {
        var (manifest, bytes) = Read(path);
        if (expected is not null && JsonSerializer.Serialize(manifest, DocumentJson.Options) != JsonSerializer.Serialize(expected, DocumentJson.Options))
            throw new IOException("Transportdatei wurde nach der Vorschau geändert. Bitte erneut öffnen und prüfen.");
        return (manifest, bytes);
    }
}

public sealed partial class SqliteAdministrationStore
{
    public void BackupTo(string newPath)
    {
        using (new FileStream(newPath, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
        using var target = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = newPath, Pooling = false }.ToString());
        target.Open(); db.BackupDatabase(target);
        // The copy takes over damaged pages silently; a broken copy must never pass for a backup.
        if (!Intact(target)) throw new InvalidDataException("Der Lehrerbestand ist beschädigt und lässt sich nicht sichern. Bitte nicht weiterarbeiten und die letzte Sicherung öffnen.");
    }

    /// <summary>The file itself is broken or empty, as opposed to locked, unreachable or written by another program version.</summary>
    public static bool IsDamaged(string path)
    {
        // Not read-only: after a crash SQLite has to finish its own recovery from the journal before the file can be judged.
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadWrite, Pooling = false }.ToString());
        connection.Open();
        return !Intact(connection);
    }
    private static bool Intact(SqliteConnection connection)
    {
        const int corrupt = 11, notADatabase = 26;
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT count(*) FROM sqlite_master"; if (Convert.ToInt64(command.ExecuteScalar()) == 0) return false;
            command.CommandText = "PRAGMA integrity_check(1)"; return command.ExecuteScalar() as string == "ok";
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode is corrupt or notADatabase) { return false; }
    }
}
