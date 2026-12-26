using System.Reflection;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using GsmKurswahl.AdministrationStorage;
using GsmKurswahl.Domain;
using GsmKurswahl.Storage;
using GsmKurswahl.TeacherApp;

namespace GsmKurswahl.StudentApp.Tests;

// Nutzerauftrag 23.12.2026: settle yellow hints on the choice page. Works on a copy of the frozen database in format 1.
public sealed class HintClearingWindowTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "gsm-hintui-" + Guid.NewGuid());
    private readonly TeacherWindow window;
    public HintClearingWindowTests()
    {
        var catalog = JsonDocuments.ReadCatalog(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "samples", "fachangebot-demo.json")));
        var database = Path.Combine(root, "Abitur-2029", "verwaltung.db"); Directory.CreateDirectory(Path.GetDirectoryName(database)!);
        File.Copy(Frozen(), database);
        var workspace = new TeacherWorkspace(root); workspace.Attach(catalog, database, "demo-beratung");
        workspace.Update(workspace.Active! with { Step = YearSetupStep.Complete });
        window = new TeacherWindow(root) { Width = 1400, Height = 900 }; window.Show(); window.UpdateLayout();
    }
    public void Dispose() { window.Close(); Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(root, true); }
    private static string Frozen([CallerFilePath] string source = "") =>
        Path.Combine(Path.GetDirectoryName(source)!, "..", "GsmKurswahl.Storage.Tests", "Compatibility", "legacy", "administration-v1.sqlite");
    private IEnumerable<T> All<T>() where T : Control => window.GetLogicalDescendants().OfType<T>().Distinct();
    private T Named<T>(string name) where T : Control => All<T>().Single(c => c.Name == name);
    private bool Has(string name) => All<Control>().Any(c => c.Name == name);
    private void Click(string name) { Named<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Avalonia.Threading.Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }
    private void Menu(string label) { All<Button>().Single(b => b.Classes.Contains("nav") && b.Content?.ToString() == label).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); window.UpdateLayout(); }

    [AvaloniaFact]
    public void HintIsSettledWithReasonStaysReadableAndCanBeReopened()
    {
        Assert.Equal("1", Named<TextBlock>("WorkReviewsCount").Text);
        Menu("Kurswahlen bearbeiten"); Click("ResultOpen_demo-001");
        Assert.True(Has("ChoiceHints")); Assert.False(Has("ChoiceCleared"));
        Click("ChoiceHintSettle_0"); Assert.True(Named<TextBox>("ChoiceHintReason_0").IsEffectivelyVisible);
        Click("ChoiceHintConfirm_0"); // without a reason nothing is stored
        Assert.True(Named<Border>("ChoiceHintError_0").IsVisible); Assert.True(Has("ChoiceHints"));
        Named<TextBox>("ChoiceHintReason_0").Text = "Umfang besprochen"; Click("ChoiceHintConfirm_0");
        Assert.False(Has("ChoiceHints")); Assert.True(Has("ChoiceOk"));
        Assert.Equal("Formal gültig · 1 geklärt", Named<TextBlock>("ResultReview_demo-001").Text);
        Named<Expander>("ChoiceCleared").IsExpanded = true; window.UpdateLayout();
        Assert.Contains(All<TextBlock>(), t => t.Text?.Contains("von demo-beratung: Umfang besprochen") == true);
        Menu("Übersicht"); Assert.Equal("✓ 0", Named<TextBlock>("WorkReviewsCount").Text);

        Menu("Kurswahlen bearbeiten"); Named<Expander>("ChoiceCleared").IsExpanded = true; window.UpdateLayout();
        Click("ChoiceHintReopen_0");
        Assert.True(Has("ChoiceHints")); Assert.False(Has("ChoiceCleared"));
        Assert.Equal("Fachlich zu klären", Named<TextBlock>("ResultReview_demo-001").Text);
    }

    [AvaloniaFact]
    public void TypedExplanationSurvivesARedrawAndLeavingAsksForIt()
    {
        void Answer(string name) { window.OwnedWindows.Single().GetLogicalDescendants().OfType<Button>().Single(b => b.Name == name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Avalonia.Threading.Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }
        Menu("Kurswahlen bearbeiten"); Click("ResultOpen_demo-001"); Click("ChoiceHintSettle_0"); Named<TextBox>("ChoiceHintReason_0").Text = "Umfang besprochen";
        // A choice of somebody else comes in: the page is drawn again.
        typeof(TeacherWindow).GetMethod("ShowResults", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, null); window.UpdateLayout();
        Assert.True(Named<TextBox>("ChoiceHintReason_0").IsEffectivelyVisible); Assert.Equal("Umfang besprochen", Named<TextBox>("ChoiceHintReason_0").Text);
        Menu("Kursplanung"); Answer("UnsavedCancel"); Assert.Equal("Umfang besprochen", Named<TextBox>("ChoiceHintReason_0").Text);
        Menu("Kursplanung"); Answer("UnsavedSave"); Menu("Kurswahlen bearbeiten");
        Assert.True(Has("ChoiceCleared")); Assert.False(Has("ChoiceHints"));
        Click("ChoiceHintReopen_0"); Assert.False(Named<TextBox>("ChoiceHintReason_0").IsEffectivelyVisible); // the old text is not proposed again
    }

    [AvaloniaFact]
    public void UnsavedChangesMustBeSavedBeforeAHintCanBeSettled()
    {
        Menu("Kurswahlen bearbeiten"); Click("ResultOpen_demo-001");
        Named<CheckBox>("Choice_CH_BF_4").IsChecked = false; window.UpdateLayout();
        Assert.False(Has("ChoiceHintSettle_0")); Assert.True(Has("ChoiceHintsSaveFirst"));
        Named<CheckBox>("Choice_CH_BF_4").IsChecked = true; window.UpdateLayout();
        Assert.True(Has("ChoiceHintSettle_0")); Assert.False(Has("ChoiceHintsSaveFirst"));
    }
}
