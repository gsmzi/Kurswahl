using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using GsmKurswahl.Domain;
using GsmKurswahl.Rules;
using Setup = GsmKurswahl.StudentApp.Tests.UnsavedInputTests.Setup;

namespace GsmKurswahl.StudentApp.Tests;

// Nutzerentscheidung 26.12.2026: choosing the Italian profile by hand enters „I“ among the languages, visibly. Synthetic persons only.
public sealed class ItalianProfileTests
{
    private static PriorEducation Stored(Setup s, string id) => s.Store.Students().Single(r => r.Student.ExternalStudentId == id).Student.Prerequisites;
    private static bool Locked(Setup s, string id, string subject) => AcademicRules.LanguageExcluded(subject, new ProfileContext(ProfileStatus.Verified, Stored(s, id)));
    /// <summary>Types like a person does: into the field, then on to the next one.</summary>
    private static void Type(Setup s, string field, string text, string next) { var box = s.Named<TextBox>(field); box.Focus(); box.Text = text; s.Named<Control>(next).Focus(); s.Pump(); }

    [AvaloniaFact]
    public void DetailsEnterItalianVisiblyAndTakeItBackWithTheProfile()
    {
        using var s = new Setup(); s.Call("OpenStudent", "demo-001"); string Languages() => s.Named<TextBox>("PrereqLanguages").Text ?? ""; var note = s.Named<TextBlock>("PrereqLanguagesNote");
        Type(s, "PrereqLanguages", "E, F", "PrereqBridge"); Assert.Equal("E, F", Languages()); Assert.False(note.IsVisible);
        s.Named<ComboBox>("PrereqItalian").SelectedItem = Knowledge.Yes; s.Pump(); Assert.Equal("E, F, I", Languages()); Assert.True(note.IsVisible); Assert.StartsWith("„I“ ist ergänzt", note.Text);
        s.Named<ComboBox>("PrereqItalian").SelectedItem = Knowledge.No; s.Pump(); Assert.Equal("E, F", Languages()); Assert.False(note.IsVisible);
        s.Named<ComboBox>("PrereqItalian").SelectedItem = Knowledge.Yes; s.Pump(); s.Press("SavePrerequisites");
        Assert.Equal((Knowledge.Yes, "E, F, I"), (Stored(s, "demo-001").ItalianProfile, string.Join(", ", Stored(s, "demo-001").ContinuedLanguages)));
    }

    [AvaloniaFact]
    public void ExceptionStaysAndIsExplained()
    {
        using var s = new Setup(); s.Call("OpenStudent", "demo-001"); Type(s, "PrereqLanguages", "E, F", "PrereqBridge");
        s.Named<ComboBox>("PrereqItalian").SelectedItem = Knowledge.Yes; s.Pump(); Type(s, "PrereqLanguages", "E, F", "PrereqBridge");
        Assert.Equal("E, F", s.Named<TextBox>("PrereqLanguages").Text); Assert.StartsWith("Ohne „I“ zählt Italienisch", s.Named<TextBlock>("PrereqLanguagesNote").Text); s.Press("SavePrerequisites");
        Assert.Equal((Knowledge.Yes, "E, F"), (Stored(s, "demo-001").ItalianProfile, string.Join(", ", Stored(s, "demo-001").ContinuedLanguages)));
        // Opened again: nothing changes by itself, neither when shown nor when another entry is corrected.
        s.Call("OpenStudent", "demo-001"); Assert.False(s.Unsaved); Assert.True(s.Named<TextBlock>("PrereqLanguagesNote").IsVisible);
        s.Named<TextBox>("PrereqLanguages").Focus(); s.Named<ComboBox>("PrereqBridge").Focus(); s.Pump(); Assert.False(s.Unsaved);
        Type(s, "PrereqLanguages", "E, L", "PrereqBridge"); s.Press("SavePrerequisites"); Assert.Equal("E, L", string.Join(", ", Stored(s, "demo-001").ContinuedLanguages));
    }

    [AvaloniaFact]
    public void UnknownLanguagesStayUnknownSoFrenchAndLatinAreNotLocked()
    {
        using var s = new Setup(); s.Call("OpenStudent", "demo-001"); Assert.Equal("", s.Named<TextBox>("PrereqLanguages").Text ?? "");
        s.Named<ComboBox>("PrereqItalian").SelectedItem = Knowledge.Yes; s.Pump();
        Assert.Equal("", s.Named<TextBox>("PrereqLanguages").Text ?? ""); Assert.Contains("ergänzt das Programm dann selbst", s.Named<TextBlock>("PrereqLanguagesNote").Text); s.Press("SavePrerequisites");
        Assert.Empty(Stored(s, "demo-001").ContinuedLanguages); Assert.False(Locked(s, "demo-001", "F")); Assert.False(Locked(s, "demo-001", "L"));
        // Entered later on, „I“ comes along, even when the button is pressed with the cursor still in the field.
        s.Call("OpenStudent", "demo-001"); s.Named<TextBox>("PrereqLanguages").Text = "E, L"; s.Press("SavePrerequisites");
        Assert.Equal("E, L, I", string.Join(", ", Stored(s, "demo-001").ContinuedLanguages)); Assert.True(Locked(s, "demo-001", "F")); Assert.False(Locked(s, "demo-001", "L"));
    }

    [AvaloniaTheory]
    [InlineData("AbroadSave_demo-003")]
    [InlineData("AbroadSaveAll")]
    public void CardsOfPupilsAbroadDoTheSame(string save)
    {
        using var s = new Setup(); s.Call("ShowPage", "import"); s.Named<Expander>("AbroadExpander").IsExpanded = true; s.Pump();
        string Languages() => s.Named<TextBox>("AbroadLanguages_demo-003").Text ?? ""; void Profile(string label) { var box = s.Named<ComboBox>("AbroadProfile_demo-003"); box.SelectedItem = box.Items.Cast<object>().Single(i => i.ToString() == label); s.Pump(); }
        Profile("Italienisch"); Assert.Equal("", Languages()); Assert.True(s.Named<TextBlock>("AbroadLanguages_demo-003Note").IsVisible);
        Type(s, "AbroadLanguages_demo-003", "E, F", "AbroadBridge_demo-003"); Assert.Equal("E, F, I", Languages());
        Profile("IMP"); Assert.Equal("E, F", Languages()); Assert.False(s.Named<TextBlock>("AbroadLanguages_demo-003Note").IsVisible); Profile("Italienisch"); Assert.Equal("E, F, I", Languages());
        // Deleted for an exception; a redraw of the cards (minute check, another card saved) must not bring it back.
        Type(s, "AbroadLanguages_demo-003", "E, F", "AbroadBridge_demo-003"); s.Call("RenderAbroadStudents"); Assert.Equal("E, F", Languages());
        s.Named<TextBox>("AbroadLanguages_demo-003").Focus(); s.Named<ComboBox>("AbroadBridge_demo-003").Focus(); s.Pump(); Assert.Equal("E, F", Languages());
        Profile("Unbekannt"); Profile("Italienisch"); Assert.Equal("E, F, I", Languages());
        s.Press(save); Assert.Equal((Knowledge.Yes, "E, F, I"), (Stored(s, "demo-003").ItalianProfile, string.Join(", ", Stored(s, "demo-003").ContinuedLanguages)));
    }

    [AvaloniaFact]
    public void RedrawWhileTypingDoesNotSwallowItalian()
    {
        using var s = new Setup(); s.Call("ShowPage", "import"); s.Named<Expander>("AbroadExpander").IsExpanded = true; s.Pump();
        var box = s.Named<ComboBox>("AbroadProfile_demo-003"); box.SelectedItem = box.Items.Cast<object>().Single(i => i.ToString() == "Italienisch"); s.Pump();
        s.Named<TextBox>("AbroadLanguages_demo-003").Focus(); s.Named<TextBox>("AbroadLanguages_demo-003").Text = "E, L"; s.Call("RenderAbroadStudents");
        Assert.Equal("E, L, I", s.Named<TextBox>("AbroadLanguages_demo-003").Text); // visible, not only when saving
        s.Press("AbroadSaveAll"); Assert.Equal("E, L, I", string.Join(", ", Stored(s, "demo-003").ContinuedLanguages));
    }

    [AvaloniaFact]
    public async Task MinuteCheckWithoutNewsLeavesTheCursorWhereItIs()
    {
        using var s = new Setup(); await Check(); s.Call("ShowPage", "import"); s.Named<Expander>("AbroadExpander").IsExpanded = true; s.Pump();
        var box = s.Named<TextBox>("AbroadLanguages_demo-003"); box.Focus(); box.Text = "E, "; Assert.True(box.IsFocused);
        await Check(); Assert.Same(box, s.Named<TextBox>("AbroadLanguages_demo-003")); Assert.True(box.IsFocused); Assert.Equal("E, ", box.Text);

        async Task Check() { for (var i = 0; i < 300 && s.Get<bool>("collecting"); i++) { await Task.Delay(10); s.Pump(); } await (Task)s.Call("CollectAutomatically")!; s.Pump(); }
    }
}
