using System.Text.Json;
using GsmKurswahl.Domain;

namespace GsmKurswahl.AdministrationStorage;

public sealed class TeacherWorkspaceLocation(string settingsDirectory)
{
    private sealed record Location(int SchemaVersion, string Directory);
    private string PathName => Path.Combine(settingsDirectory, "location.json");
    private static Location Parse(byte[] bytes)
    {
        var location = JsonSerializer.Deserialize<Location>(bytes, DocumentJson.Options);
        if (location is null || location.SchemaVersion != 1 || !Path.IsPathFullyQualified(location.Directory)) throw new InvalidDataException("Ungültige Speicherort-Einstellung; Datei bleibt erhalten.");
        return location;
    }
    public string Load()
    {
        if (!File.Exists(PathName)) return settingsDirectory;
        var location = Parse(File.ReadAllBytes(PathName));
        if (!Directory.Exists(location.Directory)) throw new DirectoryNotFoundException("Gespeichertes Verwaltungsverzeichnis ist nicht erreichbar.");
        return location.Directory;
    }
    public void Remember(string root)
    {
        // Validate the current file before replacement; never silently repair malformed settings.
        var before = File.Exists(PathName) ? File.ReadAllBytes(PathName) : null;
        if (before is not null) _ = Parse(before);
        Directory.CreateDirectory(settingsDirectory);
        using var lease = new FileStream(PathName + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var now = File.Exists(PathName) ? File.ReadAllBytes(PathName) : null;
        if ((before is null) != (now is null) || before is not null && !before.SequenceEqual(now!)) throw new IOException("Speicherort inzwischen geändert.");
        var temp = PathName + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var committed = false;
        try
        {
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { output.Write(JsonSerializer.SerializeToUtf8Bytes(new Location(1, Path.GetFullPath(root)), DocumentJson.Options)); output.Flush(true); }
            WorkspaceTransfer.AdministrationFileIO.ReplaceWithRetry(temp, PathName, PathName + ".bak");
            committed = true;
        }
        finally { if (!committed && File.Exists(temp)) try { File.Delete(temp); } catch { } }
    }
}
