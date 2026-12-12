using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using GsmKurswahl.Application;

namespace GsmKurswahl.Application.Tests;

public sealed class ProgramVersionTests
{
    private static string Repository([CallerFilePath] string source = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source)!, "..", ".."));

    [Fact]
    public void VersionIsTheNextPackageNumberFromVersionFileAndCarriesCommit()
    {
        var packageVersion = File.ReadAllText(Path.Combine(Repository(), "version.txt")).Trim();
        Assert.Matches(@"^\d+\.\d+\.\d+$", packageVersion);
        var full = ProgramVersion.Read(typeof(ProgramVersion).Assembly);
        Assert.Matches("^" + Regex.Escape(packageVersion) + @"\+([0-9a-f]+(\.geaendert)?|unbekannt)$", full);
        Assert.Equal(typeof(ProgramVersion).Assembly.GetName().Version!.ToString(2), Version.Parse(packageVersion).ToString(2));
    }
}
