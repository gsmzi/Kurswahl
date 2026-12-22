using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using GsmKurswahl.AdministrationStorage;
using GsmKurswahl.Application;
using GsmKurswahl.Domain;
using GsmKurswahl.TeacherApp;
using GsmKurswahl.Tests;

namespace GsmKurswahl.StudentApp.Tests;

public sealed class PlanningWindowTests
{
    [AvaloniaFact]
    public void PlanningPreviewRequiresConfirmationAndReopensCommittedCatalog()
    {
        var root = Path.Combine(Path.GetTempPath(), "gsm-planning-ui-" + Guid.NewGuid());
        var workspace = new TeacherWorkspace(root); workspace.Create(TestData.WorkflowCatalog, "demo-beratung");
        workspace.Update(workspace.Active! with { Step = YearSetupStep.Complete });
        using (var store = workspace.OpenActive())
        {
            foreach (var (id, name) in new[] { ("demo-001", "Demo Eins"), ("demo-002", "Demo Zwei") })
            {
            store.SaveStudent(new(SchemaVersions.StudentRecord, new(Guid.NewGuid(), id, name, "10a", 2029, DepartureStatus.Active, PriorEducation.Unknown), "", "", false, 1, "demo-beratung", DateTimeOffset.UtcNow, null), null);
            new TeacherSession(store, TestData.WorkflowCatalog, "demo-beratung").Save(TestData.Choice with
            { StudentId = id, Selections = [TestData.Select(TestData.WorkflowCatalog.Offers.Single(o => o.Id == "BIO-LF"))] }, null, RevisionSource.StudentSubmission, "Demo Abgabe");
            }
        }
        var window = new TeacherWindow(root);
        try
        {
            void Click(string label)
            {
                window.GetLogicalDescendants().OfType<Button>().Distinct().Single(b => b.Content?.ToString() == label).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.UpdateLayout();
            }
            T Control<T>(string name) where T : Avalonia.Controls.Control => window.GetLogicalDescendants().OfType<T>().Distinct().Single(c => c.Name == name);
            window.Show(); Click("Kursplanung");
            var store = (SqliteAdministrationStore)typeof(TeacherWindow).GetField("store", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
            Assert.DoesNotContain(window.GetLogicalDescendants().OfType<NumericUpDown>(), c => c.Name == "PlanningGroupSize");
            window.UpdateLayout();
            Control<TabControl>("PlanningTabs").SelectedIndex = 1;
            Click("Planungsstand unveränderlich speichern");
            Assert.Single(store.PlanningDocuments());
            Control<TabControl>("PlanningTabs").SelectedIndex = 2;
            Assert.DoesNotContain(window.GetLogicalDescendants().OfType<CheckBox>(), c => c.Name is "PlanningCancel_D_LF" or "PlanningCancel_M_LF" or "PlanningCancel_G_BF");
            Control<CheckBox>("PlanningCancel_BIO_LF").IsChecked = true; Click("Streichung nur simulieren");
            Assert.Single(store.History("demo-001"));
            Assert.Contains(Control<StackPanel>("PlanningImpact").GetLogicalDescendants().OfType<TextBlock>(), t => t.Text == "Demo Eins");
            Assert.DoesNotContain(window.GetLogicalDescendants().OfType<TextBox>(), c => c.Name == "PlanningReason");
            Click("Geprüfte Angebotsänderung im Lehrerbestand übernehmen"); Assert.Single(store.History("demo-001"));
            Control<CheckBox>("PlanningConfirm").IsChecked = true;
            Click("Geprüfte Angebotsänderung im Lehrerbestand übernehmen");
            Assert.Equal(2, store.History("demo-001").Length);
            Assert.Single(Directory.GetFiles(Path.Combine(root, "Nachwahlboegen"), "*.pdf", SearchOption.AllDirectories));
            var word = Assert.Single(Directory.GetFiles(Path.Combine(root, "Nachwahlboegen"), "*.docx", SearchOption.AllDirectories));
            using (var zip = System.IO.Compression.ZipFile.OpenRead(word))
            using (var xml = zip.GetEntry("word/document.xml")!.Open())
            {
                var document = System.Xml.Linq.XDocument.Load(xml);
                System.Xml.Linq.XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
                Assert.Equal(2, document.Descendants(w + "sectPr").Count());
                Assert.Equal(4, document.Descendants(w + "tbl").Count()); // per person: table to fill in and remaining courses
                // The name is part of the page header, so it is on every page of that person.
                string Header(int index) { using var part = zip.GetEntry($"word/gsm-header-{index}.xml")!.Open(); return System.Xml.Linq.XDocument.Load(part).ToString(); }
                Assert.Contains("Demo Eins", Header(0)); Assert.Contains("Demo Zwei", Header(1));
            }
            Assert.Equal(2, store.History("demo-002").Length);
            Assert.Equal(OfferStatus.Cancelled, new TeacherWorkspace(root).Active!.Catalog.Offers.Single(o => o.Id == "BIO-LF").Status);
            if (Environment.GetEnvironmentVariable("GSM_UI_SCREENSHOTS") is { Length: > 0 } screenshots)
            {
                Directory.CreateDirectory(screenshots); window.UpdateLayout();
                using var frame = window.CaptureRenderedFrame(); frame?.Save(Path.Combine(screenshots, "teacher-planning.png"));
            }
            window.Close();
            // Simulate a crash after the SQLite commit but before the workspace copy was synchronized.
            var staleWorkspace = new TeacherWorkspace(root);
            staleWorkspace.Update(staleWorkspace.Active! with { Catalog = TestData.WorkflowCatalog });
            window = new TeacherWindow(root); window.Show(); Click("Kursplanung");
            Assert.Equal(OfferStatus.Cancelled, new TeacherWorkspace(root).Active!.Catalog.Offers.Single(o => o.Id == "BIO-LF").Status);
            Control<TabControl>("PlanningTabs").SelectedIndex = 2; Assert.DoesNotContain(window.GetLogicalDescendants().OfType<CheckBox>(), c => c.Name == "PlanningCancel_BIO_LF");
            Click("Kurswahlen bearbeiten"); Click("Kursplanung"); Click("Hilfe"); Click("Kursplanung");
        }
        finally { window.Close(); Directory.Delete(root, true); }
    }
}
