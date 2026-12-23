using GsmKurswahl.AdministrationStorage;

namespace GsmKurswahl.Storage.Tests;

/// <summary>Replacing a file never leaves a moment without it and does not depend on Windows ReplaceFile (two steps; refused on shares with only "Modify").</summary>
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
    public void OlderBackupIsReplacedAndTheBackupIsOptional()
    {
        var target = Path.Combine(root, "workspace.json");
        File.WriteAllText(target, "alt"); File.WriteAllText(target + ".bak", "älter");
        var temp = Temp("neu");
        AdministrationFile.Replace(temp, target, target + ".bak");
        Assert.Equal("neu", File.ReadAllText(target)); Assert.Equal("alt", File.ReadAllText(target + ".bak")); Assert.False(File.Exists(temp));
        AdministrationFile.Replace(Temp("ohne Sicherung"), target, null);
        Assert.Equal("ohne Sicherung", File.ReadAllText(target)); Assert.Equal("alt", File.ReadAllText(target + ".bak"));
    }

    // A kill test on 23.12.2026 found workspace.json missing: File.Replace moves the target away before the new file takes its place.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TargetIsThereAtEveryMomentOfAReplacement(bool teacher)
    {
        var target = Path.Combine(root, "ziel.json"); File.WriteAllText(target, "0"); var running = true; long checks = 0, gaps = 0;
        var observer = new Thread(() => { while (Volatile.Read(ref running)) { checks++; if (!File.Exists(target)) gaps++; } }); observer.Start();
        try
        {
            for (var i = 1; i <= 400; i++)
                if (teacher) AdministrationFile.Replace(Temp(i.ToString()), target, target + ".bak"); else new GsmKurswahl.Storage.AtomicFileCommitter().Commit(Temp(i.ToString()), target, exists: true);
        }
        finally { Volatile.Write(ref running, false); observer.Join(); }
        Assert.Equal("400", File.ReadAllText(target)); Assert.Equal("399", File.ReadAllText(target + ".bak")); Assert.True(checks > 400); Assert.Equal(0, gaps);
    }

    private string Temp(string content)
    {
        var path = Path.Combine(root, Guid.NewGuid().ToString("N") + ".tmp"); File.WriteAllText(path, content); return path;
    }

    public void Dispose() { try { Directory.Delete(root, true); } catch (IOException) { } }
}
