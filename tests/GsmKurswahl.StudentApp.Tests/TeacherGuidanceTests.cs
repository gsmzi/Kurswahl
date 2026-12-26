using System.Reflection;
using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using GsmKurswahl.AdministrationStorage;
using GsmKurswahl.Domain;
using GsmKurswahl.Storage;
using GsmKurswahl.TeacherApp;
using GsmKurswahl.Tests;

namespace GsmKurswahl.StudentApp.Tests;

// Nutzerauftrag 22.12.2026: the workflow explains itself inside the teacher program. Synthetic persons only.
public sealed class TeacherGuidanceTests
{
    private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;

    private sealed class Setup : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "gsm-guide-" + Guid.NewGuid());
        public TeacherWindow Window { get; }
        public Setup(DateOnly? deadline)
        {
            var workspace = new TeacherWorkspace(Root); workspace.Create(TestData.Catalog, "demo-beratung");
            workspace.Update(workspace.Active! with { Step = YearSetupStep.Complete, SubmissionDeadline = deadline, Catalog = workspace.Active!.Catalog with { SubmissionDeadline = deadline } });
            using (var db = workspace.OpenActive())
                foreach (var (id, name) in new[] { ("demo-001", "Demo Eins"), ("demo-002", "Demo Zwei") })
                {
                    Directory.CreateDirectory(Home(id));
                    var record = new StudentRecord(SchemaVersions.StudentRecord, new(Guid.NewGuid(), id, name, "10a", 2029, DepartureStatus.Active, PriorEducation.Unknown), "DEMO\\" + id, Home(id), true, 1, "demo-beratung", DateTimeOffset.UtcNow, null);
                    db.SaveStudent(record, null);
                    var service = new ProfileDistribution(db);
                    Assert.Equal("verteilt", service.Distribute(record, service.Issue(record), workspace.Active!.Catalog).Status);
                }
            File.WriteAllBytes(Path.Combine(StudentFolderLayout.Data(Home("demo-001")), "aktuell.json"), JsonDocuments.WriteChoice(TestData.Choice));
            Window = new TeacherWindow(Root) { Width = 1400, Height = 900 };
            Window.Show(); Window.UpdateLayout();
        }
        public string Home(string id) => Path.Combine(Root, "homes", "10a", id);
        public IEnumerable<T> All<T>() where T : Control => Window.GetLogicalDescendants().OfType<T>().Distinct();
        public T Named<T>(string name) where T : Control => All<T>().Single(c => c.Name == name);
        public void Page(string page) { typeof(TeacherWindow).GetMethod("ShowPage", Hidden)!.Invoke(Window, [page]); Window.UpdateLayout(); }
        public async Task Click(string name)
        {
            Named<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Settle();
        }
        public async Task Collect() { await (Task)typeof(TeacherWindow).GetMethod("CollectAutomatically", Hidden)!.Invoke(Window, null)!; await Settle(); }
        private async Task Settle()
        {
            for (var i = 0; i < 300; i++)
            {
                await Task.Delay(10); Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                if (i > 5 && !(bool)typeof(TeacherWindow).GetField("collecting", Hidden)!.GetValue(Window)! && Named<Button>("FinalCollection").IsEffectivelyEnabled) break;
            }
            Window.UpdateLayout();
        }
        public StudentRecord[] Distributable() => (StudentRecord[])typeof(TeacherWindow).GetMethod("DistributableStudents", Hidden)!.Invoke(Window, null)!;
        public void Dispose() { Window.Close(); Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(Root, true); }
    }

    [AvaloniaFact]
    public async Task FinalCollectionLeavesUnfinishedAndMissingChoicesUntilExplicitlyIncluded()
    {
        using var s = new Setup(DateOnly.FromDateTime(DateTime.Today).AddDays(-1));
        s.Page("collection"); await s.Collect();
        // demo-001 saved a single course: started, but not finished.
        Assert.StartsWith("1 von 2 Kurswahlen eingelesen · 1 fehlen · 1 noch nicht fertig", s.Named<TextBlock>("CollectionProgressSummary").Text);
        var state = ((TextBlock)s.Named<Border>("FinalCollectionState").Child!).Text;
        Assert.Contains("Demo Zwei (10a)", state); Assert.Contains("mit der Wahl noch nicht fertig: Demo Eins (10a)", state);
        var include = s.Named<CheckBox>("FinalCollectionIncludeMissing");
        Assert.True(include.IsVisible); Assert.NotEqual(true, include.IsChecked);
        var unfinished = s.Named<CheckBox>("FinalCollectionIncludeUnfinished");
        Assert.True(unfinished.IsVisible); Assert.NotEqual(true, unfinished.IsChecked);

        s.Named<CheckBox>("FinalCollectionConfirm").IsChecked = true;
        await s.Click("FinalCollection");
        Assert.True(File.Exists(Path.Combine(StudentFolderLayout.Data(s.Home("demo-001")), "aktuell.json"))); // the pupil can still finish it
        s.Named<CheckBox>("FinalCollectionConfirm").IsChecked = true; s.Named<CheckBox>("FinalCollectionIncludeUnfinished").IsChecked = true;
        await s.Click("FinalCollection");
        Assert.False(Directory.Exists(StudentFolderLayout.Root(s.Home("demo-001"))));
        Assert.True(File.Exists(Path.Combine(StudentFolderLayout.Data(s.Home("demo-002")), "profil.json")));
        Assert.StartsWith("1 von 1 Schülerordnern geräumt. 1 Person kann noch wählen", s.Named<TextBlock>("FinalCollectionSummary").Text);
        // As long as somebody can still choose, the result does not send the advisers on to step 5 (the overview neither).
        Assert.Contains("noch einmal abschließend einsammeln", s.Named<TextBlock>("FinalCollectionNext").Text);
        // A later delivery (longer deadline) must not refill the cleared folder without its choice.
        Assert.Equal("demo-002", Assert.Single(s.Distributable()).Student.ExternalStudentId);

        s.Named<CheckBox>("FinalCollectionConfirm").IsChecked = true; s.Named<CheckBox>("FinalCollectionIncludeMissing").IsChecked = true;
        await s.Click("FinalCollection");
        Assert.False(Directory.Exists(StudentFolderLayout.Root(s.Home("demo-002"))));
        Assert.Contains("Schritt 5", s.Named<TextBlock>("FinalCollectionNext").Text);
        Assert.Empty(s.Distributable());
    }

    [AvaloniaFact]
    public async Task DeadlineStaysEditableAfterTheFirstChoiceAndOffersRedistribution()
    {
        using var s = new Setup(DateOnly.FromDateTime(DateTime.Today).AddDays(-1));
        s.Page("collection"); await s.Collect(); s.Page("collection");
        Assert.Contains("vorbei", s.Named<TextBlock>("CollectionDeadlineHint").Text);
        Assert.False(s.Named<Button>("CollectionDeadlineRedistribute").IsVisible);
        var extended = DateTime.Today.AddDays(7);
        s.Named<CalendarDatePicker>("CollectionDeadline").SelectedDate = extended;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs(); s.Window.UpdateLayout(); // the picker reports its date through the dispatcher
        Assert.True(s.Named<Button>("CollectionDeadlineRedistribute").IsVisible);
        var active = new TeacherWorkspace(s.Root).Active!;
        Assert.Equal(DateOnly.FromDateTime(extended), active.SubmissionDeadline);
        Assert.Equal(DateOnly.FromDateTime(extended), active.Catalog.SubmissionDeadline);
        var store = (IAdministrationStore)typeof(TeacherWindow).GetField("store", Hidden)!.GetValue(s.Window)!;
        Assert.Single(store.History("demo-001"));
    }

    [AvaloniaFact]
    public async Task OfferPageKeepsItsPromiseThatTheDeadlineStaysEditable()
    {
        using var s = new Setup(null);
        s.Page("collection"); await s.Collect();
        s.Window.JumpToWorkflowStep(0); s.Window.UpdateLayout();
        Assert.True(s.Named<CalendarDatePicker>("CatalogDeadline").IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public void OpeningTheYearThinsOldAutomaticBackupsAndSettingsExplainTheRule()
    {
        using var s = new Setup(null);
        var workspace = new TeacherWorkspace(s.Root);
        Directory.CreateDirectory(TransferBackups.DirectoryOf(s.Root));
        var old = new DateTime(DateTime.Today.Year - 1, 5, 20);
        var keep = TransferBackups.NewPath(s.Root, 2029, old); var drop = TransferBackups.NewPath(s.Root, 2029, old.AddDays(-3));
        var store = (SqliteAdministrationStore)typeof(TeacherWindow).GetField("store", Hidden)!.GetValue(s.Window)!;
        WorkspaceTransfer.Export(workspace.Active!, store, keep); File.Copy(keep, drop);
        File.Delete(TransferBackups.Find(s.Root).Single(b => b.Daily).Path); // the first opening of a new day
        typeof(TeacherWindow).GetMethod("OpenActiveYear", Hidden)!.Invoke(s.Window, null); s.Window.UpdateLayout();
        Assert.True(File.Exists(keep)); Assert.False(File.Exists(drop));
        Assert.Contains(s.All<TextBlock>(), t => t.Text?.Contains("Eine ältere automatische Sicherung wurde entfernt") == true);
        typeof(TeacherWindow).GetMethod("ShowSettings", Hidden)!.Invoke(s.Window, null); s.Window.UpdateLayout();
        Assert.StartsWith("Automatische Sicherungen: 2 · zusammen 0,1 MB.", s.Named<TextBlock>("BackupSummary").Text); // plus the one of today
    }

    [AvaloniaFact]
    public async Task OpeningTheYearSavesItOncePerDayAndAnEarlierStateCanBeBroughtBack()
    {
        using var s = new Setup(null);
        AutomaticBackup[] Daily() => [.. TransferBackups.Find(s.Root).Where(b => b.Daily)];
        SqliteAdministrationStore Store() => (SqliteAdministrationStore)typeof(TeacherWindow).GetField("store", Hidden)!.GetValue(s.Window)!;
        var today = Assert.Single(Daily()); Assert.Contains(s.All<TextBlock>(), t => t.Text?.Contains("Die Sicherung von heute ist angelegt.") == true);
        s.Page("collection"); await s.Collect(); Assert.Single(Store().History("demo-001"));
        typeof(TeacherWindow).GetMethod("OpenActiveYear", Hidden)!.Invoke(s.Window, null); s.Window.UpdateLayout(); Assert.Single(Daily());
        typeof(TeacherWindow).GetMethod("ShowSettings", Hidden)!.Invoke(s.Window, null); s.Window.UpdateLayout();
        s.Named<Expander>("BackupHistory").GetLogicalDescendants().OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); s.Window.UpdateLayout();
        Assert.Contains(s.All<Border>(), b => b.Name == "TransferLossWarning"); // the choice came in after the backup
        s.Named<CheckBox>("TransferReplaceAnyway").IsChecked = true; await Press(s.Window, "Diesen Stand zurückholen");
        Assert.Empty(Store().History("demo-001")); Assert.Contains(s.All<TextBlock>(), t => t.Text?.StartsWith("Sicherung vom ") == true && t.Text.Contains("(0 Kurswahlen)"));
        Assert.Equal([false, true], TransferBackups.Find(s.Root).Select(b => b.Daily).Order()); // the replaced state is a backup now, too
        Assert.True(File.Exists(today.Path));
        // Left open over night: the timer writes the backup of the new day.
        void Tick(bool due) { if (due) typeof(TeacherWindow).GetField("nextBackupCheck", Hidden)!.SetValue(s.Window, default(DateTime)); typeof(TeacherWindow).GetMethod("CheckBackupWhileOpen", Hidden)!.Invoke(s.Window, null); }
        File.Delete(today.Path); Tick(false); Assert.Empty(Daily()); Tick(true); Assert.Single(Daily());
    }

    [AvaloniaFact]
    public void FirstDayIsBackedUpEvenIfTheListIsImportedAndTheProgramClosedAtOnce()
    {
        var root = Path.Combine(Path.GetTempPath(), "gsm-firstday-" + Guid.NewGuid()); new TeacherWorkspace(root).Create(TestData.Catalog, "demo-beratung");
        AutomaticBackup[] Daily() => [.. TransferBackups.Find(root).Where(b => b.Daily)];
        void Import(TeacherWindow w, string id) => OpenStore(w).SaveStudent(new(SchemaVersions.StudentRecord, new(Guid.NewGuid(), id, "Demo Eins", "10a", 2029, DepartureStatus.Active, PriorEducation.Unknown), "", "", false, 1, "demo-beratung", DateTimeOffset.UtcNow, null), null);
        try
        {
            var window = new TeacherWindow(root); window.Show(); window.UpdateLayout(); void Tick() => typeof(TeacherWindow).GetMethod("CheckBackupWhileOpen", Hidden)!.Invoke(window, null);
            Tick(); Assert.Empty(Daily()); // nobody there yet
            Import(window, "demo-001"); Tick(); Assert.Single(Daily()); window.Close(); Assert.Single(Daily());
            // Closed before the next tick.
            File.Delete(Daily()[0].Path); window = new TeacherWindow(root); window.Show(); File.Delete(Daily()[0].Path); window.Close(); Assert.Single(Daily());
            Assert.Single(TransferBackups.Find(root)); Assert.Equal(1, WorkspaceTransfer.Inspect(Daily()[0].Path) is null ? 0 : 1);
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(root, true); }
    }

    private static async Task Press(TeacherWindow window, string label)
    {
        window.GetLogicalDescendants().OfType<Button>().First(b => b.Content?.ToString() == label).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(50); Avalonia.Threading.Dispatcher.UIThread.RunJobs(); window.UpdateLayout();
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LostStockOffersTheLastBackupInPlainWords(bool damaged)
    {
        using var s = new Setup(null); s.Window.Close(); var database = new TeacherWorkspace(s.Root).Active!.DatabasePath;
        if (damaged) File.WriteAllText(database, "synthetische kaputte Datei"); else File.Delete(database);
        var window = new TeacherWindow(s.Root); window.Show(); window.UpdateLayout();
        string[] Texts() => [.. window.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")];
        Assert.Contains(Texts(), t => t.StartsWith(damaged ? "Die Datei mit dem Lehrerbestand ist beschädigt" : "Die Datei mit dem Lehrerbestand fehlt"));
        await Press(window, "Letzte Sicherung prüfen und öffnen"); await Press(window, "Abbrechen"); // back to the offer, not to an empty page
        await Press(window, "Letzte Sicherung prüfen und öffnen"); await Press(window, "Diesen Stand zurückholen");
        using (var store = OpenStore(window)) Assert.Equal(2, store.Students().Length);
        Assert.Equal(damaged ? 1 : 0, Directory.GetFiles(TransferBackups.DirectoryOf(s.Root), "*-beschaedigt-*.db").Length); window.Close();
    }
    private static SqliteAdministrationStore OpenStore(TeacherWindow window) => (SqliteAdministrationStore)typeof(TeacherWindow).GetField("store", Hidden)!.GetValue(window)!;

    [AvaloniaFact]
    public void LostStockWithoutABackupAndStockInUseNeverOfferAReplacement()
    {
        using var s = new Setup(null);
        var second = new TeacherWindow(s.Root); second.Show(); second.UpdateLayout(); // the first window still holds the stock
        Assert.DoesNotContain(second.GetLogicalDescendants().OfType<Border>(), b => b.Name == "RestoreCard"); second.Close();
        s.Window.Close(); Directory.Delete(TransferBackups.DirectoryOf(s.Root), true); File.Delete(new TeacherWorkspace(s.Root).Active!.DatabasePath);
        var window = new TeacherWindow(s.Root); window.Show(); window.UpdateLayout();
        Assert.Contains(window.GetLogicalDescendants().OfType<Border>(), b => b.Name == "RestoreCard"); Assert.DoesNotContain(window.GetLogicalDescendants().OfType<Button>(), b => b.Name == "RestoreBackup"); window.Close();
    }

    [AvaloniaFact]
    public async Task FailedBackupStaysVisibleButTheYearOpens()
    {
        using var s = new Setup(null); s.Window.Close(); var folder = TransferBackups.DirectoryOf(s.Root);
        Directory.Delete(folder, true); File.WriteAllText(folder, "Datei statt Ordner"); // writing a backup is impossible now
        var window = new TeacherWindow(s.Root); window.Show(); window.UpdateLayout();
        IEnumerable<Border> Problems() => window.GetLogicalDescendants().OfType<Border>().Where(b => b.Name == "BackupProblem");
        Assert.Single(Problems()); Assert.Contains(window.GetLogicalDescendants().OfType<Button>(), b => b.Classes.Contains("nav") && b.Content?.ToString() == "Kursplanung");
        File.Delete(folder); await Press(window, "Erneut sichern");
        Assert.Empty(Problems()); Assert.Single(TransferBackups.Find(s.Root)); window.Close();
    }

    [AvaloniaFact]
    public void LaterAreasAreAnnouncedDuringSetupAndOpenAfterwards()
    {
        string[] later = ["Übersicht", "Kurswahlen bearbeiten", "Kursplanung", "ASV-Abgleich"];
        using var s = new Setup(null);
        Button Area(string label) => s.All<Button>().Single(b => b.Classes.Contains("nav") && b.Content?.ToString() == label);
        var setStep = typeof(TeacherWindow).GetMethod("SetStep", Hidden)!;
        foreach (var step in new[] { YearSetupStep.Import, YearSetupStep.Mapping })
        {
            setStep.Invoke(s.Window, [step]); s.Window.UpdateLayout();
            // The two persons' choices can be entered already (pupils abroad choose by mail); the evaluation comes later.
            Assert.All(later, l => Assert.Equal(l == "Kurswahlen bearbeiten", Area(l).IsEffectivelyEnabled));
            Assert.True(Area("Zur Einrichtung").IsEffectivelyEnabled); Assert.True(Area("Einstellungen").IsEffectivelyEnabled);
            Assert.True(s.Named<TextBlock>("SetupNavigationHint").IsVisible);
        }
        // The hint names a button on this page: it has to be there whichever network is chosen.
        var defer = s.Named<Button>("DeferDelivery"); Assert.Contains(defer.Content!.ToString()!, s.Named<TextBlock>("SetupNavigationHint").Text);
        foreach (var network in new[] { "NetworkAdmin", "NetworkPupil" })
        {
            s.Named<RadioButton>(network).IsChecked = true; s.Window.UpdateLayout();
            Assert.True(defer.IsEffectivelyVisible);
        }
        defer.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); s.Window.UpdateLayout();
        Assert.All(later, l => Assert.True(Area(l).IsEffectivelyEnabled));
        Assert.False(s.Named<TextBlock>("SetupNavigationHint").IsVisible);
        Assert.DoesNotContain(s.All<Button>(), b => b.Content?.ToString() == "Zur Einrichtung");
    }

    // Continues the choice in the folder like the pupil program, or starts a new one.
    private static async Task Choose(string home, params string[] oral)
    {
        var path = Path.Combine(StudentFolderLayout.Data(home), "aktuell.json"); var store = new JsonChoiceStore(path); var before = await store.LoadAsync();
        await store.SaveAsync(before is null ? TestData.Choice : before.Choice with { Revision = before.Choice.Revision + 1, PlannedOralSubjects = [.. oral] }, before?.ContentToken);
    }

    [AvaloniaFact]
    public async Task ChoiceAfterANewDeliveryToAClearedPupilIsShownInsteadOfIgnored()
    {
        using var s = new Setup(DateOnly.FromDateTime(DateTime.Today).AddDays(-1));
        s.Page("collection"); await s.Collect(); s.Named<CheckBox>("FinalCollectionIncludeUnfinished").IsChecked = true; s.Named<CheckBox>("FinalCollectionConfirm").IsChecked = true; await s.Click("FinalCollection");
        var store = (SqliteAdministrationStore)typeof(TeacherWindow).GetField("store", Hidden)!.GetValue(s.Window)!;
        Assert.Contains("demo-001", store.CollectedStudentIds());
        var record = store.Students().Single(r => r.Student.ExternalStudentId == "demo-001"); var service = new ProfileDistribution(store);
        Assert.Equal("verteilt", service.Distribute(record, service.Issue(record), TestData.Catalog).Status);
        await Choose(record.HomeDirectory); await s.Collect();
        Assert.True(s.Named<Border>("CollectionConflictSection").IsVisible); Assert.Single(store.History("demo-001"));
    }

    [AvaloniaFact]
    public async Task ChoiceLeftInAClearedFolderNeedsADecision()
    {
        using var s = new Setup(DateOnly.FromDateTime(DateTime.Today).AddDays(-1));
        s.Page("collection"); await s.Collect();
        var store = (SqliteAdministrationStore)typeof(TeacherWindow).GetField("store", Hidden)!.GetValue(s.Window)!;
        // The pupil saved between archiving and removal: the changed file stayed in the folder.
        store.ArchiveCollectedFiles([new(1, Guid.NewGuid(), "demo-001", DateTimeOffset.UtcNow, "demo-beratung", "aktuell.json", StudentFolderCleanup.Token([1]), [1])]);
        await Choose(s.Home("demo-001"), "D"); await s.Collect();
        Assert.True(s.Named<Border>("CollectionConflictSection").IsVisible); Assert.Single(store.History("demo-001"));
    }

    [AvaloniaFact]
    public async Task OlderTransferFileIsNotTakenOverWithoutAnExplicitDecision()
    {
        using var s = new Setup(null); var file = Path.Combine(s.Root, "alt.gsm-transfer");
        SqliteAdministrationStore Store() => (SqliteAdministrationStore)typeof(TeacherWindow).GetField("store", Hidden)!.GetValue(s.Window)!;
        WorkspaceTransfer.Export(new TeacherWorkspace(s.Root).Active!, Store(), file);
        void Preview() { typeof(TeacherWindow).GetMethod("ShowTransferPreview", Hidden)!.Invoke(s.Window, [file, null]); s.Window.UpdateLayout(); }
        async Task TakeOver() { s.All<Button>().Single(b => b.Content?.ToString() == "Transportstand übernehmen und öffnen").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(50); Avalonia.Threading.Dispatcher.UIThread.RunJobs(); s.Window.UpdateLayout(); }
        Preview(); Assert.DoesNotContain(s.All<Border>(), b => b.Name == "TransferLossWarning");
        s.Page("collection"); await s.Collect(); Assert.Single(Store().History("demo-001"));
        Preview(); Assert.Contains(s.All<Border>(), b => b.Name == "TransferLossWarning");
        await TakeOver(); Assert.Single(Store().History("demo-001"));
        s.Named<CheckBox>("TransferReplaceAnyway").IsChecked = true; await TakeOver();
        Assert.Single(TransferBackups.Find(s.Root), b => !b.Daily);
    }

    [AvaloniaFact]
    public void MissingIndexNeverLooksLikeAnEmptyStart()
    {
        using var s = new Setup(null); s.Window.Close();
        File.Move(Path.Combine(s.Root, "workspace.json"), Path.Combine(s.Root, "workspace.json.bak"), true);
        var window = new TeacherWindow(s.Root); window.Show(); window.UpdateLayout();
        IEnumerable<Button> Buttons() => window.GetLogicalDescendants().OfType<Button>();
        Assert.DoesNotContain(Buttons(), b => b.Name == "CreateYear");
        Buttons().Single(b => b.Name == "RestoreIndex").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); window.UpdateLayout();
        Assert.Contains(Buttons(), b => b.Classes.Contains("nav") && b.Content?.ToString() == "Kursplanung"); window.Close();
    }

    [AvaloniaFact]
    public void PupilLeafletWithDemoCatalogAndLongPathStaysOnOnePage()
    {
        var catalog = JsonDocuments.ReadCatalog(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "samples", "fachangebot-demo.json")));
        var pdf = GsmKurswahl.ImportExport.PupilLeaflet.Render(new(2029, "Alle Klassen (M:) → Allgemein → Klassenverzeichnisse → Schuljahr", new DateOnly(2027, 3, 19),
            [.. GsmKurswahl.Application.PupilGuide.Glossary(catalog).Select(e => (e.Term, e.Meaning))]));
        Assert.Single(Regex.Matches(System.Text.Encoding.Latin1.GetString(pdf), @"/Type\s*/Page[^s]"));
    }

    [AvaloniaFact]
    public void GuideNamesOnlyAreasThatExistInTheProgram()
    {
        using var s = new Setup(null);
        var seen = new HashSet<string>();
        void Remember()
        {
            s.Window.UpdateLayout();
            foreach (var t in s.All<TextBlock>()) seen.Add((t.Text ?? "").Trim());
            foreach (var b in s.All<Button>()) seen.Add((b.Content?.ToString() ?? "").Trim());
        }
        foreach (var label in new[] { "Übersicht", "Kurswahlen bearbeiten", "Kursplanung", "ASV-Abgleich", "Einstellungen" })
        {
            s.All<Button>().Single(b => b.Content?.ToString() == label).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Remember();
        }
        // Names outside this program: ASV reports, the unpacked starter and the pupils' folder.
        string[] external = ["GSM Export für Kurswahl", "zz Kursstufe Fächerwahl", "Lehrerprogramm starten.cmd", StudentFolderLayout.RootFolder];
        Assert.Equal(GsmKurswahl.Application.TeacherWorkflow.Steps, TeacherWindow.GuideSteps.Length);
        foreach (var name in TeacherWindow.GuideSteps.SelectMany(g => g.Actions.Add(g.Gist).Add(g.Done)).SelectMany(t => Regex.Matches(t, "„([^“]+)“").Select(m => m.Groups[1].Value)).Distinct().Except(external))
            Assert.Contains(name, seen);
        for (var i = 1; i <= TeacherWindow.GuideSteps.Length; i++) Assert.Contains(s.All<Expander>().Concat(OverviewSteps(s)), e => e.Name == "OverviewGuideStep" + i);
    }
    private static IEnumerable<Expander> OverviewSteps(Setup s)
    {
        s.All<Button>().Single(b => b.Content?.ToString() == "Übersicht").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); s.Window.UpdateLayout();
        return s.All<Expander>();
    }
}
