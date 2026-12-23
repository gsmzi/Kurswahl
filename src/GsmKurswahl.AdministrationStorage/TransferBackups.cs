using System.Globalization;
using System.Text.RegularExpressions;
using GsmKurswahl.Domain;

namespace GsmKurswahl.AdministrationStorage;

public sealed record TransferBackupSummary(int Count, long Bytes);
public sealed record AutomaticBackup(string Path, int Year, DateTime At, bool Daily);

/// <summary>
/// The automatic backups: one per day on which the year is opened, and one before a transfer file replaces the year. All
/// of the last 30 days stay, older ones are thinned to the newest readable one per month. A backup goes only if the open
/// stock contains everything it holds; if a wrong file once replaced the stock, the backup with the lost work therefore
/// stays. Only files with the automatic name are touched: whatever somebody saved here on purpose is never deleted.
/// </summary>
public static partial class TransferBackups
{
    public const int KeepAllDays = 30;
    private const string Stamp = "yyyyMMdd-HHmmss";

    [GeneratedRegex(@"^Abitur-(\d{4})-(vor-Netzwechsel|taeglich)-(\d{8}-\d{6})-[0-9a-f]{6}\.gsm-transfer$")]
    private static partial Regex AutomaticName();

    public static string DirectoryOf(string workspaceRoot) => Path.Combine(workspaceRoot, "Sicherungen");

    public static string NewPath(string workspaceRoot, int graduationYear, DateTime at, bool daily = false) =>
        Path.Combine(DirectoryOf(workspaceRoot), Name(graduationYear, daily ? "taeglich" : "vor-Netzwechsel", at) + ".gsm-transfer");
    private static string Name(int graduationYear, string kind, DateTime at) =>
        $"Abitur-{graduationYear}-{kind}-{at.ToString(Stamp, CultureInfo.InvariantCulture)}-{Guid.NewGuid().ToString("N")[..6]}";

    public static TransferBackupSummary Summary(string workspaceRoot)
    {
        var files = Find(workspaceRoot).Select(b => new FileInfo(b.Path)).ToArray();
        return new(files.Length, files.Sum(f => f.Length));
    }

    /// <summary>
    /// Writes the backup of the day unless there is one already; returns its path, or null if nothing had to be done. A
    /// stock without any person is not worth the only backup of the day. The copy is checked before it counts as a backup.
    /// </summary>
    public static string? WriteDaily(string workspaceRoot, DateTime now, TeacherYear year, SqliteAdministrationStore stock)
    {
        if (Find(workspaceRoot).Any(b => b.Daily && b.Year == year.Catalog.GraduationYear && b.At.Date == now.Date) || stock.Students().IsEmpty) return null;
        Directory.CreateDirectory(DirectoryOf(workspaceRoot));
        var path = NewPath(workspaceRoot, year.Catalog.GraduationYear, now, daily: true);
        WorkspaceTransfer.Export(year, stock, path);
        return path;
    }

    /// <summary>The newest backup of this year that can really be opened, whatever occasion it was written on.</summary>
    public static AutomaticBackup? Latest(string workspaceRoot, int graduationYear) =>
        Find(workspaceRoot).Where(b => b.Year == graduationYear).OrderByDescending(b => b.At).ThenBy(b => b.Path, StringComparer.Ordinal).FirstOrDefault(Readable);

    /// <summary>
    /// Keeps a broken database and its journal before a backup takes its place. The journal is moved, not copied: beside
    /// the restored database SQLite would apply it to the wrong file. Returns the kept files.
    /// </summary>
    public static IReadOnlyList<string> KeepDamaged(string workspaceRoot, string database, int graduationYear, DateTime now)
    {
        var journal = database + "-journal"; var kept = new List<string>();
        if (!File.Exists(database) && !File.Exists(journal)) return kept;
        Directory.CreateDirectory(DirectoryOf(workspaceRoot));
        using var lease = new FileStream(database + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var copy = Path.Combine(DirectoryOf(workspaceRoot), Name(graduationYear, "beschaedigt", now) + ".db");
        if (File.Exists(database)) { File.Copy(database, copy, overwrite: false); kept.Add(copy); }
        if (File.Exists(journal)) { File.Move(journal, copy + "-journal", overwrite: false); kept.Add(copy + "-journal"); }
        return kept;
    }

    /// <summary>Thins the backups of the open year; returns the number of deleted ones. Files that cannot be read or deleted right now simply stay.</summary>
    public static int Thin(string workspaceRoot, DateTime now, SqliteAdministrationStore stock, int graduationYear)
    {
        var deleted = 0;
        var months = Find(workspaceRoot).Where(b => b.Year == graduationYear && b.At < now.AddDays(-KeepAllDays)).GroupBy(b => (b.Year, Month: b.At.ToString("yyyyMM", CultureInfo.InvariantCulture)));
        foreach (var month in months)
        {
            var newestFirst = month.OrderByDescending(b => b.At).ThenBy(b => b.Path, StringComparer.Ordinal).ToArray();
            if (newestFirst.Length < 2) continue;
            // Nothing goes before another backup of the same month has proved readable.
            if (newestFirst.FirstOrDefault(Readable) is not { } keep) continue;
            foreach (var old in newestFirst.Where(b => b != keep))
                try
                {
                    if (Readable(old) && !WorkspaceTransfer.OnlyInFile(old.Path, stock).IsEmpty) continue;
                    File.Delete(old.Path); deleted++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException or Microsoft.Data.Sqlite.SqliteException) { }
        }
        return deleted;
    }

    private static bool Readable(AutomaticBackup backup)
    {
        try { return WorkspaceTransfer.Inspect(backup.Path).Year.Catalog.GraduationYear == backup.Year; }
        catch (Exception) { return false; }
    }

    public static IEnumerable<AutomaticBackup> Find(string workspaceRoot)
    {
        var directory = DirectoryOf(workspaceRoot);
        if (!Directory.Exists(directory)) yield break;
        foreach (var path in Directory.GetFiles(directory, "*.gsm-transfer", SearchOption.TopDirectoryOnly))
            if (AutomaticName().Match(Path.GetFileName(path)) is { Success: true } match
                && DateTime.TryParseExact(match.Groups[3].Value, Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out var at))
                yield return new(path, int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture), at, match.Groups[2].Value == "taeglich");
    }
}
