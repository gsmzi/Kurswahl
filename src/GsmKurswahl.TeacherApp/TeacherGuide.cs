using System.Collections.Immutable;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using GsmKurswahl.AdministrationStorage;
using GsmKurswahl.Application;
using GsmKurswahl.Domain;

namespace GsmKurswahl.TeacherApp;

/// <summary>One step of the yearly workflow. Labels in „…“ are button or area names of this program (checked by a test).</summary>
public sealed record GuideStep(int Number, string Title, string Network, string Gist, ImmutableArray<string> Actions, string Done);

// The workflow explained inside the program (Nutzerwunsch 22.12.2026): the same eight steps on the overview, on the
// help page and as a hint on the page where the work is done, so no separate manual has to be read.
public sealed partial class TeacherWindow
{
    private const string AdminNetwork = "Verwaltungsnetz", PupilNetwork = "Pädagogisches Netz";
    public static readonly ImmutableArray<GuideStep> GuideSteps =
    [
        new(1, "Fächer auswählen", AdminNetwork, "Angebotene Leistungsfächer ankreuzen und Abgabetermin eintragen.",
            ["Mindestens drei Leistungsfächer ankreuzen. Jede Auswahl wird sofort gespeichert.",
             "Abgabetermin eintragen. Er steht im Schülerprogramm und auf dem Merkblatt und lässt sich später jederzeit ändern.",
             "Nur bei Bedarf: optionale Kurse anpassen und Koop- oder Aufsetzerkurse markieren."],
            "Fertig, sobald die Leistungsfächer stimmen. Nach der ersten Kurswahl sind Kurse nur noch über die Kursplanung änderbar."),
        new(2, "Schülerliste importieren", AdminNetwork, "ASV-Liste der Klassen 10 einlesen und die Angaben zur Vorbildung kontrollieren.",
            ["In ASV-BW die Liste „GSM Export für Kurswahl“ der Klassen 10 als Excel-Datei speichern. Die genaue Anleitung steht auf der Importseite.",
             "Die Datei auswählen, die Vorschau prüfen und die Personen übernehmen.",
             "Unbekannte Angaben zur Vorbildung ergänzen. Fehlen sie, zeigt das Schülerprogramm manche Fächer als ungeklärt.",
             "Wer vom Sport befreit ist, bei der Person eintragen, am besten vor dem Verteilen. Ohne Eintrag geht das Programm von keiner Befreiung aus."],
            "Fertig, wenn alle Personen da sind und keine Angaben mehr fehlen."),
        new(3, "Schülerdateien verteilen", PupilNetwork, "Mit dem Paket ins pädagogische Netz wechseln und jedem Schülerordner Programm und Profil geben.",
            ["Noch im Verwaltungsnetz: das Paket als ZIP speichern und ins pädagogische Netz mitnehmen. Es enthält Programm und Daten.",
             "Im pädagogischen Netz: das ZIP vollständig in einen eigenen Ordner auf Laufwerk U: entpacken und dort „Lehrerprogramm starten.cmd“ öffnen.",
             "Zielordner prüfen und verteilen. Jede Person erhält in ihrem Ordner den Unterordner „Kurswahl“.",
             "Merkblatt für Schüler drucken und austeilen. Darauf stehen Ordner, Startdatei und Abgabetermin."],
            "Fertig, wenn alle Schülerdateien verteilt sind. Bis Schritt 5 im Verwaltungsnetz nichts mehr ändern."),
        new(4, "Wahlen einsammeln", PupilNetwork, "Die Schüler wählen; das Programm liest ihre Wahlen automatisch ein.",
            ["Ist das Lehrerprogramm geöffnet, liest es neue Wahlen jede Minute ein. Es muss nicht dauernd laufen: Die Wahlen warten in den Schülerordnern.",
             "Der Stand der Wahlen zeigt je Klasse, wer fertig ist, wer erst angefangen hat und wer fehlt. Alle eingelesenen Wahlen lassen sich hier im pädagogischen Netz auch einzeln ansehen.",
             "Reicht die Zeit nicht: neuen Abgabetermin eintragen und erneut verteilen. Angefangene Wahlen bleiben erhalten.",
             "Nach dem Abgabetermin abschließend einsammeln. Erst dabei werden die Schülerordner geräumt. Wer noch nicht fertig ist, behält seinen Ordner."],
            "Fertig, wenn alle Wahlen eingesammelt und die Ordner geräumt sind."),
        new(5, "Stand zurückbringen", "Beide Netze", "Die Transportdatei aus dem pädagogischen Netz im Verwaltungsnetz öffnen.",
            ["Im pädagogischen Netz: den Stand für das Verwaltungsnetz als Transportdatei speichern und mitnehmen.",
             "Im Verwaltungsnetz: das gewohnte Lehrerprogramm starten und unter „Einstellungen“ die Transportdatei öffnen. Der bisherige Stand wird vorher automatisch gesichert.",
             "Vergleichen, ob die Zahl der eingelesenen Wahlen in beiden Netzen gleich ist.",
             "Danach im pädagogischen Netz den ganzen Paketordner und die ZIP-Datei löschen. Sie enthalten Schülerdaten."],
            "Fertig, wenn die Wahlen im Verwaltungsnetz zu sehen sind und das Paket gelöscht ist."),
        new(6, "Kurswahlen prüfen", AdminNetwork, "Fehlende Wahlen ergänzen, Regelverletzungen und offene Fragen klären.",
            ["Auf der Übersicht unter „Heute zu erledigen“ von oben nach unten vorgehen: fehlende Wahlen, Regelverletzungen, fachlich zu klären.",
             "Unter „Kurswahlen bearbeiten“ einen Namen anklicken, die Halbjahre im Raster ändern und speichern. Die ursprüngliche Schülerwahl bleibt in der Historie.",
             "Gelbe Hinweise, die besprochen sind, bei der Person als geklärt markieren. Ändert sich die Wahl, gehen sie wieder auf.",
             "Abgänger in der Spalte „Abgänger“ markieren. Bestätigte Abgänger zählen danach nirgends mehr mit; ihre Wahl bleibt gespeichert."],
            "Fertig, wenn keine Regelverletzung mehr offen ist. Gelb markierte Punkte entscheidet die Oberstufenberatung."),
        new(7, "Kurse planen, Nachwahl", AdminNetwork, "Wahlzahlen ansehen, Kurse streichen, Betroffene nachwählen lassen.",
            ["Unter „Kursplanung“ die Wahlzahlen ansehen. Ein Kurs, der nicht zustande kommt, wird über das ✕ neben der Zahl gestrichen; vorher zeigt eine Vorschau alle Betroffenen.",
             "Unter „Kurswahlen bearbeiten“ die Nachwahlbögen der Betroffenen drucken und austeilen.",
             "Ausgefüllte Bögen dort bei der Person eintragen."],
            "Fertig, wenn keine Nachwahl mehr offen ist."),
        new(8, "In ASV eintragen und abgleichen", AdminNetwork, "Die Wahlen in ASV-BW erfassen und beide Bestände vergleichen.",
            ["Dieses Programm schreibt nichts nach ASV. Die Kurswahlen werden in ASV-BW erfasst; als Vorlage eignen sich die Kontrollbögen oder die Übersicht aus „Kurswahlen bearbeiten“.",
             "Danach in ASV-BW die Liste „zz Kursstufe Fächerwahl“ exportieren und unter „ASV-Abgleich“ einlesen.",
             "Abweichungen in ASV oder hier berichtigen und den Export noch einmal einlesen."],
            "Fertig, wenn der Abgleich keine Abweichungen mehr zeigt.")
    ];

    private readonly Dictionary<(string Guide, int Step), bool> guideExpanded = [];

    /// <summary>True in the copy that was unpacked from the network package, i.e. where the pupils' folders are reachable.</summary>
    private bool InPedagogicalPackage => transferPackageDirectory is not null;

    /// <summary>Until the deadline a finished choice can still be changed, as long as the folder is there. Without a deadline that is so until the final collection.</summary>
    private bool ChoiceStillOpen => workspace?.Active?.SubmissionDeadline is { } end ? end >= DateOnly.FromDateTime(DateTime.Today) : InPedagogicalPackage;

    private TeacherDashboard BuildDashboard() => TeacherDashboardBuilder.Build(store!, session!, (store as SqliteAdministrationStore)?.CollectedStudentIds(), ChoiceStillOpen);

    private TeacherNextStep NextStep(TeacherDashboard summary) => TeacherWorkflow.Next(summary, collections.Length, InPedagogicalPackage,
        workspace?.Active?.SubmissionDeadline, DateOnly.FromDateTime(DateTime.Today), foldersReachable: pupilFoldersReachable != false);

    private int CurrentGuideStep() => workspace?.Active?.Step switch
    {
        null or YearSetupStep.Offer => 1,
        YearSetupStep.Import => 2,
        YearSetupStep.Mapping or YearSetupStep.Review => 3,
        _ => store is null || session is null ? 1 : NextStep(BuildDashboard()).Step
    };

    private async Task OpenTarget(TeacherTarget target)
    {
        switch (target)
        {
            case TeacherTarget.Import: ShowPage("import"); break;
            case TeacherTarget.Distribution: ShowPage("profiles"); break;
            case TeacherTarget.Conflicts: ShowPage("collection"); Reveal(conflictSection); break;
            case TeacherTarget.Collection: ShowPage("collection"); break;
            case TeacherTarget.FinalCollection: ShowPage("collection"); Reveal(finalCollectionExpander); break;
            case TeacherTarget.BringBack: ShowPage("collection"); Reveal(transferBackExpander); break;
            case TeacherTarget.OpenTransfer: await ImportTransfer(); break;
            case TeacherTarget.MissingChoices: ShowChoices(ChoiceStateFilter.WithoutChoice); break;
            case TeacherTarget.Violations: ShowChoices(ChoiceStateFilter.Violation); break;
            case TeacherTarget.Reselections: ShowChoices(ChoiceStateFilter.ReselectionOpen); break;
            case TeacherTarget.Results: ShowChoices(ChoiceStateFilter.All); break;
            case TeacherTarget.Planning: ShowPlanning(); break;
            case TeacherTarget.Asv: ShowReconciliation(); break;
        }
    }
    private void ShowChoices(ChoiceStateFilter filter) { choiceFilter = new(State: filter); ShowResults(); }

    /// <summary>Opens an area further down the page and scrolls to it, so nobody has to look for „unten“.</summary>
    private static void Reveal(Control? control)
    {
        if (control is null) return;
        if (control is Expander expander) expander.IsExpanded = true;
        Avalonia.Threading.Dispatcher.UIThread.Post(() => control.BringIntoView(), Avalonia.Threading.DispatcherPriority.Background);
    }

    /// <summary>Goes to the page where a workflow step is done; usable from the overview and from help.</summary>
    private void OpenGuideStep(int number)
    {
        if (number <= 5) { JumpToWorkflowStep(number - 1); return; }
        if (workspace?.Active?.Step != YearSetupStep.Complete)
            throw new InvalidOperationException(LaterStep);
        switch (number)
        {
            case 6: ShowChoices(ChoiceStateFilter.All); break;
            case 7: ShowPlanning(); break;
            default: ShowReconciliation(); break;
        }
        UpdateWorkflowProgress(); UpdateVisualNavigation();
    }

    private static Border NetworkBadge(string network) => new()
    {
        Background = network == AdminNetwork ? Brush.Parse("#EEF0F8") : Brush.Parse("#FFF1DC"), CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 2), VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock { Text = network, FontSize = 11, FontWeight = FontWeight.SemiBold, Foreground = network == AdminNetwork ? Accent : Brush.Parse("#785311") }
    };

    private static StackPanel GuideDetails(GuideStep step)
    {
        var details = new StackPanel { Spacing = 6 };
        for (var i = 0; i < step.Actions.Length; i++)
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("22,*") };
            row.Children.Add(new TextBlock { Text = $"{i + 1}.", Foreground = Accent, FontWeight = FontWeight.SemiBold });
            var text = Text(step.Actions[i]); Grid.SetColumn(text, 1); row.Children.Add(text);
            details.Children.Add(row);
        }
        details.Children.Add(new TextBlock { Text = step.Done, Foreground = SuccessInk, TextWrapping = TextWrapping.Wrap });
        return details;
    }

    /// <summary>The hint on a working page: one visible sentence, the steps behind a click.</summary>
    private Control PageGuide(int number, bool expanded = false)
    {
        var step = GuideSteps[number - 1];
        var header = new WrapPanel { Orientation = Orientation.Horizontal };
        header.Children.Add(new TextBlock { Text = $"So geht’s · Schritt {step.Number} von {TeacherWorkflow.Steps}", FontWeight = FontWeight.SemiBold, Foreground = Accent, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center });
        var badge = NetworkBadge(step.Network); badge.Margin = new Thickness(0, 0, 10, 0); header.Children.Add(badge);
        header.Children.Add(new TextBlock { Text = step.Gist, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
        var body = GuideDetails(step);
        if (number < GuideSteps.Length)
            body.Children.Add(new TextBlock { Text = $"Danach: Schritt {number + 1} · {GuideSteps[number].Title} ({GuideSteps[number].Network}).", Foreground = Muted, TextWrapping = TextWrapping.Wrap });
        body.Margin = new Thickness(12);
        return new Expander { Name = "PageGuide" + number, Header = header, Content = body, IsExpanded = expanded, HorizontalAlignment = HorizontalAlignment.Stretch };
    }

    /// <summary>All eight steps with their state; the current one is open. Used on the overview and on the help page.</summary>
    private Control WorkflowGuide(string name, TeacherDashboard? summary)
    {
        var current = CurrentGuideStep();
        var list = new StackPanel { Name = name, Spacing = 4 };
        foreach (var step in GuideSteps)
        {
            var isCurrent = step.Number == current;
            var done = GuideStepDone(step.Number, current, summary);
            var number = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center,
                Background = isCurrent ? Accent : done ? SoftAccent : Brush.Parse("#ECEEF4"),
                Child = new TextBlock { Text = done && !isCurrent ? "✓" : isCurrent ? "➤" : "", FontSize = 12, FontWeight = FontWeight.Bold, Foreground = isCurrent ? Brushes.White : done ? Accent : Muted,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            var header = new WrapPanel { Orientation = Orientation.Horizontal };
            header.Children.Add(number);
            header.Children.Add(new TextBlock { Text = $"{step.Number} · {step.Title}", FontWeight = isCurrent ? FontWeight.SemiBold : FontWeight.Normal, Foreground = isCurrent ? Accent : Ink, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center });
            header.Children.Add(NetworkBadge(step.Network));
            if (isCurrent) header.Children.Add(new TextBlock { Text = "Sie sind hier", FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = Accent, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            var body = new StackPanel { Spacing = 8, Margin = new Thickness(12) };
            body.Children.Add(new TextBlock { Text = step.Gist, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
            body.Children.Add(GuideDetails(step));
            if (workspace?.Active is not null && store is not null)
            {
                var target = step.Number;
                var open = Compact(Button($"Schritt {step.Number} öffnen →", async () => { if (await ConfirmLeavePage()) OpenGuideStep(target); }));
                open.Name = name + "Open" + step.Number; body.Children.Add(open);
            }
            var row = new Expander { Name = name + "Step" + step.Number, Header = header, Content = body, HorizontalAlignment = HorizontalAlignment.Stretch,
                IsExpanded = guideExpanded.GetValueOrDefault((name, step.Number), isCurrent && name == "OverviewGuide") };
            // The overview is redrawn after every automatic collection; what somebody is reading must stay open.
            var key = (name, step.Number);
            row.PropertyChanged += (_, e) => { if (e.Property == Expander.IsExpandedProperty) guideExpanded[key] = row.IsExpanded; };
            AutomationProperties.SetName(row, $"Schritt {step.Number}: {step.Title}, {step.Network}" + (isCurrent ? ", aktueller Schritt" : done ? ", erledigt" : ", noch offen"));
            list.Children.Add(row);
        }
        return list;
    }

    private bool GuideStepDone(int number, int current, TeacherDashboard? summary) => number < current && (number, summary) switch
    {
        (3, { } s) => s.DeliveryPending == 0,
        (4, { } s) => !s.AnyoneChoosing,
        (5, { } s) => !InPedagogicalPackage && s.Collected > 0,
        (7, { } s) => s.Reselections == 0,
        _ => true
    };
}
