namespace GsmKurswahl.AdministrationStorage;

/// <summary>
/// Replaces an administration file by a fully written temporary file in the same folder: the old state is copied to the
/// backup, then the temporary file is renamed over the target in one step, so the target never goes missing. Windows
/// ReplaceFile (File.Replace) is deliberately not used: it works in two steps (target to backup, new file to target), and
/// a program killed in between leaves no target at all. It is also refused with "Access to the path is denied" on shares
/// where the teacher has only "Modify" (e.g. \\vrwapp01\GSM-Kurswahl\daten).
/// </summary>
public static class AdministrationFile
{
    public static void Replace(string tempPath, string targetPath, string? backupPath = null) =>
        RetryOnTransientShare(() =>
        {
            if (!File.Exists(targetPath)) { File.Move(tempPath, targetPath, overwrite: false); return; }
            if (backupPath is not null) File.Copy(targetPath, backupPath, overwrite: true);
            File.Move(tempPath, targetPath, overwrite: true);
        });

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
