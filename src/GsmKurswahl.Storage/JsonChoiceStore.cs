using System.Security.Cryptography;
using GsmKurswahl.Domain;

namespace GsmKurswahl.Storage;

public sealed class ChoiceConflictException(string message) : IOException(message);

public interface IFileCommitter
{
    void Commit(string temporaryPath, string targetPath, bool exists);
}
public sealed class AtomicFileCommitter : IFileCommitter
{
    public void Commit(string temporaryPath, string targetPath, bool exists)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                // A first save must remain create-only, even on a retry.
                // Windows replaces in two steps (target -> .bak, new file -> target). If the network drops in between, the
                // target is missing: finish the second step instead of giving up and losing the new file.
                if (!exists || !File.Exists(targetPath) && File.Exists(temporaryPath)) File.Move(temporaryPath, targetPath, overwrite: false);
                else
                    try { File.Replace(temporaryPath, targetPath, targetPath + ".bak"); }
                    catch (UnauthorizedAccessException) when (File.Exists(temporaryPath) && File.Exists(targetPath))
                    {
                        // Shares that grant only "Modify" may refuse ReplaceFile (see AdministrationFile): backup copy, then one atomic rename.
                        File.Copy(targetPath, targetPath + ".bak", overwrite: true);
                        File.Move(temporaryPath, targetPath, overwrite: true);
                    }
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
