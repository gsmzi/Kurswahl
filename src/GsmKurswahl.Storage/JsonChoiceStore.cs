using System.Security.Cryptography;
using GsmKurswahl.Domain;

namespace GsmKurswahl.Storage;

public sealed class ChoiceConflictException(string message) : IOException(message);

public interface IFileCommitter
{
    void Commit(string temporaryPath, string targetPath, bool exists);
}
/// <summary>
/// First choice is a backup copy and one rename: the choice file never goes missing, even if the program or the network
/// breaks off. Windows refuses that rename while somebody has the file open (virus scanner, the teacher program collecting);
/// then File.Replace takes over, which accepts open readers but works in two steps. Same as AdministrationFile.
/// </summary>
public sealed class AtomicFileCommitter : IFileCommitter
{
    public void Commit(string temporaryPath, string targetPath, bool exists)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                // A first save must remain create-only, even on a retry.
                // If an interrupted replacement of an earlier version left no target, the new file simply takes its place.
                if (!exists || !File.Exists(targetPath) && File.Exists(temporaryPath)) File.Move(temporaryPath, targetPath, overwrite: false);
                else
                    try
                    {
                        File.Copy(targetPath, targetPath + ".bak", overwrite: true);
                        RenameOver(temporaryPath, targetPath, patient: attempt == 0);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && File.Exists(temporaryPath) && File.Exists(targetPath))
                    { File.Replace(temporaryPath, targetPath, targetPath + ".bak"); }
                return;
            }
            catch (IOException) when (!exists && File.Exists(targetPath))
            {
                throw new ChoiceConflictException("Die Wahldatei wurde inzwischen angelegt. Neu laden und Entwurf vorher sichern.");
            }
            catch (Exception ex) when (attempt < 4 && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(40 * (1 << attempt));
            }
        }
    }

    // Another program may have the file open for a moment (at most 66 ms measured): wait before the fallback, which leaves
    // the folder without the file for 1 to 2 ms. Only once, so that a missing write permission is reported soon.
    private static readonly int[] RenameWaits = [10, 30, 60, 100, 150];
    private static void RenameOver(string temporaryPath, string targetPath, bool patient)
    {
        for (var attempt = 0; ; attempt++)
        {
            try { File.Move(temporaryPath, targetPath, overwrite: true); return; }
            catch (UnauthorizedAccessException) when (patient && attempt < RenameWaits.Length) { Thread.Sleep(RenameWaits[attempt]); }
        }
    }
}

public sealed class StorageUnavailableException(string message) : IOException(message);

public sealed class JsonChoiceStore : IChoiceStore
{
    private const int MaximumBytes = 2 * 1024 * 1024;
    private readonly string target;
    private readonly string? storageRoot;
    private readonly IFileCommitter fileCommitter;

    // storageRoot (e.g. the home directory) must already exist; it is never created, so an unavailable
    // network drive is reported instead of being mistaken for "no saved choice".
    public JsonChoiceStore(string path, string? storageRoot = null, IFileCommitter? committer = null)
    {
        target = Path.GetFullPath(path);
        if (storageRoot is not null)
        {
            this.storageRoot = Path.GetFullPath(storageRoot);
            var prefix = Path.EndsInDirectorySeparator(this.storageRoot) ? this.storageRoot : this.storageRoot + Path.DirectorySeparatorChar;
            var comparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!target.StartsWith(prefix, comparison))
                throw new ArgumentException("Die Wahldatei liegt nicht im konfigurierten Speicherort.");
        }
        fileCommitter = committer ?? new AtomicFileCommitter();
    }

    public async Task<StoredChoice?> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (await ReadStoredAsync(target, cancellationToken) is { } stored) return stored;
        // Never call it "nothing saved" while a backup of an earlier save lies beside it.
        return await ReadStoredAsync(target + ".bak", cancellationToken) is { } backup ? backup with { FromBackup = true } : null;
    }

    private async Task<StoredChoice?> ReadStoredAsync(string file, CancellationToken cancellationToken)
    {
        try
        {
            var bytes = await ReadBoundedAsync(file, cancellationToken);
            var stored = JsonDocuments.SchemaVersionOf(bytes);
            return new(JsonDocuments.ReadChoice(bytes), Token(bytes))
            { UpgradedFromSchema = stored is { } v && v != SchemaVersions.Choice ? v : null };
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            EnsureStorageReachable();
            return null;
        }
        // Do not turn malformed data, denied access or an unavailable drive into an empty draft.
    }

    public async Task<StoredChoice> SaveAsync(CourseChoice choice, string? expectedToken, CancellationToken cancellationToken = default)
    {
        var bytes = JsonDocuments.WriteChoice(choice);
        if (bytes.Length > MaximumBytes) throw new IOException("Wahldatei überschreitet 2 MiB.");
        EnsureStorageReachable();
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        // All writers in this application cooperate through this exclusive lock. The file may remain after a crash.
        using var writeLock = new FileStream(target + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var current = await ReadStoredAsync(target, cancellationToken);
        if (current?.ContentToken != expectedToken)
            throw new ChoiceConflictException("Die Datei wurde zwischenzeitlich geändert. Neu laden; Entwurf vorher sichern.");
        if (current is not null && (current.Choice.DocumentId != choice.DocumentId || current.Choice.StudentId != choice.StudentId
            || current.Choice.GraduationYear != choice.GraduationYear || choice.Revision != current.Choice.Revision + 1))
            throw new ChoiceConflictException("Identität oder Revisionsfolge stimmt nicht mit dem geladenen Entwurf überein.");
        var temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await stream.WriteAsync(bytes, cancellationToken);
                await stream.FlushAsync(cancellationToken);
                stream.Flush(flushToDisk: true);
            }
            cancellationToken.ThrowIfCancellationRequested();
            fileCommitter.Commit(temporary, target, current is not null);
            return new(choice, Token(bytes));
        }
        finally
        {
            if (File.Exists(temporary)) try { File.Delete(temporary); } catch { }
        }
    }

    private void EnsureStorageReachable()
    {
        var required = storageRoot ?? Path.GetPathRoot(target);
        if (!string.IsNullOrEmpty(required) && !Directory.Exists(required))
            throw new StorageUnavailableException("Speicherort nicht erreichbar (z. B. Netzlaufwerk getrennt). Es wurde nichts gelesen oder geschrieben.");
    }

    private static string Token(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    private static async Task<byte[]> ReadBoundedAsync(string file, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 4096, FileOptions.Asynchronous);
        if (stream.Length > MaximumBytes) throw new IOException("Wahldatei überschreitet 2 MiB.");
        using var buffer = new MemoryStream();
        var block = new byte[8192];
        int count;
        while ((count = await stream.ReadAsync(block, cancellationToken)) > 0)
        {
            if (buffer.Length + count > MaximumBytes) throw new IOException("Wahldatei überschreitet 2 MiB.");
            buffer.Write(block, 0, count);
        }
        return buffer.ToArray();
    }
}
