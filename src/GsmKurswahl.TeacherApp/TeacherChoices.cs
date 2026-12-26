using System.Collections.Immutable;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using GsmKurswahl.Application;
using GsmKurswahl.Domain;
using GsmKurswahl.ImportExport;
using GsmKurswahl.Rules;

namespace GsmKurswahl.TeacherApp;

// Page "Kurswahlen": after collection all choices live in the teacher stock. List with filters on the left,
// the selected pupil's choice as a semester grid on the right. Every decision comes from ChoiceOverview/ChoiceValidator.
public sealed partial class TeacherWindow
{
    private static readonly IBrush Red = Brush.Parse("#A32D2D"), RedSoft = Brush.Parse("#FCEBEB"),
        Yellow = Brush.Parse("#854F0B"), YellowSoft = Brush.Parse("#FAEEDA"), Green = Brush.Parse("#3B6D11"), GreenSoft = Brush.Parse("#EAF3DE");
    private ChoiceFilter choiceFilter = new();
    private string? choiceSelectedId;
    // The open choice editor. It survives redraws of the list (filters, search, departure status) while it holds
    // unsaved input; switching person, closing it or leaving the page asks first (see ConfirmLeaveChoiceEditor).
    private ChoiceEditor? choiceEditor;
    // Drawn again while the editor is open, the page is a new one: the editor always works with the visible one.
    private Action choiceReload = () => { };
    private ChoiceEditorNavigation? choiceNavigation;
    private bool choiceListCollapsed;
    // Explanations typed for a hint but not confirmed yet. They outlive every redraw of the editor, e.g. when a new choice comes in.
    private readonly Dictionary<(string StudentId, string Hint), string> hintNotes = [];
    private void DropHintNotes(string studentId) { foreach (var key in hintNotes.Keys.Where(k => k.StudentId == studentId).ToArray()) hintNotes.Remove(key); }
    /// <summary>What the editor needs from the list: step to the previous/next shown person, collapse the list.</summary>
    private sealed record ChoiceEditorNavigation(Func<int, string?> Neighbor, Func<int, Task> Move, Action ToggleList);
    private sealed record ChoiceEditor(string StudentId, string StudentName, Control View, Func<bool> HasUnsavedInput, Func<bool> TrySave, Action UpdateNavigation, Action CheckOutdated, Func<bool> OnlyNotes);
    private sealed record FilterItem(string? Value, string Label) { public override string ToString() => Label; }

    private TeacherState[] YearStates() => [.. session!.Overview().Where(s => s.Record.Student.GraduationYear == session.Catalog.GraduationYear)];

    private void ShowResults()
    {
        Ready(); ClearError(); visiblePage = "results";
        var all = YearStates();
        var root = new Grid { Name = "ChoicePage" };
        var listPanel = new DockPanel();
        var top = new StackPanel { Spacing = 6, Margin = new Thickness(0, 0, 0, 8) };
        var summary = Text("");
        var search = new TextBox { Name = "ResultsSearch", Watermark = "Name, Klasse oder Schüler-ID", Width = 220, Text = choiceFilter.Text, Margin = new Thickness(0, 0, 8, 6) };
        var classItems = new[] { new FilterItem(null, "Alle Klassen") }.Concat(ChoiceOverview.Classes(all).Select(c => new FilterItem(c, "Klasse " + c))).ToArray();
        var classBox = new ComboBox { Name = "ResultsClassFilter", ItemsSource = classItems, SelectedItem = classItems.FirstOrDefault(i => i.Value == choiceFilter.ClassName) ?? classItems[0], MinWidth = 130, Margin = new Thickness(0, 0, 8, 6) };
        var stateBox = new ComboBox { Name = "ResultsStatusFilter", SelectedIndex = (int)choiceFilter.State, MinWidth = 200, Margin = new Thickness(0, 0, 8, 6),
            ItemsSource = new[] { "Alle Prüfstände", "Ohne Wahl", "Unvollständige Kurswahl", "Regelverletzung (rot)", "Fachlich zu klären (gelb)", "Formal gültig", "Nachwahl offen", "Feststellungsprüfung nötig", "Mit geklärten Hinweisen" } };
        var offerItems = new[] { new FilterItem(null, "Alle Kurse") }.Concat(session!.Catalog.Offers
            .Where(o => o.Status is OfferStatus.Offered or OfferStatus.Established || all.Any(s => s.Active?.Snapshot.Selections.Any(c => c.OfferId == o.Id) == true))
            .OrderBy(o => SubjectName(o.SubjectId), StringComparer.CurrentCulture).ThenBy(o => o.Type).ThenBy(o => o.Variant)
            .Select(o => new FilterItem(o.Id, ChoiceOverview.OfferTitle(session.Catalog, o)))).ToArray();
        var offerBox = new ComboBox { Name = "ResultsCourseFilter", ItemsSource = offerItems, SelectedItem = offerItems.FirstOrDefault(i => i.Value == choiceFilter.OfferId) ?? offerItems[0], MinWidth = 210, Margin = new Thickness(0, 0, 8, 6) };
        var semesterBox = new ComboBox { Name = "ResultsSemesterFilter", ItemsSource = new[] { "Alle Halbjahre", "HJ 1", "HJ 2", "HJ 3", "HJ 4" }, SelectedIndex = choiceFilter.Semester ?? 0, MinWidth = 130, Margin = new Thickness(0, 0, 8, 6) };
        var resetFilters = Compact(new Button { Name = "ResultsResetFilters", Content = "Filter zurücksetzen", Margin = new Thickness(0, 0, 0, 6), VerticalAlignment = VerticalAlignment.Center });
        ToolTip.SetTip(stateBox, "Unvollständig: keine Wahl, fehlende Pflichtbelegung, weniger als 42 Kurse oder keine zwei mündlichen Fächer geplant · Rot: Regelverletzung, auch wenn noch etwas fehlt · Gelb: Besonderheit, die die Oberstufenberatung klärt und danach als geklärt markieren kann.");
        ToolTip.SetTip(offerBox, "Zeigt nur Personen, die diesen Kurs belegen. Zusammen mit dem Halbjahr entsteht die Kursliste.");
        var filters = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var control in new Control[] { search, classBox, stateBox, offerBox, semesterBox, resetFilters }) filters.Children.Add(control);
        var actions = new WrapPanel { Orientation = Orientation.Horizontal };
        TeacherState[] shown = [];
        // All printouts of the shown list in one menu instead of four buttons.
        var printMenu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        var printButton = new Button { Name = "PrintMenu", Content = "Drucken und exportieren ▾", Flyout = printMenu, Margin = new Thickness(0, 0, 8, 6), Padding = new Thickness(10, 4) };
        ToolTip.SetTip(printButton, "PDF-Ausgaben für die links angezeigten Personen (Filter werden berücksichtigt).");
        actions.Children.Add(printButton);
        void AddAction(string label, string name, Func<Task> action, string help)
        {
            var item = new MenuItem { Header = label, Name = name };
            ToolTip.SetTip(item, new TextBlock { Text = help, TextWrapping = TextWrapping.Wrap, MaxWidth = 420 });
            item.Click += async (_, _) => { ClearError(); try { await action(); } catch (Exception ex) { SetError(ex.Message); } };
            printMenu.Items.Add(item);
        }
        AddAction("Übersicht (PDF) …", "PrintOverview", () => SavePdf(OverviewPdf(shown), "Kurswahlen-Uebersicht"),
            "Eine Zeile je angezeigter Person: Leistungsfächer, Basis- und Wahlfächer, mündliche Planung, Prüfstand.");
        AddAction("Kontrollbögen (PDF) …", "PrintControlSheets", () => SavePdf(ControlSheetsPdf(shown), "Kontrollboegen"),
            "Ein Kontrollbogen je angezeigter Person in einer Datei (Übersicht ohne Unterschriftenzeile).");
        AddAction("Kurslisten (PDF) …", "PrintCourseLists", () => SavePdf(CourseListsPdf(shown), "Kurslisten"),
            "Mit gewähltem Kurs: die Liste dieses Kurses (ggf. nur das gewählte Halbjahr). Ohne Kursfilter: alle Kurslisten der angezeigten Personen, je Kurs eine Seite.");
        AddAction("Nachwahlbögen (PDF) …", "PrintReselections", () => SavePdf(ReselectionsPdf(shown), "Nachwahlboegen"),
            "Ein Nachwahlbogen je angezeigter Person mit offener Nachwahl oder Regelverletzung, alle in einer Datei.");
        top.Children.Add(PageGuide(6)); top.Children.Add(summary); top.Children.Add(filters); top.Children.Add(actions);
        var header = new ContentControl(); top.Children.Add(header);
        DockPanel.SetDock(top, Dock.Top); listPanel.Children.Add(top);
        var rows = new StackPanel { Spacing = 1, Name = "ResultRows" };
        listPanel.Children.Add(new ScrollViewer { Content = rows });
        var detail = new ContentControl { Name = "ChoiceDetail" };
        root.Children.Add(listPanel); root.Children.Add(detail);

        var resetting = false;
        // Previous/next follow the list as currently filtered; a person outside the filter steps to the first/last shown.
        string? Neighbor(int delta)
        {
            if (shown.Length == 0) return null;
            var index = Array.FindIndex(shown, s => s.Record.Student.ExternalStudentId == choiceSelectedId);
            var target = index < 0 ? (delta > 0 ? 0 : shown.Length - 1) : index + delta;
            return target >= 0 && target < shown.Length ? shown[target].Record.Student.ExternalStudentId : null;
        }
        choiceReload = Render;
        choiceNavigation = new ChoiceEditorNavigation(Neighbor, async delta =>
        {
            if (Neighbor(delta) is not { } next || !await ConfirmLeaveChoiceEditor()) return;
            choiceSelectedId = next; Render();
        }, () => { choiceListCollapsed = !choiceListCollapsed; Render(); });
        void Render()
        {
            all = YearStates();
            shown = [.. ChoiceOverview.Apply(all, choiceFilter)];
            resetFilters.IsEnabled = !string.IsNullOrEmpty(choiceFilter.Text) || choiceFilter.ClassName is not null
                || choiceFilter.State != ChoiceStateFilter.All || choiceFilter.OfferId is not null || choiceFilter.Semester is not null;
            var selected = choiceSelectedId is null ? null : all.FirstOrDefault(s => s.Record.Student.ExternalStudentId == choiceSelectedId);
            var open = selected is not null;
            var collapsed = open && choiceListCollapsed;
            root.ColumnDefinitions = new ColumnDefinitions(!open ? "*" : collapsed ? "0,0,*" : "1.05*,14,*");
            listPanel.IsVisible = !collapsed;
            Grid.SetColumn(detail, open ? 2 : 0); detail.IsVisible = open;
            if (!open) choiceEditor = null;
            else if (choiceEditor is not { } kept || kept.StudentId != choiceSelectedId || !kept.HasUnsavedInput())
                choiceEditor = BuildChoiceEditor(selected!);
            choiceEditor?.UpdateNavigation(); choiceEditor?.CheckOutdated();
            var view = choiceEditor?.View;
            if (view?.Parent is ContentControl previousHost && !ReferenceEquals(previousHost, detail)) previousHost.Content = null;
            detail.Content = view;
            var leavers = all.Count(s => s.HasLeft); var withChoice = all.Where(s => s.Active is not null && !s.HasLeft).ToArray();
            summary.Text = $"{shown.Length} von {all.Length} Personen angezeigt · {withChoice.Length} Kurswahlen · {all.Length - leavers - withChoice.Length} ohne Wahl · "
                + $"{withChoice.Count(s => s.Validation?.Status == ReviewStatus.Invalid)} mit Regelverletzung · {withChoice.Count(s => s.Validation?.Status == ReviewStatus.NeedsReview)} fachlich zu klären · "
                + $"{all.Count(s => s.RequiresReselection)} Nachwahl offen{(leavers == 0 ? "" : $" · nicht mitgezählt: {(leavers == 1 ? "1 bestätigter Abgänger" : $"{leavers} bestätigte Abgänger")}")}. Name anklicken, um die Wahl zu bearbeiten.";
            var columns = open ? "175,45,120,48,*,150" : "175,45,125,*,48,80,165,150";
            header.Content = new Border { Background = SoftAccent, Child = CompactLine(columns, open
                ? [Text("Schüler"), Text("Kl."), Text("Leistungsfächer"), Text("Kurse"), Text("Prüfstand"), Text("Abgänger")]
                : [Text("Schüler"), Text("Kl."), Text("Leistungsfächer"), Text("Basis- und Wahlfächer"), Text("Kurse"), Text("Mündlich"), Text("Prüfstand"), Text("Abgänger")]) };
            rows.Children.Clear();
            var index = 0;
            foreach (var state in shown)
            {
                var record = state.Record; var id = record.Student.ExternalStudentId;
                var choice = state.Active?.Snapshot;
                var religion = ReligionCases.For(state);
                var name = new Button { Name = "ResultOpen_" + id, Content = record.Student.DisplayName, Padding = new Thickness(4, 1), MinHeight = 24, Background = Brushes.Transparent,
                    HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, FontWeight = id == choiceSelectedId ? FontWeight.SemiBold : FontWeight.Normal };
                ToolTip.SetTip(name, id + " · Kurswahl dieser Person anzeigen und bearbeiten");
                name.Click += async (_, _) =>
                {
                    if (id == choiceSelectedId || !await ConfirmLeaveChoiceEditor()) return;
                    choiceSelectedId = id; Render();
                };
                var review = Text(FormatStatus(state.Validation?.Status) + (state.RequiresReselection ? " · Nachwahl" : "") + (religion?.AssessmentSubject is { } fp ? " · FP " + fp : "")
                    + (state.ClearedHints.IsEmpty ? "" : $" · {state.ClearedHints.Length} geklärt"));
                review.Name = "ResultReview_" + id;
                review.Foreground = state.Validation?.Status switch { ReviewStatus.Invalid => Red, ReviewStatus.NeedsReview => Yellow, ReviewStatus.Valid => Green, _ => Muted };
                var hints = ChoiceOverview.Violations(state.Validation).Select(v => "Regelverletzung: " + v).Concat(ChoiceOverview.Hints(state.Validation).Select(h => "Fachlich zu klären: " + h))
                    .Concat(state.ClearedHints.Select(h => $"Geklärt: {h.Message}\n{ClearedBy(h)}")).ToArray();
                ToolTip.SetTip(review, new TextBlock { TextWrapping = TextWrapping.Wrap, MaxWidth = 520,
                    Text = state.Active is null ? "Noch keine Kurswahl." : hints.Length == 0 ? "Keine offenen Punkte." : string.Join("\n\n", hints) });
                var departure = new ComboBox { Name = "ResultDeparture_" + id, ItemsSource = new[] { "Aktiv", "Voraussichtlich", "Bestätigt" }, SelectedIndex = (int)record.Student.Departure,
                    MinHeight = 28, Padding = new Thickness(6, 2), HorizontalAlignment = HorizontalAlignment.Stretch };
                var updating = false;
                departure.SelectionChanged += (_, _) =>
                {
                    if (updating || departure.SelectedIndex < 0 || departure.SelectedIndex == (int)record.Student.Departure) return;
                    try
                    {
                        var next = record with { Student = record.Student with { Departure = (DepartureStatus)departure.SelectedIndex }, Version = record.Version + 1, ChangedAt = DateTimeOffset.UtcNow, Actor = Actor };
                        store!.SaveStudent(next, record.Version); record = next;
                        all = [.. all.Select(s => s.Record.Student.ExternalStudentId == id ? s with { Record = record } : s)];
                        shown = [.. shown.Select(s => s.Record.Student.ExternalStudentId == id ? s with { Record = record } : s)];
                        Refresh(preserveEditor: true);
                        if (detail.GetLogicalDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "ChoiceSave")?.IsEnabled != true)
                            Render();
                        SetStatus(record.Student.DisplayName + ": Abgängerstatus gespeichert." + (record.HasLeft() ? " Die Person zählt jetzt nirgends mehr mit; ihre Wahl bleibt gespeichert." : " Kursplanung berücksichtigt die Änderung."), FeedbackKind.Success);
                    }
                    catch (Exception ex)
                    {
                        updating = true; departure.SelectedIndex = (int)record.Student.Departure; updating = false;
                        SetStatus("Abgängerstatus nicht gespeichert: " + ex.Message + " Kurswahlen erneut öffnen.", FeedbackKind.Error);
                    }
                };
                var lf = choice is null ? "–" : PlanningPresentation.Choices(choice, true, session!.Catalog);
                var count = Text(choice is null ? "–" : choice.Selections.Sum(s => s.Semesters.Length).ToString());
                if (choice is not null && choice.Selections.Sum(s => s.Semesters.Length) < ChoiceWorkflow.MinimumCourses) count.Foreground = Red;
                Control[] cells = open
                    ? [name, Text(record.Student.ClassName), Text(lf), count, review, departure]
                    : [name, Text(record.Student.ClassName), Text(lf), Text(choice is null ? "" : PlanningPresentation.Choices(choice, false, session!.Catalog).Replace(" · ", ", ")), count,
                        Text(choice is null ? "" : string.Join(", ", choice.PlannedOralSubjects)), review, departure];
                rows.Children.Add(new Border { Background = id == choiceSelectedId ? SoftAccent : index++ % 2 == 0 ? RowAlt : Brushes.White, Child = CompactLine(columns, cells) });
            }
            if (shown.Length == 0) rows.Children.Add(new TextBlock { Text = "Keine Person passt zu diesen Filtern.", Foreground = Muted, Margin = new Thickness(8, 12) });
        }
        void FilterChanged()
        {
            // Text events arrive deferred; ignore them once the page or the year is gone.
            if (resetting || session is null || store is null || visiblePage != "results" || !ReferenceEquals(pageHost.Content, root)) return;
            choiceFilter = new(search.Text ?? "", (classBox.SelectedItem as FilterItem)?.Value, (ChoiceStateFilter)Math.Max(0, stateBox.SelectedIndex),
                (offerBox.SelectedItem as FilterItem)?.Value, semesterBox.SelectedIndex > 0 ? semesterBox.SelectedIndex : null);
            Render();
        }
        resetFilters.Click += (_, _) =>
        {
            resetting = true;
            try
            {
                search.Text = "";
                classBox.SelectedIndex = 0;
                stateBox.SelectedIndex = 0;
                offerBox.SelectedIndex = 0;
                semesterBox.SelectedIndex = 0;
                choiceFilter = new();
            }
            finally { resetting = false; }
            Render();
        };
        search.TextChanged += (_, _) => FilterChanged();
        foreach (var box in new[] { classBox, stateBox, offerBox, semesterBox }) box.SelectionChanged += (_, _) => FilterChanged();
        Render();
        pageHost.Content = root; UpdateVisualNavigation();
    }

    // The working copy stays in memory until it is saved with a reason as a new teacher revision.
    private ChoiceEditor BuildChoiceEditor(TeacherState state)
    {
        var record = state.Record; var id = record.Student.ExternalStudentId; var active = state.Active; var catalog = session!.Catalog;
        var now = DateTimeOffset.UtcNow;
        var original = active?.Snapshot ?? new CourseChoice(2, Guid.NewGuid(), id, record.Student.GraduationYear, catalog.Version, ChoiceValidator.Version, 1, now, now,
            SubmissionStatus.Draft, ElectionPhase.Preliminary, [], []);
        var draft = original;
        var panel = new StackPanel { Spacing = 8, Margin = new Thickness(4, 0, 8, 0) };
        var titleRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto") };
        var navButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        Button NavButton(string name, string label, string tip, Func<Task> action)
        {
            var b = Button(label, action, tip); b.Name = name; b.Padding = new Thickness(8, 3); navButtons.Children.Add(b); return b;
        }
        var toggleList = NavButton("ChoiceToggleList", choiceListCollapsed ? "☰ Liste" : "⇤ Liste", choiceListCollapsed ? "Personenliste wieder einblenden." : "Personenliste ausblenden, um mehr Platz für die Bearbeitung zu haben.",
            () => { choiceNavigation!.ToggleList(); return Task.CompletedTask; });
        var previous = NavButton("ChoicePrevious", "◀", "Vorherige Person der angezeigten Liste.", () => choiceNavigation!.Move(-1));
        var nextPerson = NavButton("ChoiceNext", "▶", "Nächste Person der angezeigten Liste.", () => choiceNavigation!.Move(1));
        void UpdateNavigation() { previous.IsEnabled = choiceNavigation!.Neighbor(-1) is not null; nextPerson.IsEnabled = choiceNavigation!.Neighbor(1) is not null; }
        titleRow.Children.Add(navButtons);
        var titleWrap = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        titleWrap.Children.Add(new TextBlock { Name = "ChoiceEditorTitle", Text = $"{record.Student.DisplayName} · Klasse {record.Student.ClassName}", FontSize = 18, FontWeight = FontWeight.SemiBold, Foreground = Ink, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
        var dirtyBadge = new Border
        {
            Name = "ChoiceDirtyBadge", Background = YellowSoft, BorderBrush = Brush.Parse("#C48723"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 2), Margin = new Thickness(8, 2, 0, 2), VerticalAlignment = VerticalAlignment.Center, IsVisible = false,
            Child = new TextBlock { Text = "Ungespeicherte Änderungen", FontSize = 11, FontWeight = FontWeight.SemiBold, Foreground = Yellow }
        };
        Grid.SetColumn(titleWrap, 1); titleRow.Children.Add(titleWrap);
        var master = Button("Stammdaten und Historie", async () => { if (await ConfirmLeaveChoiceEditor()) OpenStudent(id); }, "Vorbildung, Ordner, frühere Stände und Wiederherstellung dieser Person.");
        master.Padding = new Thickness(8, 3); Grid.SetColumn(master, 2); titleRow.Children.Add(master);
        var close = Button("Schließen", async () => { if (!await ConfirmLeaveChoiceEditor()) return; choiceSelectedId = null; choiceReload(); }); close.Name = "ChoiceClose"; close.Padding = new Thickness(8, 3); close.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(close, 3); titleRow.Children.Add(close);
        panel.Children.Add(titleRow);
        dirtyBadge.HorizontalAlignment = HorizontalAlignment.Left; dirtyBadge.Margin = new Thickness(0, 0, 0, 0);
        panel.Children.Add(dirtyBadge);
        if (active is null) panel.Children.Add(Text("Für diese Person liegt noch keine Kurswahl vor. Sie können sie hier im Namen der Beratung erfassen."));
        else panel.Children.Add(new TextBlock { Foreground = Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap,
            Text = $"Aktueller Stand: {FormatRevisionSource(active.Source)} vom {active.ChangedAt.LocalDateTime:g}" + (state.RequiresReselection ? " · Nachwahl offen" + (string.IsNullOrWhiteSpace(state.Note) ? "" : " (" + state.Note + ")") : "") });

        // A new pupil's choice can come in while somebody is editing here. It is stored; only this working copy is behind then.
        bool NewerChoice() => store!.History(id).LastOrDefault()?.Id != active?.Id;
        const string newerText = "Inzwischen ist ein neuer Stand dieser Person eingegangen, zum Beispiel eine neue Schülerwahl. Klicken Sie auf „Verwerfen“, dann sehen Sie ihn und können Ihre Änderung dort eintragen.";
        var newer = new Border { Name = "ChoiceOutdated", Background = YellowSoft, CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 6), IsVisible = false, Child = Text(newerText) };
        panel.Children.Add(newer);
        void CheckOutdated() => newer.IsVisible = NewerChoice();
        string[] TypedNotes() => [.. hintNotes.Where(n => n.Key.StudentId == id && !string.IsNullOrWhiteSpace(n.Value)).Select(n => n.Key.Hint)];
        var gridHost = new StackPanel { Spacing = 2, Name = "ChoiceGrid" };
        var feedback = new StackPanel { Spacing = 6, Name = "ChoiceFeedback" };
        var reason = new TextBox { Name = "ChoiceReason", Watermark = "Begründung der Änderung (Pflicht, steht im Änderungsprotokoll)" };
        var force = new CheckBox { Name = "ChoiceForce", Content = "Trotz Regelverletzung speichern (Sonderfall, z. B. Zwischenstand)", IsVisible = false };
        var closeFollowUp = new CheckBox { Name = "ChoiceCloseReselection", Content = "Nachwahl damit abschließen", IsChecked = true, IsVisible = false };
        var editorErrorBox = InlineErrorBox("ChoiceEditorError", out var editorErrorText);
        reason.TextChanged += (_, _) => { reason.ClearValue(BorderBrushProperty); SetInlineError(editorErrorBox, editorErrorText, null); };
        force.IsCheckedChanged += (_, _) => SetInlineError(editorErrorBox, editorErrorText, null);
        Button save = null!;
        var storedValidation = active is null ? null : session.Judge(original, record).Validation;
        var comparison = new ContentControl { Name = "ChoiceComparisonHost" };
        var lastProposal = "";
        bool Changed() => !draft.Selections.OrderBy(s => s.OfferId, StringComparer.Ordinal).Select(s => s.OfferId + ":" + string.Join(",", s.Semesters.Order()))
                .SequenceEqual(original.Selections.OrderBy(s => s.OfferId, StringComparer.Ordinal).Select(s => s.OfferId + ":" + string.Join(",", s.Semesters.Order())))
            || !draft.PlannedOralSubjects.SequenceEqual(original.PlannedOralSubjects);

        void RenderFeedback()
        {
            feedback.Children.Clear();
            var judged = session.Judge(draft, record); var validation = judged.Validation;
            var summaries = ChoiceValidator.Summarize(draft, catalog);
            var total = draft.Selections.Sum(s => s.Semesters.Length);
            var totals = new TextBlock { Name = "ChoiceTotals", TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold, Foreground = total < ChoiceWorkflow.MinimumCourses ? Red : Ink,
                Text = $"{total} Halbjahreskurse (mindestens {ChoiceWorkflow.MinimumCourses}) · Kurse je HJ: {string.Join(" / ", summaries.Select(s => s.CourseCount))} · Wochenstunden je HJ: {string.Join(" / ", summaries.Select(s => s.WeeklyHours))}" };
            feedback.Children.Add(totals);
            void Box(string name, string title, ImmutableArray<string> items, IBrush background, IBrush foreground)
            {
                if (items.IsEmpty) return;
                var list = new StackPanel { Spacing = 3 };
                list.Children.Add(new TextBlock { Text = $"{title} ({items.Length})", FontWeight = FontWeight.SemiBold, Foreground = foreground });
                foreach (var item in items) list.Children.Add(new TextBlock { Text = "• " + item, TextWrapping = TextWrapping.Wrap, FontSize = 13, Foreground = Ink });
                feedback.Children.Add(new Border { Name = name, Background = background, CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 6), Child = list });
            }
            var violations = ChoiceOverview.Violations(validation); var hints = judged.Open;
            RenderComparison(total, violations.Length, hints.Length);
            Box("ChoiceViolations", "Regelverletzungen", violations, RedSoft, Red);
            HintBox(hints);
            if (violations.IsEmpty && hints.IsEmpty)
                feedback.Children.Add(new Border { Name = "ChoiceOk", Background = GreenSoft, CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 6),
                    Child = new TextBlock { Text = "✓ Keine offenen Punkte: formal gültig.", Foreground = Green, FontWeight = FontWeight.SemiBold } });
            ClearedBox(judged.Cleared);
            force.IsVisible = !violations.IsEmpty && Changed();
            if (violations.IsEmpty) force.IsChecked = false;
            closeFollowUp.IsVisible = state.RequiresReselection && violations.IsEmpty;
            var changed = Changed();
            // The list of changes is proposed as reason as long as the field holds no own text.
            var proposal = ChoiceChanges.ReasonProposal(original, draft, catalog);
            if ((reason.Text ?? "") == lastProposal) reason.Text = proposal;
            lastProposal = proposal;
            dirtyBadge.IsVisible = changed;
            save.IsEnabled = changed;
            SetInlineError(editorErrorBox, editorErrorText, null);
        }

        // Settled is bound to the stored state; with unsaved changes the hint may not even remain.
        void HintBox(ImmutableArray<OpenHint> hints)
        {
            if (hints.IsEmpty) return;
            var list = new StackPanel { Spacing = 6 };
            list.Children.Add(new TextBlock { Text = $"Besonderheiten – von der Oberstufenberatung zu klären ({hints.Length})", FontWeight = FontWeight.SemiBold, Foreground = Yellow });
            var unsaved = active is null || Changed();
            for (var i = 0; i < hints.Length; i++)
            {
                var hint = hints[i]; var n = i;
                var entry = new StackPanel { Spacing = 4 };
                entry.Children.Add(new TextBlock { Text = "• " + hint.Text, TextWrapping = TextWrapping.Wrap, FontSize = 13, Foreground = Ink });
                if (hint.NeedsInformation)
                {
                    var enter = Compact(Button("Fehlende Angabe eintragen →", async () => { if (await ConfirmLeaveChoiceEditor()) OpenStudent(id); }, "Öffnet die Person. Sobald die Angabe unter „Vorbildung“ steht, verschwindet der Hinweis von selbst."));
                    enter.Name = "ChoiceHintInfo_" + n; enter.HorizontalAlignment = HorizontalAlignment.Left; entry.Children.Add(enter);
                }
                else if (!unsaved)
                {
                    var settle = Compact(new Button { Name = "ChoiceHintSettle_" + n, Content = "Als geklärt markieren …", HorizontalAlignment = HorizontalAlignment.Left });
                    ToolTip.SetTip(settle, "Der Hinweis zählt dann nicht mehr als offen, bleibt aber mit Begründung nachlesbar. Ändert sich die Wahl oder die Vorbildung, geht er wieder auf.");
                    var note = new TextBox { Name = "ChoiceHintReason_" + n, Watermark = "Was wurde geklärt? z. B. „mit Schulleitung besprochen, genehmigt“", MinWidth = 260,
                        Text = hintNotes.GetValueOrDefault((id, hint.Text), "") };
                    var typed = !string.IsNullOrWhiteSpace(note.Text); settle.IsVisible = !typed;
                    note.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) hintNotes[(id, hint.Text)] = note.Text ?? ""; };
                    var error = InlineErrorBox("ChoiceHintError_" + n, out var errorText);
                    var confirm = Compact(Button("Geklärt", () =>
                    {
                        try { session.SettleHint(state, hint.Text, note.Text ?? ""); }
                        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { SetInlineError(error, errorText, ex.Message); note.Focus(); return; }
                        hintNotes.Remove((id, hint.Text));
                        HintsChanged("Hinweis als geklärt markiert.");
                    }));
                    confirm.Name = "ChoiceHintConfirm_" + n; confirm.Margin = new Thickness(8, 0, 0, 0);
                    var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), IsVisible = typed }; Grid.SetColumn(confirm, 1); row.Children.Add(note); row.Children.Add(confirm);
                    settle.Click += (_, _) => { settle.IsVisible = false; row.IsVisible = true; note.Focus(); };
                    entry.Children.Add(settle); entry.Children.Add(row); entry.Children.Add(error);
                }
                list.Children.Add(entry);
            }
            if (unsaved && hints.Any(h => !h.NeedsInformation))
                list.Children.Add(new TextBlock { Name = "ChoiceHintsSaveFirst", Text = "Zum Abhaken zuerst die Kurswahl speichern: Eine Klärung gilt immer für den gespeicherten Stand.", TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Muted });
            feedback.Children.Add(new Border { Name = "ChoiceHints", Background = YellowSoft, CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 6), Child = list });
        }
        void ClearedBox(ImmutableArray<HintClearance> cleared)
        {
            if (cleared.IsEmpty) return;
            var list = new StackPanel { Spacing = 8 };
            for (var i = 0; i < cleared.Length; i++)
            {
                var item = cleared[i];
                var entry = new StackPanel { Spacing = 3 };
                entry.Children.Add(new TextBlock { Text = "✓ " + item.Message, TextWrapping = TextWrapping.Wrap, FontSize = 13, Foreground = Ink });
                entry.Children.Add(new TextBlock { Text = ClearedBy(item), TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Muted });
                if (active is not null && !Changed())
                {
                    var reopen = Compact(Button("Wieder öffnen", () => { session.ReopenHint(state, item); HintsChanged("Hinweis wieder geöffnet."); }, "Der Hinweis zählt wieder als offen. Die bisherige Begründung bleibt im Bestand."));
                    reopen.Name = "ChoiceHintReopen_" + i; reopen.HorizontalAlignment = HorizontalAlignment.Left; entry.Children.Add(reopen);
                }
                list.Children.Add(entry);
            }
            feedback.Children.Add(new Expander { Name = "ChoiceCleared", Header = $"Geklärte Hinweise ({cleared.Length})", IsExpanded = false, HorizontalAlignment = HorizontalAlignment.Stretch, Content = list });
        }
        void HintsChanged(string message)
        {
            choiceEditor = null; // the next redraw builds the editor from the new stored state
            Refresh(preserveEditor: true);
            SetStatus(record.Student.DisplayName + ": " + message, FeedbackKind.Success);
            choiceReload();
        }

        // Stored state against the working copy, so the left list („gespeichert“) and the editor no longer seem to contradict each other.
        void RenderComparison(int total, int violations, int hints)
        {
            if (!Changed()) { comparison.Content = null; return; }
            var storedTotal = original.Selections.Sum(s => s.Semesters.Length);
            var table = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,90,110"), RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto") };
            void Cell(int row, int column, string text, bool bold = false, IBrush? color = null)
            {
                var t = new TextBlock { Text = text, FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal, Foreground = color ?? Ink, Margin = new Thickness(0, 1, 12, 1) };
                if (column > 0) t.HorizontalAlignment = HorizontalAlignment.Right;
                Grid.SetRow(t, row); Grid.SetColumn(t, column); table.Children.Add(t);
            }
            Cell(0, 1, "Gespeichert", true, Muted); Cell(0, 2, "Bearbeitung", true, Muted);
            Cell(1, 0, "Halbjahreskurse"); Cell(1, 1, active is null ? "–" : storedTotal.ToString()); Cell(1, 2, total.ToString(), true, total < ChoiceWorkflow.MinimumCourses ? Red : Ink);
            Cell(2, 0, "Regelverletzungen"); Cell(2, 1, storedValidation is null ? "–" : ChoiceOverview.Violations(storedValidation).Length.ToString()); Cell(2, 2, violations.ToString(), true, violations > 0 ? Red : Ink);
            Cell(3, 0, "Fachlich zu klären"); Cell(3, 1, storedValidation is null ? "–" : ChoiceOverview.Hints(storedValidation).Length.ToString()); Cell(3, 2, hints.ToString(), true, hints > 0 ? Yellow : Ink);
            var box = new StackPanel { Spacing = 4 };
            box.Children.Add(new TextBlock { Text = "Gespeicherter Stand und Bearbeitung", FontWeight = FontWeight.SemiBold, Foreground = Ink });
            box.Children.Add(table);
            var changes = new StackPanel { Name = "ChoiceChangeList", Spacing = 2 };
            foreach (var line in ChoiceChanges.Describe(original, draft, catalog)) changes.Children.Add(new TextBlock { Text = "• " + line, TextWrapping = TextWrapping.Wrap, FontSize = 13, Foreground = Ink });
            box.Children.Add(new TextBlock { Text = "Änderungen", FontWeight = FontWeight.SemiBold, Foreground = Muted, FontSize = 12, Margin = new Thickness(0, 4, 0, 0) });
            box.Children.Add(changes);
            comparison.Content = new Border { Name = "ChoiceComparison", Background = Brush.Parse("#F4F6FB"), BorderBrush = Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 6), Child = box };
        }

        void Set(CourseOffer offer, IEnumerable<int> semesters)
        {
            var list = semesters.Distinct().Order().ToImmutableArray();
            var selections = draft.Selections.Where(s => s.OfferId != offer.Id).ToImmutableArray();
            if (!list.IsEmpty) selections = selections.Add(new(offer.Id, offer.SubjectId, offer.Type, offer.Variant, list));
            var oral = draft.PlannedOralSubjects.Where(o => selections.Any(s => s.SubjectId == o && s.Type != CourseType.Lf)).ToImmutableArray();
            draft = draft with { Selections = selections, PlannedOralSubjects = oral };
            RenderGrid();
        }

        void RenderGrid()
        {
            gridHost.Children.Clear();
            const string columns = "*,46,46,46,46,34";
            var head = new Grid { ColumnDefinitions = new ColumnDefinitions(columns), Margin = new Thickness(0, 0, 0, 2) };
            for (var h = 1; h <= 4; h++) { var t = new TextBlock { Text = "HJ " + h, FontSize = 12, Foreground = Muted, HorizontalAlignment = HorizontalAlignment.Center }; Grid.SetColumn(t, h); head.Children.Add(t); }
            gridHost.Children.Add(head);
            foreach (var group in new[] { (Title: "Leistungsfächer", Lf: true), (Title: "Basis-, Wahl- und Seminarkurse", Lf: false) })
            {
                gridHost.Children.Add(new TextBlock { Text = group.Title, FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = Accent, Margin = new Thickness(0, 6, 0, 0) });
                var selections = draft.Selections.Where(s => (s.Type == CourseType.Lf) == group.Lf)
                    .OrderBy(s => s.Type).ThenBy(s => SubjectName(s.SubjectId), StringComparer.CurrentCulture).ToArray();
                if (selections.Length == 0) gridHost.Children.Add(new TextBlock { Text = "– noch nichts gewählt –", Foreground = Muted, FontSize = 12 });
                foreach (var selection in selections)
                {
                    var offer = catalog.Offers.FirstOrDefault(o => o.Id == selection.OfferId);
                    var key = selection.OfferId.Replace('-', '_');
                    var row = new Grid { ColumnDefinitions = new ColumnDefinitions(columns), MinHeight = 30 };
                    var offered = offer?.Status is OfferStatus.Offered or OfferStatus.Established;
                    var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Foreground = offered ? Ink : Red,
                        Text = (offer is null ? selection.OfferId + " (unbekanntes Angebot)" : OfferLabel(offer.Id) + (offered ? "" : $" ({FormatOfferStatus(offer.Status)})"))
                            + (draft.PlannedOralSubjects.Contains(selection.SubjectId) && selection.Type != CourseType.Lf ? "  · mündlich" : "") };
                    row.Children.Add(label);
                    for (var h = 1; h <= 4; h++)
                    {
                        var semester = h;
                        var scheduled = offer?.Schedule.Any(s => s.Semester == semester) == true;
                        var box = new CheckBox { Name = $"Choice_{key}_{semester}", IsChecked = selection.Semesters.Contains(semester), IsEnabled = offer is not null && (scheduled || selection.Semesters.Contains(semester)),
                            HorizontalAlignment = HorizontalAlignment.Center, MinWidth = 0, Padding = new Thickness(0) };
                        ToolTip.SetTip(box, scheduled ? (offer!.Type is CourseType.Lf or CourseType.Seminar ? "Wird immer für alle angebotenen Halbjahre belegt." : "Halbjahr " + semester + " belegen oder abwählen.") : "In diesem Halbjahr nicht angeboten.");
                        box.IsCheckedChanged += (_, _) =>
                        {
                            if (offer is null) return;
                            if (offer.Type is CourseType.Lf or CourseType.Seminar) Set(offer, box.IsChecked == true ? offer.Schedule.Select(s => s.Semester) : []);
                            else Set(offer, box.IsChecked == true ? selection.Semesters.Add(semester) : selection.Semesters.Remove(semester));
                        };
                        var stored = original.Selections.FirstOrDefault(s => s.OfferId == selection.OfferId)?.Semesters.Contains(semester) == true;
                        Control cell = box;
                        if (stored != selection.Semesters.Contains(semester))
                        {
                            cell = new Border { Name = $"ChoiceChanged_{key}_{semester}", Background = YellowSoft, BorderBrush = Brush.Parse("#C48723"), BorderThickness = new Thickness(1),
                                CornerRadius = new CornerRadius(4), HorizontalAlignment = HorizontalAlignment.Center, Child = box };
                            ToolTip.SetTip(cell, stored ? "Gegenüber dem gespeicherten Stand abgewählt." : "Gegenüber dem gespeicherten Stand neu belegt.");
                        }
                        Grid.SetColumn(cell, h); row.Children.Add(cell);
                    }
                    var remove = new Button { Name = "ChoiceRemove_" + key, Content = "✕", Padding = new Thickness(6, 1), MinHeight = 24, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center };
                    ToolTip.SetTip(remove, "Diesen Kurs vollständig aus der Wahl entfernen.");
                    remove.Click += (_, _) => { draft = draft with { Selections = [.. draft.Selections.Where(s => s.OfferId != selection.OfferId)],
                        PlannedOralSubjects = [.. draft.PlannedOralSubjects.Where(o => o != selection.SubjectId || draft.Selections.Any(s => s.SubjectId == o && s.OfferId != selection.OfferId && s.Type != CourseType.Lf))] }; RenderGrid(); };
                    Grid.SetColumn(remove, 5); row.Children.Add(remove);
                    gridHost.Children.Add(new Border { BorderBrush = Line, BorderThickness = new Thickness(0, 0, 0, 1), Child = row });
                }
                // Courses of the stored state that the working copy no longer contains: visible and restorable.
                foreach (var removed in original.Selections.Where(o => (o.Type == CourseType.Lf) == group.Lf && !draft.Selections.Any(s => s.OfferId == o.OfferId))
                    .OrderBy(s => SubjectName(s.SubjectId), StringComparer.CurrentCulture))
                {
                    var key = removed.OfferId.Replace('-', '_');
                    var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), MinHeight = 30 };
                    var label = new TextBlock { Name = "ChoiceRemoved_" + key, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Foreground = Muted,
                        TextDecorations = TextDecorations.Strikethrough, Text = OfferLabel(removed.OfferId) + $" ({string.Join(", ", removed.Semesters.Select(h => "HJ " + h))})" };
                    row.Children.Add(label);
                    var restore = new Button { Name = "ChoiceRestore_" + key, Content = "↺ wiederherstellen", Padding = new Thickness(6, 1), MinHeight = 24, FontSize = 12 };
                    ToolTip.SetTip(restore, "Diesen Kurs wie im gespeicherten Stand wieder aufnehmen.");
                    restore.Click += (_, _) => { draft = draft with { Selections = [.. draft.Selections.Where(s => s.OfferId != removed.OfferId), removed] }; RenderGrid(); };
                    Grid.SetColumn(restore, 1); row.Children.Add(restore);
                    gridHost.Children.Add(new Border { Background = YellowSoft, BorderBrush = Line, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(4, 0), Child = row });
                }
            }
            var profile = new ProfileContext(ProfileStatus.Verified, record.Student.Prerequisites);
            var addItems = catalog.Offers.Where(o => o.Status is OfferStatus.Offered or OfferStatus.Established && !draft.Selections.Any(s => s.OfferId == o.Id))
                .OrderBy(o => o.Type == CourseType.Lf ? 0 : 1).ThenBy(o => SubjectName(o.SubjectId), StringComparer.CurrentCulture).ThenBy(o => o.Type)
                .Select(o => new FilterItem(o.Id, OfferLabel(o.Id) + (new ChoiceValidator().GetAvailability(o, profile, catalog).CanSelect ? "" : "  (persönliche Voraussetzung fehlt/unklar)"))).ToArray();
            var add = new ComboBox { Name = "ChoiceAdd", ItemsSource = addItems, PlaceholderText = "Kurs hinzufügen …", MinWidth = 300, Margin = new Thickness(0, 8, 0, 0) };
            add.SelectionChanged += (_, _) =>
            {
                if ((add.SelectedItem as FilterItem)?.Value is not { } offerId) return;
                var offer = catalog.Offers.Single(o => o.Id == offerId);
                // Choosing a subject as LF replaces its basic course, as in the pupil program.
                if (offer.Type == CourseType.Lf) draft = draft with { Selections = [.. draft.Selections.Where(s => !(s.SubjectId == offer.SubjectId && s.Type != CourseType.Lf))],
                    PlannedOralSubjects = draft.PlannedOralSubjects.Remove(offer.SubjectId) };
                var required = ChoiceWorkflow.Required(draft with { PlannedOralSubjects = [] }, profile).FirstOrDefault(r => r.SubjectId == offer.SubjectId);
                // Sport only in the semesters without exemption, civics and geography only where they are compulsory.
                Set(offer, offer.Type == CourseType.Bf && required is not null && offer.SubjectId is "GK" or "GEO" or "SP" ? required.Semesters : offer.Schedule.Select(s => s.Semester));
            };
            gridHost.Children.Add(add);
            var oralSubjects = draft.Selections.Where(s => s.Type == CourseType.Bf && s.SubjectId != "GEO").Select(s => s.SubjectId).Distinct().OrderBy(SubjectName, StringComparer.CurrentCulture).ToArray();
            var oralRow = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            oralRow.Children.Add(new TextBlock { Text = "Mündlich geplant:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            var oralBoxes = new List<ComboBox>();
            for (var i = 0; i < 2; i++)
            {
                var current = draft.PlannedOralSubjects.ElementAtOrDefault(i);
                var items = new[] { new FilterItem(null, "— nicht geplant —") }.Concat(oralSubjects.Select(s => new FilterItem(s, SubjectName(s)))).ToList();
                if (current is not null && !oralSubjects.Contains(current)) items.Add(new FilterItem(current, SubjectName(current) + " (derzeit nicht wählbar)"));
                var box = new ComboBox { Name = "ChoiceOral" + (i + 1), ItemsSource = items, SelectedItem = items.FirstOrDefault(x => x.Value == current) ?? items[0], MinWidth = 170, Margin = new Thickness(0, 0, 8, 0) };
                oralBoxes.Add(box); oralRow.Children.Add(box);
            }
            foreach (var box in oralBoxes) box.SelectionChanged += (_, _) =>
            {
                draft = draft with { PlannedOralSubjects = [.. oralBoxes.Select(b => (b.SelectedItem as FilterItem)?.Value).OfType<string>().Distinct()] };
                RenderGrid();
            };
            ToolTip.SetTip(oralRow, "Unverbindliche Planung der zwei mündlichen Prüfungsfächer. Zur Auswahl stehen die belegten Basisfächer.");
            gridHost.Children.Add(oralRow);
            RenderFeedback();
        }

        void SaveEdits()
        {
            try
            {
                if (NewerChoice()) { CheckOutdated(); throw new InvalidOperationException(newerText); }
                var validation = session.Judge(draft, record).Validation;
                if (validation.Status == ReviewStatus.Invalid && force.IsChecked != true)
                    throw new InvalidOperationException("Bitte die Regelverletzungen beheben oder „Trotz Regelverletzung speichern“ ankreuzen.");
                var text = reason.Text ?? "";
                session.Save(draft with { OfferVersion = catalog.Version, RuleVersion = ChoiceValidator.Version, Revision = active is null ? 1 : active.Snapshot.Revision + 1, UpdatedAt = DateTimeOffset.UtcNow },
                    active?.Id, RevisionSource.TeacherEdit, text);
                var closed = false;
                if (state.RequiresReselection && closeFollowUp.IsChecked == true && validation.Status != ReviewStatus.Invalid) { session.FollowUp(id, false, null, text); closed = true; }
                // Saved: the next redraw builds the editor from the new stored state.
                choiceEditor = null;
                Refresh(preserveEditor: true);
                SetStatus(record.Student.DisplayName + ": Kurswahl als neuer Stand gespeichert" + (closed ? "; Nachwahl abgeschlossen." : ".")
                    + (validation.Status == ReviewStatus.Invalid ? " Es bestehen weiterhin Regelverletzungen." : ""),
                    validation.Status == ReviewStatus.Invalid ? FeedbackKind.Warning : FeedbackKind.Success);
                choiceReload();
            }
            catch (Exception ex)
            {
                SetInlineError(editorErrorBox, editorErrorText, ex.Message);
                if (string.IsNullOrWhiteSpace(reason.Text)) { reason.BorderBrush = Red; reason.Focus(); }
                throw;
            }
        }
        save = Button("Änderung speichern", SaveEdits, "Speichert die geänderte Wahl als neuen Stand mit Begründung. Die ursprüngliche Schülerwahl bleibt in der Historie.");
        save.Name = "ChoiceSave";
        var print = Button("Kontrollbogen (PDF) …", () =>
        {
            try
            {
                if (Changed()) throw new InvalidOperationException("Bitte zuerst die Änderung speichern; gedruckt wird der gespeicherte Stand.");
                return SavePdf(ControlSheetsPdf([state]), "Kontrollbogen-" + id);
            }
            catch (Exception ex)
            {
                SetInlineError(editorErrorBox, editorErrorText, ex.Message);
                throw;
            }
        }, "Kontrollbogen dieser Person als PDF (ohne Unterschriftenzeile).");
        print.Name = "ChoicePrint";
        var reset = Button("Verwerfen", () =>
        {
            DropHintNotes(id);
            // Changed elsewhere in the meantime: start again from what is stored now.
            if (NewerChoice() || store!.Students().FirstOrDefault(s => s.Student.ExternalStudentId == id)?.Version != record.Version) { choiceEditor = null; choiceReload(); return; }
            draft = original; reason.Text = ""; lastProposal = ""; reason.ClearValue(BorderBrushProperty); SetInlineError(editorErrorBox, editorErrorText, null); RenderGrid();
        }, "Ungespeicherte Änderungen zurücknehmen.");
        reset.Name = "ChoiceReset";
        RenderGrid();
        // Warnings first: red and yellow must be visible without scrolling.
        panel.Children.Add(comparison); panel.Children.Add(feedback); panel.Children.Add(gridHost);
        // Reason and save stay visible at the bottom, however long the grid is.
        var footer = new StackPanel { Name = "ChoiceSaveBar", Spacing = 6, Margin = new Thickness(4, 8, 8, 0) };
        reason.AcceptsReturn = false; ToolTip.SetTip(reason, "Wird mit der Liste der Änderungen vorbelegt, solange Sie keinen eigenen Text eingeben.");
        footer.Children.Add(reason); footer.Children.Add(force); footer.Children.Add(closeFollowUp); footer.Children.Add(editorErrorBox);
        var buttons = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var button in new[] { Primary(save), reset, print }) { button.Margin = new Thickness(0, 0, 8, 6); buttons.Children.Add(button); }
        footer.Children.Add(buttons);
        var layout = new DockPanel();
        var footerBorder = new Border { BorderBrush = Line, BorderThickness = new Thickness(0, 1, 0, 0), Background = Brushes.White, Child = footer };
        DockPanel.SetDock(footerBorder, Dock.Bottom); layout.Children.Add(footerBorder);
        layout.Children.Add(new ScrollViewer { Content = panel });
        var view = new Border { BorderBrush = Line, BorderThickness = new Thickness(1, 0, 0, 0), Padding = new Thickness(12, 0, 0, 0), Child = layout };
        // A reason that only repeats the proposal is no own input; the changes themselves count.
        bool ChoiceTouched() => Changed() || !string.IsNullOrWhiteSpace(reason.Text) && reason.Text != lastProposal;
        bool TrySave() => Succeeds(() =>
        {
            if (ChoiceTouched()) SaveEdits();
            // Typed explanations belong to the state that is stored now; a hint that is gone needs none.
            foreach (var hint in TypedNotes())
            {
                var stored = YearStates().Single(s => s.Record.Student.ExternalStudentId == id);
                if (session!.Judge(stored.Active!.Snapshot, stored.Record).Open.Any(h => h.Text == hint && !h.NeedsInformation)) session.SettleHint(stored, hint, hintNotes[(id, hint)]);
                hintNotes.Remove((id, hint));
            }
        });
        return new ChoiceEditor(id, record.Student.DisplayName, view, () => ChoiceTouched() || TypedNotes().Length > 0, TrySave, UpdateNavigation, CheckOutdated, () => !ChoiceTouched());
    }

    /// <summary>
    /// Before the open choice editor is replaced (other person, closing, other page, closing the window): with unsaved
    /// input ask „Speichern / Verwerfen / Abbrechen“. Returns whether the caller may continue.
    /// </summary>
    private async Task<bool> ConfirmLeaveChoiceEditor()
    {
        if (choiceEditor is not { } editor || !editor.HasUnsavedInput()) return true;
        switch (await AskUnsavedChoice(editor))
        {
            case UnsavedChoiceAnswer.Save: return editor.TrySave();
            case UnsavedChoiceAnswer.Discard: DropHintNotes(editor.StudentId); choiceEditor = null; return true;
            default: return false;
        }
    }

    private Task<UnsavedChoiceAnswer> AskUnsavedChoice(ChoiceEditor editor) => editor.OnlyNotes()
        ? AskUnsaved("UnsavedChoiceDialog", $"Bei {editor.StudentName} steht eine Klärung, die noch nicht bestätigt ist.",
            "Speichern markiert den Hinweis als geklärt. Verwerfen löscht den eingetippten Text.", allowSave: true)
        : AskUnsaved("UnsavedChoiceDialog", $"Die Kurswahl von {editor.StudentName} enthält ungespeicherte Änderungen.",
            "Speichern legt einen neuen Stand mit der eingegebenen Begründung an. Verwerfen nimmt die Änderungen zurück.", allowSave: true);

    private static string ClearedBy(HintClearance clearance) => $"geklärt am {clearance.At.LocalDateTime:dd.MM.yyyy} von {clearance.Actor}: {clearance.Reason}";

    private string FilterDescription()
    {
        var parts = new List<string>();
        if (choiceFilter.ClassName is { } c) parts.Add("Klasse " + c);
        if (choiceFilter.State != ChoiceStateFilter.All) parts.Add(choiceFilter.State switch
        {
            ChoiceStateFilter.WithoutChoice => "ohne Wahl", ChoiceStateFilter.Incomplete => "unvollständige Kurswahl", ChoiceStateFilter.Violation => "Regelverletzung",
            ChoiceStateFilter.NeedsReview => "zu prüfen", ChoiceStateFilter.Valid => "formal gültig", ChoiceStateFilter.ReselectionOpen => "Nachwahl offen", ChoiceStateFilter.HintsCleared => "mit geklärten Hinweisen", _ => "Feststellungsprüfung nötig"
        });
        if (choiceFilter.OfferId is { } o && session!.Catalog.Offers.FirstOrDefault(x => x.Id == o) is { } offer) parts.Add(ChoiceOverview.OfferTitle(session.Catalog, offer));
        if (choiceFilter.Semester is { } h) parts.Add("HJ " + h);
        if (!string.IsNullOrWhiteSpace(choiceFilter.Text)) parts.Add("Suche „" + choiceFilter.Text.Trim() + "“");
        return "Abitur " + session!.Catalog.GraduationYear + " · " + (parts.Count == 0 ? "alle Personen" : string.Join(" · ", parts));
    }

    internal byte[] OverviewPdf(IReadOnlyCollection<TeacherState> states) => PlanningPrint.Overview(session!.Catalog.GraduationYear, FilterDescription(),
        [.. states.Select(s => new[] { s.Record.Student.DisplayName, s.Record.Student.ClassName,
            s.Active is null ? "–" : PlanningPresentation.Choices(s.Active.Snapshot, true, session!.Catalog), s.Active is null ? "" : PlanningPresentation.Choices(s.Active.Snapshot, false, session!.Catalog).Replace(" · ", ", "),
            s.Active is null ? "" : string.Join(", ", s.Active.Snapshot.PlannedOralSubjects),
            FormatStatus(s.Validation?.Status) + (s.RequiresReselection ? ", Nachwahl" : "") + (s.Record.Student.Departure == DepartureStatus.Active ? "" : ", Abgänger: " + FormatDeparture(s.Record.Student.Departure).ToLowerInvariant()) })]);

    internal byte[] ControlSheetsPdf(IReadOnlyCollection<TeacherState> states) => PlanningPrint.ControlSheets(
        states.Select(s =>
        {
            var guidance = DocumentGuidance.FormatControlSheetMessages(s.Validation, session!.Catalog, s.Active?.Snapshot);
            return new ControlSheetItem(s.Record, s.Active?.Snapshot, [.. guidance.Violations], [.. guidance.Hints]);
        }), session!.Catalog);

    internal byte[] CourseListsPdf(IReadOnlyCollection<TeacherState> states)
    {
        var lists = choiceFilter.OfferId is { } offerId
            ? [ChoiceOverview.Members(states, session!.Catalog, offerId, choiceFilter.Semester)]
            : ChoiceOverview.AllCourseLists(states, session!.Catalog, choiceFilter.Semester);
        return PlanningPrint.CourseLists(session.Catalog.GraduationYear, lists.Where(l => !l.Members.IsEmpty).Select(l => new CourseListPrint(
            l.Title + (choiceFilter.ClassName is { } c ? " · Klasse " + c : "") + (l.Leavers == 0 ? "" : l.Leavers == 1 ? " · 1 bestätigter Abgänger nicht aufgeführt" : $" · {l.Leavers} bestätigte Abgänger nicht aufgeführt"),
            [.. l.Members.Select((m, i) => new[] { (i + 1).ToString(), m.Student.Student.DisplayName, m.Student.Student.ClassName,
                m.Semesters.SequenceEqual(new[] { 1, 2, 3, 4 }) ? "HJ 1–4" : "HJ " + string.Join(", ", m.Semesters) })])));
    }

    internal byte[] ReselectionsPdf(IReadOnlyCollection<TeacherState> states)
    {
        var catalog = session!.Catalog;
        var items = states.Where(s => s.Active is not null && (s.RequiresReselection || s.Validation?.Status == ReviewStatus.Invalid)).Select(s =>
        {
            var removed = s.Active!.Source == RevisionSource.OfferCancellation
                ? s.Active.Changes.Where(c => c.Before.Length > 0 && c.After.Length == 0 && catalog.Offers.Any(o => o.Id == c.OfferId)).Select(c => c.OfferId).ToArray() : [];
            var guidance = DocumentGuidance.BuildReselection(s.Record, s.Active.Snapshot, catalog, removed);
            return new ReselectionPrintItem(s.Record, s.Active.Snapshot, removed)
            {
                Steps = [.. guidance.Steps.Select(x => new ReselectionStep(x.Heading, x.Text, x.Options))],
                SummaryNote = guidance.SummaryNote,
                Deadline = s.ReselectionDeadline is { } due ? DateOnly.FromDateTime(due.LocalDateTime) : null
            };
        }).ToArray();
        if (items.Length == 0) throw new InvalidOperationException("Unter den angezeigten Personen ist keine Nachwahl offen, und keine Wahl verletzt eine Regel.");
        return PlanningPrint.Reselections(items, catalog);
    }

    /// <summary>Same page for everyone, without personal data; the folder comes from the root chosen for the distribution.</summary>
    internal byte[] PupilLeafletPdf()
    {
        Ready();
        var root = (distributionRoot.Text ?? "").Trim();
        // Explorer wording instead of a technical path: „M:\Allgemein“ becomes „M: → Allgemein“.
        var folder = string.Join(" → ", root.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries));
        return PupilLeaflet.Render(new(session!.Catalog.GraduationYear, folder, workspace?.Active?.SubmissionDeadline,
            [.. PupilGuide.Glossary(session.Catalog).Select(g => (g.Term, g.Meaning))]));
    }

    private async Task SavePdf(byte[] pdf, string name)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { Title = "PDF speichern und zum Drucken öffnen", DefaultExtension = "pdf",
            SuggestedFileName = $"{name}-Abitur-{session!.Catalog.GraduationYear}-{DateTime.Now:yyyyMMdd-HHmm}.pdf", FileTypeChoices = [new("PDF") { Patterns = ["*.pdf"] }] });
        var path = file?.TryGetLocalPath(); if (path is null) return;
        if (!Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Dateiendung muss .pdf sein.");
        WriteNew(path, pdf);
        SetStatus("PDF gespeichert: " + path + ". Im PDF-Programm drucken (Strg+P). Enthält personenbezogene Daten – nur intern verwenden.", FeedbackKind.Success);
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception ex) { SetStatus((status.Text ?? "") + " Automatisches Öffnen nicht möglich: " + ex.Message, FeedbackKind.Warning); }
    }
}
