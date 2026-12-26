using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using GsmKurswahl.AdministrationStorage;
using GsmKurswahl.Application;
using GsmKurswahl.Domain;
using GsmKurswahl.TeacherApp;
using GsmKurswahl.Tests;

namespace GsmKurswahl.StudentApp.Tests;

// Nutzerauftrag 26.12.2026: nothing typed in the teacher program disappears without a question. Synthetic persons only.
public sealed class UnsavedInputTests
{
    private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;

    internal sealed class Setup : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "gsm-unsaved-" + Guid.NewGuid());
        public TeacherWindow Window { get; }
        public Setup(YearSetupStep step = YearSetupStep.Complete)
        {
            var catalog = TestData.WorkflowCatalog; var workspace = new TeacherWorkspace(Root); workspace.Create(catalog, "demo-beratung");
            workspace.Update(workspace.Active! with { Step = step });
            using (var db = workspace.OpenActive())
            {
                foreach (var (id, name, group, confirmed) in new[] { ("demo-001", "Demo Eins", "10a", true), ("demo-002", "Demo Zwei", "10a", false), ("demo-003", "Demo Drei", "10 Ausland", false) })
                {
                    var home = Path.Combine(Root, "homes", id); Directory.CreateDirectory(home);
                    db.SaveStudent(new(SchemaVersions.StudentRecord, new(Guid.NewGuid(), id, name, group, 2029, DepartureStatus.Active, PriorEducation.Unknown), "", confirmed ? home : group + "/" + id, confirmed, 1, "demo-beratung", DateTimeOffset.UtcNow, null), null);
                }
                var session = new TeacherSession(db, catalog, "demo-beratung");
                foreach (var id in new[] { "demo-001", "demo-002" })
                    session.Save(TestData.Choice with { StudentId = id, Selections = [TestData.Select(catalog.Offers.Single(o => o.Id == "D-LF")), TestData.Select(catalog.Offers.Single(o => o.Id == "BIO-LF"))] }, null, RevisionSource.StudentSubmission, "Synthetischer Ausgangsstand");
            }
            Window = new TeacherWindow(Root) { Width = 1500, Height = 1000 }; Window.Show(); Pump();
        }
        public void Pump() { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); Window.UpdateLayout(); }
        public IEnumerable<T> All<T>() where T : Control => Window.GetLogicalDescendants().OfType<T>().Distinct();
        public T Named<T>(string name) where T : Control => All<T>().Single(c => c.Name == name);
        public void Press(Button button) { button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(); }
        public void Press(string name) => Press(Named<Button>(name));
        public object? Call(string method, params object[] arguments) { var result = typeof(TeacherWindow).GetMethods(Hidden).Single(m => m.Name == method && m.GetParameters().Length == arguments.Length).Invoke(Window, arguments); Pump(); return result; }
        public T Get<T>(string field) => (T)typeof(TeacherWindow).GetField(field, Hidden)!.GetValue(Window)!;
        public IAdministrationStore Store => Get<IAdministrationStore>("store");
        public string Page => Get<string>("visiblePage");
        public bool Unsaved => (bool)typeof(TeacherWindow).GetMethod("HasUnsavedInput", Hidden)!.Invoke(Window, null)!;
        public bool Asked => Window.OwnedWindows.Count > 0;
        public void Answer(string name) { Window.OwnedWindows.Single().GetLogicalDescendants().OfType<Button>().Single(b => b.Name == name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(); }
        public void Dispose() { TestWindows.CloseDiscarding(Window); Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(Root, true); }

        /// <summary>Opens the page and leaves something typed there.</summary>
        public void Type(string page)
        {
            if (Asked) Answer("UnsavedDiscard");
            switch (page)
            {
                case "people": Call("OpenFromImportReview", "demo-001"); Named<TextBox>("PrereqLanguages").Text = "E, F, L"; break;
                case "people-folder": Call("OpenStudent", "demo-001"); Named<Expander>("StudentFolderExpander").IsExpanded = true; Pump(); Named<TextBox>("StudentUsername").Text = "DEMO\\neu"; break;
                case "import": Call("ShowPage", "import"); Named<Expander>("AbroadExpander").IsExpanded = true; Pump(); Named<TextBox>("AbroadLanguages_demo-003").Text = "E, SPA"; break;
                default: Call("ShowResults"); if (!All<Button>().Any(b => b.Name == "ChoiceRemove_BIO_LF")) Press("ResultOpen_demo-001"); Press("ChoiceRemove_BIO_LF"); break;
            }
            Pump(); Assert.True(Unsaved);
        }
    }

    // Buttons that save or discard on purpose.
    private static readonly string[] Deliberate = ["SavePrerequisites", "AbroadSave_demo-003", "AbroadSaveAll", "ChoiceReset", "ChoiceSave", "Zuordnung speichern"];

    // Once with the finished setup and once during it: menu, buttons and tiles differ.
    [AvaloniaTheory]
    [InlineData("people", YearSetupStep.Complete)]
    [InlineData("people-folder", YearSetupStep.Complete)]
    [InlineData("import", YearSetupStep.Complete)]
    [InlineData("results", YearSetupStep.Complete)]
    [InlineData("people", YearSetupStep.Mapping)]
    [InlineData("import", YearSetupStep.Mapping)]
    [InlineData("results", YearSetupStep.Mapping)]
    public void EveryButtonAndTileKeepsTypedInputOrAsks(string page, YearSetupStep step)
    {
        using var s = new Setup(step); s.Type(page); var start = s.Page; var asked = 0; var tiles = 0;
        (string Key, Func<Control?> Find)[] Targets()
        {
            string Key(Button b) => b.Name ?? b.Content?.ToString() ?? "?";
            var buttons = s.All<Button>().Where(b => b.IsEffectivelyVisible && b.IsEffectivelyEnabled).ToArray();
            return [.. buttons.GroupBy(Key).SelectMany(g => g.Select((_, i) => (g.Key, (Func<Control?>)(() => s.All<Button>().Where(b => b.IsEffectivelyVisible && Key(b) == g.Key).ElementAtOrDefault(i))))),
                .. s.All<Border>().Where(b => b.IsEffectivelyVisible && b.Name?.StartsWith("WorkflowStep") == true).Select(b => (b.Name!, (Func<Control?>)(() => s.Named<Border>(b.Name!))))];
        }
        var targets = Targets(); Assert.True(targets.Length > 12);
        foreach (var (key, find) in targets.Where(t => !Deliberate.Contains(t.Key)))
        {
            if (!s.Unsaved || s.Page != start) s.Type(page);
            if (find() is not { } control) continue;
            if (control is Button button) s.Press(button);
            else
            {
                var center = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), s.Window)!.Value;
                s.Window.MouseDown(center, MouseButton.Left); s.Window.MouseUp(center, MouseButton.Left); s.Pump(); tiles++;
                Assert.True(s.Asked || key == "WorkflowStep1" && page == "import", $"Kachel „{key}“ fragt nicht nach."); // the tile of the visible page stays there
            }
            if (s.Asked) { asked++; s.Answer("UnsavedCancel"); Assert.True(s.Page == start, $"„{key}“ verlässt die Seite trotz „Abbrechen“."); }
            Assert.True(s.Unsaved, $"„{key}“ verwirft eine ungespeicherte Eingabe ohne Nachfrage.");
            Assert.True(s.Page == start, $"„{key}“ verlässt die Seite {start} ohne Nachfrage.");
        }
        Assert.True(asked >= 10, $"Nur {asked} Wege haben nachgefragt."); // menu, year switch, other persons
        Assert.Equal(page == "results" ? 0 : 5, tiles); // the choices page has no tiles
    }

    [AvaloniaTheory]
    [InlineData("people")]
    [InlineData("import")]
    [InlineData("results")]
    public void ClosingAsksEvenWhenAnotherPageIsVisible(string page)
    {
        using var s = new Setup(); s.Type(page); s.Call("ShowPage", "profiles");
        s.Window.Close(); s.Pump(); Assert.True(s.Asked); s.Answer("UnsavedCancel"); Assert.True(s.Window.IsVisible); Assert.True(s.Unsaved);
    }

    [AvaloniaFact]
    public void DetailsOfAPersonCanBeSavedRightFromTheQuestion()
    {
        using var s = new Setup(); s.Call("ShowPage", "import"); s.Call("OpenFromImportReview", "demo-001");
        s.Named<TextBox>("PrereqSportSemesters").Text = "3, 4"; s.Pump(); s.Press("ImportReviewNextGap"); s.Answer("UnsavedSave");
        Assert.Equal([3, 4], s.Store.Students().Single(r => r.Student.ExternalStudentId == "demo-001").Student.Prerequisites.SportExemptSemesters!.Value.ToArray());
        Assert.NotEqual("demo-001", s.Get<string>("selectedStudentId")); Assert.False(s.Unsaved); // went on to the next person
        // Wrong input: the save fails, nobody is moved on and the text is still there.
        s.Call("OpenFromImportReview", "demo-001"); s.Named<TextBox>("PrereqSportSemesters").Text = "7"; s.Pump(); s.Press("ImportReviewBack"); s.Answer("UnsavedSave");
        Assert.Equal("people", s.Page); Assert.Equal("7", s.Named<TextBox>("PrereqSportSemesters").Text);
    }

    [AvaloniaFact]
    public void NewerChoiceIsAnnouncedAndDiscardingShowsIt()
    {
        using var s = new Setup(); s.Type("results"); var active = s.Store.History("demo-001").Last();
        // The minute check stores a new pupil's choice for the person being edited.
        new TeacherSession(s.Store, TestData.WorkflowCatalog, "demo-beratung").Save(active.Snapshot with { Revision = active.Snapshot.Revision + 1, Selections = [.. active.Snapshot.Selections, TestData.Select(TestData.WorkflowCatalog.Offers.Single(o => o.Id == "M-LF"))] }, active.Id, RevisionSource.StudentSubmission, "Synthetische neue Schülerwahl");
        s.Call("ShowResults"); Assert.True(s.Unsaved); Assert.True(s.Named<Border>("ChoiceOutdated").IsVisible);
        s.Named<CheckBox>("ChoiceForce").IsChecked = true; s.Named<TextBox>("ChoiceReason").Text = "Probe"; s.Press("ChoiceSave"); Assert.Equal(2, s.Store.History("demo-001").Length); // refused, nothing lost
        s.Press("ChoiceReset"); Assert.False(s.Named<Border>("ChoiceOutdated").IsVisible); Assert.Contains(s.All<Button>(), b => b.Name == "ChoiceRemove_M_LF");
        s.Press("ChoiceRemove_BIO_LF"); s.Named<CheckBox>("ChoiceForce").IsChecked = true; s.Named<TextBox>("ChoiceReason").Text = "Probe"; s.Press("ChoiceSave"); Assert.Equal(3, s.Store.History("demo-001").Length);
    }

    [AvaloniaFact]
    public void AddingSportLeavesOutTheExemptSemesters()
    {
        using var s = new Setup(); var record = s.Store.Students().Single(r => r.Student.ExternalStudentId == "demo-001");
        s.Store.SaveStudent(record with { Version = record.Version + 1, Student = record.Student with { Prerequisites = record.Student.Prerequisites with { SportExemptSemesters = [3, 4] } } }, record.Version);
        s.Call("ShowResults"); s.Press("ResultOpen_demo-001"); var add = s.Named<ComboBox>("ChoiceAdd");
        add.SelectedItem = add.ItemsSource!.Cast<object>().Single(o => o.GetType().GetProperty("Value")!.GetValue(o) as string == "SP-BF"); s.Pump();
        Assert.Equal([1, 2], Enumerable.Range(1, 4).Where(h => s.Named<CheckBox>("Choice_SP_BF_" + h).IsChecked == true));
    }
}
