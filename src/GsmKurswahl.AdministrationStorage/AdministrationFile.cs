namespace GsmKurswahl.AdministrationStorage;

/// <summary>
/// Replaces an administration file by a fully written temporary file in the same folder: the old state is copied to the
/// backup, then the temporary file is renamed over the target in one step, so the target never goes missing. Windows
/// ReplaceFile (File.Replace) works in two steps (target to backup, new file to target); a program killed in between
/// leaves no target at all, and shares where the teacher has only "Modify" refuse it. But it accepts a target that a virus
/// scanner or another reader has open, which the rename does not. So it is the fallback, never the first choice.
/// The same procedure is used for the pupils' choice file (GsmKurswahl.Storage.AtomicFileCommitter).
/// </summary>
public static class AdministrationFile
{
    public static void Replace(string tempPath, string targetPath, string? backupPath = null) =>
        RetryOnTransientShare(() =>
        {
            if (!File.Exists(targetPath)) { File.Move(tempPath, targetPath, overwrite: false); return; }
            try
            {
                if (backupPath is not null) File.Copy(targetPath, backupPath, overwrite: true);
                RenameOver(tempPath, targetPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && File.Exists(tempPath) && File.Exists(targetPath))
            { File.Replace(tempPath, targetPath, backupPath); }
        });

    // On network drives the copy just made may keep the target open for a few milliseconds: try again before the fallback.
    private static void RenameOver(string tempPath, string targetPath)
    {
        for (var attempt = 0; ; attempt++)
        {
            try { File.Move(tempPath, targetPath, overwrite: true); return; }
            catch (UnauthorizedAccessException) when (attempt < 2) { Thread.Sleep(10 + 20 * attempt); }
        }
    }

    internal static void RetryOnTransientShare(Action action)
    {
        for (var attempt = 0; ; attempt++)
        {
            try { action(); return; }
            catch (Exception ex) when (attempt < 4 && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(40 * (1 << attempt));
            }
        }
    }
}
