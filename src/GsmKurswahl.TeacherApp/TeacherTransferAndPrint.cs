using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using GsmKurswahl.AdministrationStorage;
using GsmKurswahl.Application;
using GsmKurswahl.Domain;
using GsmKurswahl.ImportExport;

namespace GsmKurswahl.TeacherApp;

public sealed partial class TeacherWindow
{
    private Expander? transferBackExpander;

    private Control NetworkTransferHint(bool returning)
    {
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(new TextBlock
        {
            Text = returning
                ? "1. Hier im pädagogischen Netz: den Stand speichern und die Datei mitnehmen.\n2. Im Verwaltungsnetz: das gewohnte Lehrerprogramm öffnen, „Einstellungen“ → „Transportdatei öffnen …“. Der dortige Stand wird vorher automatisch gesichert.\n3. Im Verwaltungsnetz prüfen, ob gleich viele Wahlen eingelesen sind wie hier.\n4. Erst dann hier das Programm schließen und den ganzen Paketordner sowie die ZIP-Datei löschen. Sie enthalten Schülerdaten."
                : "1. Paket hier speichern. Es enthält Lehrerprogramm, Schülerprogramm und den ganzen Jahrgang.\n2. ZIP-Datei ins pädagogische Netz mitnehmen und dort vollständig in einen eigenen Ordner auf Laufwerk U: entpacken. Lokale Ordner der Rechner werden beim Neustart gelöscht.\n3. Im entpackten Ordner „Lehrerprogramm starten.cmd“ öffnen und den Stand übernehmen.\n4. Dort auf dieser Seite weitermachen. Hier im Verwaltungsnetz nichts mehr ändern, bis der Stand zurück ist.",
            TextWrapping = TextWrapping.Wrap, Foreground = Muted, FontSize = 13
        });
        var actions = new WrapPanel { Orientation = Orientation.Horizontal };
        if (returning)
        {
            var exportBack = Primary(Button("Stand für Verwaltungsnetz speichern …", () => ExportTransfer(true)));
            exportBack.Margin = new Thickness(0, 0, 8, 6);
            actions.Children.Add(exportBack);
        }
        else
        {
            var exportBundle = Primary(Button("Paket für pädagogisches Netz speichern (.zip inkl. Programm) …", ExportPedagogicalPackage,
                "Erstellt eine ZIP-Datei mit Lehrerprogramm, selbstenthaltendem Schülerprogramm (falls vorhanden), Transportstand (.gsm-transfer), Startdatei und Anleitung für das pädagogische Netz."));
            exportBundle.Name = "ExportTransferBundle";
            exportBundle.Margin = new Thickness(0, 0, 8, 6);
            actions.Children.Add(exportBundle);

            var exportOut = Button("Nur Transportdatei speichern …", () => ExportTransfer(false),
                "Selten nötig. Speichert nur die .gsm-transfer-Datei, falls das Lehrerprogramm im pädagogischen Netz bereits vorhanden ist.");
            exportOut.Margin = new Thickness(0, 0, 8, 6);
            actions.Children.Add(exportOut);
        }
        var openTransfer = Button("Transportdatei öffnen …", ImportTransfer);
        openTransfer.Margin = new Thickness(0, 0, 0, 6);
        actions.Children.Add(openTransfer);
        panel.Children.Add(actions);
        if (returning)
            panel.Children.Add(Help("Kann ich zwischendurch schon einen Stand mitnehmen?", "Ja. Sie können den Stand jederzeit speichern und im Verwaltungsnetz öffnen, um die bisherigen Wahlen dort anzusehen. Ändern Sie dort aber noch nichts: Der nächste mitgebrachte Stand ersetzt ihn. Zum reinen Ansehen ist kein Wechsel nötig – oben unter „Stand der Wahlen“ sehen Sie alle Wahlen auch hier im pädagogischen Netz."));
        else
            panel.Children.Add(Help("Wozu die anderen beiden Knöpfe?", "„Nur Transportdatei speichern …“ genügt, wenn das Lehrerprogramm im anderen Netz schon vorhanden ist. „Transportdatei öffnen …“ übernimmt einen Stand, den Sie aus dem anderen Netz mitgebracht haben. Eine Transportdatei enthält Schülerliste, Fachangebot, alle Wahlen und die Historie."));
        var expander = new Expander
        {
            Name = returning ? "TransferBackExpander" : "TransferOutExpander",
            Header = returning
                ? "5 · Stand zurück ins Verwaltungsnetz bringen"
                : "Paket für das pädagogische Netz erstellen",
            IsExpanded = !returning && !InPedagogicalPackage,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Content = SubtleCard(panel, 12)
        };
        if (returning) transferBackExpander = expander;
        return expander;
    }

    private Task ExportTransfer() => ExportTransfer(false);

    private async Task ExportTransfer(bool returning)
    {
        Ready();
        if (collecting) throw new InvalidOperationException("Einsammeln läuft noch. Bitte danach erneut sichern.");
        if (collections.Length > 0) throw new InvalidOperationException("Bitte zuerst die offenen Einsammelkonflikte klären; diese Vorschau ist noch nicht im Verwaltungsbestand gespeichert.");
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = returning ? "Jahrgang für Rückwechsel ins Verwaltungsnetz sichern" : "Jahrgang für Netzwechsel sichern",
            DefaultExtension = "gsm-transfer",
            SuggestedFileName = $"Abitur-{session!.Catalog.GraduationYear}-{DateTime.Now:yyyyMMdd-HHmmss}.gsm-transfer"
        });
        var path = file?.TryGetLocalPath(); if (path is null) return;
        WorkspaceTransfer.Export(workspace!.Active! with { Catalog = session!.Catalog }, (SqliteAdministrationStore)store!, path);
        SetStatus(returning
            ? $"Stand gespeichert ({BuildDashboard().Choices} Kurswahlen): {path}. Jetzt im Verwaltungsnetz unter Einstellungen → „Transportdatei öffnen …“ laden und die Zahl der Wahlen vergleichen. Erst danach hier den Paketordner löschen."
            : $"Transportdatei gespeichert: {path}. Im anderen Netz im Lehrerprogramm über „Transportdatei öffnen …“ laden.",
            FeedbackKind.Success);
    }

    private async Task ExportPedagogicalPackage()
    {
        Ready();
        if (collecting) throw new InvalidOperationException("Einsammeln läuft noch. Bitte danach erneut sichern.");
        if (collections.Length > 0) throw new InvalidOperationException("Bitte zuerst die offenen Einsammelkonflikte klären; diese Vorschau ist noch nicht im Verwaltungsbestand gespeichert.");
        if (store is not SqliteAdministrationStore sql) throw new InvalidOperationException("Paket-Export ist nur aus einem gespeicherten Lehrerbestand möglich.");

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Paket inkl. Programm für pädagogisches Netz speichern",
            DefaultExtension = "zip",
            SuggestedFileName = $"GSM-Kurswahl-Paedagogisches-Netz-Abitur-{session!.Catalog.GraduationYear}-{DateTime.Now:yyyyMMdd-HHmmss}.zip",
            FileTypeChoices = [new FilePickerFileType("Paket für pädagogisches Netz (.zip)") { Patterns = ["*.zip"] }]
        });
        var path = file?.TryGetLocalPath(); if (path is null) return;

        var year = workspace!.Active! with { Catalog = session!.Catalog };
        var effectiveStudentProgram = EffectiveProgramDirectory();
        PedagogicalPackageResult? result = null;
        await RunWithProgress(100, async report =>
        {
            result = await Task.Run(() => PedagogicalTransferPackage.Export(
                year,
                sql,
                path,
                AppContext.BaseDirectory,
                effectiveStudentProgram,
                (done, total, text) => Dispatcher.UIThread.Post(() =>
                    report((int)Math.Round(100.0 * done / Math.Max(1, total)), text))));
        });
        if (result is null) return;

        var extras = new List<string>
        {
            result.StudentIncluded ? "inkl. Schülerprogramm" : "ohne Schülerprogramm (kein selbstenthaltender StudentApp-Ordner gefunden)"
        };
        if (!result.TeacherSelfContained)
            extras.Add("Hinweis: Lehrerprogramm benötigt im Zielnetz eine installierte .NET-10-Desktop-Laufzeit");
        SetStatus($"Paket für das pädagogische Netz gespeichert: {result.ArchivePath} ({string.Join("; ", extras)}). Im pädagogischen Netz vollständig in einen eigenen Ordner im persönlichen Laufwerk (U:) entpacken und „{PedagogicalTransferPackage.StarterFileName}“ starten."
            + (result.StudentIncluded ? "" : " Achtung: Ohne Schülerprogramm können die Schüler nicht wählen. Tragen Sie seinen Ordner in Schritt 1 unter „Erweitert“ ein und speichern Sie das Paket noch einmal."), result.StudentIncluded ? FeedbackKind.Success : FeedbackKind.Warning);
    }

    private async Task ImportTransfer()
    {
        ClearError();
        var path = await Pick("Jahrgang nach Netzwechsel öffnen", "Transportdatei", "*.gsm-transfer"); if (path is null) return;
        ShowTransferPreview(path, null);
    }

    private StockGap? ReplacedStockGap(string path, int graduationYear)
    {
        if (workspace?.Document.Years.FirstOrDefault(y => y.Catalog.GraduationYear == graduationYear) is not { } replaced || !File.Exists(replaced.DatabasePath)) return null;
        if (SqliteAdministrationStore.IsDamaged(replaced.DatabasePath)) return null; // nothing left to compare with
        if (store is SqliteAdministrationStore open && workspace.Active?.Catalog.GraduationYear == graduationYear) return WorkspaceTransfer.MissingInFile(open, path);
        using var other = new SqliteAdministrationStore(replaced.DatabasePath);
        return WorkspaceTransfer.MissingInFile(other, path);
    }

    private void ShowTransferPreview(string path, string? targetWorkspaceRoot)
    {
        var manifest = WorkspaceTransfer.Inspect(path);
        if (workspace?.Active is null)
        {
            visiblePage = "new";
            heading.Text = "Transportstand übernehmen";
            RebuildNavigation();
            UpdateWorkflowProgress();
            UpdateVisualNavigation();
        }
        var backup = targetWorkspaceRoot is not null || workspace is null ? null : TransferBackups.Find(workspace.Root).FirstOrDefault(b => string.Equals(b.Path, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase));
        var panel = new StackPanel { Spacing = 12 };
        Intro(panel, backup is null ? "Transportstand prüfen" : "Sicherung prüfen", $"Abitur {manifest.Year.Catalog.GraduationYear} · gesichert {manifest.CreatedAt.LocalDateTime:g} · Angebot {manifest.Year.Catalog.Version}");
        var gap = targetWorkspaceRoot is null ? ReplacedStockGap(path, manifest.Year.Catalog.GraduationYear) : null;
        panel.Children.Add(Text(backup is not null
            ? $"Abitur {backup.Year} bekommt wieder genau den Stand vom {Moment(backup.At)}. Andere Jahrgänge bleiben unverändert. Was jetzt da ist, wird vorher im Unterordner „Sicherungen“ aufgehoben." + (gap is { IsEmpty: true } ? " Der Vergleich zeigt: Ihr jetziger Stand enthält nichts, was in dieser Sicherung fehlt." : "")
            : targetWorkspaceRoot is not null
            ? $"Dieser Stand stammt aus dem mitgelieferten Paket und wird lokal im Unterordner „{Path.GetFileName(targetWorkspaceRoot)}“ geöffnet. Er enthält den ganzen Jahrgang mit allen bisherigen Wahlen."
            : workspace is not null
                ? $"Dieser Stand wird für Abitur {manifest.Year.Catalog.GraduationYear} direkt in die aktuelle Arbeitsmappe übernommen. Alle übrigen Abiturjahrgänge bleiben unverändert erhalten. Ein bereits vorhandener Stand dieses Jahrgangs wird zuvor automatisch als .gsm-transfer im Unterordner „Sicherungen“ gesichert."
                : "Dieser Stand wird als neuer lokaler Verwaltungsbestand geöffnet. Der bisherige Bestand bleibt erhalten."));
        // A wrong or older file is the easiest way to lose work: compare before anything is replaced.
        CheckBox? replaceAnyway = null;
        if (gap is { IsEmpty: false })
        {
            var parts = new[] { (gap.Choices, "Kurswahlen"), (gap.MasterData, "Stammdaten"), (gap.Other, "Nachwahl, Klärungen, Planung und Archiv") }.Where(x => x.Item1 > 0).Select(x => $"{x.Item2}: {x.Item1}");
            replaceAnyway = new CheckBox { Name = "TransferReplaceAnyway", Content = "Trotzdem ersetzen; ich weiß, dass diese Änderungen danach nur noch in der Sicherung stehen" };
            var warning = new StackPanel { Spacing = 8 };
            warning.Children.Add(new TextBlock { Text = "Achtung: Ihr jetziger Stand enthält Änderungen, die in " + (backup is null ? "dieser Datei" : "dieser Sicherung") + " fehlen", FontWeight = FontWeight.SemiBold, Foreground = Red, TextWrapping = TextWrapping.Wrap });
            warning.Children.Add(Text("Fehlende Änderungen – " + string.Join(" · ", parts) + (gap.LatestChoice is { } latest ? $". Letzte Kurswahl-Änderung: {latest.LocalDateTime:dd.MM.yyyy, HH:mm} Uhr." : ".")
                + (backup is null ? " Vielleicht ist es eine ältere Datei, oder in diesem Netz wurde inzwischen weitergearbeitet. Prüfen Sie Datum und Datei, bevor Sie fortfahren." : " Holen Sie den früheren Stand nur zurück, wenn Sie auf diese Änderungen verzichten wollen.")));
            warning.Children.Add(replaceAnyway);
            panel.Children.Add(new Border { Name = "TransferLossWarning", Background = RedSoft, BorderBrush = Red, BorderThickness = new Thickness(4, 1, 1, 1), CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 10), Child = warning });
        }
        panel.Children.Add(Primary(Button(backup is null ? "Transportstand übernehmen und öffnen" : "Diesen Stand zurückholen", () =>
        {
            if (replaceAnyway is { IsChecked: not true }) throw new InvalidOperationException("Ihr jetziger Stand enthält neuere Änderungen. Bitte erst die Warnung prüfen und das Häkchen setzen.");
            if (collecting) throw new InvalidOperationException("Einsammeln läuft noch. Bitte kurz warten.");
            if (targetWorkspaceRoot is null && workspace is not null)
            {
                var released = false;
                try
                {
                    WorkspaceTransfer.ImportInto(workspace, path, manifest, () =>
                    {
                        released = true;
                        collectionTimer.Stop();
                        store?.Dispose();
                        store = null;
                        session = null;
                    });
                }
                catch
                {
                    if (released && store is null) OpenActiveYear();
                    throw;
                }
                OpenActiveYear();
                if (backup is null && workspace.Active?.Step == YearSetupStep.Complete && store is not null && session is not null)
                {
                    if (NextStep(BuildDashboard()).Target == TeacherTarget.Distribution) ShowPage("profiles");
                }
                SetStatus(backup is not null ? $"Sicherung vom {Moment(backup.At)} geöffnet ({BuildDashboard().Choices} Kurswahlen). Bitte prüfen, was seitdem geändert wurde. Der vorherige Stand liegt im Unterordner „Sicherungen“."
                    : $"Transportstand für Abitur {manifest.Year.Catalog.GraduationYear} übernommen ({BuildDashboard().Choices} Kurswahlen); der bisherige Stand wurde gesichert. Kommt die Datei aus dem pädagogischen Netz, vergleichen Sie diese Zahl mit der Anzeige dort und löschen Sie danach dort den Paketordner.", FeedbackKind.Success);
                return;
            }
            var root = targetWorkspaceRoot ?? Path.Combine(TeacherWorkspace.DefaultRoot, "Netzwechsel", $"Abitur-{manifest.Year.Catalog.GraduationYear}-" + Guid.NewGuid().ToString("N"));
            if (targetWorkspaceRoot is not null && Directory.Exists(root) && !Directory.EnumerateFileSystemEntries(root).Any())
                Directory.Delete(root);
            var next = WorkspaceTransfer.Import(path, root, manifest);
            if (targetWorkspaceRoot is null && explicitWorkspaceRoot is null)
                new TeacherWorkspaceLocation(TeacherWorkspace.DefaultRoot).Remember(next.Root);
            workspace = next;
            OpenActiveYear();
            if (workspace.Active?.Step == YearSetupStep.Complete && store is not null && session is not null)
            {
                if (NextStep(BuildDashboard()).Target == TeacherTarget.Distribution) ShowPage("profiles");
            }
            SetStatus(targetWorkspaceRoot is not null
                ? "Transportstand im Paketordner lokal geöffnet. Jetzt im pädagogischen Netz das Schülerlaufwerk prüfen und Schülerdateien verteilen."
                : "Transportstand lokal geöffnet. Vor Verteilung/Einsammeln das Schülerlaufwerk prüfen. "
                    + (explicitWorkspaceRoot is null ? "Dieser Stand wird beim nächsten Start wieder geöffnet." : "Teststarter öffnet erneut seinen Demo-Bestand; diesen Transportstand bei Bedarf über Einstellungen öffnen."),
                FeedbackKind.Success);
        })));
        panel.Children.Add(Button("Abbrechen", () => { if (workspace?.Active is not null && store is null) LoadWorkspace(); else ShowCurrentStep(); }));
        pageHost.Content = Scroll(panel);
    }

    private static void WriteNew(string path, byte[] bytes)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var moved = false;
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { stream.Write(bytes); stream.Flush(true); }
            AdministrationFile.Replace(temp, path, path + ".bak");
            moved = true;
        }
        finally { if (!moved && File.Exists(temp)) File.Delete(temp); }
    }
    private async Task PrintPlanning(PlanningDocument document)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { Title = "Wahlzahlen als PDF speichern und zum Drucken öffnen", DefaultExtension = "pdf",
            SuggestedFileName = $"Wahlzahlen-{document.Catalog.GraduationYear}-{DateTime.Now:yyyyMMdd-HHmmss}.pdf" });
        var path = file?.TryGetLocalPath(); if (path is null) return;
        var filter = document.IncludeExpectedDepartures ? "Mit voraussichtlichen Abgängern" : "Ohne voraussichtliche Abgänger";
        WriteNew(path, PlanningPrint.Demand(document.Catalog.GraduationYear, document.Name + $" | Stand {document.CreatedAt.LocalDateTime:g}" + (document.IsScenario ? " | Szenario" : ""), filter + "; bestätigte Abgänger ausgeschlossen", PlanningPresentation.DemandTable(document), document.Catalog));
        SetStatus("PDF gespeichert: " + path + ". Im PDF-Programm auf Papier drucken (Strg+P).", FeedbackKind.Success);
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception ex) { SetStatus((status.Text ?? "") + " Automatisches Öffnen nicht möglich: " + ex.Message, FeedbackKind.Warning); }
    }
    private string[] OpenCancellations(TeacherState state)
    {
        var id = state.Record.Student.ExternalStudentId;
        return [.. CancelledCourses.Open(store!.History(id), session!.Catalog, state.RequiresReselection, (store as SqliteAdministrationStore)?.ReselectionCompletedAt(id))];
    }
    /// <summary>One sheet, the same wherever it is printed: the cancelled courses, what is missing now and until when.</summary>
    private ReselectionPrintItem ReselectionItem(TeacherState state)
    {
        var cancelled = OpenCancellations(state);
        var guidance = DocumentGuidance.BuildReselection(state.Record, state.Active!.Snapshot, session!.Catalog, cancelled);
        return new(state.Record, state.Active.Snapshot, cancelled)
        {
            Steps = [.. guidance.Steps.Select(x => new ReselectionStep(x.Heading, x.Text, x.Options))],
            SummaryNote = guidance.SummaryNote,
            Deadline = state.ReselectionDeadline is { } due ? DateOnly.FromDateTime(due.LocalDateTime) : null
        };
    }
    /// <summary>Whoever has to choose again, and whoever lost a course without having to: they learn about it from the sheet.</summary>
    private bool NeedsReselectionSheet(TeacherState state) => !state.HasLeft && state.Active is not null && (state.RequiresReselection || OpenCancellations(state).Length > 0);

    /// <param name="only">The persons of the cancellation just made; without it everybody who is still open.</param>
    private (string Folder, int Count)? CreateReselectionSheets(IReadOnlySet<string>? only = null)
    {
        Ready();
        var items = YearStates().Where(s => only?.Contains(s.Record.Student.ExternalStudentId) != false && NeedsReselectionSheet(s)).Select(ReselectionItem).ToArray();
        if (items.Length == 0) return null;
        var folder = Path.Combine(workspace!.Root, "Nachwahlboegen", DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        var fileName = "Nachwahlboegen-Abitur-" + session!.Catalog.GraduationYear;
        WriteNew(Path.Combine(folder, fileName + ".pdf"), PlanningPrint.Reselections(items, session.Catalog));
        WriteNew(Path.Combine(folder, fileName + ".docx"), ReselectionWord.Render(items, session.Catalog));
        return (folder, items.Length);
    }
    private void OpenReselectionFolder()
    {
        var folder = Path.Combine(workspace!.Root, "Nachwahlboegen");
        if (!Directory.Exists(folder)) throw new InvalidOperationException("Noch keine Nachwahlbögen erstellt.");
        Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
    }
}
