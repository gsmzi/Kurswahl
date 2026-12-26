using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using GsmKurswahl.AdministrationStorage;

namespace GsmKurswahl.TeacherApp;

// Nutzerauftrag 23.12.2026: the stock is backed up by itself, and the way back is offered where it is needed.
public sealed partial class TeacherWindow
{
    private static readonly TimeSpan BackupCheckInterval = TimeSpan.FromMinutes(30);
    private DateTime nextBackupCheck;
    private string? backupProblem;

    private static string Moment(DateTime at) => at.ToString("dd.MM.yyyy, HH:mm", CultureInfo.InvariantCulture) + " Uhr";

    /// <summary>
    /// The backup of the day, on opening and from the timer (a program left open over night, persons imported after the
    /// start). A failure never keeps the year from opening; it stays visible and is tried again later.
    /// </summary>
    private bool SaveDailyBackup()
    {
        if (store is not SqliteAdministrationStore stock || session is null || workspace?.Active is not { } year || DateTime.Now < nextBackupCheck) return false;
        nextBackupCheck = DateTime.Now + BackupCheckInterval;
        backupProblem = null;
        try
        {
            // Nobody there yet, nothing to save. On the first day the list is imported right afterwards: look again with the
            // next tick, not only half an hour later.
            if (stock.Students().IsEmpty) { nextBackupCheck = default; return false; }
            return TransferBackups.WriteDaily(workspace.Root, DateTime.Now, year with { Catalog = session.Catalog }, stock) is not null;
        }
        catch (Exception ex) { backupProblem = ex.Message; return false; }
    }
    /// <summary>A short session: whoever imported the list and closes at once still gets a backup for this day.</summary>
    private void BackupOnClosing()
    {
        try { nextBackupCheck = default; SaveDailyBackup(); }
        catch (Exception) { } // closing must always work; the next start tries again and reports a problem
    }
    private void CheckBackupWhileOpen()
    {
        if (busy || collecting || DateTime.Now < nextBackupCheck) return;
        SaveDailyBackup();
        if (backupProblem is not null && feedbackKind != FeedbackKind.Error) SetStatus(BackupProblemStatus, FeedbackKind.Warning);
    }
    private const string BackupProblemStatus = "Der Jahrgang ist geöffnet, aber die automatische Sicherung von heute fehlt. Grund und nächster Schritt stehen unter „Einstellungen“.";

    private Border BackupProblemCard()
    {
        var content = new StackPanel { Spacing = 6 };
        content.Children.Add(new TextBlock { Text = "Die automatische Sicherung von heute fehlt", FontWeight = FontWeight.SemiBold, Foreground = Red, TextWrapping = TextWrapping.Wrap });
        content.Children.Add(Text(StockLoss(new InvalidDataException()) is { } loss
            ? loss + ". Bitte nicht weiterarbeiten. Schließen Sie das Programm und öffnen Sie es wieder: Gibt es eine Sicherung, bietet es sie dann an. Sonst fragen Sie die IT nach der Serversicherung dieser Datei."
            : "Bestätigte Änderungen werden weiter gespeichert, es gibt davon heute nur keine zweite Kopie. Versuchen Sie es hier noch einmal oder speichern Sie den Jahrgang unter „Einstellungen“ → „Jahrgang sichern …“ an einem anderen Ort."));
        content.Children.Add(new TextBlock { Text = "Meldung: " + backupProblem, Foreground = Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap });
        var retry = Compact(Button("Erneut sichern", () =>
        {
            nextBackupCheck = default; var saved = SaveDailyBackup();
            if (visiblePage == "settings") ShowSettings(); else UpdateDashboard();
            if (backupProblem is { } reason) throw new InvalidOperationException(reason);
            SetStatus(saved ? "Sicherung von heute gespeichert." : "Für heute gibt es bereits eine Sicherung.", FeedbackKind.Success);
        }));
        retry.Name = "RetryBackup"; content.Children.Add(retry);
        return new() { Name = "BackupProblem", Background = RedSoft, BorderBrush = Red, BorderThickness = new Thickness(4, 1, 1, 1), CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 10), Child = content };
    }

    /// <summary>
    /// Says in plain words that the stock is lost, or null for everything else: in use by another program, unreachable
    /// drive, newer format. In those cases the stock still exists and must not be replaced.
    /// </summary>
    private string? StockLoss(Exception cause)
    {
        if (workspace?.Active is not { } year || cause is IOException and not FileNotFoundException) return null;
        try
        {
            if (File.Exists(year.DatabasePath))
                return SqliteAdministrationStore.IsDamaged(year.DatabasePath) ? "Die Datei mit dem Lehrerbestand ist beschädigt: " + year.DatabasePath : null;
            var reachable = Directory.Exists(Path.GetDirectoryName(year.DatabasePath))
                || Path.GetFullPath(year.DatabasePath).StartsWith(Path.TrimEndingDirectorySeparator(workspace.Root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            return reachable ? "Die Datei mit dem Lehrerbestand fehlt: " + year.DatabasePath : null;
        }
        catch (Exception) { return null; }
    }
    private Border RestoreCard()
    {
        var content = new StackPanel { Spacing = 8 };
        content.Children.Add(Heading("Bestand aus einer Sicherung zurückholen"));
        AutomaticBackup? latest = null;
        try { latest = TransferBackups.Latest(workspace!.Root, workspace.Active!.Catalog.GraduationYear); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        if (latest is null)
            content.Children.Add(Text("Im Unterordner „Sicherungen“ liegt keine automatische Sicherung, die sich öffnen lässt. Fragen Sie die IT nach der Serversicherung dieser Datei, oder öffnen Sie unter „Speicherort und Einstellungen“ eine selbst gespeicherte Transportdatei."));
        else
        {
            content.Children.Add(Text($"Die letzte automatische Sicherung ist vom {Moment(latest.At)}. Was danach geändert wurde, fehlt darin. Hat die IT eine neuere Serversicherung der Datei, ist diese besser. Eine beschädigte Datei wird nicht gelöscht, sondern im Unterordner „Sicherungen“ aufgehoben."));
            var open = Primary(Button("Letzte Sicherung prüfen und öffnen", () => ShowTransferPreview(latest.Path, null)));
            open.Name = "RestoreBackup"; content.Children.Add(open);
        }
        return new() { Name = "RestoreCard", Background = YellowSoft, BorderBrush = Brush.Parse("#C48723"), BorderThickness = new Thickness(4, 1, 1, 1), CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 10), Child = content };
    }

    private const string BackupRule = "Das Programm sichert den Jahrgang von selbst: an jedem Tag, an dem es geöffnet ist, einmal, und bevor ein Stand aus dem anderen Netz ihn ersetzt. Die Sicherungen liegen im Unterordner „Sicherungen“. Nach 30 Tagen bleibt je Monat nur die letzte. Selbst gespeicherte Dateien löscht das Programm nie."
        + " Die Sicherungen liegen auf demselben Laufwerk wie der Bestand. Fällt das Laufwerk aus, hilft nur eine Kopie an einem anderen Ort: „Jahrgang sichern …“ oder die Serversicherung der IT.";
    private string BackupSummary()
    {
        try
        {
            var summary = TransferBackups.Summary(workspace!.Root);
            // German text, so a comma on every computer, whatever its language is.
            var size = Math.Max(0.1, summary.Bytes / 1048576d).ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',');
            return (summary.Count == 0 ? "Automatische Sicherungen: noch keine. " : $"Automatische Sicherungen: {summary.Count} · zusammen {size} MB. ") + BackupRule;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return "Automatische Sicherungen: Ordner gerade nicht lesbar. " + BackupRule; }
    }
    /// <summary>Every automatic backup of the open year, so nobody has to search files to look at an earlier state.</summary>
    private Expander? BackupHistory()
    {
        if (workspace?.Active is not { } year) return null;
        AutomaticBackup[] backups;
        try { backups = [.. TransferBackups.Find(workspace.Root).Where(b => b.Year == year.Catalog.GraduationYear).OrderByDescending(b => b.At)]; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        if (backups.Length == 0) return null;
        var list = new StackPanel { Spacing = 4, Margin = new Thickness(12) };
        list.Children.Add(Text("Öffnen zeigt zuerst, was dadurch verloren ginge. Ersetzt wird erst nach Ihrer Bestätigung, und der jetzige Stand wird vorher gesichert."));
        foreach (var backup in backups)
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("190,230,Auto"), HorizontalAlignment = HorizontalAlignment.Left };
            var kind = new TextBlock { Text = backup.Daily ? "tägliche Sicherung" : "vor dem Ersetzen", Foreground = Muted, VerticalAlignment = VerticalAlignment.Center };
            var open = Compact(Button("Ansehen …", () => ShowTransferPreview(backup.Path, null)));
            Grid.SetColumn(kind, 1); Grid.SetColumn(open, 2);
            row.Children.Add(new TextBlock { Text = Moment(backup.At), VerticalAlignment = VerticalAlignment.Center }); row.Children.Add(kind); row.Children.Add(open);
            list.Children.Add(row);
        }
        return new() { Name = "BackupHistory", Header = $"Früheren Stand von Abitur {year.Catalog.GraduationYear} zurückholen ({backups.Length} {(backups.Length == 1 ? "Sicherung" : "Sicherungen")})", IsExpanded = false, HorizontalAlignment = HorizontalAlignment.Stretch, Content = list };
    }
}
