using GsmKurswahl.Application;

namespace GsmKurswahl.Application.Tests;

// Nutzerentscheidung 26.12.2026: with the Italian profile entered by hand „I“ is entered among the languages, too.
public sealed class LanguageEntryTests
{
    [Theory]
    [InlineData("E, F", "E, F, I")]
    [InlineData("e,l", "E, L, I")]
    [InlineData("E, F, I", "E, F, I")]
    [InlineData("e, f, i", "e, f, i")] // nothing to add, so the text stays as it was typed
    [InlineData("", "")] // „I“ alone would say that French and Latin were never taught, and lock both
    public void ChoosingTheProfileEntersItalian(string typed, string expected) => Assert.Equal(expected, new LanguageEntry(false, "").ProfileChanged(true, typed));

    [Fact]
    public void WithoutAnyLanguageItalianFollowsAsSoonAsTheOthersAreEntered()
    {
        var entry = new LanguageEntry(false, "");
        Assert.Equal("", entry.ProfileChanged(true, "")); Assert.Contains("„I“ für Italienisch ergänzt das Programm", entry.Note(true, ""));
        Assert.Equal("E, L, I", entry.Completed(true, "E, L")); // saved without leaving the field
        Assert.Equal("E, L, I", entry.Entered(true, "E, L")); Assert.StartsWith("„I“ ist ergänzt", entry.Note(true, "E, L, I"));
    }

    [Fact]
    public void RemovedOnPurposeItStaysRemoved()
    {
        var entry = new LanguageEntry(false, ""); var text = entry.ProfileChanged(true, "E, F"); Assert.Equal("E, F, I", text);
        Assert.Equal("E, F", entry.Entered(true, "E, F")); Assert.Equal("E, F", entry.Completed(true, "E, F")); Assert.StartsWith("Ohne „I“ zählt Italienisch bei dieser Person nicht", entry.Note(true, "E, F"));
        Assert.Equal("E, L", entry.Entered(true, "E, L"));
        // Emptied, the languages are unknown again; the next entry starts anew.
        Assert.Equal("", entry.Entered(true, "")); Assert.Equal("E, L, I", entry.Entered(true, "E, L"));
    }

    [Fact]
    public void StoredExceptionIsNotTouchedUntilTheProfileIsChosenAgain()
    {
        var entry = new LanguageEntry(true, "E, F");
        Assert.Equal("E, F", entry.Entered(true, "E, F")); Assert.Equal("E, L", entry.Completed(true, "E, L")); Assert.StartsWith("Ohne „I“", entry.Note(true, "E, F"));
        Assert.Equal("E, F", entry.ProfileChanged(false, "E, F")); Assert.Equal("E, F, I", entry.ProfileChanged(true, "E, F"));
    }

    [Fact]
    public void TakingTheProfileBackRemovesOnlyWhatTheProgramEntered()
    {
        var added = new LanguageEntry(false, "E, F"); Assert.Equal("E, F, I", added.ProfileChanged(true, "E, F")); Assert.Equal("E, F", added.ProfileChanged(false, "E, F, I")); Assert.Equal("", added.Note(false, "E, F"));
        var stored = new LanguageEntry(true, "E, F, I"); Assert.Equal("", stored.Note(true, "E, F, I")); Assert.Equal("E, F, I", stored.ProfileChanged(false, "E, F, I"));
        var typed = new LanguageEntry(false, ""); Assert.Equal("E, I", typed.ProfileChanged(true, "E, I")); Assert.Equal("E, I", typed.ProfileChanged(false, "E, I"));
    }

    [Fact]
    public void WithoutTheProfileNothingIsEntered()
    {
        var entry = new LanguageEntry(false, "E, F"); Assert.Equal("E, F", entry.Entered(false, "E, F")); Assert.Equal("E, F", entry.Completed(false, "E, F")); Assert.Equal("", entry.Note(false, ""));
    }

    [Fact]
    public void LanguagesAreReadInAnySpelling() => Assert.Equal(["E", "F", "SPA"], LanguageEntry.Parse(" e , F,,spa, e ").ToArray());
}
