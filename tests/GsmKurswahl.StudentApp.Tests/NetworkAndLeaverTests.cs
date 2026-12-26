using System.Reflection;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using GsmKurswahl.AdministrationStorage;
using GsmKurswahl.Application;
using GsmKurswahl.Domain;
using GsmKurswahl.Storage;
using GsmKurswahl.TeacherApp;
using GsmKurswahl.Tests;

namespace GsmKurswahl.StudentApp.Tests;

// Nutzerauftrag 26.12.2026: missing program, leavers, time before the deadline and the administration network. Synthetic persons only.
public sealed class NetworkAndLeaverTests
{
    private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;

    private sealed class Setup : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "gsm-net-" + Guid.NewGuid().ToString("N")[..12]);
        public TeacherWindow Window { get; private set; } = null!;
        public string Homes => Path.Combine(Root, "homes");
        /// <param name="supplied">Profile and offer lie in the folders already; otherwise the persons are only imported.</param>
        public Setup(DateOnly? deadline = null, bool supplied = true, string program = "", params (string Id, DepartureStatus Status)[] persons)
        {
            var catalog = TestData.WorkflowCatalog with { SubmissionDeadline = deadline }; var workspace = new TeacherWorkspace(Root); workspace.Create(catalog, "demo-beratung");
            workspace.Update(workspace.Active! with { Step = supplied ? YearSetupStep.Complete : YearSetupStep.Mapping, SubmissionDeadline = deadline });
            File.WriteAllBytes(Path.Combine(Root, SchoolDefaults.FileName), JsonSerializer.SerializeToUtf8Bytes(new SchoolDefaults(1, Homes, program), DocumentJson.Options));
            using (var db = workspace.OpenActive())
                foreach (var (id, status) in persons)
                {
                    Directory.CreateDirectory(Home(id));
                    var record = new StudentRecord(SchemaVersions.StudentRecord, new(Guid.NewGuid(), id, "Person " + id[^3..] + ", Demo", "10a", 2029, status, PriorEducation.Unknown), "", supplied ? Home(id) : "10a/" + id, supplied, 1, "demo-beratung", DateTimeOffset.UtcNow, null);
                    db.SaveStudent(record, null);
                    if (supplied) { var service = new ProfileDistribution(db); Assert.Equal("verteilt", service.Distribute(record, service.Issue(record), catalog).Status); }
                }
            Open();
        }
        public void Open() { Window = new TeacherWindow(Root) { Width = 1400, Height = 900 }; Window.Show(); Window.UpdateLayout(); }
        public string Home(string id) => Path.Combine(Homes, "10a", id);
        public string ChoiceFile(string id) => Path.Combine(StudentFolderLayout.Data(Home(id)), "aktuell.json");
        public void Choose(string id, int revision = 1, params string[] oral) => File.WriteAllBytes(ChoiceFile(id), JsonDocuments.WriteChoice(Finished with { StudentId = id, Revision = revision, PlannedOralSubjects = oral.Length == 0 ? Finished.PlannedOralSubjects : [.. oral] }));
        public IEnumerable<T> All<T>() where T : Control => Window.GetLogicalDescendants().OfType<T>().Distinct();
        public T Named<T>(string name) where T : Control => All<T>().Single(c => c.Name == name);
        public bool Shows(string text) => All<TextBlock>().Any(t => t.Text?.Contains(text) == true);
        public T Get<T>(string field) => (T)typeof(TeacherWindow).GetField(field, Hidden)!.GetValue(Window)!;
        public string Status => Get<TextBlock>("status").Text ?? "";
        public SqliteAdministrationStore Store => Get<SqliteAdministrationStore>("store");
        public object? Call(string method, params object[] arguments) { var result = typeof(TeacherWindow).GetMethods(Hidden).Single(m => m.Name == method && m.GetParameters().Length == arguments.Length).Invoke(Window, arguments); Window.UpdateLayout(); return result; }
        public async Task Press(string name) { All<Button>().Single(b => b.Name == name || b.Content?.ToString() == name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Settle(); }
        public async Task Collect() { await Settle(); await (Task)Call("CollectAutomatically")!; await Settle(); }
        public async Task Settle() { for (var i = 0; i < 500; i++) { await Task.Delay(10); Avalonia.Threading.Dispatcher.UIThread.RunJobs(); if (i > 4 && !Get<bool>("collecting") && !Get<bool>("busy")) break; } Window.UpdateLayout(); }
        public void Reopen() { Window.Close(); Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Open(); }
        public void Dispose() { TestWindows.CloseDiscarding(Window); Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(Root, true); }
    }
    // Everything compulsory, 42 courses, two oral subjects: nothing is missing.
    private static readonly CourseChoice Finished = TestData.Choice with
    {
        GraduationYear = 2029, PlannedOralSubjects = ["G", "BIO"],
        Selections = [.. new[] { "D-LF", "M-LF", "E-LF", "BIO-BF", "CH-BF", "G-BF", "BK-BF", "ETH-BF", "SP-BF", "GK-BF", "GEO-BF", "PSY-WF" }.Where(id => TestData.WorkflowCatalog.Offers.Any(o => o.Id == id)).Select(id => TestData.Select(TestData.WorkflowCatalog.Offers.Single(o => o.Id == id)))]
    };
    private static readonly (string, DepartureStatus)[] Two = [("demo-001", DepartureStatus.Active), ("demo-002", DepartureStatus.Active)];
    private static DateOnly InDays(int days) => DateOnly.FromDateTime(DateTime.Today).AddDays(days);

    [AvaloniaFact]
    public async Task PersonWithoutTheProgramIsReportedAndStaysOpen()
    {
        var program = Path.Combine(Path.GetTempPath(), "gsm-program-" + Guid.NewGuid().ToString("N")[..12]); Directory.CreateDirectory(program);
        try
        {
            File.WriteAllText(Path.Combine(program, "GsmKurswahl.StudentApp.exe"), "neu"); File.WriteAllText(Path.Combine(program, "hostfxr.dll"), "x");
            File.WriteAllText(Path.Combine(program, "GsmKurswahl.StudentApp.runtimeconfig.json"), """{"runtimeOptions":{"includedFrameworks":[{"name":"Microsoft.NETCore.App","version":"10.0.14"}]}}""");
            using var s = new Setup(supplied: false, program: program, persons: Two);
            var foreign = Path.Combine(StudentFolderLayout.Program(s.Home("demo-002")), "GsmKurswahl.StudentApp.exe"); Directory.CreateDirectory(Path.GetDirectoryName(foreign)!); File.WriteAllText(foreign, "fremd");
            await s.Settle(); s.Window.JumpToWorkflowStep(2); s.Named<RadioButton>("NetworkPupil").IsChecked = true; s.Call("PrepareDelivery"); await s.Press("2 Zuordnungen bestätigen und Schülerdateien verteilen");
            Assert.True(s.Shows("1 von 2 Schülerdateien verteilt.")); Assert.True(s.Shows("Person 002, Demo: Das Schülerprogramm fehlt")); // in the open, not behind an expander
            Assert.Equal(YearSetupStep.Mapping, new TeacherWorkspace(s.Root).Active!.Step);
            // Tried again after the cause is gone, everything is there.
            File.Delete(foreign); s.Call("PrepareDelivery"); await s.Press("2 Zuordnungen bestätigen und Schülerdateien verteilen");
            Assert.True(s.Shows("2 von 2 Schülerdateien verteilt.")); Assert.True(File.Exists(StudentFolderLayout.Launcher(s.Home("demo-002")))); Assert.Equal(YearSetupStep.Complete, new TeacherWorkspace(s.Root).Active!.Step);
            // The program itself cannot be read: nothing at all is written.
            File.Delete(Path.Combine(program, "hostfxr.dll")); var before = s.Store.DistributionLog().Length; s.Call("ShowPage", "profiles"); s.Call("PrepareDelivery"); await s.Press("2 Zuordnungen bestätigen und Schülerdateien verteilen");
            Assert.Contains("Es wurde nichts verteilt", s.Status); Assert.Equal(before, s.Store.DistributionLog().Length);
        }
        finally { Directory.Delete(program, true); }
    }

    [AvaloniaFact]
    public async Task ConfirmedLeaverWithoutChoiceStopsNeitherCollectionNorCourseLists()
    {
        using var s = new Setup(InDays(-1), persons: [("demo-001", DepartureStatus.Active), ("demo-002", DepartureStatus.Active), ("demo-003", DepartureStatus.ConfirmedDeparture)]);
        s.Choose("demo-001"); s.Choose("demo-002"); await s.Collect(); s.Call("ShowPage", "collection");
        Assert.Equal("2 von 2 Kurswahlen eingelesen", s.Named<TextBlock>("CollectionProgressSummary").Text); Assert.Contains("1 bestätigter Abgänger (Person 003, Demo)", s.Named<TextBlock>("CollectionLeavers").Text);
        Assert.Contains("mitgeräumt: Person 003, Demo", ((TextBlock)s.Named<Border>("FinalCollectionState").Child!).Text); Assert.False(s.Named<CheckBox>("FinalCollectionIncludeMissing").IsVisible);
        Assert.Equal(["demo-001", "demo-002"], Array.ConvertAll((StudentRecord[])s.Call("DistributableStudents")!, r => r.Student.ExternalStudentId));
        s.Named<CheckBox>("FinalCollectionConfirm").IsChecked = true; await s.Press("FinalCollection");
        Assert.StartsWith("3 von 3 Schülerordnern geräumt.", s.Named<TextBlock>("FinalCollectionSummary").Text); Assert.False(Directory.Exists(StudentFolderLayout.Root(s.Home("demo-003"))));
        s.Call("ShowPage", "start"); Assert.DoesNotContain("noch nicht gewählt", s.Named<TextBlock>("NextTaskText").Text); Assert.True(s.Shows("dazu 1 bestätigter Abgänger"));
        s.Call("ShowResults"); Assert.True(s.Shows("nicht mitgezählt: 1 bestätigter Abgänger")); Assert.Contains(s.All<Button>(), b => b.Name == "ResultOpen_demo-003"); // still there to take the mark back
    }

    /// <summary>
    /// The same stock once with and once without confirmed leavers (one finished, one unfinished, one without a choice and abroad).
    /// No page may show another number, except where it names them.
    /// </summary>
    [AvaloniaFact]
    public async Task ConfirmedLeaversChangeNoFigureOnAnyPage()
    {
        async Task<string[]> Figures(bool withLeavers)
        {
            (string Id, DepartureStatus Status)[] persons = [("demo-001", DepartureStatus.Active), ("demo-002", DepartureStatus.Active), ("demo-003", DepartureStatus.Active)];
            if (withLeavers) persons = [.. persons, ("demo-007", DepartureStatus.ConfirmedDeparture), ("demo-008", DepartureStatus.ConfirmedDeparture), ("demo-009", DepartureStatus.ConfirmedDeparture)];
            using var s = new Setup(InDays(-1), persons: persons);
            foreach (var id in new[] { "demo-003", "demo-009" })
                if (s.Store.Students().SingleOrDefault(r => r.Student.ExternalStudentId == id) is { } r)
                    s.Store.SaveStudent(r with { Student = r.Student with { ClassName = "10 Ausland" }, Version = r.Version + 1 }, r.Version);
            s.Choose("demo-001"); if (withLeavers) { s.Choose("demo-007"); File.WriteAllBytes(s.ChoiceFile("demo-008"), JsonDocuments.WriteChoice(Finished with { StudentId = "demo-008", Selections = [Finished.Selections[0]], PlannedOralSubjects = [] })); }
            await s.Collect(); var found = new List<string>();
            void Look(string page)
            {
                s.Window.UpdateLayout();
                foreach (var text in s.All<Control>().Select(c => c switch { TextBlock t => t.Text, Button { Content: string b } => b, Expander { Header: string h } => h, _ => null }).OfType<string>().Where(t => !t.StartsWith("Automatisch"))) // what was read, not the progress; see the next test
                    foreach (var part in System.Text.RegularExpressions.Regex.Split(text, @" · |; |, davon |(?<=[.:]) |\n"))
                        if (part.Any(char.IsAsciiDigit) && !part.Contains("Abgänger") && !persons.Any(p => part.Contains("Person " + p.Id[^3..])) && !part.Contains(s.Root) && !System.Text.RegularExpressions.Regex.IsMatch(part, @"\d\d:\d\d|^10|planungsrelevant aus"))
                            found.Add(page + ": " + part);
            }
            foreach (var page in new[] { "start", "profiles", "collection" }) { s.Call("ShowPage", page); Look(page); }
            foreach (var page in new[] { "Wahl organisieren", "Kursplanung", "ASV-Abgleich" }) { await s.Press(page); Look(page); }
            s.Call("ShowPage", "import"); found.Add(s.Named<TextBlock>("AbroadSummary").Text!.Split(" · nicht")[0]); found.Add((string)s.Named<Expander>("AbroadExpander").Header!);
            s.Call("ShowResults"); found.Add(s.All<TextBlock>().Select(t => t.Text ?? "").Single(t => t.Contains("Personen angezeigt · ")).Split(" · nicht")[0].Split("angezeigt")[1].Split(". Name")[0]);
            return [.. found.Order(StringComparer.Ordinal)];
        }
        var without = await Figures(false); Assert.True(without.Length > 20); Assert.Contains("1 Auslandsschüler · 1 mit unbekannten Klasse-10-Angaben · 1 ohne erfasste Kurswahl", without);
        Assert.Equal(without, await Figures(true));
    }
    [AvaloniaFact]
    public async Task ReadChoicesOfConfirmedLeaversAreNamedSoTheNumbersMatch()
    {
        using var s = new Setup(InDays(-1), persons: [("demo-001", DepartureStatus.Active), ("demo-002", DepartureStatus.ConfirmedDeparture)]);
        s.Choose("demo-001"); s.Choose("demo-002"); await s.Collect();
        Assert.StartsWith("Automatische Sammlung: 2 neue Wahlen, davon 1 von einem bestätigten Abgänger.", s.Status);
        s.Choose("demo-002", 2, "G", "CH"); await s.Collect(); Assert.StartsWith("Automatische Sammlung: 1 neue Wahl von einem bestätigten Abgänger.", s.Status);
    }
    [AvaloniaFact]
    public async Task BeforeTheDeadlineTilesAndNextStepAgreeAndChangedFilesAreDistributedAgain()
    {
        using var s = new Setup(InDays(5), persons: Two); s.Choose("demo-001"); s.Choose("demo-002"); await s.Collect();
        string Next() { s.Call("ShowPage", "start"); return s.All<TextBlock>().First(t => t.Text?.StartsWith("Als Nächstes · Schritt") == true).Text!; }
        string State(int step) { s.Call("ShowPage", "collection"); return s.Named<TextBlock>("WorkflowState" + (step - 1)).Text!; }
        Assert.StartsWith("Als Nächstes · Schritt 4", Next()); Assert.Equal(("Erledigt", "Aktueller Schritt", "Noch offen"), (State(3), State(4), State(5)));
        var record = s.Store.Students().First(); s.Store.SaveStudent(record with { Version = 2, Student = record.Student with { Prerequisites = record.Student.Prerequisites with { ContinuousBilingual = Knowledge.Yes } } }, 1);
        Assert.StartsWith("Als Nächstes · Schritt 3", Next()); Assert.True(s.Shows("Eine Person braucht neue Schülerdateien")); Assert.True(s.Shows("1 / 2")); Assert.Equal("Zustellungen offen", State(3)); Assert.NotEqual("Erledigt", State(4));
    }

    [AvaloniaFact]
    public async Task AdministrationNetworkNeitherWarnsNorOffersToClear()
    {
        using var s = new Setup(InDays(-1), persons: Two); s.Choose("demo-001"); s.Choose("demo-002"); await s.Collect(); Assert.Equal(2, s.Store.Students().Count(r => s.Store.History(r.Student.ExternalStudentId).Length == 1));
        s.Window.Close(); Directory.Move(s.Homes, s.Homes + "-weg"); s.Reopen(); await s.Collect(); s.Call("ShowPage", "collection");
        Assert.Contains("im Verwaltungsnetz normal", s.Named<TextBlock>("CollectionState").Text); Assert.DoesNotContain("Automatische Sammlung", s.Status); Assert.DoesNotContain("Hinweis", s.Named<TextBlock>("CollectionState").Text);
        Assert.Contains("nur im pädagogischen Netz", ((TextBlock)s.Named<Border>("FinalCollectionState").Child!).Text);
        s.Named<CheckBox>("FinalCollectionConfirm").IsChecked = true; await s.Press("FinalCollection"); Assert.Contains("nur im pädagogischen Netz", s.Status);
        s.Call("ShowPage", "start"); Assert.DoesNotContain(s.All<Button>(), b => b.Content?.ToString() == "Schülerordner noch räumen");
        // Folders are back (one computer for everything, or the drive was only gone for a moment).
        Directory.Move(s.Homes + "-weg", s.Homes); await s.Collect(); s.Call("ShowPage", "collection"); Assert.StartsWith("Automatisch eingelesen", s.Named<TextBlock>("CollectionState").Text);
    }

    [AvaloniaFact]
    public async Task TheSameHintDoesNotReplaceTheLastMessageEveryMinute()
    {
        using var s = new Setup(persons: Two); s.Choose("demo-001"); Directory.Delete(s.Home("demo-002"), true); await s.Collect(); Assert.Contains("1 Hinweis", s.Status);
        var kind = typeof(TeacherWindow).Assembly.GetTypes().First(t => t.Name == "FeedbackKind"); s.Call("SetStatus", "Eigene Meldung", Enum.Parse(kind, "Success"));
        await s.Collect(); Assert.Equal("Eigene Meldung", s.Status); s.Call("ShowPage", "collection"); Assert.True(s.Shows("Person 002, Demo: Der Schülerordner ist nicht erreichbar"));
        s.Choose("demo-001", 2, "G", "CH"); await s.Collect(); Assert.Contains("1 neue Wahl", s.Status); // something new is told at once
    }

    [AvaloniaFact]
    public async Task SheetsCoverEverybodyStillOpenAfterSeveralCancellations()
    {
        using var s = new Setup(InDays(-1), persons: [.. Two, ("demo-003", DepartureStatus.ConfirmedDeparture)]); foreach (var id in new[] { "demo-001", "demo-002", "demo-003" }) s.Choose(id); await s.Collect();
        async Task Cancel(string offer) { s.Call("ShowPlanning"); await s.Press("CancelOffer_" + offer); await s.Press("CancelConfirm"); }
        string[] Sheets() => [.. Directory.GetDirectories(Path.Combine(s.Root, "Nachwahlboegen"))]; int Pages(string folder) { using var zip = System.IO.Compression.ZipFile.OpenRead(Directory.GetFiles(folder, "*.docx").Single()); using var reader = new StreamReader(zip.GetEntry("word/document.xml")!.Open()); return System.Text.RegularExpressions.Regex.Matches(reader.ReadToEnd(), "<w:sectPr").Count; } // one section per person
        s.Call("ShowPlanning"); await s.Press("CancelOffer_CH_BF"); Assert.True(s.Shows("Personen mit diesem Kurs: 2 und 1 bestätigter Abgänger.")); Assert.True(s.Shows("bestätigter Abgänger, keine Nachwahl"));
        await s.Press("CancelConfirm"); Assert.Contains("bei 3 Personen entfernt. 2 Personen brauchen eine Nachwahl", s.Status); Assert.Equal(2, Pages(Sheets().Single()));
        await Cancel("BIO_LF"); Assert.Single(Sheets()); // nobody had it: no new folder, no error
        s.Call("ShowPlanning"); await s.Press("Nachwahlbögen jetzt erstellen"); Assert.StartsWith("Nachwahlbögen für alle 2 Personen", s.Status); Assert.Equal(2, Sheets().Length);
        Assert.DoesNotContain(s.All<Button>(), b => b.Name == "PlanningRedistribute"); await s.Press("PlanningEditReselections");
        Assert.Equal((int)ChoiceStateFilter.ReselectionOpen, s.Named<ComboBox>("ResultsStatusFilter").SelectedIndex); Assert.Equal(2, s.Named<StackPanel>("ResultRows").Children.Count);
    }

    [AvaloniaFact]
    public async Task ChangedOfferAsksForNewFilesOnlyWhilePupilsStillChoose()
    {
        using var s = new Setup(InDays(5), persons: Two); s.Choose("demo-001"); await s.Collect();
        void Change(string offer) { s.Call("ShowPlanning"); s.Named<TabControl>("PlanningTabs").SelectedIndex = 2; s.Window.UpdateLayout(); s.Named<CheckBox>("PlanningCancel_" + offer).IsChecked = true; }
        async Task Apply() { await s.Press("Streichung nur simulieren"); s.Named<CheckBox>("PlanningConfirm").IsChecked = true; await s.Press("Geprüfte Angebotsänderung im Lehrerbestand übernehmen"); }
        Change("BIO_LF"); await Apply(); Assert.Contains("Verteilen Sie das neue Angebot", s.Status); Assert.Contains(s.All<Button>(), b => b.Name == "PlanningRedistribute");
        var year = s.Get<TeacherWorkspace>("workspace"); year.Update(year.Active! with { SubmissionDeadline = InDays(-1) }); s.Choose("demo-002"); await s.Collect();
        Change("CH_BF"); await Apply(); Assert.Contains("Zu verteilen ist nichts mehr", s.Status); Assert.DoesNotContain(s.All<Button>(), b => b.Name == "PlanningRedistribute");
    }

    [AvaloniaFact]
    public async Task DismissedConflictStaysDismissedAfterARestart()
    {
        using var s = new Setup(InDays(-1), persons: Two); s.Choose("demo-001"); s.Choose("demo-002"); await s.Collect();
        var active = s.Store.History("demo-001").Last(); new TeacherSession(s.Store, TestData.WorkflowCatalog, "demo-beratung").Save(active.Snapshot, active.Id, RevisionSource.TeacherEdit, "Synthetische Beratung");
        s.Choose("demo-001", 2, "G", "CH"); await s.Collect(); s.Call("ShowPage", "collection"); Assert.True(s.Named<Border>("CollectionConflictSection").IsVisible);
        await s.Press("Ausgewählte Konflikte verwerfen (Stand der Beratung bleibt)"); Assert.False(s.Named<Border>("CollectionConflictSection").IsVisible); Assert.Contains("1 Konflikt verworfen", s.Status);
        s.Reopen(); await s.Collect(); s.Call("ShowPage", "collection"); Assert.False(s.Named<Border>("CollectionConflictSection").IsVisible); Assert.Equal(["G", "BIO"], s.Store.History("demo-001").Last().Snapshot.PlannedOralSubjects.ToArray());
        s.Named<CheckBox>("FinalCollectionConfirm").IsChecked = true; await s.Press("FinalCollection"); Assert.StartsWith("2 von 2 Schülerordnern geräumt.", s.Named<TextBlock>("FinalCollectionSummary").Text);
    }
}
