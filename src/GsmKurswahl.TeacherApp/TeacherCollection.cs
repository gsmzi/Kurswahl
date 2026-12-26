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

// Page „Wahlen einsammeln“: state of the choices per class (also in the pedagogical network), deadline, conflicts,
// final collection and the way back to the administration network.
public sealed partial class TeacherWindow
{
    private readonly ContentControl collectionProgress = new() { Name = "CollectionProgress" };
    private readonly ContentControl collectionDeadline = new() { Name = "CollectionDeadlineHost" };
    private readonly StackPanel finalResults = new() { Name = "FinalCollectionResults", Spacing = 6 };
    private readonly Border finalStateBox = new() { Name = "FinalCollectionState", BorderThickness = new Thickness(4, 1, 1, 1), CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 8) };
    private readonly CheckBox finalIncludeMissing = new() { Name = "FinalCollectionIncludeMissing" };
    private readonly CheckBox finalIncludeUnfinished = new() { Name = "FinalCollectionIncludeUnfinished" };
    private Expander? finalCollectionExpander;

    private static bool HasReachableFolder(TeacherState state) => state.Record.MappingConfirmed;

    /// <summary>Redraws everything on the page that depends on who has chosen. Called after each collection.</summary>
    private void RenderCollectionProgress(TeacherState[] states)
    {
        if (store is null || session is null) return;
        var cleared = ClearedStudentIds();
        var leavers = states.Where(s => s.HasLeft).ToArray(); states = [.. states.Where(s => !s.HasLeft)];
        var missing = states.Where(s => s.Active is null).ToArray();
        var unfinished = states.Where(s => s.Active is not null && !ChoiceOverview.IsFinished(s)).ToArray();
        var card = new StackPanel { Spacing = 8 };
        card.Children.Add(Heading("Stand der Wahlen"));
        card.Children.Add(new TextBlock
        {
            Name = "CollectionProgressSummary", FontSize = 16, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, Foreground = missing.Length + unfinished.Length == 0 && states.Length > 0 ? SuccessInk : Accent,
            Text = $"{states.Length - missing.Length} von {states.Length} Kurswahlen eingelesen"
                + (missing.Length > 0 ? $" · {missing.Length} fehlen" : "") + (unfinished.Length > 0 ? $" · {unfinished.Length} noch nicht fertig" : "")
        });
        const string columns = "110,90,90,130,90,*";
        card.Children.Add(new Border { Background = SoftAccent, Child = CompactLine(columns, [Text("Klasse"), Text("Personen"), Text("Fertig"), Text("Noch nicht fertig"), Text("Fehlen"), Text("")]) });
        foreach (var name in ChoiceOverview.Classes(states))
        {
            var group = states.Where(s => s.Record.Student.ClassName == name).ToArray();
            var open = group.Count(s => s.Active is null);
            var started = group.Count(s => s.Active is not null && !ChoiceOverview.IsFinished(s));
            TextBlock Count(int n) { var t = Text(n == 0 ? "✓ 0" : n.ToString()); t.Foreground = n == 0 ? SuccessInk : Yellow; return t; }
            var openText = Count(open);
            card.Children.Add(CompactLine(columns, [Text(name), Text(group.Length.ToString()), Text((group.Length - open - started).ToString()), Count(started), openText,
                Text(open == 0 ? "" : string.Join("; ", group.Where(s => s.Active is null).Take(4).Select(s => s.Record.Student.DisplayName)) + (open > 4 ? " …" : ""))]));
        }
        if (leavers.Length > 0)
            card.Children.Add(new TextBlock { Name = "CollectionLeavers", Foreground = Muted, FontSize = 13, TextWrapping = TextWrapping.Wrap,
                Text = $"Nicht mitgezählt: {(leavers.Length == 1 ? "1 bestätigter Abgänger" : $"{leavers.Length} bestätigte Abgänger")} ({string.Join("; ", leavers.Take(4).Select(s => s.Record.Student.DisplayName))}{(leavers.Length > 4 ? " …" : "")})." });
        var actions = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        void Add(string name, string label, bool enabled, ChoiceStateFilter filter, string help)
        {
            var button = Button(label, () => ShowChoices(filter), help); button.Name = name; button.IsEnabled = enabled; button.Margin = new Thickness(0, 0, 8, 6); actions.Children.Add(button);
        }
        Add("ProgressAll", "Eingelesene Wahlen einzeln ansehen →", states.Length > missing.Length, ChoiceStateFilter.All, "Öffnet alle Wahlen mit Kursen und Prüfstand. Das geht in beiden Netzen und verändert nichts.");
        Add("ProgressMissing", $"Fehlende Personen zeigen ({missing.Length}) →", missing.Length > 0, ChoiceStateFilter.WithoutChoice, "Liste zum Erinnern; dort über „Drucken und exportieren“ auch als PDF.");
        Add("ProgressUnfinished", $"Nicht fertige Wahlen zeigen ({unfinished.Length}) →", unfinished.Length > 0, ChoiceStateFilter.Violation, "Diese Personen haben gespeichert, aber es fehlt noch etwas, oder die Wahl verletzt eine Regel. Im Schülerprogramm steht, was noch zu tun ist.");
        card.Children.Add(actions);
        collectionProgress.Content = Surface(card, 14);
        RenderFinalState(states, missing, cleared, leavers);
    }

    private void RenderFinalState(TeacherState[] states, TeacherState[] missing, IReadOnlySet<string> cleared, TeacherState[] leavers)
    {
        var waiting = missing.Where(s => HasReachableFolder(s) && !cleared.Contains(s.Record.Student.ExternalStudentId)).ToArray();
        var unfinished = states.Where(s => HasReachableFolder(s) && ChoiceOverview.IsUnfinishedByPupil(s) && !cleared.Contains(s.Record.Student.ExternalStudentId)).ToArray();
        var ready = states.Count(s => s.Active is not null && HasReachableFolder(s) && !cleared.Contains(s.Record.Student.ExternalStudentId)) - unfinished.Length;
        var warn = waiting.Length > 0 || unfinished.Length > 0;
        static string Names(TeacherState[] group) => string.Join("; ", group.Take(6).Select(s => s.Record.Student.DisplayName + " (" + s.Record.Student.ClassName + ")")) + (group.Length > 6 ? $" und {group.Length - 6} weitere" : "");
        finalStateBox.Background = warn ? YellowSoft : SuccessSoft; finalStateBox.BorderBrush = warn ? Brush.Parse("#C48723") : SuccessBorder;
        var lines = new List<string> { cleared.Count == 0 ? $"{ready} Schülerordner mit fertiger Wahl {(ready == 1 ? "kann" : "können")} geräumt werden."
            : $"{cleared.Count} Schülerordner {(cleared.Count == 1 ? "ist" : "sind")} bereits geräumt" + (ready == 0 ? "." : ready == 1 ? ", 1 weiterer kann geräumt werden." : $", {ready} weitere können geräumt werden.") };
        if (waiting.Length > 0) lines.Add($"{waiting.Length} {(waiting.Length == 1 ? "Person hat" : "Personen haben")} noch nicht gewählt: {Names(waiting)}. {(waiting.Length == 1 ? "Dieser Ordner bleibt" : "Diese Ordner bleiben")} stehen, damit die Wahl noch möglich ist.");
        if (unfinished.Length > 0) lines.Add($"{unfinished.Length} {(unfinished.Length == 1 ? "Person ist" : "Personen sind")} mit der Wahl noch nicht fertig: {Names(unfinished)}. {(unfinished.Length == 1 ? "Dieser Ordner bleibt" : "Diese Ordner bleiben")} stehen, damit die Wahl fertig werden kann.");
        var leaving = leavers.Where(s => HasReachableFolder(s) && !cleared.Contains(s.Record.Student.ExternalStudentId)).ToArray();
        if (leaving.Length > 0) lines.Add($"{(leaving.Length == 1 ? "Der Ordner eines bestätigten Abgängers wird" : $"Die Ordner von {leaving.Length} bestätigten Abgängern werden")} dabei mitgeräumt: {Names(leaving)}.");
        // Without the folders there is nothing to clear, whatever the numbers say.
        if (pupilFoldersReachable == false && states.Any(s => HasReachableFolder(s) && !cleared.Contains(s.Record.Student.ExternalStudentId)))
            lines = ["Die Schülerordner sind hier nicht erreichbar. Räumen lassen sie sich nur im pädagogischen Netz."];
        finalStateBox.Child = Text(string.Join("\n", lines));
        finalIncludeMissing.IsVisible = waiting.Length > 0;
        if (waiting.Length == 0) finalIncludeMissing.IsChecked = false;
        finalIncludeMissing.Content = $"Auch {(waiting.Length == 1 ? "den Ordner" : $"die {waiting.Length} Ordner")} ohne Wahl räumen – {(waiting.Length == 1 ? "diese Person kann" : "diese Personen können")} danach nicht mehr selbst wählen";
        finalIncludeUnfinished.IsVisible = unfinished.Length > 0;
        if (unfinished.Length == 0) finalIncludeUnfinished.IsChecked = false;
        finalIncludeUnfinished.Content = $"Auch {(unfinished.Length == 1 ? "den Ordner" : $"die {unfinished.Length} Ordner")} mit nicht fertiger Wahl räumen – danach kann nur noch die Oberstufenberatung daran weiterarbeiten";
    }

    /// <summary>Who is cleared now: only pupils with a finished choice, unless the adviser explicitly includes the others.</summary>
    private StudentRecord[] FinalCollectionTargets(bool includeMissing, bool includeUnfinished)
    {
        var cleared = ClearedStudentIds();
        return [.. YearStates().Where(HasReachableFolder).Where(s =>
            // Already cleared once: only what could not be removed then (e.g. a file in use). That was decided before.
            cleared.Contains(s.Record.Student.ExternalStudentId) ? Directory.Exists(StudentFolderLayout.Root(s.Record.HomeDirectory))
            // Nobody waits for a confirmed leaver. The folder may be gone already together with the account.
            : s.HasLeft ? Directory.Exists(StudentFolderLayout.Root(s.Record.HomeDirectory))
            : s.Active is null ? includeMissing : includeUnfinished || !ChoiceOverview.IsUnfinishedByPupil(s)).Select(s => s.Record)];
    }

    private void BuildCollection()
    {
        Intro(collectionPanel, "4 · Kurswahlen einsammeln (im pädagogischen Netz)", "Solange dieses Programm geöffnet ist, liest es neue Wahlen jede Minute automatisch ein. Sie müssen nur eingreifen, wenn unten ein Konflikt erscheint, und nach dem Abgabetermin abschließend einsammeln.");
        collectionPanel.Children.Add(PageGuide(4));
        collectionPanel.Children.Add(collectionProgress);
        collectionPanel.Children.Add(collectionDeadline);

        var liveStack = new StackPanel { Spacing = 8 };
        liveStack.Children.Add(Heading("Laufender Wahleingang"));
        liveStack.Children.Add(Button("Jetzt auf neue Kurswahlen prüfen", CollectNow, "Sofort einlesen, ohne auf die automatische Prüfung zu warten."));
        liveStack.Children.Add(collectionResults);
        liveStack.Children.Add(Help("Muss ich eine Datei auswählen?", "Nein. Bei der gemeinsamen Verteilung merkt sich das Programm den Ordner jeder Person und liest die Wahl von dort. Sind Schülerordner gerade nicht erreichbar, etwa im Verwaltungsnetz, geht nichts verloren: Die Wahlen werden beim nächsten Öffnen im pädagogischen Netz eingelesen.\n\nTechnisch: Gelesen wird " + StudentFolderLayout.RootFolder + "\\" + StudentFolderLayout.DataFolder + "\\aktuell.json. Ein PDF-Kontrollbogen lässt sich nicht einlesen."));
        liveStack.Children.Add(Help("Was ist ein Konflikt?", "Ein Konflikt entsteht, wenn die Beratung die Wahl einer Person bereits geändert hat und danach eine andere Schülerwahl im Ordner liegt. Das Programm übernimmt sie dann nicht automatisch.\n\n• „Übernehmen“: Die Schülerwahl gilt (Häkchen setzen und Begründung eintragen).\n• „Verwerfen“: Der Stand der Beratung gilt; dieselbe Schülerwahl wird nicht erneut gemeldet.\n\nIn beiden Fällen bleibt die Historie vollständig erhalten."));
        collectionPanel.Children.Add(Surface(liveStack, 14));

        var conflictStack = new StackPanel { Spacing = 8 };
        conflictStack.Children.Add(Heading("Offene Wahlkonflikte entscheiden"));
        var conflictErrorBox = InlineErrorBox("CollectionConflictError", out var conflictErrorText);
        conflict.IsCheckedChanged += (_, _) => SetInlineError(conflictErrorBox, conflictErrorText, null);
        reason.TextChanged += (_, _) => SetInlineError(conflictErrorBox, conflictErrorText, null);
        conflictStack.Children.Add(conflict); conflictStack.Children.Add(reason); conflictStack.Children.Add(conflictErrorBox);
        var conflictActions = new WrapPanel { Orientation = Orientation.Horizontal };
        var acceptConflicts = Button("Ausgewählte Konflikte übernehmen (Schülerwahl gilt)", () =>
        {
            Ready(); var results = new List<string>(); var errors = new List<string>(); var remaining = ImmutableArray.CreateBuilder<CollectionPreview>();
            var chosen = conflictSelection.Count > 0 ? conflictSelection.Select(c => (c.Box.IsChecked == true, c.Preview)).ToArray() : collections.Select(p => (true, p)).ToArray();
            foreach (var (selected, preview) in chosen)
            {
                if (!selected) { remaining.Add(preview); continue; }
                try { session!.Confirm(preview, true, conflict.IsChecked == true, reason.Text ?? ""); results.Add(preview.Student.Student.DisplayName + ": übernommen"); }
                catch (Exception ex) when (ex is InvalidOperationException or ArgumentException) { remaining.Add(preview); results.Add(preview.Student.Student.DisplayName + ": " + ex.Message); errors.Add(ex.Message); }
            }
            collections = remaining.ToImmutable(); conflict.IsChecked = false;
            SetInlineError(conflictErrorBox, conflictErrorText, errors.FirstOrDefault());
            RenderCollectionStatus(0, results); Refresh();
            SetStatus(string.Join(" · ", results), errors.Count == 0 ? FeedbackKind.Success : errors.Count == chosen.Count(c => c.Item1) ? FeedbackKind.Error : FeedbackKind.Warning);
        }, "Übernimmt die ausgewählten Schülerwahlen als neuen aktuellen Stand. Häkchen oben und Begründung sind erforderlich.");
        acceptConflicts.Margin = new Thickness(0, 0, 10, 6);
        var dismissButton = Button("Ausgewählte Konflikte verwerfen (Stand der Beratung bleibt)", () =>
        {
            Ready(); var remaining = ImmutableArray.CreateBuilder<CollectionPreview>(); var dismissed = 0; var errors = new List<string>();
            var chosen = conflictSelection.Count > 0 ? conflictSelection.Select(c => (c.Box.IsChecked == true, c.Preview)).ToArray() : collections.Select(p => (true, p)).ToArray();
            foreach (var (selected, preview) in chosen)
            {
                if (!selected) { remaining.Add(preview); continue; }
                try { session!.Reject(preview, reason.Text ?? ""); dismissed++; }
                catch (Exception ex) when (ex is InvalidOperationException or ArgumentException) { remaining.Add(preview); errors.Add(ex.Message); }
            }
            collections = remaining.ToImmutable(); conflict.IsChecked = false;
            SetInlineError(conflictErrorBox, conflictErrorText, errors.FirstOrDefault());
            RenderCollectionStatus(0, []); Refresh();
            if (dismissed == 0 && errors.Count > 0) throw new InvalidOperationException(errors[0]);
            SetStatus($"{(dismissed == 1 ? "1 Konflikt" : $"{dismissed} Konflikte")} verworfen; der Stand der Beratung bleibt gültig. Das steht in der Historie der Person." + (errors.Count > 0 ? " " + errors[0] : ""), errors.Count > 0 ? FeedbackKind.Warning : FeedbackKind.Success);
        }, "Behält den aktuellen Lehrerbestand bei und meldet dieselbe Schülerdatei nicht erneut.");
        conflictActions.Children.Add(acceptConflicts); conflictActions.Children.Add(dismissButton);
        conflictStack.Children.Add(conflictActions);
        conflictSection = new Border
        {
            Name = "CollectionConflictSection",
            Background = Brush.Parse("#FFF6E5"), BorderBrush = Brush.Parse("#C48723"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(14),
            IsVisible = false, Child = conflictStack
        };
        collectionPanel.Children.Add(conflictSection);

        var finalStack = new StackPanel { Spacing = 8 };
        var finalConfirm = new CheckBox { Name = "FinalCollectionConfirm", Content = "Abgabetermin ist vorbei: Wahlordner jetzt räumen" };
        var finalErrorBox = InlineErrorBox("FinalCollectionError", out var finalErrorText);
        finalConfirm.IsCheckedChanged += (_, _) => SetInlineError(finalErrorBox, finalErrorText, null);
        var finalCollection = Primary(Button("Abschließend einsammeln und Schülerordner räumen", async () =>
        {
            try
            {
                Ready();
                if (finalConfirm.IsChecked != true) throw new InvalidOperationException("Bitte das Häkchen „Abgabetermin ist vorbei“ setzen.");
                if (store is not SqliteAdministrationStore sql) throw new InvalidOperationException("Nur im lokalen Lehrerbestand möglich.");
                await CollectAutomatically();
                if (pupilFoldersReachable == false) throw new InvalidOperationException("Die Schülerordner sind hier nicht erreichbar. Abschließend einsammeln geht nur im pädagogischen Netz.");
                var records = FinalCollectionTargets(finalIncludeMissing.IsVisible && finalIncludeMissing.IsChecked == true, finalIncludeUnfinished.IsVisible && finalIncludeUnfinished.IsChecked == true);
                if (records.Length == 0) throw new InvalidOperationException("Es gibt keinen Schülerordner mit fertiger Wahl, der geräumt werden könnte.");
                var results = new List<CleanupResult>();
                var actorName = Actor;
                await RunWithProgress(records.Length, async report =>
                {
                    for (var i = 0; i < records.Length; i++)
                    {
                        var record = records[i];
                        report(i, $"Räumen {i + 1} von {records.Length}: {record.Student.DisplayName}");
                        results.Add(await Task.Run(() => StudentFolderCleanup.Clean(sql, record, actorName)));
                    }
                });
                finalConfirm.IsChecked = false; finalIncludeMissing.IsChecked = false; finalIncludeUnfinished.IsChecked = false;
                Refresh();
                RenderFinalResults(results);
            }
            catch (Exception ex) { SetInlineError(finalErrorBox, finalErrorText, ex.Message); throw; }
        }, "Liest zuerst alle neuen Wahlen ein, archiviert dann jede Datei im Lehrerbestand und löscht erst danach Programm, Profil und Wahl aus dem Schülerordner. Ordner ohne fertige Wahl oder mit offenem Konflikt bleiben unverändert."));
        finalCollection.Name = "FinalCollection";
        finalStack.Children.Add(finalStateBox);
        finalStack.Children.Add(finalConfirm); finalStack.Children.Add(finalIncludeMissing); finalStack.Children.Add(finalIncludeUnfinished); finalStack.Children.Add(finalErrorBox); finalStack.Children.Add(finalCollection); finalStack.Children.Add(finalResults);
        finalStack.Children.Add(Help("Was passiert beim abschließenden Einsammeln?", "Das Programm liest zuerst alle neuen Wahlen ein. Danach archiviert es je Person jede Datei vollständig im Lehrerbestand und löscht erst dann den Ordner „" + StudentFolderLayout.RootFolder + "“ mit Programm, Profil und Wahl.\n\n• Wer noch nicht gewählt hat oder nicht fertig ist, behält seinen Ordner und kann weiter wählen – außer Sie räumen diese Ordner ausdrücklich mit.\n• Bei einem offenen Konflikt bleibt der Ordner ebenfalls stehen.\n• Eigene Dateien, die Schüler dort abgelegt haben, werden nicht gelöscht.\n\nNach dem Räumen nimmt nur noch die Oberstufenberatung Änderungen vor. Sie können den Schritt wiederholen, sobald weitere Wahlen da sind."));
        finalCollectionExpander = new Expander
        {
            Name = "FinalCollectionExpander",
            Header = "Nach dem Abgabetermin: abschließend einsammeln und Schülerordner räumen",
            IsExpanded = false,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Content = SubtleCard(finalStack, 14)
        };
        collectionPanel.Children.Add(finalCollectionExpander);
        collectionPanel.Children.Add(NetworkTransferHint(true));
        collectionPanel.Children.Add(new Border
        {
            Name = "PostCollectionCleanupHint", Background = SoftAccent, BorderBrush = Accent, BorderThickness = new Thickness(4, 1, 1, 1), CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 8),
            Child = Text("Ganz zum Schluss: Paketordner und ZIP-Datei im pädagogischen Netz löschen, sie enthalten Schülerdaten. Aber erst, wenn der Stand im Verwaltungsnetz geöffnet und die Zahl der Wahlen verglichen ist.")
        });
    }

    private void RenderFinalResults(IReadOnlyList<CleanupResult> results)
    {
        finalResults.Children.Clear();
        var names = CurrentStudents().ToDictionary(s => s.Student.ExternalStudentId, s => s.Student);
        var done = results.Count(r => r.Status == "geräumt");
        var problems = results.Where(r => r.Status != "geräumt").ToArray();
        var after = BuildDashboard(); var waiting = after.StillChoosing + after.Unfinished;
        var summary = $"{done} von {results.Count} Schülerordnern geräumt." + (waiting > 0 ? $" {waiting} {(waiting == 1 ? "Person kann" : "Personen können")} noch wählen; ihre Ordner stehen weiter bereit." : "");
        var card = new StackPanel { Spacing = 8 };
        card.Children.Add(new TextBlock { Name = "FinalCollectionSummary", Text = summary, FontWeight = FontWeight.SemiBold, Foreground = problems.Length == 0 ? SuccessInk : Yellow, TextWrapping = TextWrapping.Wrap });
        if (problems.Length > 0)
        {
            card.Children.Add(Text("Nicht vollständig geräumt:"));
            foreach (var r in problems)
                card.Children.Add(Text($"• {(names.TryGetValue(r.StudentId, out var s) ? $"{s.DisplayName} ({s.ClassName})" : r.StudentId)}: {r.Detail}"));
        }
        // The same order as on the overview: first the folders that are still open, then the way back. Pupils' own files
        // always stay, repeating changes nothing there.
        var retry = problems.Any(r => r.Status != "teilweise"); var open = retry || waiting > 0;
        card.Children.Add(new TextBlock { Name = "FinalCollectionNext", TextWrapping = TextWrapping.Wrap, Text = retry
            ? "Als Nächstes: Die Ursache oben klären und das abschließende Einsammeln wiederholen. Bereits geräumte Ordner bleiben davon unberührt."
            : waiting > 0 ? "Als Nächstes: Warten, bis diese Wahlen fertig sind, und dann noch einmal abschließend einsammeln. Wollen Sie nicht warten, räumen Sie die Ordner mit dem Häkchen oben gleich mit."
            : "Als Nächstes: Schritt 5 – den Stand zurück ins Verwaltungsnetz bringen." });
        var next = Button(open ? "Trotzdem den Stand zurückbringen ↓" : "Stand zurückbringen ↓", () => Reveal(transferBackExpander)); next.Name = "FinalGoToTransfer"; card.Children.Add(next);
        finalResults.Children.Add(new Border { Background = problems.Length == 0 ? SuccessSoft : YellowSoft, BorderBrush = problems.Length == 0 ? SuccessBorder : Brush.Parse("#C48723"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(12), Child = card });
        SetStatus(summary + (open ? "" : " Weiter mit Schritt 5: den Stand zurück ins Verwaltungsnetz bringen."), problems.Length == 0 ? FeedbackKind.Success : FeedbackKind.Warning);
        Reveal(finalResults);
    }

    /// <summary>
    /// The deadline is only a hint for the pupils, so it stays editable during the whole choice (extension). Saving a new
    /// offer snapshot makes the pupils' files outdated; the hint below offers the redistribution at once.
    /// </summary>
    private Control DeadlineEditor(string name)
    {
        var active = workspace!.Active!;
        var stack = new StackPanel { Spacing = 6 };
        var picker = new CalendarDatePicker { Name = name, Width = 220, Watermark = "noch kein Termin", SelectedDate = active.SubmissionDeadline?.ToDateTime(TimeOnly.MinValue) };
        AutomationProperties.SetName(picker, "Abgabetermin");
        var hint = new TextBlock { Name = name + "Hint", TextWrapping = TextWrapping.Wrap, FontSize = 13 };
        var redistribute = Compact(Button("Erneut verteilen, damit alle den neuen Termin sehen →", () => ShowPage("profiles"))); redistribute.Name = name + "Redistribute";
        void Describe()
        {
            var value = workspace.Active!.SubmissionDeadline; var today = DateOnly.FromDateTime(DateTime.Today);
            hint.Text = value switch
            {
                null => "Ohne Termin erscheint im Schülerprogramm und auf dem Merkblatt kein Datum.",
                { } d when d < today => "Der Termin ist vorbei. Zum Verlängern einfach ein neues Datum wählen. Das Programm sperrt nach dem Termin nichts.",
                { } d => (d == today ? "Der Termin ist heute." : $"Noch {d.DayNumber - today.DayNumber} {(d.DayNumber - today.DayNumber == 1 ? "Tag" : "Tage")}.") + " Der Termin erscheint im Schülerprogramm und auf dem Merkblatt. Das Programm sperrt danach nichts."
            };
            hint.Foreground = value is { } end && end < today ? Yellow : Muted;
            // Also when everybody has a choice already: as long as folders are open, pupils there still read the old date.
            var summary = BuildDashboard(); var openFolders = summary.DeliveredOnce - summary.Collected;
            redistribute.IsVisible = workspace.Active!.Step == YearSetupStep.Complete && openFolders > 0 && summary.Delivered < openFolders;
        }
        picker.SelectedDateChanged += (_, _) =>
        {
            try
            {
                var value = picker.SelectedDate is { } date ? DateOnly.FromDateTime(date) : (DateOnly?)null;
                if (value == workspace.Active!.SubmissionDeadline) return;
                var current = workspace.Active!;
                var next = current.Catalog with { SubmissionDeadline = value };
                if (store is SqliteAdministrationStore sql) sql.SaveCatalogChange(current.Catalog, next, Actor, "Abgabetermin geändert");
                workspace.Update(current with { SubmissionDeadline = value, Catalog = next });
                session = new TeacherSession(store!, next, Actor);
                Describe(); UpdateWorkflowProgress();
                SetStatus((value is null ? "Abgabetermin entfernt." : $"Abgabetermin {value:dd.MM.yyyy} gespeichert.")
                    + (redistribute.IsVisible ? " Die Schüler sehen ihn erst nach erneutem Verteilen; angefangene Wahlen bleiben dabei erhalten." : ""), FeedbackKind.Success);
            }
            catch (Exception ex) { SetStatus("Abgabetermin nicht gespeichert: " + ex.Message, FeedbackKind.Error); }
        };
        Describe();
        var row = new WrapPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock { Text = "Abgabetermin", FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) });
        picker.Margin = new Thickness(0, 0, 14, 0); row.Children.Add(picker); row.Children.Add(redistribute);
        stack.Children.Add(row); stack.Children.Add(hint);
        return SubtleCard(stack, 12);
    }
}
