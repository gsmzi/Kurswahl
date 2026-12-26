using GsmKurswahl.AdministrationStorage;

namespace GsmKurswahl.Storage.Tests;

/// <summary>Replacing a file never leaves a moment without it, and somebody who has the file open does not prevent saving.</summary>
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
        // Listing the folder does not touch the file. File.Exists opens it for a moment on Windows, and exactly that makes
        // the rename fail (seen on GitHub): then the test would observe the fallback instead of the normal case.
        // Measured 26.12.2026 with 400 replacements each: the two-step procedure shows at least 6,900 gaps, one step none.
        // About every 50th run the listing itself misses the file once while it is renamed (a direct look never does), and
        // a foreign program holding the file may force a single fallback (about 20 gaps). So the limit lies far from both.
        bool IsThere() => OperatingSystem.IsWindows() ? Directory.EnumerateFiles(root, "ziel.json").Any() : File.Exists(target);
        var observer = new Thread(() => { while (Volatile.Read(ref running)) { checks++; if (!IsThere()) gaps++; } }); observer.Start();
        try { for (var i = 1; i <= 400; i++) Replace(teacher, Temp(i.ToString()), target); }
        finally { Volatile.Write(ref running, false); observer.Join(); }
        Assert.Equal("400", File.ReadAllText(target)); Assert.Equal("399", File.ReadAllText(target + ".bak")); Assert.True(checks > 100); Assert.InRange(gaps, 0, 100);
    }

    // Regression of 1.0.34: with the file open elsewhere (virus scanner, automatic collection) saving was refused.
    [Theory]
    [InlineData(true, FileShare.Read | FileShare.Delete)]
    [InlineData(false, FileShare.Read | FileShare.Delete)]
    [InlineData(true, FileShare.ReadWrite | FileShare.Delete)]
    [InlineData(false, FileShare.ReadWrite | FileShare.Delete)]
    public void ReaderWithTheFileOpenDoesNotPreventSaving(bool teacher, FileShare share)
    {
        var target = Path.Combine(root, "ziel.json"); File.WriteAllText(target, "alt");
        using (var reader = new StreamReader(new FileStream(target, FileMode.Open, FileAccess.Read, share)))
        {
            Replace(teacher, Temp("neu"), target);
            Assert.Equal("neu", File.ReadAllText(target)); Assert.Equal("alt", reader.ReadToEnd());
        }
        Assert.Equal("alt", File.ReadAllText(target + ".bak")); Assert.Equal(2, Directory.GetFiles(root).Length);
    }

    private static void Replace(bool teacher, string temp, string target)
    {
        if (teacher) AdministrationFile.Replace(temp, target, target + ".bak");
        else new GsmKurswahl.Storage.AtomicFileCommitter().Commit(temp, target, exists: true);
    }

    private string Temp(string content)
    {
        var path = Path.Combine(root, Guid.NewGuid().ToString("N") + ".tmp"); File.WriteAllText(path, content); return path;
    }

    public void Dispose() { try { Directory.Delete(root, true); } catch (IOException) { } }
}
