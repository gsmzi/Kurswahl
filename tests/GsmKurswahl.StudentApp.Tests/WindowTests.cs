using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Themes.Fluent;
using Avalonia.VisualTree;
using GsmKurswahl.Application;
using GsmKurswahl.Domain;
using GsmKurswahl.Rules;
using GsmKurswahl.Storage;
using GsmKurswahl.Tests;

[assembly: AvaloniaTestApplication(typeof(GsmKurswahl.StudentApp.Tests.TestAppBuilder))]

namespace GsmKurswahl.StudentApp.Tests;

public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp()
    {
        var render = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("GSM_UI_SCREENSHOTS"));
        var builder = AppBuilder.Configure<TestApp>();
        if (render) builder = builder.UseSkia();
        return builder.UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = !render });
    }
}
public sealed class TestApp : Avalonia.Application
{
    public override void Initialize()
    {
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light;
        var theme = new FluentTheme();
        theme.Palettes[Avalonia.Styling.ThemeVariant.Light] = new ColorPaletteResources { Accent = Color.Parse("#1E287D") };
        Styles.Add(theme);
    }
}

public class WindowTests
{
    [AvaloniaFact]
    public async Task HoursWarningPersistsAcrossStepsAndReloadAndDisappearsAfterReduction()
    {
        var catalog = TestData.WorkflowCatalog;
        catalog = catalog with { Offers = [.. catalog.Offers.Select(o => o.Type == CourseType.Lf
            ? o with { Schedule = [.. o.Schedule.Select(h => h with { WeeklyHours = 5 })] } : o)] };
        var session = new StudentSession(catalog, "demo-001", new UiMemoryStore());
        var window = new MainWindow(session, "demo.json", "demo-account");
        try
        {
            window.Show();
            Border Warning() => window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "HoursWarning");
            Assert.False(Warning().IsVisible);
            foreach (var subject in new[] { "D", "M", "E" }) session.SetSelection(subject + "-LF", [1, 2, 3, 4]);
            session.NextStep(); session.SetOral("BIO", true); session.SetOral("G", true); session.NextStep();
            foreach (var subject in new[] { "BK", "ETH", "CH" }) session.SetSelection(subject + "-BF", [1, 2, 3, 4]);
            session.SetSelection("GK-BF", [1, 2, 3, 4]);
            Assert.True(Warning().IsVisible);
            Assert.Contains("HJ 3: 38 Wochenstunden", ((TextBlock)Warning().Child!).Text);
            session.NextStep(); Assert.True(Warning().IsVisible);
            session.NextStep(); Assert.True(Warning().IsVisible);
            window.UpdateLayout();
            var origin = Warning().TranslatePoint(default, window);
            Assert.NotNull(origin);
            Assert.True(origin.Value.Y >= 0 && origin.Value.Y + Warning().Bounds.Height <= window.ClientSize.Height);
            await session.SaveAsync(); await session.LoadAsync();
            Assert.True(Warning().IsVisible);
            session.SetSelection("CH-BF", []);
            Assert.False(Warning().IsVisible);
        }
        finally { await session.SaveAsync(); window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(ProfileStatus.Verified)]
    [InlineData(ProfileStatus.Missing)]
    [InlineData(ProfileStatus.Unverified)]
    [InlineData(ProfileStatus.ProfileInvalid)]
    public void UnknownReligionOffersEverySubjectWithVisibleReviewHint(ProfileStatus status)
    {
        var catalog = TestData.WorkflowCatalog with
        {
            Subjects = [.. TestData.WorkflowCatalog.Subjects, new("KR", "Katholische Religion"), new("ER", "Evangelische Religion")],
            Offers = [.. TestData.WorkflowCatalog.Offers, TestData.Offer("KR-BF", "KR"), TestData.Offer("ER-BF", "ER")]
        };
        var profile = new ProfileContext(status, PriorEducation.Unknown with { ReligionEthicsPermission = Knowledge.Yes });
        var session = new StudentSession(catalog, "demo-001", new UiMemoryStore(), profile);
        var window = new MainWindow(session, "demo.json", "demo-account");
        try
        {
            window.Show();
            foreach (var subject in new[] { "E", "BIO", "W" }) session.SetSelection(subject + "-LF", [1, 2, 3, 4]);
            session.NextStep();
            Assert.Contains("ER", session.OralCandidates); Assert.Contains("KR", session.OralCandidates);
            session.NextStep();
            window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "Task_PLAN_AREA_RELIGION")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            foreach (var subject in new[] { "ER", "KR", "ETH" })
                Assert.True(window.GetVisualDescendants().OfType<ToggleButton>().Single(b => b.Name == $"Option_{subject}_BF").IsEnabled);
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("beide Religionsfächer vorläufig wählbar") == true);
            foreach (var subject in new[] { "ER", "KR" })
            {
                window.GetVisualDescendants().OfType<ToggleButton>().Single(b => b.Name == $"Option_{subject}_BF").IsChecked = true;
                Assert.Contains(session.Choice.Selections, s => s.SubjectId == subject);
                var row = session.Plan.Single(r => r.OfferId == subject + "-BF");
                Assert.Equal(ReviewStatus.NeedsReview, row.Issue);
                Assert.Contains("PREREQUISITE-UNKNOWN", row.IssueText);
            }
        }
        finally { session.SaveAsync().GetAwaiter().GetResult(); window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("ER", "KR")]
    [InlineData("KR", "ER")]
    public void ContinuingReligionHasNoBlanketBadgeAndSwitchToEthicsShowsAction(string grade10, string other)
    {
        var catalog = TestData.WorkflowCatalog with
        {
            Subjects = [.. TestData.WorkflowCatalog.Subjects, new("KR", "Katholische Religion"), new("ER", "Evangelische Religion")],
            Offers = [.. TestData.WorkflowCatalog.Offers, TestData.Offer("KR-BF", "KR"), TestData.Offer("ER-BF", "ER")]
        };
        var profile = new ProfileContext(ProfileStatus.Verified, PriorEducation.Unknown with { ReligionEthicsGrade10 = grade10 });
        var session = new StudentSession(catalog, "demo-001", new UiMemoryStore(), profile);
        var window = new MainWindow(session, "demo.json", "demo-account");
        try
        {
            window.Show();
            foreach (var subject in new[] { "E", "BIO", "W" }) session.SetSelection(subject + "-LF", [1, 2, 3, 4]);
            session.NextStep();
            Assert.DoesNotContain(window.GetVisualDescendants().OfType<ToggleButton>(), b => b.Name == "Oral_" + other);
            session.NextStep();
            Assert.DoesNotContain(window.GetVisualDescendants().OfType<ToggleButton>(), b => b.Name == "Option_" + other + "_BF");
            Assert.Contains(grade10 + "-BF", session.Tasks.Single(t => t.Id == "PLAN-AREA-RELIGION").OptionOfferIds);
            session.ChooseTaskOption("PLAN-AREA-RELIGION", grade10 + "-BF", true);
            Assert.Null(session.Plan.Single(r => r.OfferId == grade10 + "-BF").Issue);
            session.NextStep();
            Assert.DoesNotContain(window.GetVisualDescendants().OfType<ToggleButton>(), b => b.Name == "Offer_ETH_BF");
            session.GoToStep(3);
            session.ChooseTaskOption("PLAN-AREA-RELIGION", "ETH-BF", true);
            Assert.DoesNotContain(session.Choice.Selections, s => s.SubjectId == grade10);
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("Die Abmeldung vom Religionsunterricht muss beantragt werden.") == true);
            session.NextStep(); session.NextStep();
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("Für eine mündliche Prüfung in Ethik ist eine Feststellungsprüfung notwendig.") == true);
        }
        finally { session.SaveAsync().GetAwaiter().GetResult(); window.Close(); }
    }

    [AvaloniaFact]
    public async Task ShippedCatalogShowsFrenchLatinAndScienceAsAlternatives()
    {
        var catalog = JsonDocuments.ReadCatalog(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "samples", "fachangebot-demo.json")));
        var session = new StudentSession(catalog, "demo-001", new UiMemoryStore());
        var window = new MainWindow(session, "demo.json", "demo-account");
        try
        {
            window.Show();
            foreach (var s in new[] { "E", "BIO", "W" }) session.SetSelection(s + "-LF", [1, 2, 3, 4]);
            session.NextStep(); session.NextStep();
            session.ChooseTaskOption("PLAN-AREA-ART", "BK-BF", true);
            session.ChooseTaskOption("PLAN-AREA-RELIGION", "ETH-BF", true);
            window.UpdateLayout();
            var toggles = window.GetVisualDescendants().OfType<ToggleButton>().ToArray();
            foreach (var id in new[] { "Option_F_BF", "Option_L_BF", "Option_CH_BF" })
                Assert.Contains(toggles, b => b.Name == id && b.IsEnabled);
            toggles.Single(b => b.Name == "Option_F_BF").IsChecked = true;
            Assert.True(session.Tasks.Single(t => t.Id == "PLAN-AREA-BREADTH").IsSatisfied);
            Assert.DoesNotContain(session.Choice.Selections, s => s.SubjectId == "CH");
        }
        finally { await session.SaveAsync(); window.Close(); }
    }
    [AvaloniaFact]
    public async Task ReviewShowsControlSheetAndRequiresExamPlanning()
    {
        var session = new StudentSession(TestData.WorkflowCatalog, "demo-001", new UiMemoryStore());
        var window = new MainWindow(session, "demo.json", "demo-account");
        try
        {
            window.Show();
            foreach (var subject in new[] { "D", "M", "E" }) session.SetSelection(subject + "-LF", [1, 2, 3, 4]);
            session.NextStep();
            window.UpdateLayout();
            Assert.DoesNotContain(window.GetVisualDescendants().OfType<Button>(), b => b.Name == "DeferOralButton");
            Assert.False(window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "NextStep").IsEnabled);
            session.SetOral("BIO", true);
            session.SetOral("G", true);
            session.NextStep(); session.NextStep(); session.NextStep();
            await session.SaveAsync();
            window.UpdateLayout();
            Assert.Equal(new[] { "BIO", "G" }, session.Choice.PlannedOralSubjects);
            Assert.Contains(window.GetVisualDescendants().OfType<Button>(), b => b.Name == "ControlSheetButton");
            Assert.Contains("PDF", window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ControlSheetButton").Content?.ToString());
            Assert.DoesNotContain(window.GetVisualDescendants().OfType<Button>(), b => b.Content?.ToString()?.Contains("Drucken") == true);
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), b => b.Text?.Contains("Mögliche mündliche Kombinationen") == true);
            var visibleTexts = window.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToArray();
            Assert.DoesNotContain(visibleTexts, t => t.Contains("Ausbaustufen") || t.Contains("needs_review"));
            Assert.Contains(visibleTexts, t => t.Contains("Das klärt die Oberstufenberatung mit dir"));
            Assert.Contains(visibleTexts, t => t.Contains("Das musst du noch tun") || t.Contains("Nichts mehr zu tun"));
            var sportRow = session.Plan.Single(r => r.OfferId == "SP-BF");
            Assert.Equal(ReviewStatus.NeedsReview, sportRow.Issue);
            Assert.Contains("AGVO-SPORT", sportRow.IssueText);
            Assert.Contains(window.GetVisualDescendants().OfType<Control>(), c => ToolTip.GetTip(c)?.ToString()?.Contains("AGVO-SPORT") == true);
        }
        finally { if (session.IsDirty) await session.SaveAsync(); window.Close(); }
    }

    [AvaloniaFact]
    public async Task CompleteReviewMakesControlSheetExportOptional()
    {
        var profile = new ProfileContext(ProfileStatus.Verified,
            new PriorEducation(Knowledge.No, Knowledge.No, Knowledge.No, Knowledge.No, "ETH", [])
            {
                ContinuedLanguages = ["E", "F"],
                ReligionEthicsPermission = Knowledge.Yes,
                PermanentSportExemption = Knowledge.No
            });
        var session = new StudentSession(TestData.WorkflowCatalog, "demo-001", new UiMemoryStore(), profile);
        var window = new MainWindow(session, "demo.json", "demo-account");
        try
        {
            window.Show();
            foreach (var subject in new[] { "D", "M", "E" }) session.SetSelection(subject + "-LF", [1, 2, 3, 4]);
            session.NextStep();
            session.SetOral("BIO", true);
            session.SetOral("G", true);
            session.NextStep();
            session.ChooseTaskOption("PLAN-AREA-ART", "BK-BF", true);
            session.ChooseTaskOption("PLAN-AREA-RELIGION", "ETH-BF", true);
            session.ChooseTaskOption("PLAN-AREA-BREADTH", "CH-BF", true);
            session.NextStep();
            session.SetSelection("GK-BF", [1, 2, 3, 4]);
            session.NextStep();
            window.UpdateLayout();

            Assert.Equal(5, session.Step);
            var visibleTexts = window.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToArray();
            Assert.Contains(visibleTexts, t => t.Contains("✓ Nichts mehr zu tun"));
            Assert.Contains(visibleTexts, t => t.Contains("Wenn du möchtest, kannst du zusätzlich den Kontrollbogen als PDF exportieren."));
            Assert.DoesNotContain(visibleTexts, t => t.Contains("und exportiere den Kontrollbogen"));
            // Not yet saved: the closing message asks to save and does not claim the choice is collected.
            TextBlock Closing() => window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "ClosingMessage");
            Assert.Contains("Speichere deine Wahl jetzt", Closing().Text);
            Assert.DoesNotContain("gespeichert.", Closing().Text);

            // Saved: no request to save any more, a clear final message instead.
            await session.SaveAsync();
            window.UpdateLayout();
            Assert.StartsWith("✓ Deine Wahl ist gespeichert.", Closing().Text);
            Assert.Contains("eine eigene Abgabe ist nicht nötig", Closing().Text);
            visibleTexts = window.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToArray();
            Assert.DoesNotContain(visibleTexts, t => t.Contains("Speichere"));
            Assert.DoesNotContain(visibleTexts, t => t.Contains("außer Speichern"));

            var exportButton = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ControlSheetButton");
            Assert.True(exportButton.IsEnabled);
            Assert.NotEqual(Color.Parse("#185FA5"), (exportButton.Background as ISolidColorBrush)?.Color);
            Assert.NotEqual(Color.Parse("#1E287D"), (exportButton.Background as ISolidColorBrush)?.Color);
            Assert.DoesNotContain("primary", exportButton.Classes);
        }
        finally { if (session.IsDirty) await session.SaveAsync(); window.Close(); }
    }
    [AvaloniaTheory]
    [InlineData(1920, 1000)]
    [InlineData(1536, 780)]
    [InlineData(1280, 640)]
    public void FullHdWorkingAreasKeepHeaderAndNavigationAccessible(int width, int height)
    {
        // Logical client areas approximating Full HD at 100/125/150%, after window chrome/taskbar.
        // This checks layout constraints, not native DPI rendering.
        var window = new MainWindow(new StudentSession(TestData.WorkflowCatalog, "demo-001", new EmptyStore()), "demo.json", "demo-account")
        { WindowState = WindowState.Normal, Width = width, Height = height };
        try
        {
            window.Show();
            window.UpdateLayout();
            Control Find(string name) => window.GetVisualDescendants().OfType<Control>().Single(c => c.Name == name);
            Rect Area(Control control)
            {
                var origin = control.TranslatePoint(default, window);
                Assert.NotNull(origin);
                return new Rect(origin.Value, control.Bounds.Size);
            }
            var heading = Area(Find("WindowHeading"));
            var toolbar = Area(Find("FileToolbar"));
            var logo = Assert.IsType<Image>(Find("SchoolLogo"));
            var logoArea = Area(logo);
            Assert.True(logo.IsVisible);
            Assert.True(logoArea.Width > 100 && logoArea.Height > 35);
            Assert.False(heading.Intersects(toolbar));
            Assert.False(heading.Intersects(logoArea));
            Assert.False(toolbar.Intersects(logoArea));
            foreach (var name in new[] { "SchoolLogo", "SaveButton", "LoadButton", "PreviousStep", "NextStep", "Step_5", "Prerequisites" })
            {
                var area = Area(Find(name));
                Assert.True(area.Width > 0 && area.Height > 0, name);
                Assert.True(area.Left >= 0 && area.Top >= 0 && area.Right <= window.ClientSize.Width + 1 && area.Bottom <= window.ClientSize.Height + 1, name);
            }
            if (Environment.GetEnvironmentVariable("GSM_UI_SCREENSHOTS") is { Length: > 0 } directory)
            {
                Directory.CreateDirectory(directory);
                window.UpdateLayout();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                using var bitmap = window.CaptureRenderedFrame();
                Assert.NotNull(bitmap);
                bitmap.Save(Path.Combine(directory, $"student-{width}x{height}.png"));
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task ExtraCoursesShowCountAndHoursBeforeTheyAreAdded()
    {
        var profile = new ProfileContext(ProfileStatus.Verified,
            new PriorEducation(Knowledge.No, Knowledge.No, Knowledge.No, Knowledge.No, "ETH", []) { ContinuedLanguages = ["E", "F"], ReligionEthicsPermission = Knowledge.Yes, PermanentSportExemption = Knowledge.No });
        var session = new StudentSession(TestData.WorkflowCatalog, "demo-001", new UiMemoryStore(), profile);
        var window = new MainWindow(session, "demo.json", "demo-account");
        try
        {
            window.Show();
            foreach (var subject in new[] { "D", "M", "E" }) session.SetSelection(subject + "-LF", [1, 2, 3, 4]);
            session.NextStep();
            session.SetOral("BIO", true); session.SetOral("G", true);
            session.NextStep();
            session.ChooseTaskOption("PLAN-AREA-ART", "BK-BF", true);
            session.ChooseTaskOption("PLAN-AREA-RELIGION", "ETH-BF", true);
            session.ChooseTaskOption("PLAN-AREA-BREADTH", "CH-BF", true);
            session.NextStep();
            window.UpdateLayout();
            Assert.Equal(4, session.Step);
            var courses = ChoiceWorkflow.CoursesForMinimum(session.Choice, session.Profile);
            var previews = window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name?.StartsWith("Preview_") == true).ToArray();
            Assert.NotEmpty(previews);
            var mu = previews.Single(t => t.Name == "Preview_MU_BF");
            Assert.StartsWith($"Mit diesem Kurs: Halbjahreskurse: {courses} → {courses + 4} · Wochenstunden je HJ: ", mu.Text);
            // The preview changes nothing.
            Assert.Equal(courses, ChoiceWorkflow.CoursesForMinimum(session.Choice, session.Profile));
            Assert.DoesNotContain(session.Choice.Selections, s => s.OfferId == "MU-BF");
        }
        finally { if (session.IsDirty) await session.SaveAsync(); window.Close(); }
    }

    [AvaloniaFact]
    public async Task CancelledDraftLoadKeepsAutomaticSaveRunning()
    {
        var session = new StudentSession(TestData.WorkflowCatalog, "demo-001", new UiMemoryStore());
        var window = new MainWindow(session, "demo.json", "demo-account");
        try
        {
            window.Show();
            var timer = (Avalonia.Threading.DispatcherTimer)typeof(MainWindow).GetField("timer", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(window)!;
            window.GetVisualDescendants().OfType<ToggleButton>().Single(b => b.Name == "Offer_E_LF").IsChecked = true;
            Assert.True(session.IsDirty);
            Assert.True(timer.IsEnabled);

            window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "LoadButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            var dialog = window.OwnedWindows.Single();
            dialog.GetLogicalDescendants().OfType<Button>().Single(b => b.Content?.ToString() == "Abbrechen").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            Assert.Empty(window.OwnedWindows);
            Assert.True(session.IsDirty);
            Assert.True(timer.IsEnabled);
        }
        finally { if (session.IsDirty) await session.SaveAsync(); window.Close(); }
    }

    [AvaloniaFact]
    public async Task GuidedWorkflowSaveAndReloadWorkWithActualJsonStore()
    {
        var directory = Path.Combine(Path.GetTempPath(), "gsm-ui-" + Guid.NewGuid());
        var path = Path.Combine(directory, "aktuell.json");
        var session = new StudentSession(TestData.WorkflowCatalog, "demo-001", new JsonChoiceStore(path));
        var window = new MainWindow(session, path, "demo-account");
        try
        {
            window.Show();
            ToggleButton Box(string name) => window.GetVisualDescendants().OfType<ToggleButton>().Single(b => b.Name == name);
            bool Has(string name) => window.GetVisualDescendants().OfType<Control>().Any(b => b.Name == name);
            var next = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "NextStep");
            Assert.False(next.IsEnabled);
            foreach (var subject in new[] { "E", "BIO", "W" }) Box("Offer_" + subject + "_LF").IsChecked = true;
            Assert.True(next.IsEnabled);
            next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            // D/M are forced and shown as fixed facts, not as disabled checkboxes.
            Assert.Equal(new[] { "D", "M" }, session.Choice.PlannedOralSubjects);
            Assert.False(Has("Oral_D"));
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("ist gesetzt") == true);
            next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(3, session.Step);
            // Only open decisions are asked; required courses are not offered as controls.
            Assert.False(Has("Offer_G_BF"));
            Assert.IsType<RadioButton>(Box("Option_BK_BF"));
            Box("Option_BK_BF").IsChecked = true;
            // The answered question collapses and the next open one follows; "Ändern" reopens it.
            Assert.False(Has("Option_MU_BF"));
            Assert.True(Has("Option_ETH_BF"));
            window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "Task_PLAN_AREA_ART").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Box("Option_MU_BF").IsChecked = true;
            window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "TaskDone").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.DoesNotContain(session.Choice.Selections, s => s.SubjectId == "BK");
            Box("Option_ETH_BF").IsChecked = true;
            Box("Option_CH_BF").IsChecked = true;
            Assert.All(session.Tasks, t => Assert.True(t.IsSatisfied));
            Assert.True(Has("Plan_0"));
            next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(4, session.Step);
            Assert.False(Box("Sem_GK_BF_1").IsEnabled);
            Box("Sem_GK_BF_3_4").IsChecked = true;
            Assert.Equal(new[] { 1 }, session.Choice.Selections.Single(s => s.SubjectId == "GK").Semesters);
            Assert.False(Box("Sem_GK_BF_3_4").IsChecked);
            Box("Sem_GK_BF_2").IsChecked = true;
            Assert.Equal(new[] { 1, 2 }, session.Choice.Selections.Single(s => s.SubjectId == "GK").Semesters);
            Assert.False(Has("Sem_GK_BF_3"));
            Assert.False(Has("Sem_GK_BF_4"));
            Box("Sem_GK_BF_3_4").IsChecked = true;
            Assert.Equal(new[] { 1, 2, 3, 4 }, session.Choice.Selections.Single(s => s.SubjectId == "GK").Semesters);
            Box("Sem_GK_BF_2").IsChecked = false;
            Assert.Equal(new[] { 1, 2, 3, 4 }, session.Choice.Selections.Single(s => s.SubjectId == "GK").Semesters);
            Assert.True(Box("Sem_GK_BF_2").IsChecked);
            Box("Sem_GK_BF_3_4").IsChecked = false;
            Box("Sem_GK_BF_2").IsChecked = false;
            Assert.Equal(new[] { 1 }, session.Choice.Selections.Single(s => s.SubjectId == "GK").Semesters);
            Box("Sem_GEO_BF_4").IsChecked = true;
            Assert.Equal(new[] { 3, 4 }, session.Choice.Selections.Single(s => s.SubjectId == "GEO").Semesters);
            Box("Sem_GEO_BF_4").IsChecked = false;
            Box("Offer_BK_BF").IsChecked = true;
            Assert.Contains(session.Choice.Selections, s => s.SubjectId == "BK");
            Assert.True(Has("Offer_BK_BF"));
            Assert.False(Has("Sem_BK_BF_1"));
            Capture(window, "student-year-pairs");
            Box("Sem_BK_BF_1_2").IsChecked = false;
            Assert.Equal(new[] { 3, 4 }, session.Choice.Selections.Single(s => s.SubjectId == "BK").Semesters);
            Box("Sem_BK_BF_1_2").IsChecked = true;
            var save = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "SaveButton");
            save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (var i = 0; i < 200 && session.IsBusy; i++) await Task.Delay(10);
            Assert.False(session.IsBusy);
            Assert.False(session.IsDirty);
            Assert.True(File.Exists(path));
            var second = new StudentSession(TestData.WorkflowCatalog, "demo-001", new JsonChoiceStore(path));
            await second.LoadAsync();
            Assert.Equal(session.Choice.Selections.Length, second.Choice.Selections.Length);
            Assert.Equal(new[] { "D", "M" }, second.Choice.PlannedOralSubjects);
            Assert.Equal(ReviewStatus.NeedsReview, second.Validation.Status);
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("nicht eingereicht") == true);
        }
        finally { window.Close(); if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [AvaloniaFact]
    public async Task CompletedChoicePromotesBasicToLfThroughVisibleControls()
    {
        var session = new StudentSession(TestData.WorkflowCatalog, "demo-001", new UiMemoryStore());
        var window = new MainWindow(session, "demo.json", "demo-account");
        try
        {
            window.Show();
            ToggleButton Box(string name) => window.GetVisualDescendants().OfType<ToggleButton>().Single(b => b.Name == name);
            Button Button(string name) => window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name);
            void Click(string name) => Button(name).RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            foreach (var subject in new[] { "D", "M", "W" }) Box("Offer_" + subject + "_LF").IsChecked = true;
            Click("NextStep");
            Box("Oral_E").IsChecked = true; Box("Oral_BIO").IsChecked = true;
            Click("NextStep");
            Box("Option_BK_BF").IsChecked = true;
            Box("Option_ETH_BF").IsChecked = true;
            Box("Option_CH_BF").IsChecked = true;
            Click("NextStep"); Click("NextStep");
            Assert.Equal(5, session.Step);
            Click("Step_1");
            Assert.DoesNotContain(window.GetVisualDescendants().OfType<ToggleButton>(), b => b.Name == "Offer_E_BF");
            // An LF change after the later steps shows its effects first; cancel keeps everything as it was.
            Window Preview() => window.OwnedWindows.Single(w => w.Name == "ChangePreview");
            string PreviewText() => string.Join("|", Preview().GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text));
            void Answer(string name) { Preview().GetLogicalDescendants().OfType<Button>().Single(b => b.Name == name).RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent)); Avalonia.Threading.Dispatcher.UIThread.RunJobs(); }
            var before = session.Choice;
            Box("Offer_W_LF").IsChecked = false;
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.Contains("Du wählst W als Leistungsfach ab.", PreviewText());
            Assert.Contains("W LF entfernt", PreviewText());
            Assert.Contains("Halbjahreskurse:", PreviewText());
            Answer("PreviewCancel");
            Assert.Empty(window.OwnedWindows);
            Assert.Same(before, session.Choice);
            Assert.True(Box("Offer_W_LF").IsChecked);
            Box("Offer_W_LF").IsChecked = false;
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Answer("PreviewApply");
            Assert.DoesNotContain(session.Choice.Selections, s => s.OfferId == "W-LF");
            Box("Offer_E_LF").IsChecked = true;
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.Contains("E BF entfernt", PreviewText());
            Assert.Contains("E LF hinzugefügt (HJ 1–4)", PreviewText());
            Answer("PreviewApply");
            Assert.True(Button("NextStep").IsEnabled);
            Assert.Equal("E-LF", Assert.Single(session.Choice.Selections.Where(s => s.SubjectId == "E")).OfferId);
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("Basisfachbelegung wurde automatisch entfernt") == true);
            Capture(window, "student-lf-change");
            Click("NextStep");
            Assert.False(Button("NextStep").IsEnabled);
            Box("Oral_G").IsChecked = true;
            Click("NextStep");
            Assert.Equal(new[] { 1, 2 }, session.Choice.Selections.Single(s => s.SubjectId == "GK").Semesters);
            Assert.Equal(new[] { 3, 4 }, session.Choice.Selections.Single(s => s.SubjectId == "GEO").Semesters);
            Click("NextStep"); Click("NextStep");
            Assert.Equal(5, session.Step);
            Assert.DoesNotContain(session.Validation.Messages, m => m.Rule.Id is "SUBJECT-DUPLICATE" or "AGVO-SEMESTERS");
        }
        finally { await session.SaveAsync(); window.Close(); }
    }

    private static void Capture(MainWindow window, string name)
    {
        if (Environment.GetEnvironmentVariable("GSM_UI_SCREENSHOTS") is not { Length: > 0 } directory) return;
        Directory.CreateDirectory(directory);
        window.UpdateLayout(); AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        using var bitmap = window.CaptureRenderedFrame();
        Assert.NotNull(bitmap); bitmap.Save(Path.Combine(directory, name + ".png"));
    }

    [AvaloniaFact]
    public void RestrictedOfferIsHiddenAndReasonAvailable()
    {
        var offer = TestData.Offer("D-LF", type: CourseType.Lf) with { Variant = CourseVariant.Bilingual, Requirements = [Requirement.ContinuousBilingual] };
        var window = new MainWindow(new StudentSession(TestData.Catalog with { Offers = [offer] }, "demo-001", new EmptyStore()), "demo.json", "demo-account");
        try
        {
            window.Show();
            // Restricted offers are not shown as options, but their reason stays reachable in a collapsed list.
            Assert.DoesNotContain(window.GetVisualDescendants().OfType<CheckBox>(), b => b.Name == "Offer_D_LF");
            var restricted = window.GetVisualDescendants().OfType<Expander>().Single(e => e.Name is not ("Prerequisites" or "Glossary"));
            Assert.Contains(restricted.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text?.Contains("Persönliche Voraussetzung ungeprüft") == true);
            // Compact footer information stays available, read-only and initially collapsed.
            var prerequisites = window.GetVisualDescendants().OfType<Expander>().Single(e => e.Name == "Prerequisites");
            Assert.False(prerequisites.IsExpanded);
            Assert.Contains("ungeprüft", Assert.IsType<TextBlock>(prerequisites.Header).Text);
            prerequisites.IsExpanded = true;
            var texts = prerequisites.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToArray();
            Assert.Contains(texts, t => t?.Contains("Durchgängig bilingualer Bildungsgang: ungeprüft") == true);
            Assert.Contains(texts, t => t?.Contains("Religion/Ethik in Klasse 10") == true);
            Assert.DoesNotContain(prerequisites.GetLogicalDescendants().OfType<Control>(), c => c is ToggleButton or TextBox);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void TestversionStartsAtStepZeroAndConfiguresPrerequisitesInUi()
    {
        var catalog = JsonDocuments.ReadCatalog(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "samples", "fachangebot-demo.json")));
        var session = new StudentSession(catalog, "demo-testversion", new UiMemoryStore(), allowSelfServicePrerequisites: true);
        var window = new MainWindow(session, "browser://test", "test");
        try
        {
            window.Show();
            ToggleButton Box(string name) => window.GetVisualDescendants().OfType<ToggleButton>().Single(b => b.Name == name);
            Button Btn(string name) => window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name);
            bool Has(string name) => window.GetVisualDescendants().OfType<Control>().Any(c => c.Name == name);

            Assert.Equal(0, session.Step);
            Assert.True(Has("Step_0"));
            Assert.False(Btn("PreviousStep").IsEnabled);
            Assert.True(Btn("NextStep").IsEnabled);

            Box("Prereq_Lang_L").IsChecked = true;
            Box("Prereq_Italian").IsChecked = true;
            Box("Prereq_Imp").IsChecked = true;
            Box("Prereq_Bili").IsChecked = true;
            Box("Prereq_Rel_KR").IsChecked = true;
            Box("Prereq_Sport_12").IsChecked = true;

            Assert.Equal(new[] { "E", "L", "I" }, session.Profile.Prerequisites.ContinuedLanguages);
            Assert.Equal(Knowledge.Yes, session.Profile.Prerequisites.ItalianProfile);
            Assert.Equal(Knowledge.Yes, session.Profile.Prerequisites.InformaticsImp);
            Assert.Equal(Knowledge.Yes, session.Profile.Prerequisites.ContinuousBilingual);
            Assert.Equal("KR", session.Profile.Prerequisites.ReligionEthicsGrade10);
            Assert.Equal(new[] { 1, 2 }, session.Profile.Prerequisites.SportExemptSemesters);

            var prerequisites = window.GetVisualDescendants().OfType<Expander>().Single(e => e.Name == "Prerequisites");
            prerequisites.IsExpanded = true;
            var footerTexts = prerequisites.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToArray();
            Assert.Contains(footerTexts, t => t.Contains("Katholische Religion"));
            Assert.Contains(footerTexts, t => t.Contains("Durchgängig bilingualer Bildungsgang: ja"));
            Assert.Contains(footerTexts, t => t.Contains("Sportbefreiung: HJ 1, 2"));

            Btn("NextStep").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(1, session.Step);
            Assert.True(Btn("PreviousStep").IsEnabled);
            Assert.True(Has("Offer_BIO_LF_BILI"));
            Assert.False(Has("Offer_F_LF"));
            Assert.False(Has("Offer_SP_LF"));

            foreach (var s in new[] { "D", "M", "E" }) Box("Offer_" + s + "_LF").IsChecked = true;
            Btn("NextStep").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(2, session.Step);
            Assert.True(Has("Oral_KR"));
            Assert.False(Has("Oral_ER"));
            Assert.False(Has("Oral_SP"));

            Box("Oral_BIO").IsChecked = true;
            Box("Oral_G").IsChecked = true;
            Btn("NextStep").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(3, session.Step);
            var relTask = session.Tasks.Single(t => t.Id == "PLAN-AREA-RELIGION");
            Assert.Contains("KR-BF", relTask.OptionOfferIds);
            Assert.DoesNotContain("ER-BF", relTask.OptionOfferIds);
            var breadthTask = session.Tasks.Single(t => t.Id == "PLAN-AREA-BREADTH");
            Assert.Contains("INF-BF", breadthTask.OptionOfferIds);
            Assert.DoesNotContain("F-BF", breadthTask.OptionOfferIds);

            Btn("Step_0").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(0, session.Step);
            Assert.Equal(3, session.Choice.Selections.Count(s => s.Type == CourseType.Lf));
        }
        finally { session.SaveAsync().GetAwaiter().GetResult(); window.Close(); }
    }

    [AvaloniaFact]
    public void UsabilityFeedbackBlockerHintAndTodoJumpWork()
    {
        var session = new StudentSession(TestData.WorkflowCatalog, "demo-001", new UiMemoryStore());
        var window = new MainWindow(session, "demo.json", "demo-account");
        try
        {
            window.Show();
            window.UpdateLayout();
            T Vis<T>(string name) where T : Control => window.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
            void Click(string name)
            {
                Vis<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.UpdateLayout();
            }

            Assert.Equal(1, session.Step);
            var blocker = Vis<TextBlock>("StepBlockerHint");
            Assert.True(blocker.IsVisible);
            Assert.False(string.IsNullOrWhiteSpace(blocker.Text));
            Assert.DoesNotContain("PLAN-LF:", blocker.Text);
            Assert.False(Vis<Button>("NextStep").IsEnabled);
            Assert.DoesNotContain(window.GetVisualDescendants().OfType<TextBlock>(),
                t => t.Text?.Contains("bisheriges Basisfach als Leistungsfach") == true);

            foreach (var s in new[] { "D", "M", "E" }) Vis<CheckBox>("Offer_" + s + "_LF").IsChecked = true;
            window.UpdateLayout();
            Assert.False(Vis<TextBlock>("StepBlockerHint").IsVisible);
            Click("NextStep");

            Vis<CheckBox>("Oral_BIO").IsChecked = true;
            Vis<CheckBox>("Oral_G").IsChecked = true;
            Click("NextStep"); // Step 3 (Pflichtbereiche)
            Click("NextStep"); // Step 4 (Weitere Kurse, open tasks allowed with "Später entscheiden, weiter")
            Click("NextStep"); // Step 5 (Überblick)
            Assert.Equal(5, session.Step);

            var jumpToThree = window.GetVisualDescendants().OfType<Button>()
                .First(b => b.Name is not null && b.Name.StartsWith("TodoJump_", StringComparison.Ordinal) && b.Name.EndsWith("_3", StringComparison.Ordinal));
            jumpToThree.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            Assert.Equal(3, session.Step);

            Click("Step_1");
            Assert.Equal(1, session.Step);
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(),
                t => t.Text?.Contains("bisheriges Basisfach als Leistungsfach") == true);
        }
        finally { session.SaveAsync().GetAwaiter().GetResult(); window.Close(); }

        var failingSession = new StudentSession(TestData.WorkflowCatalog, "demo-001", new FailingLoadStore());
        var failWindow = new MainWindow(failingSession, "demo.json", "demo-account");
        try
        {
            failWindow.Show();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            failWindow.UpdateLayout();
            var errorNotice = failWindow.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "ErrorNotice");
            Assert.True(errorNotice.IsVisible);
            failWindow.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "DismissError")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            failWindow.UpdateLayout();
            Assert.False(errorNotice.IsVisible);
        }
        finally { failWindow.Close(); }
    }

    private sealed class FailingLoadStore : IChoiceStore
    {
        public Task<StoredChoice?> LoadAsync(CancellationToken cancellationToken = default) =>
            Task.FromException<StoredChoice?>(new IOException("Synthetischer Lesefehler"));
        public Task<StoredChoice> SaveAsync(CourseChoice choice, string? expectedToken, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
    private sealed class UiMemoryStore : IChoiceStore
    {
        private StoredChoice? value;
        public Task<StoredChoice?> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(value);
        public Task<StoredChoice> SaveAsync(CourseChoice choice, string? expectedToken, CancellationToken cancellationToken = default)
        {
            value = new(choice, "synthetic-token");
            return Task.FromResult(value);
        }
    }
    private sealed class EmptyStore : IChoiceStore
    {
        public Task<StoredChoice?> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult<StoredChoice?>(null);
        public Task<StoredChoice> SaveAsync(CourseChoice choice, string? expectedToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
