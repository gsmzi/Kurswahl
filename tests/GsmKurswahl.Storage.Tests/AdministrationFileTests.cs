using GsmKurswahl.AdministrationStorage;

namespace GsmKurswahl.Storage.Tests;

/// <summary>Saving on a share with only "Modify" must not depend on Windows ReplaceFile (Access to the path is denied).</summary>
public sealed class AdministrationFileTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("gsm-adminfile-").FullName;

    [Fact]
    public void ReplaceCreatesReplacesAndKeepsBackup()
    {
        var target = Path.Combine(root, "workspace.json");
        AdministrationFile.Replace(Temp("eins"), target, target + ".bak");
        Assert.Equal("eins", File.ReadAllText(target)); Assert.False(File.Exists(target + ".bak"));
        AdministrationFile.Replace(Temp("zwei"), target, target + ".bak");
        Assert.Equal("zwei", File.ReadAllText(target)); Assert.Equal("eins", File.ReadAllText(target + ".bak"));
        Assert.Equal(2, Directory.GetFiles(root).Length);
    }

    [Fact]
    public void RenameFallbackOverwritesTargetAndBackupWithoutGap()
    {
        var target = Path.Combine(root, "workspace.json");
        File.WriteAllText(target, "alt"); File.WriteAllText(target + ".bak", "älter");
        var temp = Temp("neu");
        AdministrationFile.ReplaceByRename(temp, target, target + ".bak");
        Assert.Equal("neu", File.ReadAllText(target)); Assert.Equal("alt", File.ReadAllText(target + ".bak")); Assert.False(File.Exists(temp));
        AdministrationFile.ReplaceByRename(Temp("ohne Sicherung"), target, null);
        Assert.Equal("ohne Sicherung", File.ReadAllText(target)); Assert.Equal("alt", File.ReadAllText(target + ".bak"));
    }

    private string Temp(string content)
    {
        var path = Path.Combine(root, Guid.NewGuid().ToString("N") + ".tmp"); File.WriteAllText(path, content); return path;
    }

    public void Dispose() { try { Directory.Delete(root, true); } catch (IOException) { } }
}
