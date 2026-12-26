using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Headless;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using GsmKurswahl.TeacherApp;
using GsmKurswahl.ImportExport;
using GsmKurswahl.AdministrationStorage;
using GsmKurswahl.Domain;
using GsmKurswahl.Tests;
using Avalonia.Interactivity;

namespace GsmKurswahl.StudentApp.Tests;

public class TeacherWindowTests
{
    [AvaloniaTheory]
    [InlineData("ER", "KR", false)]
    [InlineData("KR", "ER", false)]
    [InlineData("ETH", "KR", false)]
    [InlineData(null, "KR", false)]
    [InlineData("ER", "KR", true)]
    public void GridMarksForbiddenReligionAndKeepsStoredEntriesForRemoval(string? grade10, string other, bool stored)
    {
        var root = Path.Combine(Path.GetTempPath(), "gsm-religion-editor-" + Guid.NewGuid());
        var catalog = TestData.WorkflowCatalog with
        {
            Subjects = [.. TestData.WorkflowCatalog.Subjects, new("ER", "Evangelische Religion"), new("KR", "Katholische Religion")],
            Offers = [.. TestData.WorkflowCatalog.Offers, TestData.Offer("ER-BF", "ER"), TestData.Offer("KR-BF", "KR")]
        };
        var workspace = new TeacherWorkspace(root); workspace.Create(catalog, "demo-beratung");
        workspace.Update(workspace.Active! with { Step = YearSetupStep.Complete });
        using (var db = workspace.OpenActive())
        {
            db.SaveStudent(new(SchemaVersions.StudentRecord, new(Guid.NewGuid(), "demo-001", "Demo Eins", "10a", 2029, DepartureStatus.Active,
                PriorEducation.Unknown with { ReligionEthicsGrade10 = grade10, ReligionEthicsPermission = Knowledge.Yes }), "", "10a/Eins.Demo", true, 1, "demo-beratung", DateTimeOffset.UtcNow, null), null);
            if (stored) new GsmKurswahl.Application.TeacherSession(db, catalog, "demo-beratung").Save(TestData.Choice with
            {
                Selections = [new(other + "-BF", other, CourseType.Bf, CourseVariant.Normal, [1])], PlannedOralSubjects = [other]
            }, null, RevisionSource.TeacherEdit, "Synthetischer Bestandsfall");
        }
        var window = new TeacherWindow(root);
        try
        {
            window.Show(); window.UpdateLayout();
            void Click(string label)
            {
                window.GetLogicalDescendants().OfType<Button>().Single(b => b.Content?.ToString() == label).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.UpdateLayout();
            }
            IEnumerable<T> All<T>() where T : Control => window.GetLogicalDescendants().OfType<T>().Distinct();
            void ClickNamed(string name) { All<Button>().Single(b => b.Name == name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); window.UpdateLayout(); }
            string? Offered(string id) => All<ComboBox>().Single(b => b.Name == "ChoiceAdd").ItemsSource!.Cast<object>().SingleOrDefault(o => o.GetType().GetProperty("Value")!.GetValue(o) as string == id)?.ToString();
            const string marked = "persönliche Voraussetzung fehlt";
            Click("Kurswahlen bearbeiten"); ClickNamed("ResultOpen_demo-001");
            Assert.DoesNotContain(marked, Offered("ETH-BF"));
            if (grade10 is "ER" or "KR") Assert.DoesNotContain(marked, Offered(grade10 + "-BF"));
            if (stored)
            {
                // A stored entry against the rule stays visible and is named as violation; it can only be taken out.
                Assert.True(All<CheckBox>().Single(b => b.Name == $"Choice_{other}_BF_1").IsChecked); Assert.Null(Offered(other + "-BF"));
                Assert.Contains(All<TextBlock>(), t => t.Text?.Contains("katholische Religion nicht wählbar") == true);
                ClickNamed($"ChoiceRemove_{other}_BF"); Assert.DoesNotContain(All<CheckBox>(), b => b.Name == $"Choice_{other}_BF_1");
            }
            if (grade10 is null or "ETH") Assert.DoesNotContain(marked, Offered(other + "-BF")); else Assert.Contains(marked, Offered(other + "-BF"));
        }
        finally { TestWindows.CloseDiscarding(window); if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [AvaloniaFact]
    public void ProgressShowsCurrentStepAndDoesNotMarkDeferredDeliveryComplete()
    {
        var root = Path.Combine(Path.GetTempPath(), "gsm-progress-" + Guid.NewGuid());
        var workspace = new TeacherWorkspace(root); workspace.Create(GsmKurswahl.Storage.JsonDocuments.ReadCatalog(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "samples", "fachangebot-demo.json"))), "demo-beratung");
        using (var db = workspace.OpenActive())
            db.SaveStudent(new(SchemaVersions.StudentRecord, new(Guid.NewGuid(), "demo-001", "Demo Muster", "10a", 2029, DepartureStatus.Active, PriorEducation.Unknown), "DEMO\\test1", "", false, 1, "demo-beratung", DateTimeOffset.UtcNow, null), null);
        var window = new TeacherWindow(root);
        void Click(string label)
        {
            window.GetLogicalDescendants().OfType<Button>().Single(b => b.Content?.ToString() == label).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
        }
        string? State(int step) => window.GetLogicalDescendants().OfType<TextBlock>().Single(t => t.Name == "WorkflowState" + step).Text;
        void Capture(string name)
        {
            if (Environment.GetEnvironmentVariable("GSM_UI_SCREENSHOTS") is not { Length: > 0 } directory) return;
            Directory.CreateDirectory(directory); window.UpdateLayout(); AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            using var bitmap = window.CaptureRenderedFrame(); Assert.NotNull(bitmap); bitmap.Save(Path.Combine(directory, name + ".png"));
        }
        void AssertLogoFits()
        {
            var logo = window.GetLogicalDescendants().OfType<Image>().Single(i => i.Name == "SchoolLogo");
            Assert.True(logo.IsVisible);
            Assert.True(logo.Bounds.Width > 100 && logo.Bounds.Height > 35);
            var origin = logo.TranslatePoint(default, window);
            Assert.NotNull(origin);
            Assert.True(origin.Value.X >= 0 && origin.Value.X + logo.Bounds.Width <= window.ClientSize.Width + 1);
        }
        try
        {
            window.Show(); window.UpdateLayout();
            AssertLogoFits();
            Assert.Equal("Aktueller Schritt", State(0)); Assert.Equal("Noch offen", State(2)); Capture("teacher-offer");
            Click("Fachangebot bestätigen · weiter zur Schülerliste");
            Assert.Equal("Erledigt", State(0)); Assert.Equal("Aktueller Schritt", State(1)); Capture("teacher-import");
            window.JumpToWorkflowStep(2); window.UpdateLayout();
            Assert.Equal("Erledigt", State(1)); Assert.Equal("Aktueller Schritt", State(2)); Capture("teacher-distribution");
            window.JumpToWorkflowStep(0); window.UpdateLayout();
            Assert.Equal("Aktueller Schritt", State(0));
            window.JumpToWorkflowStep(2); window.UpdateLayout();
            Assert.Equal("Aktueller Schritt", State(2));
            Click("Später verteilen · Übersicht öffnen");
            Assert.False(window.GetLogicalDescendants().OfType<StackPanel>().Single(p => p.Name == "WorkflowProgress").IsVisible); Capture("teacher-dashboard"); Click("Wahl organisieren"); Assert.Equal("Zustellungen offen", State(2));
            window.Width = 900; window.Height = 600; window.UpdateLayout(); Capture("teacher-compact");
            AssertLogoFits();
            var strip = window.GetLogicalDescendants().OfType<StackPanel>().Single(p => p.Name == "WorkflowProgress");
            var steps = strip.GetLogicalDescendants().OfType<Border>().Where(b => b.Name?.StartsWith("WorkflowStep") == true).ToArray();
            Assert.Equal(5, steps.Length);
            Assert.All(steps, step => Assert.InRange(step.Bounds.Width, 100, strip.Bounds.Width / 4));
            Click("Einstellungen"); Click("Hilfe"); Click("Übersicht");
            Assert.Equal("Zustellungen offen", State(2));
        }
        finally { window.Close(); Directory.Delete(root, true); }
    }
    [AvaloniaFact]
    public async Task AutomaticCollectionImportsOnceAndLeavesTeacherConflictsOpen()
    {
        var root = Path.Combine(Path.GetTempPath(), "gsm-auto-" + Guid.NewGuid());
        var home = Path.Combine(root, "homes", "10a", "Muster.Demo"); Directory.CreateDirectory(StudentFolderLayout.Data(home));
        var workspace = new TeacherWorkspace(root); workspace.Create(TestData.Catalog, "demo-beratung");
        workspace.Update(workspace.Active! with { Step = YearSetupStep.Complete });
        using (var db = workspace.OpenActive())
            db.SaveStudent(new(SchemaVersions.StudentRecord, new(Guid.NewGuid(), "demo-001", "Demo Muster", "10a", 2029, DepartureStatus.Active, PriorEducation.Unknown), "DEMO\\test1", home, true, 1, "demo-beratung", DateTimeOffset.UtcNow, null), null);
        var path = Path.Combine(StudentFolderLayout.Data(home), "aktuell.json");
        File.WriteAllBytes(path, GsmKurswahl.Storage.JsonDocuments.WriteChoice(TestData.Choice));
        var window = new TeacherWindow(root);
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        async Task Collect()
        {
            await (Task)typeof(TeacherWindow).GetMethod("CollectAutomatically", flags)!.Invoke(window, null)!;
            for (var i = 0; i < 200 && (bool)typeof(TeacherWindow).GetField("collecting", flags)!.GetValue(window)!; i++) await Task.Delay(10);
        }
        try
        {
            window.Show(); await Collect();
            var store = (IAdministrationStore)typeof(TeacherWindow).GetField("store", flags)!.GetValue(window)!;
            Assert.Single(store.History("demo-001"));
            await Collect(); Assert.Single(store.History("demo-001"));
            var session = new GsmKurswahl.Application.TeacherSession(store, TestData.Catalog, "demo-beratung");
            session.Save(TestData.Choice, store.History("demo-001").Last().Id, RevisionSource.TeacherEdit, "Synthetische Korrektur");
            File.WriteAllBytes(path, GsmKurswahl.Storage.JsonDocuments.WriteChoice(TestData.Choice with { Revision = TestData.Choice.Revision + 1 }));
            await Collect(); Assert.Equal(2, store.History("demo-001").Length);
            Assert.Equal(RevisionSource.TeacherEdit, store.History("demo-001").Last().Source);
            var pending = (System.Collections.Immutable.ImmutableArray<GsmKurswahl.Application.CollectionPreview>)typeof(TeacherWindow).GetField("collections", flags)!.GetValue(window)!;
            Assert.Single(pending); Assert.NotEmpty(pending[0].Conflict);
        }
        finally { window.Close(); Directory.Delete(root, true); }
    }
    [AvaloniaFact]
    public void SettingsHelpAndReturnCanBeVisitedRepeatedlyBeforeSetup()
    {
        var root = Path.Combine(Path.GetTempPath(), "gsm-nav-" + Guid.NewGuid());
        var window = new TeacherWindow(root);
        try
        {
            window.Show(); window.UpdateLayout();
            for (var i = 0; i < 3; i++)
                foreach (var label in new[] { "Einstellungen", "Hilfe", "Einstellungen", "Zur Einrichtung" })
                {
                    window.GetLogicalDescendants().OfType<Button>().Single(b => b.Content?.ToString() == label).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    window.UpdateLayout();
                }
            Assert.Contains(window.GetLogicalDescendants().OfType<Button>(), b => b.Name == "CreateYear");
            Assert.DoesNotContain(window.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text?.Contains("Vorgang nicht abgeschlossen") == true);
        }
        finally { window.Close(); if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
    [AvaloniaFact]
    public void ImportPreselectsAllValidRowsAndSavesThemInOneAction()
    {
        var root = Path.Combine(Path.GetTempPath(), "gsm-batch-" + Guid.NewGuid());
        var workspace = new TeacherWorkspace(root); workspace.Create(TestData.WorkflowCatalog, "demo-beratung");
        workspace.Update(workspace.Active! with { Step = YearSetupStep.Import });
        var window = new TeacherWindow(root);
        try
        {
            window.Show(); window.UpdateLayout();
            var table = StudentTableImport.Csv("studentId;firstName;lastName;class;year;username;imp\ndemo-001;Demo;Eins;10a;2029;DEMO\\test1;ja\ndemo-002;Demo;Zwei;10b;2029;DEMO\\test2;");
            var origin = new ImportOrigin("demo.csv", "synthetic-batch", "v1", DateTimeOffset.UtcNow, "demo-beratung");
            var rows = StudentTableImport.Preview(table, table.Headers.ToDictionary(h => h, h => h), origin, "demo-beratung");
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            typeof(TeacherWindow).GetField("importRows", flags)!.SetValue(window, rows);
            typeof(TeacherWindow).GetMethod("ShowImportPreview", flags)!.Invoke(window, null);
            window.UpdateLayout();
            Assert.Equal(2, window.GetLogicalDescendants().OfType<CheckBox>().Count(c => c.IsChecked == true));
            window.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "AcceptStudentBatch").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var store = (IAdministrationStore)typeof(TeacherWindow).GetField("store", flags)!.GetValue(window)!;
            Assert.Equal(2, store.Students().Length);
            Assert.Equal("10a/Eins.Demo", store.Students().Single(s => s.Student.ExternalStudentId == "demo-001").HomeDirectory);
        }
        finally { window.Close(); Directory.Delete(root, true); }
    }
    [AvaloniaFact]
    public void TeacherWindowStartsAndExposesAdministrativeWorkflow()
    {
        var root = Path.Combine(Path.GetTempPath(), "gsm-teacher-ui-" + Guid.NewGuid());
        var window = new TeacherWindow(root);
        try
        {
            window.Show(); window.UpdateLayout();
            Assert.Contains("Lehrerverwaltung", window.Title);
            Assert.Contains(window.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text == "Abiturjahrgang einrichten");
            window.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "CreateYear").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            Assert.Equal(YearSetupStep.Offer, new TeacherWorkspace(root).Active!.Step);
            // Nothing can be collected yet: neither the menu nor the tiles lead there.
            foreach (var later in new[] { "Übersicht", "Kurswahlen bearbeiten", "Kursplanung", "ASV-Abgleich" }) Assert.False(window.GetLogicalDescendants().OfType<Button>().Single(b => b.Classes.Contains("nav") && b.Content?.ToString() == later).IsEnabled);
            foreach (var tile in new[] { 3, 4 })
            {
                window.JumpToWorkflowStep(tile); window.UpdateLayout();
                Assert.Contains(window.GetLogicalDescendants().OfType<Button>(), b => b.Name == "ConfirmSetupOffer"); Assert.Contains(window.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text?.Contains("Dieser Schritt kommt später") == true);
            }
            window.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "ConfirmSetupOffer").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(YearSetupStep.Import, new TeacherWorkspace(root).Active!.Step);
        }
        finally { window.Close(); if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
    [AvaloniaFact]
    public void CompletedWorkspaceAutomaticallyShowsNextTaskAndPersistsOnRestart()
    {
        var root = Path.Combine(Path.GetTempPath(), "gsm-teacher-ui-" + Guid.NewGuid());
        var workspace = new TeacherWorkspace(root); workspace.Create(TestData.WorkflowCatalog, "demo-beratung");
        using (var store = workspace.OpenActive()) store.SaveStudent(new(SchemaVersions.StudentRecord, new(Guid.NewGuid(), "demo-001", "Demo Eins", "10-demo", 2029, DepartureStatus.Active, PriorEducation.Unknown), "DEMO\\test1", "", false, 1, "demo-beratung", DateTimeOffset.UtcNow, null), null);
        workspace.Update(workspace.Active! with { Step = YearSetupStep.Import });
        var setup = new TeacherWindow(root);
        try
        {
            setup.Show(); setup.UpdateLayout();
            void Click(string label) => setup.GetLogicalDescendants().OfType<Button>().Single(b => b.Content?.ToString() == label).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            setup.JumpToWorkflowStep(2); setup.UpdateLayout();
            Assert.Equal(YearSetupStep.Mapping, new TeacherWorkspace(root).Active!.Step);
            Click("Später verteilen · Übersicht öffnen");
            Assert.Equal(YearSetupStep.Complete, new TeacherWorkspace(root).Active!.Step);
        }
        finally { setup.Close(); }
        var window = new TeacherWindow(root);
        try
        {
            window.Show(); window.UpdateLayout();
            Assert.Contains(window.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text == "Ihr aktueller Jahrgang");
            Assert.Equal("Schülerdateien verteilen", window.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "NextTask").Content);
            Assert.DoesNotContain(window.GetLogicalDescendants().OfType<Button>(), b => b.Name == "CreateYear");
        }
        finally { window.Close(); Directory.Delete(root, true); }
    }
    [AvaloniaFact]
    public void ColumnPickerMapsSelectedHeadersAndClearsPreviousFile()
    {
        var picker = new ImportColumnPicker();
        var window = new Window { Content = picker };
        try
        {
            window.Show();
            picker.Load(new ImportTable(["studentId", "Personenbezeichnung", "Zusatzfeld", "IMP"], []));
            var boxes = picker.GetLogicalDescendants().OfType<ComboBox>().ToDictionary(b => b.Name!);
            Assert.Equal("studentId", picker.Read()["studentId"]);
            Assert.Equal("IMP", picker.Read()["imp"]);
            Assert.DoesNotContain("name", picker.Read().Keys);
            Assert.DoesNotContain("bridge", picker.Read().Keys);
            boxes["Column_name"].SelectedIndex = 2;
            boxes["Column_bridge"].SelectedIndex = 3;
            Assert.Equal("Personenbezeichnung", picker.Read()["name"]);
            Assert.Equal("Zusatzfeld", picker.Read()["bridge"]);
            Assert.NotNull(ToolTip.GetTip(boxes["Column_imp"]));
            picker.Load(new ImportTable(["ASV-ID", "Nachname", "Vornamen"], []));
            Assert.Equal("ASV-ID", picker.Read()["studentId"]);
            Assert.Equal("Nachname", picker.Read()["lastName"]);
            Assert.Equal("Vornamen", picker.Read()["firstName"]);
            picker.Load(new ImportTable(["Andere Spalte"], []));
            Assert.Empty(picker.Read());
            picker.Clear(); Assert.Empty(picker.Read());
        }
        finally { window.Close(); }
    }
    [AvaloniaFact]
    public void StudentDetailsAllowPrerequisiteEditingAndPreserveRelativeHomeDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "gsm-edit-student-" + Guid.NewGuid());
        var workspace = new TeacherWorkspace(root); workspace.Create(TestData.WorkflowCatalog, "demo-beratung");
        workspace.Update(workspace.Active! with { Step = YearSetupStep.Complete });
        using (var db = workspace.OpenActive())
            db.SaveStudent(new(SchemaVersions.StudentRecord, new(Guid.NewGuid(), "demo-001", "Demo Eins", "10a", 2029, DepartureStatus.Active, PriorEducation.Unknown), "DEMO\\test1", "10a/Eins.Demo", false, 1, "demo-beratung", DateTimeOffset.UtcNow, null), null);
        var window = new TeacherWindow(root);
        try
        {
            window.Show(); window.UpdateLayout();
            void Click(string label)
            {
                window.GetLogicalDescendants().OfType<Button>().Single(b => b.Content?.ToString() == label).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.UpdateLayout();
            }
            Click("Wahl organisieren"); Click("Schülerbestand");
            Click("Öffnen");
            var userBox = window.GetLogicalDescendants().OfType<TextBox>().Single(t => t.Name == "StudentUsername");
            userBox.Text = "DEMO\\test2";
            Click("Zuordnung speichern");
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var store = (IAdministrationStore)typeof(TeacherWindow).GetField("store", flags)!.GetValue(window)!;
            var afterMapping = store.Students().Single();
            Assert.Equal("10a/Eins.Demo", afterMapping.HomeDirectory);
            Assert.Equal("DEMO\\test2", afterMapping.WindowsUsername);
            var impBox = window.GetLogicalDescendants().OfType<ComboBox>().Single(c => c.Name == "PrereqImp");
            impBox.SelectedItem = Knowledge.Yes;
            var departureBox = window.GetLogicalDescendants().OfType<ComboBox>().Single(c => c.Name == "StudentDeparture");
            departureBox.SelectedItem = DepartureStatus.ExpectedDeparture;
            var sportBox = window.GetLogicalDescendants().OfType<TextBox>().Single(t => t.Name == "PrereqSportSemesters");
            sportBox.Text = "2,1";
            var langBox = window.GetLogicalDescendants().OfType<TextBox>().Single(t => t.Name == "PrereqLanguages");
            langBox.Text = "E, F";
            window.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "SavePrerequisites").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            var updated = store.Students().Single();
            Assert.Equal(3, updated.Version);
            Assert.Equal(Knowledge.Yes, updated.Student.Prerequisites.InformaticsImp);
            Assert.Equal(DepartureStatus.ExpectedDeparture, updated.Student.Departure);
            Assert.Equal([1, 2], updated.Student.Prerequisites.SportExemptSemesters!.Value.ToArray());
            Assert.Equal(["E", "F"], updated.Student.Prerequisites.ContinuedLanguages.ToArray());
        }
        finally { window.Close(); if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
    [AvaloniaFact]
    public async Task SimpleDistributionDeliversProfilesWithoutCertificateOrSid()
    {
        var root = Path.Combine(Path.GetTempPath(), "gsm-distribute-ui-" + Guid.NewGuid());
        var targetFolder = Path.Combine(root, "homes", "10a", "eins.demo2");
        Directory.CreateDirectory(targetFolder);
        var workspace = new TeacherWorkspace(root); workspace.Create(TestData.WorkflowCatalog, "demo-beratung");
        workspace.Update(workspace.Active! with { Step = YearSetupStep.Mapping });
        // Own school presets without a program folder; the checked-in ones name a folder that only exists in a release.
        File.WriteAllBytes(Path.Combine(root, SchoolDefaults.FileName), System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new SchoolDefaults(1, "", ""), DocumentJson.Options));
        using (var db = workspace.OpenActive())
            db.SaveStudent(new(SchemaVersions.StudentRecord, new AdministrativeStudent(Guid.NewGuid(), "demo-001", "Demo Eins", "10a", 2029, DepartureStatus.Active, PriorEducation.Unknown with { InformaticsImp = Knowledge.Yes })
            { FirstName = "Demo", LastName = "Eins" }, "", "10a/Eins.Demo", false, 1, "demo-beratung", DateTimeOffset.UtcNow, null), null);
        // An abroad pupil (class contains „Ausland“) has no folder and is left out of the joint distribution.
        using (var db = workspace.OpenActive())
            db.SaveStudent(new(SchemaVersions.StudentRecord, new AdministrativeStudent(Guid.NewGuid(), "demo-009", "Demo Neun", "10 Ausland", 2029, DepartureStatus.Active, PriorEducation.Unknown)
            { FirstName = "Demo", LastName = "Neun" }, "", "10 Ausland/Neun.Demo", false, 1, "demo-beratung", DateTimeOffset.UtcNow, null), null);
        var window = new TeacherWindow(root);
        try
        {
            window.Show(); window.UpdateLayout();
            var targets = window.GetLogicalDescendants().OfType<ListBox>().Single(l => l.SelectionMode == SelectionMode.Multiple && l.ItemsSource?.Cast<object>().Count() == 2);
            Assert.Equal(["Demo Eins"], targets.SelectedItems!.Cast<object>().Select(i => i.ToString()!.Split(" (")[0]).ToArray());
            window.GetLogicalDescendants().OfType<TextBox>().Single(t => t.Name == "DistributionRoot").Text = Path.Combine(root, "homes");
            void Click(string label)
            {
                window.GetLogicalDescendants().OfType<Button>().Single(b => b.Content?.ToString() == label).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.UpdateLayout();
            }
            Click("Ziele prüfen und gemeinsame Verteilung vorbereiten");
            Assert.Contains("1 Auslandsschüler", window.GetLogicalDescendants().OfType<TextBlock>().Single(t => t.Name == "DeliveryAbroadSkipped").Text);
            Assert.DoesNotContain(window.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text == "Demo Neun");
            var review = window.GetLogicalDescendants().OfType<CheckBox>().Single(b => b.Name == "ConfirmFolder_demo-001");
            var distribute = window.GetLogicalDescendants().OfType<Button>().Single(b => b.Content?.ToString() == "0 Zuordnungen bestätigen und Schülerdateien verteilen");
            Assert.False(review.IsChecked == true);
            Assert.False(distribute.IsEnabled);
            Assert.False(Directory.Exists(StudentFolderLayout.Data(targetFolder)));
            review.IsChecked = true;
            Assert.True(distribute.IsEnabled);
            Click("1 Zuordnungen bestätigen und Schülerdateien verteilen");
            // Distribution runs in the background; the window stays responsive and shows progress until it ends.
            var progress = window.GetLogicalDescendants().OfType<ProgressBar>().Single(p => p.Name == "BusyProgress");
            for (var wait = 0; wait < 500 && new TeacherWorkspace(root).Active!.Step != YearSetupStep.Complete; wait++)
            { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); await Task.Delay(10); }
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.Equal(progress.Maximum, progress.Value);
            Assert.False(((Control)progress.Parent!).IsVisible);
            Assert.True(File.Exists(Path.Combine(StudentFolderLayout.Data(targetFolder), "profil.json")));
            Assert.False(File.Exists(Path.Combine(StudentFolderLayout.Data(targetFolder), "profil.sig")));
            Assert.Equal(YearSetupStep.Complete, new TeacherWorkspace(root).Active!.Step);
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var store = (IAdministrationStore)typeof(TeacherWindow).GetField("store", flags)!.GetValue(window)!;
            var recorded = store.Students().Single(s => s.Student.ExternalStudentId == "demo-001");
            Assert.False(store.Students().Single(s => s.Student.ExternalStudentId == "demo-009").MappingConfirmed);
            Assert.True(recorded.MappingConfirmed);
            Assert.Equal(targetFolder, recorded.HomeDirectory);
        }
        finally { window.Close(); if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [AvaloniaFact]
    public async Task OpenDistributionRowsAllowSelectingOnlyFreeClassFolders()
    {
        var root = Path.Combine(Path.GetTempPath(), "gsm-manual-folder-" + Guid.NewGuid());
        var homes = Path.Combine(root, "homes");
        var classFolder = Path.Combine(homes, "10A");
        foreach (var name in new[] { "demo.belegt", "probe.eins", "probe.zwei" })
            Directory.CreateDirectory(Path.Combine(classFolder, name));
        Directory.CreateDirectory(Path.Combine(homes, "10B", "probe.andereklasse"));
        var workspace = new TeacherWorkspace(root);
        workspace.Create(TestData.WorkflowCatalog, "demo-beratung");
        workspace.Update(workspace.Active! with { Step = YearSetupStep.Mapping });
        using (var db = workspace.OpenActive())
        {
            for (var i = 1; i <= 3; i++)
            {
                var home = i == 3 ? Path.Combine(classFolder, "demo.belegt") : $"10A/Testperson.{i}";
                db.SaveStudent(new(SchemaVersions.StudentRecord,
                    new(Guid.NewGuid(), $"demo-{i:000}", $"Demo {i}", "10A", 2029, DepartureStatus.Active, PriorEducation.Unknown),
                    "", home, i == 3, 1, "demo-beratung", DateTimeOffset.UtcNow, null), null);
            }
        }

        var window = new TeacherWindow(root);
        try
        {
            window.Show(); window.UpdateLayout();
            void Click(string label) => window.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Content, label))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Click("Ziele prüfen und gemeinsame Verteilung vorbereiten");
            window.UpdateLayout();
            var pickers = window.GetLogicalDescendants().OfType<ComboBox>().ToArray();
            var first = pickers.Single(c => c.Name == "ChooseFolder_demo-001");
            var second = pickers.Single(c => c.Name == "ChooseFolder_demo-002");
            Assert.Equal(new[] { "Ordner auswählen …", "probe.eins", "probe.zwei" }, first.Items.Select(i => i?.ToString()));

            first.SelectedIndex = 1;
            Assert.Equal("probe.eins", first.SelectedItem?.ToString());
            Assert.Equal(new[] { "Ordner auswählen …", "probe.zwei" }, second.Items.Select(i => i?.ToString()));
            first.SelectedIndex = 0;
            Assert.Contains(second.Items, i => i?.ToString() == "probe.eins");
            second.SelectedIndex = 1;
            first.SelectedIndex = 1;
            Assert.Equal("probe.zwei", first.SelectedItem?.ToString());
            Assert.False(Directory.Exists(StudentFolderLayout.Data(Path.Combine(classFolder, "probe.eins"))));

            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var collecting = typeof(TeacherWindow).GetField("collecting", flags)!;
            for (var wait = 0; wait < 500 && (bool)collecting.GetValue(window)!; wait++)
            { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); await Task.Delay(10); }
            Assert.False((bool)collecting.GetValue(window)!);
            Click("3 Zuordnungen bestätigen und Schülerdateien verteilen");
            for (var wait = 0; wait < 500 && new TeacherWorkspace(root).Active!.Step != YearSetupStep.Complete; wait++)
            { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); await Task.Delay(10); }
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            var stored = (IAdministrationStore)typeof(TeacherWindow).GetField("store", flags)!.GetValue(window)!;
            Assert.Contains(stored.Students(), r => r.Student.ExternalStudentId == "demo-001" && r.MappingConfirmed && r.HomeDirectory == Path.Combine(classFolder, "probe.zwei"));
            Assert.Contains(stored.Students(), r => r.Student.ExternalStudentId == "demo-002" && r.MappingConfirmed && r.HomeDirectory == Path.Combine(classFolder, "probe.eins"));
            Assert.True(File.Exists(Path.Combine(StudentFolderLayout.Data(Path.Combine(classFolder, "probe.zwei")), "profil.json")));
            Assert.True(File.Exists(Path.Combine(StudentFolderLayout.Data(Path.Combine(classFolder, "probe.eins")), "profil.json")));
        }
        finally { window.Close(); if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [AvaloniaFact]
    public void ReimportPreviewDoesNotPreselectManuallyCorrectedStudent()
    {
        var root = Path.Combine(Path.GetTempPath(), "gsm-reimport-ui-" + Guid.NewGuid());
        var workspace = new TeacherWorkspace(root); workspace.Create(TestData.WorkflowCatalog, "demo-beratung");
        workspace.Update(workspace.Active! with { Step = YearSetupStep.Import });
        var window = new TeacherWindow(root);
        try
        {
            window.Show(); window.UpdateLayout();
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            void PreviewCsv(string csv, string hash)
            {
                var table = StudentTableImport.Csv(csv);
                var origin = new ImportOrigin("demo.csv", hash, "v1", DateTimeOffset.UtcNow, "demo-beratung");
                var rows = StudentTableImport.Preview(table, table.Headers.ToDictionary(h => h, h => h), origin, "demo-beratung");
                typeof(TeacherWindow).GetField("importRows", flags)!.SetValue(window, rows);
                typeof(TeacherWindow).GetMethod("ShowImportPreview", flags)!.Invoke(window, null);
                window.UpdateLayout();
            }

            PreviewCsv("studentId;firstName;lastName;class;year;username;imp\ndemo-001;Demo;Eins;10a;2029;DEMO\\test1;\ndemo-002;Demo;Zwei;10a;2029;DEMO\\test2;", "hash1");
            window.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "AcceptStudentBatch").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();

            var store = (IAdministrationStore)typeof(TeacherWindow).GetField("store", flags)!.GetValue(window)!;
            var d1 = store.Students().Single(s => s.Student.ExternalStudentId == "demo-001");
            store.SaveStudent(d1 with { Version = 2, Student = d1.Student with { Prerequisites = d1.Student.Prerequisites with { InformaticsImp = Knowledge.Yes } } }, 1);

            PreviewCsv("studentId;firstName;lastName;class;year;username;imp\ndemo-001;Demo;Eins;10a;2029;DEMO\\test1;\ndemo-002;Demo;Zwei;10b;2029;DEMO\\test2;\ndemo-003;Demo;Drei;10c;2029;DEMO\\test3;", "hash2");
            var boxes = window.GetLogicalDescendants().OfType<CheckBox>().ToArray();
            var box1 = boxes.Single(c => c.Name == "ImportSelect_demo-001");
            var box2 = boxes.Single(c => c.Name == "ImportSelect_demo-002");
            var box3 = boxes.Single(c => c.Name == "ImportSelect_demo-003");
            Assert.False(box1.IsChecked);
            Assert.True(box1.IsEnabled);
            Assert.True(box2.IsChecked);
            Assert.True(box3.IsChecked);

            window.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "AcceptStudentBatch").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();

            var students = store.Students();
            var kept = students.Single(s => s.Student.ExternalStudentId == "demo-001");
            Assert.Equal(Knowledge.Yes, kept.Student.Prerequisites.InformaticsImp);
            Assert.Equal(2, kept.Version);
            Assert.Equal("10b", students.Single(s => s.Student.ExternalStudentId == "demo-002").Student.ClassName);
            Assert.Equal("10c", students.Single(s => s.Student.ExternalStudentId == "demo-003").Student.ClassName);
        }
        finally { window.Close(); if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [AvaloniaFact]
    public void ImportReviewListsAcceptedRecordsAndMarksUnknownFields()
    {
        var root = Path.Combine(Path.GetTempPath(), "gsm-import-review-ui-" + Guid.NewGuid());
        var workspace = new TeacherWorkspace(root); workspace.Create(TestData.WorkflowCatalog, "demo-beratung");
        workspace.Update(workspace.Active! with { Step = YearSetupStep.Import });
        var window = new TeacherWindow(root);
        try
        {
            window.Show(); window.UpdateLayout();
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var table = StudentTableImport.Csv("studentId;firstName;lastName;class;year;username;imp;italian;bilingual;religion;languages;bridge\ndemo-001;Demo;Eins;10a;2029;DEMO\\test1;ja;nein;nein;ETH;E,F;ja\ndemo-002;Demo;Zwei;10b;2029;DEMO\\test2;;;;;;");
            var origin = new ImportOrigin("demo.csv", "hash-review", "v1", DateTimeOffset.UtcNow, "demo-beratung");
            var map = table.Headers.ToDictionary(h => h, h => h);
            typeof(TeacherWindow).GetField("importRows", flags)!.SetValue(window, StudentTableImport.Preview(table, map, origin, "demo-beratung"));
            typeof(TeacherWindow).GetMethod("ShowImportPreview", flags)!.Invoke(window, null);
            window.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "AcceptStudentBatch").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();

            window.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "ImportOpenReview").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            var expander = window.GetLogicalDescendants().OfType<Expander>().Single(e => e.Name == "ImportReviewExpander");
            Assert.True(expander.IsExpanded);
            Assert.Contains("(2)", expander.Header?.ToString());
            var rows = window.GetLogicalDescendants().OfType<Grid>().Where(g => g.Name?.StartsWith("ImportReviewRow_") == true).ToArray();
            Assert.Equal(2, rows.Length);
            string RowText(string id) => string.Join("|", rows.Single(r => r.Name == "ImportReviewRow_" + id).GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text));
            Assert.Contains("Demo Eins", RowText("demo-001"));
            Assert.Contains("10a", RowText("demo-001"));
            Assert.Contains("IMP", RowText("demo-001"));
            Assert.Contains("Ethik", RowText("demo-001"));
            Assert.Contains("E, F", RowText("demo-001"));
            Assert.Contains("Unbekannt", RowText("demo-002"));
            var gaps = window.GetLogicalDescendants().OfType<TextBlock>().Single(t => t.Name == "ImportReviewGaps").Text!;
            Assert.Contains("Religion/Ethik 1×", gaps);

            window.GetLogicalDescendants().OfType<ComboBox>().Single(c => c.Name == "ImportReviewGapFilter").SelectedIndex = 1;
            window.UpdateLayout();
            Assert.Equal(["ImportReviewRow_demo-002"], window.GetLogicalDescendants().OfType<Grid>().Where(g => g.Name?.StartsWith("ImportReviewRow_") == true).Select(g => g.Name!).ToArray());

            // One missing field only; the rows scroll below a fixed header.
            var gapFilter = window.GetLogicalDescendants().OfType<ComboBox>().Single(c => c.Name == "ImportReviewGapFilter");
            gapFilter.SelectedItem = "Religion/Ethik unbekannt"; window.UpdateLayout();
            Assert.Equal(["ImportReviewRow_demo-002"], window.GetLogicalDescendants().OfType<Grid>().Where(g => g.Name?.StartsWith("ImportReviewRow_") == true).Select(g => g.Name!).ToArray());
            Assert.Same(window.GetLogicalDescendants().OfType<StackPanel>().Single(p => p.Name == "ImportReviewRows"),
                window.GetLogicalDescendants().OfType<ScrollViewer>().Single(v => v.Name == "ImportReviewScroll").Content);
            gapFilter.SelectedIndex = 0; window.UpdateLayout();

            // Next incomplete record opens the details with a way back to the same row.
            void ClickNamed(string name) { window.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Avalonia.Threading.Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }
            ClickNamed("ImportReviewNextGapInList");
            Assert.Contains(window.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text?.Contains("Schüler-ID demo-002") == true);
            Assert.Contains(window.GetLogicalDescendants().OfType<WrapPanel>(), p => p.Name == "ImportReviewReturnBar");
            ClickNamed("ImportReviewNextGap");
            Assert.Contains(window.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text?.Contains("Keine weiteren unvollständigen Datensätze") == true);
            ClickNamed("ImportReviewBack");
            Assert.True(expander.IsExpanded);
            var highlighted = window.GetLogicalDescendants().OfType<Grid>().Single(g => g.Name == "ImportReviewRow_demo-002").Parent as Border;
            Assert.NotEqual(Avalonia.Media.Brushes.Transparent, highlighted!.Background);
        }
        finally { window.Close(); if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [AvaloniaFact]
    public void AbroadStudentsCanBeCompletedByHandAndFromThePreviousYear()
    {
        var root = Path.Combine(Path.GetTempPath(), "gsm-abroad-ui-" + Guid.NewGuid());
        var workspace = new TeacherWorkspace(root);
        var catalog2028 = TestData.WorkflowCatalog with { GraduationYear = 2028, Version = "demo-2028-v1" };
        workspace.Create(catalog2028, "demo-beratung");
        using (var db = workspace.OpenActive())
        {
            db.SaveStudent(new(SchemaVersions.StudentRecord, new(Guid.NewGuid(), "demo-002", "Demo Zwei", "10b", 2028, DepartureStatus.Active,
                new PriorEducation(Knowledge.No, Knowledge.No, Knowledge.Yes, Knowledge.No, "ER", []) { ContinuedLanguages = ["E", "L"] }), "", "10b/Zwei.Demo", true, 1, "demo-beratung", DateTimeOffset.UtcNow, null), null);
            new GsmKurswahl.Application.TeacherSession(db, catalog2028, "demo-beratung").Save(TestData.Choice with
            {
                StudentId = "demo-002", GraduationYear = 2028, Selections = [TestData.Select(catalog2028.Offers.Single(o => o.Id == "D-LF"))]
            }, null, RevisionSource.StudentSubmission, "Vorwahl");
        }
        workspace.Create(TestData.WorkflowCatalog, "demo-beratung");
        using (var db = workspace.OpenActive())
        {
            db.SaveStudent(new(SchemaVersions.StudentRecord, new(Guid.NewGuid(), "demo-001", "Demo Eins", "10 Ausland", 2029, DepartureStatus.Active, PriorEducation.Unknown),
                "", "", false, 1, "demo-beratung", DateTimeOffset.UtcNow, null), null);
            db.SaveStudent(new(SchemaVersions.StudentRecord, new(Guid.NewGuid(), "demo-002", "Demo Zwei", "Ausland", 2029, DepartureStatus.Active, PriorEducation.Unknown),
                "", "", false, 1, "demo-beratung", DateTimeOffset.UtcNow, null), null);
            db.SaveStudent(new(SchemaVersions.StudentRecord, new(Guid.NewGuid(), "demo-003", "Demo Drei", "10a", 2029, DepartureStatus.Active, PriorEducation.Unknown),
                "", "", false, 1, "demo-beratung", DateTimeOffset.UtcNow, null), null);
        }
        workspace.Update(workspace.Active! with { Step = YearSetupStep.Import });
        var window = new TeacherWindow(root);
        try
        {
            window.Show(); window.UpdateLayout();
            T Find<T>(string name) where T : Control => window.GetLogicalDescendants().OfType<T>().Single(c => c.Name == name);
            void Click(string name) { Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); window.UpdateLayout(); }
            var db = (IAdministrationStore)typeof(TeacherWindow).GetField("store", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(window)!;
            var expander = Find<Expander>("AbroadExpander");
            Assert.True(expander.IsVisible);
            Assert.True(expander.IsExpanded);
            Assert.Contains("(2)", expander.Header?.ToString());
            Assert.DoesNotContain(window.GetLogicalDescendants().OfType<Control>(), c => c.Name == "AbroadCard_demo-003");

            // Enter the class-10 data of demo-001 by hand.
            var profile = Find<ComboBox>("AbroadProfile_demo-001");
            profile.SelectedItem = profile.Items.Cast<object>().Single(i => i.ToString() == "Italienisch");
            Find<ComboBox>("AbroadBilingual_demo-001").SelectedItem = Knowledge.No;
            var religion = Find<ComboBox>("AbroadReligion_demo-001");
            religion.SelectedItem = religion.Items.Cast<object>().Single(i => i.ToString() == "Ethik");
            Find<TextBox>("AbroadLanguages_demo-001").Text = "e, f, i";
            Find<ComboBox>("AbroadBridge_demo-001").SelectedItem = Knowledge.No;
            // Unsaved input on the other card must survive saving the first one.
            Find<TextBox>("AbroadLanguages_demo-002").Text = "E, L";
            var religion2 = Find<ComboBox>("AbroadReligion_demo-002");
            religion2.SelectedItem = religion2.Items.Cast<object>().Single(i => i.ToString() == "Ev. Religion");
            Click("AbroadSave_demo-001");
            Assert.Equal("E, L", Find<TextBox>("AbroadLanguages_demo-002").Text);
            Assert.Equal("Ev. Religion", Find<ComboBox>("AbroadReligion_demo-002").SelectedItem?.ToString());
            Assert.Empty(db.Students().Single(s => s.Student.ExternalStudentId == "demo-002").Student.Prerequisites.ContinuedLanguages);
            // The other card is marked and can be saved together with all changed cards.
            Assert.True(Find<TextBlock>("AbroadDirty_demo-002").IsVisible);
            Assert.False(Find<TextBlock>("AbroadDirty_demo-001").IsVisible);
            Assert.Equal("Alle Änderungen speichern (1)", Find<Button>("AbroadSaveAll").Content?.ToString());
            Click("AbroadSaveAll");
            Assert.Equal(["E", "L"], db.Students().Single(s => s.Student.ExternalStudentId == "demo-002").Student.Prerequisites.ContinuedLanguages.ToArray());
            Assert.Equal("ER", db.Students().Single(s => s.Student.ExternalStudentId == "demo-002").Student.Prerequisites.ReligionEthicsGrade10);
            Assert.False(Find<Button>("AbroadSaveAll").IsEnabled);
            Assert.False(Find<TextBlock>("AbroadDirty_demo-002").IsVisible);
            {
                var p = db.Students().Single(s => s.Student.ExternalStudentId == "demo-001").Student.Prerequisites;
                Assert.Equal((Knowledge.Yes, Knowledge.No, Knowledge.No, Knowledge.No, "ETH"), (p.ItalianProfile, p.InformaticsImp, p.ContinuousBilingual, p.InformaticsBridge, p.ReligionEthicsGrade10));
                Assert.Equal(["E", "F", "I"], p.ContinuedLanguages.ToArray());
            }
            Assert.Contains("vollständig", Find<TextBlock>("AbroadState_demo-001").Text);

            // demo-002 was in class 10 with Abitur 2028: preview, then confirmed takeover.
            Click("AbroadPriorYearPreview");
            Assert.Contains("1 von 2", Find<TextBlock>("AbroadPriorYearSummary").Text);
            Assert.Empty(db.History("demo-002"));
            Click("AbroadPriorYearApply");
            {
                var p = db.Students().Single(s => s.Student.ExternalStudentId == "demo-002").Student.Prerequisites;
                Assert.Equal((Knowledge.Yes, "ER"), (p.InformaticsImp, p.ReligionEthicsGrade10));
                Assert.Equal(["D-LF"], db.History("demo-002").Single().Snapshot.Selections.Select(s => s.OfferId).ToArray());
            }
            Assert.Contains("Kurswahl erfasst", Find<TextBlock>("AbroadState_demo-002").Text);
        }
        finally { window.Close(); if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [AvaloniaFact]
    public void StudentDetailsPreserveUnknownSelectionsAndRejectInvalidSportSemesters()
    {
        var root = Path.Combine(Path.GetTempPath(), "gsm-preserve-details-" + Guid.NewGuid());
        var workspace = new TeacherWorkspace(root); workspace.Create(TestData.WorkflowCatalog, "demo-beratung");
        workspace.Update(workspace.Active! with { Step = YearSetupStep.Complete });
        using (var db = workspace.OpenActive())
        {
            db.SaveStudent(new(SchemaVersions.StudentRecord, new(Guid.NewGuid(), "demo-001", "Demo Eins", "10a", 2029, DepartureStatus.Active, PriorEducation.Unknown),
                "", "10a/Eins.Demo", false, 1, "demo-beratung", DateTimeOffset.UtcNow, null), null);
            new GsmKurswahl.Application.TeacherSession(db, TestData.WorkflowCatalog, "demo-beratung").Save(TestData.Choice with
            {
                Selections =
                [
                    new("ALT-WF", "ALT", CourseType.Elective, CourseVariant.Normal, [1, 2]),
                    new("GEO-BF", "GEO", CourseType.Bf, CourseVariant.Normal, [1, 3, 4])
                ],
                PlannedOralSubjects = ["W", "D"]
            }, null, RevisionSource.TeacherEdit, "Synthetischer Altbestand");
        }
        var window = new TeacherWindow(root);
        try
        {
            window.Show(); window.UpdateLayout();
            void Click(string label)
            {
                window.GetLogicalDescendants().OfType<Button>().Single(b => b.Content?.ToString() == label).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.UpdateLayout();
            }
            Click("Wahl organisieren"); Click("Schülerbestand"); Click("Öffnen");

            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var store = (IAdministrationStore)typeof(TeacherWindow).GetField("store", flags)!.GetValue(window)!;
            var sportBox = window.GetLogicalDescendants().OfType<TextBox>().Single(t => t.Name == "PrereqSportSemesters");
            sportBox.Text = "1, 5";
            window.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "SavePrerequisites").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            Assert.Equal(1, store.Students().Single().Version);
            Assert.Null(store.Students().Single().Student.Prerequisites.SportExemptSemesters);

            // The choice is changed in the grid; what the current offer does not know stays untouched there.
            sportBox.Text = "keine"; window.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "OpenInChoiceGrid").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); window.UpdateLayout();
            var add = window.GetLogicalDescendants().OfType<ComboBox>().Single(b => b.Name == "ChoiceAdd");
            add.SelectedItem = add.ItemsSource!.Cast<object>().Single(o => o.GetType().GetProperty("Value")!.GetValue(o) as string == "D-BF"); window.UpdateLayout();
            window.GetLogicalDescendants().OfType<CheckBox>().Single(b => b.Name == "ChoiceForce").IsChecked = true;
            window.GetLogicalDescendants().OfType<TextBox>().Single(t => t.Name == "ChoiceReason").Text = "Reguläres Fach ergänzen";
            window.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "ChoiceSave").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();

            var saved = store.History("demo-001").Last().Snapshot;
            Assert.Equal([1, 2], saved.Selections.Single(s => s.OfferId == "ALT-WF").Semesters.ToArray());
            Assert.Equal([1, 3, 4], saved.Selections.Single(s => s.OfferId == "GEO-BF").Semesters.ToArray());
            Assert.Equal([1, 2, 3, 4], saved.Selections.Single(s => s.OfferId == "D-BF").Semesters.ToArray());
            Assert.Equal(["D"], saved.PlannedOralSubjects.ToArray()); // economics was planned without a course; the list of changes names it
        }
        finally { window.Close(); if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [AvaloniaFact]
    public void UsabilityAlertsExpandersFiltersAndStudentDetailWork()
    {
        var root = Path.Combine(Path.GetTempPath(), "gsm-usability-ui-" + Guid.NewGuid());
        var workspace = new TeacherWorkspace(root);
        workspace.Create(TestData.WorkflowCatalog, "demo-beratung");
        workspace.Update(workspace.Active! with { Step = YearSetupStep.Complete });
        using (var db = workspace.OpenActive())
        {
           
            db.SaveStudent(new(SchemaVersions.StudentRecord, new(Guid.NewGuid(), "demo-001", "Demo Eins", "10a", 2029, DepartureStatus.Active, PriorEducation.Unknown),
                "", "10a/Eins.Demo", false, 1, "demo-beratung", DateTimeOffset.UtcNow, null), null);
            db.SaveStudent(new(SchemaVersions.StudentRecord, new(Guid.NewGuid(), "demo-002", "Demo Zwei", "10b", 2029, DepartureStatus.Active, PriorEducation.Unknown),
                "", "10b/Zwei.Demo", false, 1, "demo-beratung", DateTimeOffset.UtcNow, null), null);
            new GsmKurswahl.Application.TeacherSession(db, TestData.WorkflowCatalog, "demo-beratung").Save(TestData.Choice with
            {
                Selections =
                [
                    TestData.Select(TestData.WorkflowCatalog.Offers.Single(o => o.Id == "D-LF")),
                    TestData.Select(TestData.WorkflowCatalog.Offers.Single(o => o.Id == "BIO-LF"))
                ]
            }, null, RevisionSource.TeacherEdit, "Synthetischer Ausgangsstand");
        }

        var window = new TeacherWindow(root) { Width = 1400, Height = 900 };
        try
        {
            window.Show();
            window.UpdateLayout();
            IEnumerable<T> All<T>() where T : Control => window.GetLogicalDescendants().OfType<T>().Distinct();
            T Named<T>(string name) where T : Control => All<T>().Single(c => c.Name == name);
            void Click(string label)
            {
                All<Button>().Single(b => b.Content?.ToString() == label).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.UpdateLayout();
            }
            void ClickNamed(string name)
            {
                Named<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.UpdateLayout();
            }

            var alertBanner = Named<Border>("AlertBanner");

            // Student details: inline errors + banner + stale error clearing + RestoreReason + no broken tab reference
            Click("Wahl organisieren");
            Click("Schülerbestand");
            All<Button>().First(b => b.Content?.ToString() == "Öffnen").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            Assert.Contains(All<TextBox>(), t => t.Name == "RestoreReason");
            Assert.DoesNotContain(All<TextBlock>(), t => t.Text?.Contains("im Reiter „Kurswahl und Nachwahl“") == true);

            Named<TextBox>("PrereqSportSemesters").Text = "1, 5";
            ClickNamed("SavePrerequisites");
            Assert.True(Named<Border>("StudentPrereqError").IsVisible);
            Assert.True(alertBanner.IsVisible);

            // Navigating to another page clears stale error banners; the wrong input is not dropped without a question
            Click("Kurswahlen bearbeiten"); Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.OwnedWindows.Single(w => w.Name == "UnsavedStudentDialog").GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "UnsavedDiscard").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Avalonia.Threading.Dispatcher.UIThread.RunJobs(); window.UpdateLayout();
            Assert.False(alertBanner.IsVisible);

            // Choices: filter reset & inline reason validation on save
            Assert.Equal(2, Named<StackPanel>("ResultRows").Children.OfType<Border>().Count());
            Named<ComboBox>("ResultsClassFilter").SelectedIndex = 1;
            window.UpdateLayout();
            Assert.Single(Named<StackPanel>("ResultRows").Children.OfType<Border>());
            ClickNamed("ResultsResetFilters");
            Assert.Equal(2, Named<StackPanel>("ResultRows").Children.OfType<Border>().Count());

            ClickNamed("ResultOpen_demo-001");
            ClickNamed("ChoiceRemove_BIO_LF");
            Assert.True(Named<Button>("ChoiceSave").IsEnabled);
            ClickNamed("ChoiceSave");
            Assert.True(Named<Border>("ChoiceEditorError").IsVisible);

            // Planning: legend and follow-up instructions start collapsed (the unsaved edit is discarded on the way)
            Click("Kursplanung");
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.OwnedWindows.Single(w => w.Name == "UnsavedChoiceDialog").GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "UnsavedDiscard")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.False(Named<Expander>("PlanningLegend").IsExpanded);
            Assert.False(Named<Expander>("PlanningFollowUp").IsExpanded);

            // Reconciliation: name filter + reset
            Click("ASV-Abgleich");
            window.LoadAsvComparisonBytes(System.Text.Encoding.UTF8.GetBytes(",Name mit Vornamen,ASV-ID,Fächer Kursstufe\nKS1,\"Eins, Demo\",demo-001,\"D [5];1-L-X-X-X-X\"\nKS1,\"Zwei, Demo\",demo-002,\"D [5];1-L-X-X-X-X\""), "asv-test.csv");
            window.UpdateLayout();
            var summary = Named<TextBlock>("AsvSummary");
            Assert.Contains("Abweichungen: 2", summary.Text);
            Assert.Equal(2, Named<StackPanel>("AsvResultRows").Children.OfType<Border>().Count());
            Named<TextBox>("AsvSearch").Text = "Demo Zwei";
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.Single(Named<StackPanel>("AsvResultRows").Children.OfType<Border>());
            Assert.Contains(Named<StackPanel>("AsvResultRows").GetLogicalDescendants().OfType<TextBlock>(),
                t => t.Text?.Contains("Demo Zwei") == true);
            ClickNamed("AsvResetFilters");
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.Equal(2, Named<StackPanel>("AsvResultRows").Children.OfType<Border>().Count());

            // Course annotations: success status containing "bitte" must NOT be styled red as error
            Click("Einstellungen");
            Click("Jahrgang verwalten");
            Click("Fachangebot ansehen / für Schülerprogramm exportieren");
            Named<Expander>("CourseAnnotations").IsExpanded = true;
            window.UpdateLayout();
            Named<ComboBox>("Coop_CH_LF").SelectedIndex = 1;
            window.UpdateLayout();
            Assert.True(alertBanner.IsVisible);
            var alertText = string.Join(" ", alertBanner.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? ""));
            Assert.Contains("bitte", alertText, StringComparison.OrdinalIgnoreCase);
            Assert.NotEqual(Avalonia.Media.Color.Parse("#A32D2D"), ((Avalonia.Media.ISolidColorBrush)alertBanner.BorderBrush!).Color);
            Assert.NotEqual(Avalonia.Media.Color.Parse("#FCEBEB"), ((Avalonia.Media.ISolidColorBrush)alertBanner.Background!).Color);
        }
        finally
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.Close();
            try { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); } catch { }
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [AvaloniaFact]
    public void ChoiceEditorKeepsUnsavedInputAcrossFiltersAndAsksBeforeLeaving()
    {
        var root = Path.Combine(Path.GetTempPath(), "gsm-choice-editor-ui-" + Guid.NewGuid());
        var workspace = new TeacherWorkspace(root);
        workspace.Create(TestData.WorkflowCatalog, "demo-beratung");
        workspace.Update(workspace.Active! with { Step = YearSetupStep.Complete });
        using (var db = workspace.OpenActive())
        {
            db.SaveStudent(new(SchemaVersions.StudentRecord, new(Guid.NewGuid(), "demo-001", "Demo Eins", "10a", 2029, DepartureStatus.Active, PriorEducation.Unknown),
                "", "10a/Eins.Demo", false, 1, "demo-beratung", DateTimeOffset.UtcNow, null), null);
            db.SaveStudent(new(SchemaVersions.StudentRecord, new(Guid.NewGuid(), "demo-002", "Demo Zwei", "10b", 2029, DepartureStatus.Active, PriorEducation.Unknown),
                "", "10b/Zwei.Demo", false, 1, "demo-beratung", DateTimeOffset.UtcNow, null), null);
            new GsmKurswahl.Application.TeacherSession(db, TestData.WorkflowCatalog, "demo-beratung").Save(TestData.Choice with
            {
                Selections = [TestData.Select(TestData.WorkflowCatalog.Offers.Single(o => o.Id == "D-LF")), TestData.Select(TestData.WorkflowCatalog.Offers.Single(o => o.Id == "BIO-LF"))]
            }, null, RevisionSource.TeacherEdit, "Synthetischer Ausgangsstand");
        }
        var window = new TeacherWindow(root) { Width = 1400, Height = 900 };
        var closed = false;
        window.Closed += (_, _) => closed = true;
        try
        {
            window.Show(); window.UpdateLayout();
            var db = (IAdministrationStore)typeof(TeacherWindow).GetField("store", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(window)!;
            IEnumerable<T> All<T>() where T : Control => window.GetLogicalDescendants().OfType<T>().Distinct();
            T Named<T>(string name) where T : Control => All<T>().Single(c => c.Name == name);
            void Settle() { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }
            void ClickNamed(string name) { Named<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Settle(); }
            void Click(string label) { All<Button>().Single(b => b.Content?.ToString() == label).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Settle(); }
            Window? Dialog() => window.OwnedWindows.SingleOrDefault(w => w.Name == "UnsavedChoiceDialog");
            void Answer(string name)
            {
                Dialog()!.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Settle();
            }
            string EditorTitle() => Named<TextBlock>("ChoiceEditorTitle").Text ?? "";

            Click("Kurswahlen bearbeiten");
            ClickNamed("ResultOpen_demo-001");
            ClickNamed("ChoiceRemove_BIO_LF");
            Named<TextBox>("ChoiceReason").Text = "Synthetische Änderung";
            Settle();

            // Filters, search and an unrelated class redraw the list, but keep the working copy and the reason.
            Named<ComboBox>("ResultsClassFilter").SelectedIndex = 2;
            Settle();
            Named<TextBox>("ResultsSearch").Text = "Demo";
            Settle();
            Assert.Equal("Synthetische Änderung", Named<TextBox>("ChoiceReason").Text);
            Assert.True(Named<Border>("ChoiceDirtyBadge").IsVisible);
            Assert.DoesNotContain(All<Button>(), b => b.Name == "ChoiceRemove_BIO_LF");
            ClickNamed("ResultsResetFilters");
            Assert.Equal("Synthetische Änderung", Named<TextBox>("ChoiceReason").Text);

            // Another person: cancel keeps the editor, discard switches.
            ClickNamed("ResultOpen_demo-002");
            Assert.NotNull(Dialog());
            Answer("UnsavedCancel");
            Assert.Null(Dialog());
            Assert.Contains("Demo Eins", EditorTitle());
            Assert.Equal("Synthetische Änderung", Named<TextBox>("ChoiceReason").Text);
            ClickNamed("ResultOpen_demo-002");
            Answer("UnsavedDiscard");
            Assert.Contains("Demo Zwei", EditorTitle());
            Assert.Single(db.History("demo-001"));

            // Without changes no question is asked.
            ClickNamed("ResultOpen_demo-001");
            Assert.Null(Dialog());
            Assert.Contains("Demo Eins", EditorTitle());
            Assert.Contains(All<Button>(), b => b.Name == "ChoiceRemove_BIO_LF");

            // Leaving the page: saving from the question stores a new revision and then navigates.
            ClickNamed("ChoiceRemove_BIO_LF");
            Named<TextBox>("ChoiceReason").Text = "Synthetische Änderung";
            Named<CheckBox>("ChoiceForce").IsChecked = true;
            Settle();
            Click("Kursplanung");
            Answer("UnsavedSave");
            Assert.Equal(2, db.History("demo-001").Length);
            Assert.DoesNotContain(db.History("demo-001").Last().Snapshot.Selections, s => s.OfferId == "BIO-LF");
            Assert.Contains(All<Expander>(), e => e.Name == "PlanningLegend");

            // Closing the window with unsaved changes asks as well; cancel keeps it open.
            Click("Kurswahlen bearbeiten");
            ClickNamed("ResultOpen_demo-001");
            Named<TextBox>("ChoiceReason").Text = "Noch nicht gespeichert";
            Settle();
            window.Close();
            Settle();
            Assert.False(closed);
            Answer("UnsavedCancel");
            Assert.False(closed);
            window.Close();
            Settle();
            Answer("UnsavedDiscard");
            Assert.True(closed);
        }
        finally
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            if (!closed) { foreach (var owned in window.OwnedWindows.ToArray()) owned.Close(); window.Close(); }
            try { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); } catch { }
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [AvaloniaFact]
    public void ChoiceEditorComparesWithStoredStateProposesReasonAndSteps()
    {
        var root = Path.Combine(Path.GetTempPath(), "gsm-choice-compare-ui-" + Guid.NewGuid());
        var workspace = new TeacherWorkspace(root);
        workspace.Create(TestData.WorkflowCatalog, "demo-beratung");
        workspace.Update(workspace.Active! with { Step = YearSetupStep.Complete });
        using (var db = workspace.OpenActive())
        {
            db.SaveStudent(new(SchemaVersions.StudentRecord, new(Guid.NewGuid(), "demo-001", "Demo Eins", "10a", 2029, DepartureStatus.Active, PriorEducation.Unknown),
                "", "10a/Eins.Demo", false, 1, "demo-beratung", DateTimeOffset.UtcNow, null), null);
            db.SaveStudent(new(SchemaVersions.StudentRecord, new(Guid.NewGuid(), "demo-002", "Demo Zwei", "10b", 2029, DepartureStatus.Active, PriorEducation.Unknown),
                "", "10b/Zwei.Demo", false, 1, "demo-beratung", DateTimeOffset.UtcNow, null), null);
            new GsmKurswahl.Application.TeacherSession(db, TestData.WorkflowCatalog, "demo-beratung").Save(TestData.Choice with
            {
                Selections = [TestData.Select(TestData.WorkflowCatalog.Offers.Single(o => o.Id == "D-LF")), TestData.Select(TestData.WorkflowCatalog.Offers.Single(o => o.Id == "BIO-LF"))]
            }, null, RevisionSource.TeacherEdit, "Synthetischer Ausgangsstand");
        }
        var window = new TeacherWindow(root) { Width = 1400, Height = 900 };
        try
        {
            window.Show(); window.UpdateLayout();
            IEnumerable<T> All<T>() where T : Control => window.GetLogicalDescendants().OfType<T>().Distinct();
            T Named<T>(string name) where T : Control => All<T>().Single(c => c.Name == name);
            bool Exists(string name) => All<Control>().Any(c => c.Name == name);
            void Settle() { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }
            void ClickNamed(string name) { Named<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Settle(); }
            string Changes() => string.Join("|", Named<StackPanel>("ChoiceChangeList").Children.OfType<TextBlock>().Select(t => t.Text));

            All<Button>().Single(b => b.Content?.ToString() == "Kurswahlen bearbeiten").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Settle();
            ClickNamed("ResultOpen_demo-001");
            Assert.True(Exists("ChoiceSaveBar"));
            Assert.False(Exists("ChoiceComparison"));
            Assert.True(string.IsNullOrEmpty(Named<TextBox>("ChoiceReason").Text));

            // Removing a course: comparison, change list, reason proposal and a restorable crossed-out row.
            ClickNamed("ChoiceRemove_BIO_LF");
            Assert.True(Exists("ChoiceComparison"));
            Assert.Equal("• BIO LF entfernt", Changes());
            Assert.Equal("BIO LF entfernt", Named<TextBox>("ChoiceReason").Text);
            Assert.True(Exists("ChoiceRemoved_BIO_LF"));
            ClickNamed("ChoiceRestore_BIO_LF");
            Assert.False(Exists("ChoiceComparison"));
            Assert.True(string.IsNullOrEmpty(Named<TextBox>("ChoiceReason").Text));
            Assert.False(Named<Border>("ChoiceDirtyBadge").IsVisible);

            // Adding a course marks its semesters as changed; an own reason is not overwritten.
            var add = Named<ComboBox>("ChoiceAdd");
            add.SelectedItem = add.Items.Cast<object>().First(i => i.ToString()!.StartsWith("CH BF")); Settle();
            Assert.True(Exists("ChoiceChanged_CH_BF_1"));
            Assert.False(Exists("ChoiceChanged_D_LF_1"));
            Assert.Equal("CH BF hinzugefügt (HJ 1–4)", Named<TextBox>("ChoiceReason").Text);
            Named<TextBox>("ChoiceReason").Text = "Eigene Begründung"; Settle();
            add = Named<ComboBox>("ChoiceAdd");
            add.SelectedItem = add.Items.Cast<object>().First(i => i.ToString()!.StartsWith("MU BF")); Settle();
            Assert.Equal("Eigene Begründung", Named<TextBox>("ChoiceReason").Text);
            Assert.Equal("• CH BF hinzugefügt (HJ 1–4)|• MU BF hinzugefügt (HJ 1–4)", Changes());
            ClickNamed("ChoiceReset");
            Assert.False(Exists("ChoiceComparison"));

            // Previous/next follow the shown list.
            Assert.False(Named<Button>("ChoicePrevious").IsEnabled);
            ClickNamed("ChoiceNext");
            Assert.Contains("Demo Zwei", Named<TextBlock>("ChoiceEditorTitle").Text);
            Assert.False(Named<Button>("ChoiceNext").IsEnabled);
            ClickNamed("ChoicePrevious");
            Assert.Contains("Demo Eins", Named<TextBlock>("ChoiceEditorTitle").Text);

            // The list can be hidden for more room and shown again.
            ClickNamed("ChoiceToggleList");
            Assert.False(Named<StackPanel>("ResultRows").IsEffectivelyVisible);
            ClickNamed("ChoiceToggleList");
            Assert.True(Named<StackPanel>("ResultRows").IsEffectivelyVisible);
        }
        finally
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.Close();
            try { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); } catch { }
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [Fact]
    public void ImportReviewTreatsMissingFolderOfAbroadPupilsAsExpected()
    {
        StudentRecord Record(string id, string className, string home) => new(SchemaVersions.StudentRecord,
            new(Guid.NewGuid(), id, "Demo " + id, className, 2029, DepartureStatus.Active, PriorEducation.Unknown), "", home, home.Length > 0, 1, "demo-beratung", DateTimeOffset.UtcNow, null);
        var abroad = TeacherWindow.ReviewLine(Record("demo-001", "Auslandsaufenthalt", ""));
        var regular = TeacherWindow.ReviewLine(Record("demo-002", "10a", ""));
        Assert.DoesNotContain("Wahlordner", abroad.Gaps);
        Assert.Contains("Ausland", abroad.Folder);
        Assert.Contains("Wahlordner", regular.Gaps);
        Assert.Contains("Religion/Ethik", abroad.Gaps);
        // Without an entry nobody is exempt from sport: shown, but no gap.
        Assert.Equal("keine", regular.Sport); Assert.False(regular.IsSportExempt); Assert.DoesNotContain(regular.Gaps, g => g.Contains("Sport"));
        TeacherWindow.ImportReviewLine Exempt(System.Collections.Immutable.ImmutableArray<int>? semesters, Knowledge permanent) { var r = Record("demo-003", "10a", "x"); return TeacherWindow.ReviewLine(r with { Student = r.Student with { Prerequisites = r.Student.Prerequisites with { SportExemptSemesters = semesters, PermanentSportExemption = permanent } } }); }
        Assert.Equal("HJ 3, 4", Exempt([4, 3], Knowledge.No).Sport); Assert.Equal("HJ 1–4 (dauerhaft)", Exempt([1, 2, 3, 4], Knowledge.Yes).Sport);
        Assert.True(Exempt(null, Knowledge.Yes).IsSportExempt); Assert.Contains("fehlen", Exempt(null, Knowledge.Yes).Sport);
    }

    // Nutzerentscheidung 26.12.2026: „keine Sportbefreiung“ needs no click, only the exemptions are entered.
    [AvaloniaFact]
    public void SportExemptionIsPrefilledAndStaysUntouchedByOtherChanges()
    {
        var root = Path.Combine(Path.GetTempPath(), "gsm-sport-ui-" + Guid.NewGuid());
        var workspace = new TeacherWorkspace(root); workspace.Create(TestData.WorkflowCatalog, "demo-beratung"); workspace.Update(workspace.Active! with { Step = YearSetupStep.Complete });
        using (var db = workspace.OpenActive())
            db.SaveStudent(new(SchemaVersions.StudentRecord, new(Guid.NewGuid(), "demo-001", "Demo Eins", "10a", 2029, DepartureStatus.Active, PriorEducation.Unknown), "", "10a/Eins.Demo", false, 1, "demo-beratung", DateTimeOffset.UtcNow, null), null);
        var window = new TeacherWindow(root) { Width = 1400, Height = 900 };
        try
        {
            window.Show(); window.UpdateLayout();
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            T Named<T>(string name) where T : Control => window.GetLogicalDescendants().OfType<T>().Distinct().Single(c => c.Name == name);
            void Open() { typeof(TeacherWindow).GetMethod("OpenStudent", flags)!.Invoke(window, ["demo-001"]); window.UpdateLayout(); }
            void Save() { Named<Button>("SavePrerequisites").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); window.UpdateLayout(); }
            PriorEducation Stored() => ((IAdministrationStore)typeof(TeacherWindow).GetField("store", flags)!.GetValue(window)!).Students().Single().Student.Prerequisites;
            Open(); Assert.Equal("keine", Named<TextBox>("PrereqSportSemesters").Text); Assert.Equal(Knowledge.No, Named<ComboBox>("PrereqPermanentSport").SelectedItem);
            // Another change must not turn „no entry“ into an entry: delivered files and settled hints would become outdated.
            Named<ComboBox>("PrereqImp").SelectedItem = Knowledge.Yes; Save();
            Assert.Equal(Knowledge.Yes, Stored().InformaticsImp); Assert.Null(Stored().SportExemptSemesters); Assert.Equal(Knowledge.Unknown, Stored().PermanentSportExemption);
            // „Ja“ empties the prefilled „keine“; without semesters the exemption stays open instead of counting as none.
            Open(); Named<ComboBox>("PrereqPermanentSport").SelectedItem = Knowledge.Yes; Assert.Equal("", Named<TextBox>("PrereqSportSemesters").Text); Save();
            Assert.Null(Stored().SportExemptSemesters); Assert.Equal(Knowledge.Yes, Stored().PermanentSportExemption);
            Open(); Named<TextBox>("PrereqSportSemesters").Text = "1, 2, 3, 4"; Save(); Assert.Equal([1, 2, 3, 4], Stored().SportExemptSemesters!.Value.ToArray());
            // Taken back: from now on it is an explicit entry.
            Open(); Named<ComboBox>("PrereqPermanentSport").SelectedItem = Knowledge.No; Named<TextBox>("PrereqSportSemesters").Text = ""; Save();
            Assert.Empty(Stored().SportExemptSemesters!.Value); Assert.Equal(Knowledge.No, Stored().PermanentSportExemption);
        }
        finally { window.Close(); Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [AvaloniaFact]
    public void OverviewWorkListOpensFilteredViewsAndPrintoutsSitInOneMenu()
    {
        var root = Path.Combine(Path.GetTempPath(), "gsm-worklist-ui-" + Guid.NewGuid());
        var workspace = new TeacherWorkspace(root);
        workspace.Create(TestData.WorkflowCatalog, "demo-beratung");
        workspace.Update(workspace.Active! with { Step = YearSetupStep.Complete });
        using (var db = workspace.OpenActive())
        {
            db.SaveStudent(new(SchemaVersions.StudentRecord, new(Guid.NewGuid(), "demo-001", "Demo Eins", "10a", 2029, DepartureStatus.Active, PriorEducation.Unknown),
                "", "10a/Eins.Demo", false, 1, "demo-beratung", DateTimeOffset.UtcNow, null), null);
            db.SaveStudent(new(SchemaVersions.StudentRecord, new(Guid.NewGuid(), "demo-002", "Demo Zwei", "10b", 2029, DepartureStatus.Active, PriorEducation.Unknown),
                "", "10b/Zwei.Demo", false, 1, "demo-beratung", DateTimeOffset.UtcNow, null), null);
            new GsmKurswahl.Application.TeacherSession(db, TestData.WorkflowCatalog, "demo-beratung").Save(TestData.Choice with
            {
                Selections = [TestData.Select(TestData.WorkflowCatalog.Offers.Single(o => o.Id == "D-LF"))]
            }, null, RevisionSource.TeacherEdit, "Synthetischer Ausgangsstand mit nur einem Leistungsfach");
        }
        var window = new TeacherWindow(root) { Width = 1400, Height = 900 };
        try
        {
            window.Show(); window.UpdateLayout();
            IEnumerable<T> All<T>() where T : Control => window.GetLogicalDescendants().OfType<T>().Distinct();
            T Named<T>(string name) where T : Control => All<T>().Single(c => c.Name == name);
            void Settle() { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }
            void Click(string label) { All<Button>().Single(b => b.Content?.ToString() == label).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Settle(); }
            void ClickNamed(string name) { Named<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Settle(); }
            int Rows() => Named<StackPanel>("ResultRows").Children.OfType<Border>().Count();

            // Navigation names say what the pages are for.
            Assert.Contains(All<Button>(), b => b.Content?.ToString() == "Wahl organisieren");
            Assert.Contains(All<Button>(), b => b.Content?.ToString() == "Kurswahlen bearbeiten");
            Assert.DoesNotContain(All<Button>(), b => b.Content?.ToString() is "Wahl" or "Kurswahlen");

            Assert.Equal("1", Named<TextBlock>("WorkMissingChoicesCount").Text);
            Assert.Equal("1", Named<TextBlock>("WorkViolationsCount").Text);
            // A rule violation is corrected; it is no re-election by itself.
            Assert.Equal("✓ 0", Named<TextBlock>("WorkReselectionsCount").Text);
            // Nothing to do: shown as done, nothing to open.
            Assert.Equal("✓ 0", Named<TextBlock>("WorkReviewsCount").Text);
            Assert.False(Named<Button>("WorkReviews").IsEnabled);
            Assert.Equal("2", Named<TextBlock>("WorkIncompleteRecordsCount").Text);

            ClickNamed("WorkMissingChoices");
            Assert.Equal((int)GsmKurswahl.Application.ChoiceStateFilter.WithoutChoice, Named<ComboBox>("ResultsStatusFilter").SelectedIndex);
            Assert.Equal(1, Rows());
            Assert.True(Named<Button>("ResultOpen_demo-002").IsVisible);
            Assert.True(Named<Button>("PrintMenu").IsVisible);
            var menu = (MenuFlyout)Named<Button>("PrintMenu").Flyout!;
            Assert.Equal(["PrintOverview", "PrintControlSheets", "PrintCourseLists", "PrintReselections", "PrintReselectionsWord"], menu.Items.OfType<MenuItem>().Select(i => i.Name!).ToArray());
            Assert.DoesNotContain(All<Button>(), b => b.Name == "PrintOverview");

            Click("Übersicht");
            ClickNamed("WorkViolations");
            Assert.Equal((int)GsmKurswahl.Application.ChoiceStateFilter.Violation, Named<ComboBox>("ResultsStatusFilter").SelectedIndex);
            Assert.Equal(1, Rows());
            Assert.True(Named<Button>("ResultOpen_demo-001").IsVisible);

            Click("Übersicht");
            ClickNamed("WorkIncompleteRecords");
            Assert.True(Named<Expander>("ImportReviewExpander").IsExpanded);
            Assert.Equal(1, Named<ComboBox>("ImportReviewGapFilter").SelectedIndex);
            Assert.Equal(2, All<Grid>().Count(g => g.Name?.StartsWith("ImportReviewRow_") == true));
        }
        finally
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.Close();
            try { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); } catch { }
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [AvaloniaFact]
    public void StudentDetailsKeepUnsavedInputWhileFilteringAndAskBeforeSwitching()
    {
        var root = Path.Combine(Path.GetTempPath(), "gsm-student-detail-ui-" + Guid.NewGuid());
        var workspace = new TeacherWorkspace(root); workspace.Create(TestData.WorkflowCatalog, "demo-beratung");
        workspace.Update(workspace.Active! with { Step = YearSetupStep.Complete });
        using (var db = workspace.OpenActive())
        {
            db.SaveStudent(new(SchemaVersions.StudentRecord, new(Guid.NewGuid(), "demo-001", "Demo Eins", "10a", 2029, DepartureStatus.Active, PriorEducation.Unknown), "", "10a/Eins.Demo", false, 1, "demo-beratung", DateTimeOffset.UtcNow, null), null);
            db.SaveStudent(new(SchemaVersions.StudentRecord, new(Guid.NewGuid(), "demo-002", "Demo Zwei", "10b", 2029, DepartureStatus.Active, PriorEducation.Unknown), "", "10b/Zwei.Demo", false, 1, "demo-beratung", DateTimeOffset.UtcNow, null), null);
        }
        var window = new TeacherWindow(root) { Width = 1400, Height = 900 };
        var closed = false;
        window.Closed += (_, _) => closed = true;
        try
        {
            window.Show(); window.UpdateLayout();
            IEnumerable<T> All<T>() where T : Control => window.GetLogicalDescendants().OfType<T>().Distinct();
            T Named<T>(string name) where T : Control => All<T>().Single(c => c.Name == name);
            void Settle() { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }
            void Click(string label) { All<Button>().Single(b => b.Content?.ToString() == label).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Settle(); }
            Window? Dialog() => window.OwnedWindows.SingleOrDefault(w => w.Name == "UnsavedStudentDialog");
            void Answer(string name) { Dialog()!.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Settle(); }
            string Header() => Named<Expander>("PersonEditor").Header?.ToString() ?? "";
            void Open(int index) { All<Button>().Where(b => b.Content?.ToString() == "Öffnen").ElementAt(index).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Settle(); }

            Click("Wahl organisieren"); Click("Schülerbestand");
            Open(0);
            Assert.Contains("Demo Eins", Header());
            Settle();
            // Opening alone is no change.
            Named<TextBox>("RosterFilter").Text = "Demo"; Settle();
            Assert.Null(Dialog());

            Named<TextBox>("PrereqLanguages").Text = "E, F"; Settle();
            Named<TextBox>("RosterFilter").Text = "Demo E"; Settle();
            Named<TextBox>("RosterFilter").Text = ""; Settle();
            Assert.Equal("E, F", Named<TextBox>("PrereqLanguages").Text);

            // Another person: cancel keeps the input, discard switches.
            Open(1);
            Assert.NotNull(Dialog());
            Answer("UnsavedCancel");
            Assert.Contains("Demo Eins", Header());
            Assert.Equal("E, F", Named<TextBox>("PrereqLanguages").Text);
            Open(1);
            Answer("UnsavedDiscard");
            Assert.Contains("Demo Zwei", Header());

            // Saving a section clears the state; leaving the page then asks nothing.
            Named<TextBox>("PrereqLanguages").Text = "E"; Settle();
            Named<Button>("SavePrerequisites").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Settle();
            Click("Kursplanung");
            Assert.Null(Dialog());
            Assert.Contains(All<Expander>(), e => e.Name == "PlanningLegend");

            // Leaving the page and closing the window with unsaved input ask first.
            Click("Wahl organisieren"); Click("Schülerbestand");
            Open(0);
            Named<TextBox>("PrereqLanguages").Text = "L"; Settle();
            Click("Kursplanung");
            Answer("UnsavedCancel");
            Assert.Equal("L", Named<TextBox>("PrereqLanguages").Text);
            window.Close(); Settle();
            Assert.False(closed);
            Answer("UnsavedDiscard");
            Assert.True(closed);
        }
        finally
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            if (!closed) { foreach (var owned in window.OwnedWindows.ToArray()) owned.Close(); window.Close(); }
            try { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); } catch { }
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [AvaloniaFact]
    public void PedagogicalNetworkFlowShowsHintsCreatesBundleAndReopensPackageWorkspace()
    {
        var root = Path.Combine(Path.GetTempPath(), "gsm-paed-flow-" + Guid.NewGuid());
        var sourceRoot = Path.Combine(root, "source");
        TeacherWindow? sourceWindow = null;
        TeacherWindow? pkgWindow = null;
        TeacherWindow? reopenedWindow = null;
        try
        {
            var workspace = new TeacherWorkspace(sourceRoot);
            workspace.Create(TestData.WorkflowCatalog, "demo-beratung");
            workspace.Update(workspace.Active! with { Step = YearSetupStep.Complete });
            using (var db = workspace.OpenActive())
            {
                db.SaveStudent(new(SchemaVersions.StudentRecord,
                    new(Guid.NewGuid(), "demo-001", "Demo Eins", "10a", 2029, DepartureStatus.Active, PriorEducation.Unknown),
                    "", "10a/Eins.Demo", false, 1, "demo-beratung", DateTimeOffset.UtcNow, null), null);
            }

            sourceWindow = new TeacherWindow(sourceRoot) { Width = 1400, Height = 900 };
            sourceWindow.Show();
            sourceWindow.UpdateLayout();

            IEnumerable<T> AllIn<T>(TeacherWindow w) where T : Control => w.GetLogicalDescendants().OfType<T>().Distinct();
            T NamedIn<T>(TeacherWindow w, string name) where T : Control => AllIn<T>(w).Single(c => c.Name == name);
            void ClickIn(TeacherWindow w, string label)
            {
                AllIn<Button>(w).Single(b => b.Content?.ToString() == label).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                w.UpdateLayout();
            }

            ClickIn(sourceWindow, "Wahl organisieren");
            ClickIn(sourceWindow, "Schülerdateien verteilen");
            Assert.Contains(AllIn<TextBlock>(sourceWindow), t => t.Text?.Contains("im pädagogischen Netz") == true);
            Assert.True(NamedIn<Expander>(sourceWindow, "TransferOutExpander").IsExpanded);
            Assert.Contains(AllIn<Button>(sourceWindow), b => b.Name == "ExportTransferBundle");
            Assert.Contains(AllIn<Button>(sourceWindow), b => b.Content?.ToString() == "Nur Transportdatei speichern …");

            ClickIn(sourceWindow, "Wahl organisieren");
            ClickIn(sourceWindow, "Kurswahlen einsammeln");
            var cleanupHint = NamedIn<Border>(sourceWindow, "PostCollectionCleanupHint");
            Assert.Contains(cleanupHint.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text?.Contains("löschen") == true);
            var backExpander = NamedIn<Expander>(sourceWindow, "TransferBackExpander");
            Assert.Contains(backExpander.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text?.Contains("löschen") == true);

            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            sourceWindow.Close();
            sourceWindow = null;
            try { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); } catch { }

            var teacherDir = Path.Combine(root, "TeacherApp");
            Directory.CreateDirectory(teacherDir);
            File.WriteAllText(Path.Combine(teacherDir, "GsmKurswahl.TeacherApp.exe"), "synthetic-exe");
            File.WriteAllText(Path.Combine(teacherDir, TeacherProgramLease.FileName), "held");
            var classRoot = Path.Combine(root, "Synthetische Klassen");
            File.WriteAllBytes(Path.Combine(teacherDir, SchoolDefaults.FileName), System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(
                new SchoolDefaults(1, classRoot, ""), DocumentJson.Options));

            var studentDir = Path.Combine(root, "StudentApp");
            Directory.CreateDirectory(studentDir);
            File.WriteAllText(Path.Combine(studentDir, "GsmKurswahl.StudentApp.exe"), "synthetic-student");
            File.WriteAllText(Path.Combine(studentDir, "hostfxr.dll"), "synthetic-hostfxr");
            File.WriteAllText(Path.Combine(studentDir, "GsmKurswahl.StudentApp.runtimeconfig.json"),
                """{"runtimeOptions":{"includedFrameworks":[{"name":"Microsoft.NETCore.App","version":"10.0.14"}]}}""");

            var pkgZip = Path.Combine(root, "paket.zip");
            using (var db = new TeacherWorkspace(sourceRoot).OpenActive())
            {
                PedagogicalTransferPackage.Export(new TeacherWorkspace(sourceRoot).Active!, db, pkgZip, teacherDir, studentDir);
            }

            var extracted = Path.Combine(root, "extracted");
            System.IO.Compression.ZipFile.ExtractToDirectory(pkgZip, extracted);
            var pkgWorkspaceRoot = Path.Combine(extracted, PedagogicalTransferPackage.WorkspaceFolderName);

            pkgWindow = new TeacherWindow(pkgWorkspaceRoot, extracted) { Width = 1400, Height = 900 };
            pkgWindow.Show();
            pkgWindow.UpdateLayout();
            Assert.Contains(AllIn<TextBlock>(pkgWindow), t => t.Text == "Transportstand prüfen");

            ClickIn(pkgWindow, "Transportstand übernehmen und öffnen");
            Assert.True(File.Exists(Path.Combine(pkgWorkspaceRoot, "verwaltung.db")));
            Assert.Contains(AllIn<TextBlock>(pkgWindow), t => t.Text?.Contains("3 · Schülerdateien verteilen (im pädagogischen Netz)") == true);
            Assert.False(NamedIn<Expander>(pkgWindow, "TransferOutExpander").IsExpanded);
            Assert.Equal(classRoot, NamedIn<TextBox>(pkgWindow, "DistributionRoot").Text);

            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            pkgWindow.Close();
            pkgWindow = null;
            try { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); } catch { }

            reopenedWindow = new TeacherWindow(pkgWorkspaceRoot, extracted) { Width = 1400, Height = 900 };
            reopenedWindow.Show();
            reopenedWindow.UpdateLayout();
            Assert.Contains(AllIn<TextBlock>(reopenedWindow), t => t.Text == "Ihr aktueller Jahrgang");
            Assert.DoesNotContain(AllIn<TextBlock>(reopenedWindow), t => t.Text == "Transportstand prüfen");
        }
        finally
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            sourceWindow?.Close();
            pkgWindow?.Close();
            reopenedWindow?.Close();
            try { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); } catch { }
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }
}
