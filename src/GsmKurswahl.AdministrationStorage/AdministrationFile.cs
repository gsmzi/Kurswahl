namespace GsmKurswahl.AdministrationStorage;

/// <summary>
/// Replaces an administration file by a fully written temporary file in the same folder. Windows ReplaceFile
/// (File.Replace) carries the old file's owner and permissions over and is refused with "Access to the path is denied"
/// on shares where the teacher has only "Modify" (e.g. \\vrwapp01\GSM-Kurswahl\daten). Then the old state is copied to
/// the backup and the temporary file is renamed over the target in one step; the target never goes missing.
/// </summary>
public static class AdministrationFile
{
    public static void Replace(string tempPath, string targetPath, string? backupPath = null) =>
        RetryOnTransientShare(() =>
        {
            if (!File.Exists(targetPath)) { File.Move(tempPath, targetPath, overwrite: false); return; }
            try { File.Replace(tempPath, targetPath, backupPath); }
            catch (UnauthorizedAccessException) when (File.Exists(tempPath) && File.Exists(targetPath)) { ReplaceByRename(tempPath, targetPath, backupPath); }
        });

    /// <summary>Fallback without ReplaceFile: backup copy first, then an atomic rename that overwrites the target.</summary>
    public static void ReplaceByRename(string tempPath, string targetPath, string? backupPath)
    {
        if (backupPath is not null) File.Copy(targetPath, backupPath, overwrite: true);
        File.Move(tempPath, targetPath, overwrite: true);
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
