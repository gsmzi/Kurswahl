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
    // Waits before the fallback. With another program looking at the file all the time it was blocked for at most 66 ms
    // (measured 26.12.2026); the fallback on the other hand leaves the folder without the file for 1 to 2 ms.
    private static readonly int[] RenameWaits = [10, 30, 60, 100, 150];

    public static void Replace(string tempPath, string targetPath, string? backupPath = null)
    {
        var patient = true; // only once: without the permission to write, the error has to appear soon
        RetryOnTransientShare(() =>
        {
            if (!File.Exists(targetPath)) { File.Move(tempPath, targetPath, overwrite: false); return; }
            try
            {
                if (backupPath is not null) File.Copy(targetPath, backupPath, overwrite: true);
                RenameOver(tempPath, targetPath, patient);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && File.Exists(tempPath) && File.Exists(targetPath))
            { patient = false; File.Replace(tempPath, targetPath, backupPath); }
        });
    }

    private static void RenameOver(string tempPath, string targetPath, bool patient)
    {
        for (var attempt = 0; ; attempt++)
        {
            try { File.Move(tempPath, targetPath, overwrite: true); return; }
            catch (UnauthorizedAccessException) when (patient && attempt < RenameWaits.Length) { Thread.Sleep(RenameWaits[attempt]); }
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
