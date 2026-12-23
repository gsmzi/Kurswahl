using System.Globalization;
using System.Text.RegularExpressions;

namespace GsmKurswahl.AdministrationStorage;

public sealed record TransferBackupSummary(int Count, long Bytes);

/// <summary>
/// The automatic backups written before a year is replaced by a transfer file. All of the last 30 days stay, older ones
/// are thinned to the newest readable one per month. A backup goes only if the open stock contains everything it holds;
/// if a wrong file once replaced the stock, the backup with the lost work therefore stays. Only files with the automatic
/// name are touched: whatever somebody saved here on purpose is never deleted.
/// </summary>
public static partial class TransferBackups
{
    public const int KeepAllDays = 30;
    private const string Stamp = "yyyyMMdd-HHmmss";

    [GeneratedRegex(@"^Abitur-(\d{4})-vor-Netzwechsel-(\d{8}-\d{6})-[0-9a-f]{6}\.gsm-transfer$")]
    private static partial Regex AutomaticName();

    private sealed record Backup(string Path, int Year, DateTime At);

    public static string DirectoryOf(string workspaceRoot) => Path.Combine(workspaceRoot, "Sicherungen");

    public static string NewPath(string workspaceRoot, int graduationYear, DateTime at) => Path.Combine(DirectoryOf(workspaceRoot),
        $"Abitur-{graduationYear}-vor-Netzwechsel-{at.ToString(Stamp, CultureInfo.InvariantCulture)}-{Guid.NewGuid().ToString("N")[..6]}.gsm-transfer");

    public static TransferBackupSummary Summary(string workspaceRoot)
    {
        var files = Find(workspaceRoot).Select(b => new FileInfo(b.Path)).ToArray();
        return new(files.Length, files.Sum(f => f.Length));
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

    private static bool Readable(Backup backup)
    {
        try { return WorkspaceTransfer.Inspect(backup.Path).Year.Catalog.GraduationYear == backup.Year; }
        catch (Exception) { return false; }
    }

    private static IEnumerable<Backup> Find(string workspaceRoot)
    {
        var directory = DirectoryOf(workspaceRoot);
        if (!Directory.Exists(directory)) yield break;
        foreach (var path in Directory.GetFiles(directory, "*.gsm-transfer", SearchOption.TopDirectoryOnly))
            if (AutomaticName().Match(Path.GetFileName(path)) is { Success: true } match
                && DateTime.TryParseExact(match.Groups[2].Value, Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out var at))
                yield return new(path, int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture), at);
    }
}
