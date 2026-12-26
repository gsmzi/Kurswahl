using System.Collections.Immutable;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using GsmKurswahl.Application;
using GsmKurswahl.Domain;
using GsmKurswahl.ImportExport;
using GsmKurswahl.Rules;

namespace GsmKurswahl.StudentApp;

// Guided layout: stepper on top, one task area on the left, the permanent plan on the right.
// All decisions come from StudentSession/ChoiceWorkflow; this class only arranges and forwards them.
public sealed class MainWindow : Window
{
    private static readonly IBrush Page = Brush("#F3F4F8"), Card = Brushes.White, Line = Brush("#D5D7DF"),
        Ink = Brush("#1B2038"), Muted = Brush("#5A6075"), Accent = Brush("#1E287D"), AccentSoft = Brush("#EAEBF7"),
        Done = Brush("#2D6A2E"), DoneSoft = Brush("#EAF3DE"), Warn = Brush("#854F0B"), WarnSoft = Brush("#FAEEDA"),
        Danger = Brush("#A32D2D"), LfFill = Brush("#1E287D"), BfFill = Brush("#8FA6D4"), OtherFill = Brush("#D8A866"), Empty = Brush("#ECEEF3");
    private static readonly string[] StepNames = ["Leistungsfächer", "Prüfungsfächer", "Pflichtbereiche", "Weitere Kurse", "Überblick"];

    private readonly StudentSession session;
    private readonly Bitmap schoolLogo;
    private readonly WrapPanel stepper = new();
    private readonly StackPanel content = new() { Spacing = 12 };
    private readonly ScrollViewer stepScroll = new();
    private readonly StackPanel plan = new() { Spacing = 10 };
    private readonly TextBlock fileStatus = Text("", 13);
    private readonly TextBlock error = Text("", 14);
    private readonly Border errorNotice = new() { Name = "ErrorNotice", Background = Brush("#FCEBEB"), BorderBrush = Danger, BorderThickness = new Thickness(4, 1, 1, 1), CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 6), Margin = new Thickness(0, 0, 0, 8), IsVisible = false };
    private readonly TextBlock successText = Text("", 13, color: Done);
    private readonly Border successNotice = new() { Name = "SuccessNotice", Background = DoneSoft, BorderBrush = Done, BorderThickness = new Thickness(4, 1, 1, 1), CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 6), Margin = new Thickness(0, 0, 0, 8), IsVisible = false };
    private readonly TextBlock stepBlockerHint = new() { Name = "StepBlockerHint", FontSize = 13, Foreground = Warn, TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(12, 0), IsVisible = false };
    private readonly Border stateBadge = Pill("", WarnSoft, Warn);
    private readonly Border hoursWarning = Notice("", WarnSoft, Warn);
    private readonly Button previous = new() { Content = "_Zurück", Name = "PreviousStep" };
    private readonly Button next = new() { Content = "_Weiter", Name = "NextStep" };
    private readonly Button save = new() { Content = "_Speichern", Name = "SaveButton" };
    private readonly Button load = new() { Content = "Gespeicherten Stand _laden", Name = "LoadButton" };
    private readonly CheckBox autosave = new() { Content = "Automatisch zwischenspeichern", IsChecked = true };
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1.5) };
    private readonly StackPanel prerequisiteList = new() { Spacing = 3 };
    private readonly Expander prerequisiteExpander, glossaryExpander;
    private readonly string technicalDetails;
    private string? expandedTask;
    private int lastRenderedStep = -1;
    private bool closeConfirmed;
    private bool closePromptOpen;

    /// <summary>Asks before an LF change with side effects; defaults to the preview dialog. Automated runs may answer directly.</summary>
    public Func<string, ChoicePreview, Task<bool>>? LfChangeConfirmation { get; set; }

    public MainWindow(StudentSession session, string filePath, string account)
    {
        this.session = session;
        using (var logoStream = SchoolAssets.OpenLogoStream())
            schoolLogo = new Bitmap(logoStream);
        technicalDetails = $"Datei: {filePath} · Betriebssystemkonto: {account} (keine bestätigte Schulzuordnung)";
        prerequisiteExpander = new Expander
        {
            Name = "Prerequisites",
            Content = new ScrollViewer { Content = prerequisiteList, MaxHeight = 140 },
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(0), MinHeight = 0, IsExpanded = false
        };
        var glossary = new StackPanel { Spacing = 4, Margin = new Thickness(12, 8, 16, 8) };
        foreach (var entry in PupilGuide.Glossary(session.Catalog)) glossary.Children.Add(Text($"{entry.Term}: {entry.Meaning}", 13));
        glossaryExpander = new Expander
        {
            Name = "Glossary", Header = Text("Was bedeuten LF, BF, HJ und Aufgabenfelder?", 13, FontWeight.SemiBold, Accent),
            Content = new ScrollViewer { Content = glossary, MaxHeight = 200 },
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Top, Padding = new Thickness(0), MinHeight = 0, IsExpanded = false
        };
        Title = session.AllowSelfServicePrerequisites
            ? $"GSM-Kurswahl {ProgramVersion.Short} | Testversion (Selbstauskunft)"
            : $"GSM-Kurswahl {ProgramVersion.Short} | Schülerprogramm";
        Width = 1440; Height = 900; MinWidth = 900; MinHeight = 600;
        WindowState = WindowState.Maximized;
        RequestedThemeVariant = ThemeVariant.Light;
        Background = Page;
        Foreground = Ink;
        Styles.Add(new StyleInclude(new Uri("avares://GsmKurswahl.StudentApp/")) { Source = new Uri("avares://GsmKurswahl.StudentApp/StudentStyles.axaml") });
        next.Classes.Add("primary");

        var outer = new DockPanel();
        var topBarStack = new StackPanel();
        topBarStack.Children.Add(new Border { Height = 4, Background = Accent });
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), RowDefinitions = new RowDefinitions("Auto,Auto"), MaxWidth = 1760, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(20, 10) };
        var title = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        var titleLine = new WrapPanel();
        titleLine.Children.Add(Text("GSM-Kurswahl", 24, FontWeight.Bold, Accent));
        var badge = stateBadge; badge.Name = "StateBadge";
        badge.VerticalAlignment = VerticalAlignment.Center;
        badge.Margin = new Thickness(12, 4, 0, 4);
        ToolTip.SetTip(badge, "Die automatische Prüfung unterstützt deine Planung. Die Oberstufenberatung prüft abschließend gegen die Schuldaten und offene Einzelfragen.");
        titleLine.Children.Add(badge);
        title.Children.Add(titleLine);
        var identityText = session.AllowSelfServicePrerequisites
            ? "Unverbindliche Testversion (Selbstauskunft)"
            : string.IsNullOrWhiteSpace(session.Profile.DisplayName)
                ? $"Schüler-ID {session.Choice.StudentId}"
                : $"{session.Profile.DisplayName}" + (string.IsNullOrWhiteSpace(session.Profile.ClassName) ? "" : $" · Klasse {session.Profile.ClassName}") + $" ({session.Choice.StudentId})";
        var subtitleSuffix = session.AllowSelfServicePrerequisites ? " · Testangebot ohne schulische Freigabe" : "";
        title.Children.Add(Text($"{identityText} · Abitur {session.Catalog.GraduationYear}{subtitleSuffix}", 13, color: Muted));
        if (session.Catalog.SubmissionDeadline is { } deadline)
        {
            var overdue = DateOnly.FromDateTime(DateTime.Today) > deadline;
            var hint = Text(overdue
                ? $"Der Abgabetermin ({deadline:dd.MM.yyyy}) ist vorbei. Deine Wahl wird von der Oberstufenberatung eingesammelt; Änderungen bitte nur noch nach Rücksprache."
                : $"Bitte bis {deadline:dd.MM.yyyy} fertig wählen und speichern. Danach sammelt die Oberstufenberatung die Wahl ein.", 13, FontWeight.SemiBold, overdue ? Warn : null);
            hint.Name = "SubmissionDeadlineHint";
            title.Children.Add(hint);
        }
        header.Children.Add(title);
        var toolbar = new StackPanel { Name = "FileToolbar", Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        title.Name = "WindowHeading";
        toolbar.Children.Add(autosave); toolbar.Children.Add(load); toolbar.Children.Add(save);
        Grid.SetColumn(toolbar, 1); header.Children.Add(toolbar);

        var logoImage = new Image
        {
            Name = "SchoolLogo",
            Source = schoolLogo,
            Height = 46,
            Width = 46 * SchoolAssets.LogoAspectRatio,
            Stretch = Stretch.Fill,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        RenderOptions.SetBitmapInterpolationMode(logoImage, BitmapInterpolationMode.HighQuality);
        AutomationProperties.SetName(logoImage, "Schullogo Gymnasium bei St. Michael Schwäbisch Hall");
        ToolTip.SetTip(logoImage, "Gymnasium bei St. Michael Schwäbisch Hall");
        var headerDivider = new Border { Width = 1, Height = 36, Background = Line, VerticalAlignment = VerticalAlignment.Center };
        var logoBox = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(14, 0, 0, 0) };
        logoBox.Children.Add(headerDivider);
        logoBox.Children.Add(logoImage);
        Grid.SetColumn(logoBox, 2); header.Children.Add(logoBox);

        topBarStack.Children.Add(header);
        var topBar = new Border { Background = Card, BorderBrush = Line, BorderThickness = new Thickness(0, 0, 0, 1), Child = topBarStack };
        DockPanel.SetDock(topBar, Dock.Top); outer.Children.Add(topBar);

        void AdaptHeader()
        {
            var compact = ClientSize.Width < 1360;
            Grid.SetColumnSpan(title, compact ? 2 : 1);
            Grid.SetRow(toolbar, compact ? 1 : 0);
            Grid.SetColumn(toolbar, compact ? 0 : 1);
            Grid.SetColumnSpan(toolbar, compact ? 3 : 1);
            toolbar.HorizontalAlignment = compact ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            toolbar.Margin = new Thickness(0, compact ? 8 : 0, compact ? 0 : 14, 0);
            headerDivider.IsVisible = !compact;
        }
        SizeChanged += (_, _) => AdaptHeader();
        AdaptHeader();

        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), Margin = new Thickness(20, 12, 20, 16), MaxWidth = 1760 };
        root.Children.Add(stepper); stepper.Margin = new Thickness(0, 0, 0, 12);

        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("3*,2*") };
        var left = new DockPanel();
        var navigation = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Margin = new Thickness(0, 12, 0, 0) };
        navigation.Children.Add(previous);
        Grid.SetColumn(stepBlockerHint, 1); navigation.Children.Add(stepBlockerHint);
        Grid.SetColumn(next, 2); navigation.Children.Add(next);
        DockPanel.SetDock(navigation, Dock.Bottom); left.Children.Add(navigation);

        error.Foreground = Danger; error.Name = "ErrorText"; error.VerticalAlignment = VerticalAlignment.Center;
        var errorIcon = new TextBlock { Text = "⚠", FontWeight = FontWeight.Bold, Foreground = Danger, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        var dismissError = new Button { Name = "DismissError", Content = "✕", MinHeight = 24, MinWidth = 24, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        dismissError.Classes.Add("dismiss");
        ToolTip.SetTip(dismissError, "Meldung ausblenden");
        dismissError.Click += (_, _) => { error.Text = ""; errorNotice.IsVisible = false; };
        var errorGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        errorGrid.Children.Add(errorIcon);
        Grid.SetColumn(error, 1); errorGrid.Children.Add(error);
        Grid.SetColumn(dismissError, 2); errorGrid.Children.Add(dismissError);
        errorNotice.Child = errorGrid;
        DockPanel.SetDock(errorNotice, Dock.Top); left.Children.Add(errorNotice);

        successText.Name = "SuccessText"; successText.VerticalAlignment = VerticalAlignment.Center;
        var dismissSuccess = new Button { Name = "DismissSuccess", Content = "✕", MinHeight = 24, MinWidth = 24, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        dismissSuccess.Classes.Add("dismiss");
        ToolTip.SetTip(dismissSuccess, "Meldung ausblenden");
        dismissSuccess.Click += (_, _) => ClearSuccess();
        var successGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        successGrid.Children.Add(successText);
        Grid.SetColumn(dismissSuccess, 1); successGrid.Children.Add(dismissSuccess);
        successNotice.Child = successGrid;
        DockPanel.SetDock(successNotice, Dock.Top); left.Children.Add(successNotice);

        stepScroll.Content = content;
        left.Children.Add(Panel(stepScroll));
        left.Margin = new Thickness(0, 0, 16, 0);
        body.Children.Add(left);
        var right = Panel(new ScrollViewer { Content = plan });
        Grid.SetColumn(right, 1); body.Children.Add(right);
        Grid.SetRow(body, 1); root.Children.Add(body);

        var footer = new StackPanel { Spacing = 3, Margin = new Thickness(0, 10, 0, 0) };
        hoursWarning.Name = "HoursWarning";
        footer.Children.Add(hoursWarning);
        fileStatus.Name = "FileStatus";
        footer.Children.Add(fileStatus);
        prerequisiteExpander.VerticalAlignment = VerticalAlignment.Top;
        var explanations = new Grid { ColumnDefinitions = new ColumnDefinitions("3*,16,2*") };
        explanations.Children.Add(glossaryExpander);
        Grid.SetColumn(prerequisiteExpander, 2); explanations.Children.Add(prerequisiteExpander);
        footer.Children.Add(explanations);
        Grid.SetRow(footer, 2); root.Children.Add(footer);
        outer.Children.Add(root);
        Content = outer;

        previous.Click += (_, _) => Edit(session.PreviousStep);
        next.Click += (_, _) => Edit(() => { expandedTask = null; session.NextStep(); });
        save.Click += async (_, _) =>
        {
            var wasDirty = session.IsDirty || !session.HasSavedFile;
            await RunFileAction(() => session.SaveAsync());
            if (wasDirty && !session.IsDirty && !session.LoadFailed && string.IsNullOrEmpty(error.Text))
                ShowSuccess("✓ Gespeichert.");
        };
        load.Click += async (_, _) =>
        {
            timer.Stop();
            if (!session.IsDirty || await Confirm("Ungespeicherte Änderungen verwerfen und die gespeicherte Wahl laden?"))
                await RunFileAction(() => session.LoadAsync(discardChanges: true));
            // Cancelled (or loading failed): pending changes must still be saved automatically.
            if (autosave.IsChecked == true && session.IsDirty && !session.LoadFailed) timer.Start();
        };
        timer.Tick += async (_, _) =>
        {
            timer.Stop();
            if (autosave.IsChecked == true && session.IsDirty && !session.LoadFailed)
                await RunFileAction(() => session.SaveAsync());
        };
        session.Changed += Refresh;
        Opened += async (_, _) => await RunFileAction(() => session.LoadAsync());
        Closing += async (_, e) =>
        {
            if (closeConfirmed) return;
            if (session.IsBusy) { e.Cancel = true; return; }
            if (!session.IsDirty) return;
            e.Cancel = true; timer.Stop();
            if (closePromptOpen) return;
            closePromptOpen = true;
            try { if (await ConfirmClose()) { closeConfirmed = true; Close(); } }
            finally { closePromptOpen = false; }
        };
        Closed += (_, _) => { timer.Stop(); session.Changed -= Refresh; schoolLogo.Dispose(); };
        Refresh();
    }

    private void ShowSuccess(string message)
    {
        successText.Text = message;
        successNotice.IsVisible = !string.IsNullOrWhiteSpace(message);
    }

    private void ClearSuccess()
    {
        successText.Text = "";
        successNotice.IsVisible = false;
    }

    private void Edit(Action edit)
    {
        timer.Stop();
        ClearSuccess();
        try
        {
            error.Text = ""; edit();
            if (autosave.IsChecked == true && !session.LoadFailed) timer.Start();
        }
        catch (InvalidOperationException ex) { error.Text = ex.Message; Refresh(); }
    }

    private async Task RunFileAction(Func<Task> action)
    {
        ClearSuccess();
        try { error.Text = ""; await action(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or System.Text.Json.JsonException)
        { error.Text = ex.Message + " Bei Unklarheiten die Oberstufenberatung kontaktieren."; }
        Refresh();
    }

    // Controls are rebuilt from the session state; keyboard focus is restored by control name.
    private void Refresh()
    {
        var focused = (FocusManager?.GetFocusedElement() as Control)?.Name;
        if (lastRenderedStep != session.Step)
        {
            stepScroll.Offset = new Vector(0, 0);
            lastRenderedStep = session.Step;
        }
        BuildStepper();
        content.Children.Clear();
        content.Children.Add(session.Step switch { 0 => PrerequisitesStep(), 1 => LfStep(), 2 => OralStep(), 3 => AreaStep(), 4 => ExtraStep(), _ => ReviewStep() });
        BuildPlan();
        UpdatePrerequisitePanel();
        var hoursMessage = session.Validation.Messages.FirstOrDefault(m => m.Rule.Id == "GSM-HOURS-UPPER");
        hoursWarning.IsVisible = hoursMessage is not null;
        ((TextBlock)hoursWarning.Child!).Text = hoursMessage?.Explanation ?? "";
        previous.IsEnabled = !session.IsBusy && session.Step > session.FirstStep;
        next.IsVisible = session.Step < StudentSession.LastStep;
        next.IsEnabled = !session.IsBusy && session.StepError is null;
        next.Content = session.Step switch { 3 when session.Tasks.Any(t => !t.IsSatisfied) => "Später entscheiden, _weiter", _ => "_Weiter" };
        var blocker = session.Step < StudentSession.LastStep && session.StepError is { } stepErr ? PlainText(stepErr) : "";
        stepBlockerHint.Text = blocker;
        stepBlockerHint.IsVisible = blocker.Length > 0;
        ToolTip.SetTip(stepBlockerHint, blocker.Length > 0 ? blocker : null);
        save.IsEnabled = !session.IsBusy && !session.LoadFailed;
        load.IsEnabled = !session.IsBusy;
        fileStatus.Text = session.IsBusy ? "Dateivorgang läuft …" : session.Message;
        // The badge next to the title already shows saved/unsaved; the line stays for everything else (loading, errors).
        fileStatus.IsVisible = session.IsBusy || !(session.Message.StartsWith("Ungespeicherte Änderungen", StringComparison.Ordinal)
            || session.Message.StartsWith("Gespeichert", StringComparison.Ordinal));
        errorNotice.IsVisible = !string.IsNullOrEmpty(error.Text);
        var saved = !session.IsDirty && !session.LoadFailed && session.HasSavedFile;
        // Saving happens after the first click already; green and „eingesammelt“ only when nothing is left to do.
        var finished = saved && session.ReviewTodos.IsEmpty;
        ((TextBlock)stateBadge.Child!).Text = session.LoadFailed ? "Datei nicht lesbar · bitte melden"
            : session.IsDirty ? "Noch nicht gespeichert" : finished ? "Gespeichert · wird von der Oberstufenberatung eingesammelt"
            : saved ? "Gespeichert · noch nicht fertig" : "Vorläufig · noch nichts gespeichert";
        stateBadge.Background = finished ? DoneSoft : WarnSoft; ((TextBlock)stateBadge.Child!).Foreground = finished ? Done : Warn;
        if (focused is not null && content.GetLogicalDescendants().OfType<Control>()
            .Concat(plan.GetLogicalDescendants().OfType<Control>())
            .Concat(stepper.Children).FirstOrDefault(c => c.Name == focused) is { } target)
            target.Focus();
    }

    private void BuildStepper()
    {
        stepper.Children.Clear();
        var open = session.Tasks.Count(t => !t.IsSatisfied);
        for (var i = session.FirstStep; i <= StudentSession.LastStep; i++)
        {
            var step = i;
            var label = i == 0 ? "Vorinfos"
                : StepNames[i - 1] + (i == 3 && session.Step >= 3 && open > 0 ? $" · {open} offen" : "");
            var current = i == session.Step;
            var done = i < session.Step;
            // A finished step with something missing must not look done.
            var unfinished = done && (i == 3 && open > 0 || i == 4 && ProgressCourses < ChoiceWorkflow.MinimumCourses);
            var text = (unfinished ? "○ " : done ? "✓ " : $"{i} ") + label;
            if (!done || session.IsBusy)
            {
                // Not clickable: a plain label, so future steps do not look like disabled buttons.
                stepper.Children.Add(new Border
                {
                    Name = "Step_" + i, Padding = new Thickness(12, 6), Margin = new Thickness(0, 0, 6, 4), CornerRadius = new CornerRadius(4),
                    Background = current ? AccentSoft : Brushes.Transparent, BorderBrush = current ? Accent : Line, BorderThickness = new Thickness(current ? 1.5 : 1),
                    Child = Text(text, 14, current ? FontWeight.SemiBold : FontWeight.Normal, current ? Accent : Muted)
                });
                continue;
            }
            var button = new Button { Name = "Step_" + i, Content = text, Margin = new Thickness(0, 0, 6, 4) };
            button.Classes.Add(unfinished ? "step-open" : "step-done");
            ToolTip.SetTip(button, $"Zurück zu Schritt {step}");
            button.Click += (_, _) => Edit(() => { expandedTask = null; session.GoToStep(step); });
            stepper.Children.Add(button);
        }
    }

    private Control PrerequisitesStep()
    {
        var panel = Step("Deine Vorinfos für den Probelauf", "Gib hier deine bisherigen Fächer und dein Profil aus der Mittelstufe an. In der Schulversion sind diese Angaben durch die Oberstufenberatung hinterlegt.");
        var p = session.Profile.Prerequisites;
        var hasF = p.ContinuedLanguages.Contains("F", StringComparer.OrdinalIgnoreCase);
        var hasL = p.ContinuedLanguages.Contains("L", StringComparer.OrdinalIgnoreCase);
        var hasI = p.ItalianProfile == Knowledge.Yes;

        void UpdatePrior(Func<PriorEducation, PriorEducation> update) =>
            Edit(() => session.SetTestPrerequisites(update(session.Profile.Prerequisites)));

        ImmutableArray<string> BuildLanguages(bool f, bool l, bool i)
        {
            var list = ImmutableArray.CreateBuilder<string>();
            list.Add("E");
            if (f) list.Add("F");
            if (l) list.Add("L");
            if (i) list.Add("I");
            return list.ToImmutable();
        }

        void AddRadio(StackPanel target, string name, string group, string label, bool selected, Action onSelected)
        {
            var button = new RadioButton { Name = name, GroupName = group, Content = label, IsChecked = selected, IsEnabled = !session.IsBusy };
            button.IsCheckedChanged += (_, _) => { if (button.IsChecked == true) onSelected(); };
            target.Children.Add(Option(button, selected));
        }

        void AddCheck(StackPanel target, string name, string label, bool selected, Action<bool> onChanged)
        {
            var box = new CheckBox { Name = name, Content = label, IsChecked = selected, IsEnabled = !session.IsBusy };
            box.IsCheckedChanged += (_, _) => onChanged(box.IsChecked == true);
            target.Children.Add(Option(box, selected));
        }

        static Border GroupCard(StackPanel body) => new()
        {
            Background = Brush("#F7F8FB"), BorderBrush = Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 10), Child = body
        };

        var langGroup = new StackPanel { Spacing = 6 };
        langGroup.Children.Add(Text("Fortgeführte Fremdsprachen (spätestens ab Klasse 8)", 15, FontWeight.SemiBold));
        langGroup.Children.Add(Text("Englisch (1. Fremdsprache) ist am GSM für alle fortgeführt.", 12, color: Muted));
        AddRadio(langGroup, "Prereq_Lang_F", "Prereq_Lang", "Englisch + Französisch", hasF && !hasL,
            () => UpdatePrior(x => x with { ContinuedLanguages = BuildLanguages(true, false, x.ItalianProfile == Knowledge.Yes) }));
        AddRadio(langGroup, "Prereq_Lang_L", "Prereq_Lang", "Englisch + Latein", hasL && !hasF,
            () => UpdatePrior(x => x with { ContinuedLanguages = BuildLanguages(false, true, x.ItalianProfile == Knowledge.Yes) }));
        if (hasF && hasL)
            langGroup.Children.Add(Text("In deiner Wahl stehen Französisch und Latein. Bitte wähle deine zweite Fremdsprache aus.", 12));
        panel.Children.Add(GroupCard(langGroup));

        var profileGroup = new StackPanel { Spacing = 6 };
        profileGroup.Children.Add(Text("Profil & Zusatzqualifikationen (Klasse 8–10)", 15, FontWeight.SemiBold));
        AddCheck(profileGroup, "Prereq_Italian", "Italienisch als 3. Fremdsprache (sprachliches Profil ab Klasse 8)", hasI,
            yes => UpdatePrior(x => x with
            {
                ItalianProfile = yes ? Knowledge.Yes : Knowledge.No,
                ContinuedLanguages = BuildLanguages(
                    x.ContinuedLanguages.Contains("F", StringComparer.OrdinalIgnoreCase),
                    x.ContinuedLanguages.Contains("L", StringComparer.OrdinalIgnoreCase),
                    yes)
            }));
        AddCheck(profileGroup, "Prereq_Imp", "Profilfach IMP (Informatik, Mathematik, Physik) in Klasse 8–10", p.InformaticsImp == Knowledge.Yes,
            yes => UpdatePrior(x => x with { InformaticsImp = yes ? Knowledge.Yes : Knowledge.No }));
        AddCheck(profileGroup, "Prereq_InfBridge", "Informatik-Brückenkurs in Klasse 10 besucht", p.InformaticsBridge == Knowledge.Yes,
            yes => UpdatePrior(x => x with { InformaticsBridge = yes ? Knowledge.Yes : Knowledge.No }));
        AddCheck(profileGroup, "Prereq_Bili", "Durchgängig bilingualer Bildungsgang (Englisch)", p.ContinuousBilingual == Knowledge.Yes,
            yes => UpdatePrior(x => x with { ContinuousBilingual = yes ? Knowledge.Yes : Knowledge.No }));
        panel.Children.Add(GroupCard(profileGroup));

        var relGroup = new StackPanel { Spacing = 6 };
        relGroup.Children.Add(Text("Besuchter Religions- bzw. Ethikunterricht in Klasse 10", 15, FontWeight.SemiBold));
        AddRadio(relGroup, "Prereq_Rel_ETH", "Prereq_Rel", "Ethik (ETH)", p.ReligionEthicsGrade10 == "ETH",
            () => UpdatePrior(x => x with { ReligionEthicsGrade10 = "ETH", ReligionEthicsPermission = Knowledge.Yes, ReligionEthicsExamPermission = Knowledge.Unknown }));
        AddRadio(relGroup, "Prereq_Rel_ER", "Prereq_Rel", "Evangelische Religion (ER)", p.ReligionEthicsGrade10 == "ER",
            () => UpdatePrior(x => x with { ReligionEthicsGrade10 = "ER", ReligionEthicsPermission = Knowledge.Yes, ReligionEthicsExamPermission = Knowledge.Unknown }));
        AddRadio(relGroup, "Prereq_Rel_KR", "Prereq_Rel", "Katholische Religion (KR)", p.ReligionEthicsGrade10 == "KR",
            () => UpdatePrior(x => x with { ReligionEthicsGrade10 = "KR", ReligionEthicsPermission = Knowledge.Yes, ReligionEthicsExamPermission = Knowledge.Unknown }));
        AddRadio(relGroup, "Prereq_Rel_Unknown", "Prereq_Rel", "Keiner / Wechsel / Sonderfall prüfen", p.ReligionEthicsGrade10 is not ("ER" or "KR" or "ETH"),
            () => UpdatePrior(x => x with { ReligionEthicsGrade10 = null, ReligionEthicsPermission = Knowledge.Unknown, ReligionEthicsExamPermission = Knowledge.Unknown }));
        panel.Children.Add(GroupCard(relGroup));

        var sportGroup = new StackPanel { Spacing = 6 };
        sportGroup.Children.Add(Text("Sportunterricht in der Kursstufe", 15, FontWeight.SemiBold));
        var sport = p.SportExemptSemesters ?? [];
        AddRadio(sportGroup, "Prereq_Sport_None", "Prereq_Sport", "Keine Sportbefreiung (reguläre Teilnahme)", sport.IsEmpty,
            () => UpdatePrior(x => x with { SportExemptSemesters = [], PermanentSportExemption = Knowledge.No }));
        AddRadio(sportGroup, "Prereq_Sport_12", "Prereq_Sport", "Sportbefreiung in HJ 1+2", sport.SequenceEqual([1, 2]),
            () => UpdatePrior(x => x with { SportExemptSemesters = [1, 2], PermanentSportExemption = Knowledge.No }));
        AddRadio(sportGroup, "Prereq_Sport_34", "Prereq_Sport", "Sportbefreiung in HJ 3+4", sport.SequenceEqual([3, 4]),
            () => UpdatePrior(x => x with { SportExemptSemesters = [3, 4], PermanentSportExemption = Knowledge.No }));
        AddRadio(sportGroup, "Prereq_Sport_1234", "Prereq_Sport", "Dauerhafte Sportbefreiung in HJ 1–4", sport.SequenceEqual([1, 2, 3, 4]),
            () => UpdatePrior(x => x with { SportExemptSemesters = [1, 2, 3, 4], PermanentSportExemption = Knowledge.Yes }));
        panel.Children.Add(GroupCard(sportGroup));

        return panel;
    }

    private Control LfStep()
    {
        var panel = Step("Wähle drei Leistungsfächer", "Wähle mindestens zwei Fächer aus der oberen Gruppe. Auch das dritte Fach darf aus dieser Gruppe kommen. Alle drei laufen über HJ 1–4.");
        if (session.Choice.Selections.Any(s => s.Type != CourseType.Lf))
            panel.Children.Add(Text("Wenn du ein bisheriges Basisfach als Leistungsfach wählst, wird seine Basisfachbelegung automatisch entfernt. Gehe anschließend die weiteren Schritte erneut durch.", 13, color: Muted));
        if (session.LfChangeMessage.Length > 0) panel.Children.Add(Notice(session.LfChangeMessage, WarnSoft, Warn));
        var chosen = session.Choice.Selections.Where(s => s.Type == CourseType.Lf).ToArray();
        panel.Children.Add(Text(chosen.Length < 3 ? $"{chosen.Length} von 3 gewählt – noch {3 - chosen.Length}" : $"{chosen.Length} von 3 gewählt · zum Tauschen zuerst ein Leistungsfach abwählen", 15, FontWeight.SemiBold));
        if (chosen.Length >= 3 && session.StepError is { } stepError) panel.Children.Add(Notice(PlainText(stepError), WarnSoft, Warn));
        foreach (var group in session.LfOfferGroups())
        {
            panel.Children.Add(Text(group.Heading, 15, FontWeight.SemiBold));
            foreach (var offer in group.Offers)
            {
                var isChosen = chosen.Any(s => s.OfferId == offer.Id);
                // A fourth LF cannot be checked; otherwise its basic course would be removed by accident.
                var box = new CheckBox { Name = ControlName("Offer", offer.Id), Content = OfferLabel(offer), IsChecked = isChosen, IsEnabled = !session.IsBusy && (isChosen || chosen.Length < 3) };
                box.IsCheckedChanged += async (_, _) =>
                {
                    var semesters = box.IsChecked == true ? offer.Schedule.Select(h => h.Semester).ToArray() : [];
                    // Once later steps are filled, an LF change shows its effects first and takes effect only when confirmed.
                    if (session.Choice.Selections.Any(s => s.Type != CourseType.Lf) && session.Preview(offer.Id, semesters) is { HasSideEffects: true } preview
                        && !await (LfChangeConfirmation ?? ConfirmPreview)(box.IsChecked == true ? $"Du wählst {session.SubjectName(offer.SubjectId)} als Leistungsfach." : $"Du wählst {session.SubjectName(offer.SubjectId)} als Leistungsfach ab.", preview))
                    { Refresh(); return; }
                    Edit(() => session.SetSelection(offer.Id, semesters));
                };
                panel.Children.Add(Option(box, isChosen));
            }
        }
        AddRestricted(panel, session.RestrictedOffers(lf: true), "Derzeit nicht wählbare Leistungsfach-Angebote");
        return panel;
    }

    private Control OralStep()
    {
        var panel = Step("Plane zwei mündliche Prüfungsfächer", "Zusammen mit deinen Leistungsfächern müssen Deutsch, Mathematik und alle drei Aufgabenfelder abgedeckt sein. Die Planung ist unverbindlich.");
        if (session.LfChangeMessage.Length > 0) panel.Children.Add(Notice(session.LfChangeMessage, WarnSoft, Warn));
        foreach (var subject in session.ForcedOral)
            panel.Children.Add(Notice($"✓ {session.SubjectName(subject)} ist gesetzt, weil du es nicht als Leistungsfach hast.", DoneSoft, Done));
        var planned = session.Choice.PlannedOralSubjects;
        var free = 2 - planned.Length;
        panel.Children.Add(Text(free > 0 ? (free == 1 ? "Noch 1 Fach wählen" : "Noch 2 Fächer wählen") : "Beide Prüfungsfächer geplant", 15, FontWeight.SemiBold));
        if (planned.Length == 2 && session.StepError is { } stepError) panel.Children.Add(Notice(PlainText(stepError), WarnSoft, Warn));
        foreach (var subject in session.OrderSubjects(planned.Where(s => !session.ForcedOral.Contains(s)).Concat(session.UsefulOralCandidates).Distinct()))
        {
            var p = session.Profile.Prerequisites;
            var assessment = session.Profile.Status == ProfileStatus.Verified && subject is "ETH" or "ER" or "KR" && p.ReligionEthicsGrade10 is { } grade10
                && grade10 != subject && p.ReligionEthicsExamPermission == Knowledge.Unknown;
            var box = new CheckBox { Name = "Oral_" + subject, Content = session.SubjectName(subject) + (assessment ? " · nicht in Klasse 10 besucht: Feststellungsprüfung zu Beginn von HJ 1 nötig" : ""), IsChecked = planned.Contains(subject), IsEnabled = !session.IsBusy };
            box.IsCheckedChanged += (_, _) => Edit(() => session.SetOral(subject, box.IsChecked == true));
            panel.Children.Add(Option(box, box.IsChecked == true));
        }
        var hidden = session.OrderSubjects(session.OralCandidates.Except(session.UsefulOralCandidates).Except(planned)).Select(session.SubjectName).ToArray();
        if (hidden.Length > 0 && free > 0)
            panel.Children.Add(new Expander
            {
                Name = "HiddenOral", Header = $"Weitere Fächer ohne vollständige Kombination ({hidden.Length})", FontSize = 12, HorizontalAlignment = HorizontalAlignment.Stretch,
                Content = Text(string.Join(", ", hidden) + ". Mit diesen Fächern wären zusammen mit deinen Leistungsfächern Deutsch, Mathematik oder eines der drei Aufgabenfelder nicht abgedeckt. Wenn du eines davon mündlich möchtest, ändere zuerst das andere Prüfungsfach oder deine Leistungsfächer.", 12, color: Muted)
            });
        return panel;
    }

    private Control AreaStep()
    {
        var panel = Step("Pflichtbereiche", "Pflichtfächer sind eingetragen und im Plan mit „Pflicht“ markiert. Hier entscheidest du nur noch, wo es eine Auswahl gibt.");
        var automatic = session.Plan.Where(r => r.IsAutomatic && !r.IsOpen).Select(r => $"{r.Label} (HJ {Semesters(r.Semesters)})").ToArray();
        if (automatic.Length > 0) panel.Children.Add(Notice("✓ Eingetragen: " + string.Join(", ", automatic), DoneSoft, Done));
        if (session.SportExemptionNote.Length > 0)
        {
            var sportNote = Text(session.SportExemptionNote, 13, color: Muted); sportNote.Name = "SportExemptionNote"; panel.Children.Add(sportNote);
        }
        if (session.AutomaticMessage.Length > 0) panel.Children.Add(Notice(session.AutomaticMessage, WarnSoft, Warn));
        foreach (var message in session.Validation.Messages.Where(m => m.Rule.Id == "AGVO-RELIGION"))
            panel.Children.Add(Notice(message.Explanation, WarnSoft, Warn));
        var tasks = session.Tasks;
        var expanded = expandedTask ?? tasks.FirstOrDefault(t => !t.IsSatisfied && t.Choose > 0)?.Id;
        foreach (var task in tasks)
        {
            if (task.Id == expanded && task.Choose > 0) { panel.Children.Add(TaskCard(task)); continue; }
            var answer = task.FulfilledBySubjects.Select(session.SubjectName)
                .Concat(session.SelectedTaskOptions(task).Select(id => session.SubjectName(session.Catalog.Offers.Single(o => o.Id == id).SubjectId))).ToArray();
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            row.Children.Add(Text(task.IsSatisfied ? $"✓ {task.Title}: {string.Join(", ", answer)}" : $"○ {task.Title} – offen", 14, color: task.IsSatisfied ? Done : Warn));
            if (task.Choose > 0)
            {
                var change = new Button { Name = ControlName("Task", task.Id), Content = task.IsSatisfied ? "Ändern" : "Jetzt wählen", IsEnabled = !session.IsBusy };
                change.Click += (_, _) => { expandedTask = task.Id; Refresh(); };
                Grid.SetColumn(change, 1); row.Children.Add(change);
            }
            panel.Children.Add(new Border { Child = row, Padding = new Thickness(10, 6), BorderBrush = Line, BorderThickness = new Thickness(0, 0, 0, 1) });
        }
        return panel;
    }

    private Control TaskCard(ChoiceTask task)
    {
        var card = new StackPanel { Spacing = 8 };
        var open = session.Tasks.Count(t => !t.IsSatisfied);
        card.Children.Add(Text(task.IsSatisfied ? "Antwort ändern" : $"Offene Frage · noch {open} offen", 12, color: Muted));
        card.Children.Add(Text(task.Title + (task.Choose > 1 ? $" – wähle {task.Choose}" : ""), 18, FontWeight.SemiBold));
        if (task.FulfilledBySubjects.Length > 0)
            card.Children.Add(Text("Bereits belegt: " + string.Join(", ", task.FulfilledBySubjects.Select(session.SubjectName)), 13, color: Done));
        card.Children.Add(Text(task.Hint, 13, color: Muted));
        // Every course already selected for the whole period is shown as chosen. Radio buttons only while
        // a new answer simply replaces the single visible one; otherwise check boxes add or remove explicitly.
        var selected = session.SelectedTaskOptions(task);
        var replaces = session.ReplacesTaskAnswer(task);
        if (selected.Length > 1)
            card.Children.Add(Text("Du hast mehrere passende Kurse belegt. Abwählen entfernt den jeweiligen Kurs; andere Kurse bleiben erhalten.", 13, color: Muted));
        foreach (var offerId in session.OrderOffers(task.OptionOfferIds.Union(task.ChosenOfferIds).Select(id => session.Catalog.Offers.Single(o => o.Id == id))).Select(o => o.Id))
        {
            var offer = session.Catalog.Offers.Single(o => o.Id == offerId);
            var chosen = selected.Contains(offerId);
            var locked = chosen && session.IsRequiredSubject(offer.SubjectId);
            var canSwitchVariant = !chosen && task.OptionOfferIds.Contains(offerId)
                && selected.Any(id => session.Catalog.Offers.Single(o => o.Id == id).SubjectId == offer.SubjectId);
            CreateToggle(out var toggle, replaces, ControlName("Option", offerId), OfferLabel(offer) + (locked ? " · durch Prüfungsplanung gesetzt" : ""), chosen, task.Id);
            toggle.IsEnabled = !session.IsBusy && !locked && (chosen || task.OptionOfferIds.Contains(offerId))
                && (!locked || canSwitchVariant);
            toggle.IsCheckedChanged += (_, _) =>
            {
                // A radio group unchecks the previous answer itself; ChooseTaskOption replaces it in the model.
                if (toggle is RadioButton && toggle.IsChecked != true) return;
                Edit(() => session.ChooseTaskOption(task.Id, offerId, toggle.IsChecked == true));
            };
            card.Children.Add(Option(toggle, chosen));
        }
        AddRestricted(card, [.. task.Restricted.Select(r => (session.Catalog.Offers.Single(o => o.Id == r.OfferId), r.Explanation))], "Weitere derzeit nicht wählbare Angebote");
        if (task.IsSatisfied && expandedTask == task.Id)
        {
            var close = new Button { Name = "TaskDone", Content = "Fertig" };
            close.Click += (_, _) => { expandedTask = null; Refresh(); };
            card.Children.Add(close);
        }
        return new Border { Child = card, Padding = new Thickness(14), CornerRadius = new CornerRadius(8), BorderBrush = Accent, BorderThickness = new Thickness(1.5) };
    }

    private Control ExtraStep()
    {
        var panel = Step("Weitere Kurse", "Ergänze Kurse, bis du die Mindestzahl erreichst. Regulär wählst du ganze Schuljahre (HJ 1+2 bzw. HJ 3+4). Einzelhalbjahre werden nur bei einer passenden Ausnahme angeboten.");
        panel.Children.Add(Text(Progress(), 15, FontWeight.SemiBold, ProgressCourses >= ChoiceWorkflow.MinimumCourses ? Done : null));
        var adjustable = session.Choice.Selections.Where(s => s.Type != CourseType.Lf).Select(s => (Selection: s, Offer: session.Catalog.Offers.FirstOrDefault(o => o.Id == s.OfferId)))
            .Where(x => x.Offer is not null && (!session.LockedSemesters(x.Selection.OfferId).Any() || x.Offer.Schedule.Length > session.LockedSemesters(x.Selection.OfferId).Length)).ToArray();
        var adjustableOrder = session.OrderOffers(adjustable.Select(x => x.Offer!)).Select(o => o.Id).ToList();
        adjustable = [.. adjustable.OrderBy(x => adjustableOrder.IndexOf(x.Offer!.Id))];
        if (adjustable.Length > 0)
        {
            panel.Children.Add(Text("Deine Kurse anpassen", 15, FontWeight.SemiBold));
            foreach (var (selection, offer) in adjustable) panel.Children.Add(SelectionRow(selection, offer!));
        }
        var extras = session.OrderOffers(session.ExtraOffers);
        if (extras.Length > 0)
        {
            panel.Children.Add(Text("Kurs hinzufügen", 15, FontWeight.SemiBold));
            foreach (var offer in extras)
            {
                var initial = AcademicRules.InitialExtraSemesters(offer);
                var hint = offer.SubjectId == "VKM" && offer.Schedule.Length == 4 ? " · 1. Jahr, optional beide Jahre"
                    : initial.Length == 1 ? " · +1 Kurs" : $" · +{initial.Length} Kurse";
                var box = new CheckBox { Name = ControlName("Offer", offer.Id), Content = OfferLabel(offer) + hint, IsEnabled = !session.IsBusy };
                box.IsCheckedChanged += (_, _) => Edit(() => session.SetSelection(offer.Id, initial));
                // Effect on course count and weekly hours before the course is added.
                var option = new StackPanel { Spacing = 2 };
                option.Children.Add(box);
                if (session.Preview(offer.Id, initial) is { } preview)
                {
                    var line = Text("Mit diesem Kurs: " + preview.Totals, 12, color: Muted);
                    line.Name = ControlName("Preview", offer.Id); line.Margin = new Thickness(28, 0, 0, 0);
                    option.Children.Add(line);
                }
                panel.Children.Add(Option(option, false));
            }
        }
        AddRestricted(panel, session.RestrictedOffers(lf: false), "Weitere derzeit nicht wählbare Angebote");
        return panel;
    }

    private Control SelectionRow(CourseSelection selection, CourseOffer offer)
    {
        var locked = session.LockedSemesters(selection.OfferId);
        var row = new StackPanel { Spacing = 4 };
        var removable = locked.IsEmpty;
        if (removable)
        {
            var box = new CheckBox { Name = ControlName("Offer", offer.Id), Content = OfferLabel(offer), IsChecked = true, IsEnabled = !session.IsBusy };
            box.IsCheckedChanged += (_, _) => Edit(() => session.SetSelection(offer.Id, []));
            row.Children.Add(box);
        }
        else row.Children.Add(Text(OfferLabel(offer) + " · Pflicht in HJ " + Semesters(locked), 14));
        var semesters = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Thickness(28, 0, 0, 0) };
        foreach (var unit in session.SemesterSelectionUnits(offer.Id))
        {
            var isSelected = unit.All(selection.Semesters.Contains);
            var nextSemesters = (isSelected ? selection.Semesters.Except(unit) : selection.Semesters.Union(unit)).ToImmutableArray();
            var validVkmContinuation = offer.SubjectId != "VKM" || !AcademicRules.HasVkmContinuationWithoutFirstYear(nextSemesters);
            var box = new CheckBox
            {
                Name = ControlName("Sem", offer.Id) + "_" + string.Join("_", unit), Content = "HJ " + string.Join("+", unit), FontSize = 12,
                IsChecked = isSelected,
                IsEnabled = !session.IsBusy && offer.Type != CourseType.Seminar && !unit.Any(locked.Contains)
                    && unit.All(h => offer.Schedule.Any(s => s.Semester == h)) && validVkmContinuation
            };
            box.IsCheckedChanged += (_, _) => Edit(() => session.SetSelection(offer.Id, nextSemesters));
            semesters.Children.Add(box);
        }
        row.Children.Add(semesters);
        return Option(row, true);
    }

    private string PlainText(string text) => StudentReview.PlainText(text, session.Catalog);

    private string ControlSheetFileName()
    {
        var name = string.Concat((session.Profile.DisplayName ?? "").Select(c => char.IsLetterOrDigit(c) ? c : '-')).Trim('-');
        while (name.Contains("--", StringComparison.Ordinal)) name = name.Replace("--", "-", StringComparison.Ordinal);
        return $"Kurswahl-Kontrollbogen{(name.Length > 0 ? "_" + name : "")}_{DateTime.Today:yyyy-MM-dd}.pdf";
    }

    private Control ReviewStep()
    {
        var panel = Step("Überblick", "Hier siehst du, was noch fehlt und was die Oberstufenberatung mit dir klärt. Gespeicherte Wahlen sammelt die Oberstufenberatung ein; eine eigene Abgabe ist nicht nötig.");
        var messages = session.Validation.Messages;
        var todo = session.ReviewTodos;

        var todoPanel = new StackPanel { Name = "TodoList", Spacing = 6 };
        // The closing message follows the real file state: never ask to save a saved choice, never call an unsaved one done.
        var saved = !session.IsDirty && !session.LoadFailed && session.HasSavedFile;
        todoPanel.Children.Add(Text(todo.Length > 0 ? $"Das musst du noch tun ({todo.Length})" : saved || session.LoadFailed ? "✓ Nichts mehr zu tun" : "✓ Nichts mehr zu tun außer Speichern",
            16, FontWeight.SemiBold, todo.Length == 0 ? Done : Danger));
        for (var idx = 0; idx < todo.Length; idx++)
        {
            var item = todo[idx];
            if (item.TargetStep is { } target && target >= session.FirstStep && target < session.Step)
            {
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                var line = Text("• " + item.Text, 13); line.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(line);
                var jump = new Button
                {
                    Name = $"TodoJump_{idx}_{target}",
                    Content = $"→ Schritt {target}",
                    FontSize = 12,
                    Padding = new Thickness(8, 3),
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    IsEnabled = !session.IsBusy
                };
                jump.Click += (_, _) => Edit(() => { expandedTask = null; session.GoToStep(target); });
                Grid.SetColumn(jump, 1); row.Children.Add(jump);
                todoPanel.Children.Add(row);
            }
            else
                todoPanel.Children.Add(Text("• " + item.Text, 13));
        }
        if (todo.Length == 0)
        {
            var closing = new TextBlock { Name = "ClosingMessage", TextWrapping = TextWrapping.Wrap, FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = saved ? Done : Warn,
                Text = session.LoadFailed ? "Deine gespeicherte Datei ließ sich nicht lesen. Wende dich bitte an die Oberstufenberatung."
                    : saved ? "✓ Deine Wahl ist gespeichert. Die Oberstufenberatung sammelt sie ein; eine eigene Abgabe ist nicht nötig. Du kannst das Programm jetzt schließen."
                    : "Speichere deine Wahl jetzt mit „Speichern“ oben rechts. Erst die gespeicherte Wahl kann die Oberstufenberatung einsammeln." };
            todoPanel.Children.Add(closing);
            todoPanel.Children.Add(Text("Deine Wahl ist aus Sicht der automatischen Prüfung vollständig. Wenn du möchtest, kannst du zusätzlich den Kontrollbogen als PDF exportieren.", 13, color: Muted));
        }
        panel.Children.Add(new Border { Child = todoPanel, Padding = new Thickness(12, 8), CornerRadius = new CornerRadius(8), Background = todo.Length == 0 ? DoneSoft : Brush("#FCEBEB") });

        var clarify = session.ReviewClarifications;
        if (clarify.Length > 0)
        {
            var clarifyPanel = new StackPanel { Name = "ClarifyList", Spacing = 4 };
            clarifyPanel.Children.Add(Text($"Das klärt die Oberstufenberatung mit dir ({clarify.Length})", 16, FontWeight.SemiBold, Warn));
            foreach (var item in clarify) clarifyPanel.Children.Add(Text("• " + item, 13));
            clarifyPanel.Children.Add(Text("Ein solcher Hinweis bedeutet nicht, dass deine Wahl falsch ist.", 12, color: Muted));
            panel.Children.Add(new Border { Child = clarifyPanel, Padding = new Thickness(12, 8), CornerRadius = new CornerRadius(8), Background = WarnSoft });
        }

        var export = new Button { Content = "Kontrollbogen als _PDF exportieren", Name = "ControlSheetButton" };
        export.Click += async (_, _) =>
        {
            Avalonia.Platform.Storage.IStorageFile? exported = null;
            await RunFileAction(async () =>
            {
                var file = await StorageProvider.SaveFilePickerAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
                {
                    Title = "Kontrollbogen speichern", SuggestedFileName = ControlSheetFileName(), DefaultExtension = "pdf",
                    FileTypeChoices = [new("PDF-Kontrollbogen") { Patterns = ["*.pdf"] }], ShowOverwritePrompt = true
                });
                if (file is null) return;
                if (!file.Name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Kontrollbögen müssen als .pdf gespeichert werden; Wahl- und Profildateien bleiben geschützt.");
                var pdf = GsmKurswahl.ImportExport.ControlSheet.Render(session.Choice, session.Catalog,
                    session.Profile, session.Validation, session.Summary, session.ExamOptions);
                await using var stream = await file.OpenWriteAsync();
                stream.SetLength(0);
                await stream.WriteAsync(pdf);
                exported = file;
            });
            if (exported is null || !string.IsNullOrEmpty(error.Text)) return;
            ShowSuccess($"✓ Kontrollbogen gespeichert: {exported.Name}");
            // Show it at once; without a PDF viewer on the station the saved file is all that matters.
            try { await Launcher.LaunchFileAsync(exported); }
            catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or IOException or System.ComponentModel.Win32Exception) { }
        };
        panel.Children.Add(export);

        panel.Children.Add(Text(Progress(), 15, FontWeight.SemiBold, ProgressCourses >= ChoiceWorkflow.MinimumCourses ? Done : null));
        var table = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto"), Margin = new Thickness(0, 4) };
        var summary = session.Summary;
        for (var i = 0; i < summary.Length; i++)
        {
            table.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Cell(table, $"HJ {summary[i].Semester}", i, 0); Cell(table, $"{summary[i].CourseCount} Kurse", i, 1); Cell(table, $"{summary[i].WeeklyHours} Wochenstunden", i, 2);
        }
        panel.Children.Add(table);

        var exams = new StackPanel { Spacing = 4 };
        foreach (var exam in session.OrderedExamOptions)
            exams.Children.Add(Text($"{session.SubjectName(exam.First)} + {session.SubjectName(exam.Second)}", 13));
        if (session.ExamOptions.IsEmpty) exams.Children.Add(Text("Noch keine passende Kombination aus den belegten Kursen. Pflichtbelegung und offene Punkte prüfen.", 13));
        exams.Children.Add(Text("Die mündlichen Prüfungsfächer legst du erst in der Kursstufe verbindlich fest. Die Oberstufenberatung bestätigt die persönlichen Prüfungsvoraussetzungen und die endgültige Anrechnung.", 12, color: Muted));
        panel.Children.Add(new Expander { Name = "ExamOptions", Header = Text($"Mögliche mündliche Kombinationen aus deiner Belegung ({session.ExamOptions.Length})", 14), Content = exams, HorizontalAlignment = HorizontalAlignment.Stretch });

        var details = new StackPanel { Spacing = 6 };
        foreach (var note in session.PlanningNotes) details.Children.Add(Text("• " + note, 12, color: Muted));
        foreach (var m in messages) details.Children.Add(Text($"{m.Rule.Id}: {m.Explanation}\n{m.Remedy}", 12, color: m.Rule.Severity == ReviewStatus.Invalid ? Danger : Muted));
        panel.Children.Add(new Expander { Name = "RuleDetails", Header = Text($"Alle Prüfhinweise mit Regelkennung ({messages.Length}) – für die Oberstufenberatung", 14), Content = details, HorizontalAlignment = HorizontalAlignment.Stretch });
        return panel;
    }

    private void BuildPlan()
    {
        plan.Children.Clear();
        plan.Children.Add(Text("Dein Plan", 18, FontWeight.Bold));
        var rows = session.Plan;
        if (rows.IsEmpty) { plan.Children.Add(Text("Noch nichts gewählt. Beginne mit deinen Leistungsfächern.", 13, color: Muted)); }
        else
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,40,40,40,40"), Margin = new Thickness(0, 0, 16, 0) };
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            for (var h = 1; h <= 4; h++) Cell(grid, $"HJ {h}", 0, h, center: true);
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                var label = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
                label.Children.Add(Text(row.Label, 14, color: row.IsOpen ? Warn : null));
                if (row.Type == CourseType.Lf) label.Children.Add(Badge("LF", LfFill, Brushes.White));
                if (row.Variant == CourseVariant.Bilingual) label.Children.Add(Badge("bili", Empty, Muted));
                if (row.IsAutomatic && !row.IsOpen) label.Children.Add(Badge("Pflicht", Empty, Muted));
                if (row.IsOral) label.Children.Add(Badge("mündl.", AccentSoft, Accent));
                if (row.Issue == ReviewStatus.Invalid) label.Children.Add(Badge("Fehler", Brush("#FCEBEB"), Danger, row.IssueText));
                else if (row.Issue == ReviewStatus.NeedsReview && !row.IsOpen) label.Children.Add(Badge("klären", WarnSoft, Warn, row.IssueText));
                if (row.IssueText is { Length: > 0 }) ToolTip.SetTip(label, row.IssueText);
                foreach (var item in label.Children) item.Margin = new Thickness(0, 2, 5, 2);
                Control jump = label;
                if (!session.IsBusy && row.Step < session.Step)
                {
                    var target = row.Step;
                    var button = new Button
                    {
                        Name = "Plan_" + i, Content = label,
                        HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left
                    };
                    button.Classes.Add("plan-jump");
                    button.Click += (_, _) => Edit(() => { expandedTask = null; session.GoToStep(target); });
                    ToolTip.SetTip(button, row.IssueText is { Length: > 0 } ? $"{row.IssueText}\n\nKlicken, um zu Schritt {target} zu springen." : $"Zu Schritt {target} springen");
                    jump = button;
                }
                else label.Margin = new Thickness(3, 2);
                Grid.SetRow(jump, i + 1); grid.Children.Add(jump);
                for (var h = 1; h <= 4; h++)
                {
                    Control cell = row.IsOpen
                        ? new Rectangle { Stroke = Muted, StrokeThickness = 1, StrokeDashArray = new AvaloniaList<double>(3, 2), Fill = Brushes.Transparent, IsVisible = row.Semesters.Contains(h) }
                        : new Border { CornerRadius = new CornerRadius(3), Background = !row.Semesters.Contains(h) ? Empty : row.Type == CourseType.Lf ? LfFill : row.Type == CourseType.Bf ? BfFill : OtherFill };
                    cell.Height = 18; cell.Margin = new Thickness(2);
                    Grid.SetRow(cell, i + 1); Grid.SetColumn(cell, h); grid.Children.Add(cell);
                }
            }
            plan.Children.Add(grid);
            if (session.Step > session.FirstStep)
                plan.Children.Add(Text("Tipp: Klicke ein Fach an, um zum zugehörigen Schritt zurückzuspringen.", 11, color: Muted));
        }
        var legend = new WrapPanel();
        foreach (var (name, fill) in new[] { ("Leistungsfach", LfFill), ("Basisfach", BfFill), ("Wahlfach/Seminar", OtherFill) })
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(0, 0, 12, 4) };
            item.Children.Add(new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(2), Background = fill });
            item.Children.Add(Text(name, 11, color: Muted));
            legend.Children.Add(item);
        }
        legend.Children.Add(Text("gestrichelt = noch offen", 11, color: Muted));
        plan.Children.Add(legend);
        plan.Children.Add(Text(Progress(), 14, FontWeight.SemiBold));
        plan.Children.Add(new ProgressBar { Minimum = 0, Maximum = ChoiceWorkflow.MinimumCourses, Value = Math.Min(ProgressCourses, ChoiceWorkflow.MinimumCourses), Height = 8 });
        var semesterTotals = new WrapPanel();
        foreach (var semester in session.Summary)
        {
            var total = Text($"HJ {semester.Semester}: {semester.CourseCount} Kurse · {semester.WeeklyHours} Wochenstunden", 14, FontWeight.SemiBold);
            total.Margin = new Thickness(0, 2, 14, 2);
            semesterTotals.Children.Add(total);
        }
        plan.Children.Add(semesterTotals);
        plan.Children.Add(Text("Belegungszahlen und Wochenstunden sind keine Anrechnungs- oder Zulassungsbestätigung.", 11, color: Muted));
    }

    // Shown read-only in official mode; updated live in test mode when prerequisites change on step 0.
    private void UpdatePrerequisitePanel()
    {
        prerequisiteList.Children.Clear();
        prerequisiteList.Children.Add(Text(session.ProfileStatusText, 11, color: Muted));
        foreach (var item in session.Prerequisites)
        {
            prerequisiteList.Children.Add(Text($"{item.Label}: {item.Value}.", 11, color: Muted));
        }
        prerequisiteList.Children.Add(Text("Änderungen und Rückfragen: Oberstufenberatung.", 11, color: Muted));
        prerequisiteList.Children.Add(Text(technicalDetails, 11, color: Muted));
        prerequisiteExpander.Header = Text(session.Profile.Status switch
        {
            ProfileStatus.Verified => "Deine Voraussetzungen und technische Details",
            ProfileStatus.ProfileInvalid => "Voraussetzungen · Profil ungültig · Oberstufenberatung kontaktieren",
            _ => "Voraussetzungen ungeprüft · Details bei Bedarf"
        }, 11, color: Muted);
    }

    private bool CountWithoutSeminar => ChoiceWorkflow.CountWithoutSeminar(session.Profile);
    private int ProgressCourses => ChoiceWorkflow.CoursesForMinimum(session.Choice, session.Profile);

    private string Progress()
    {
        var count = ProgressCourses;
        var missing = ChoiceWorkflow.MinimumCourses - count;
        return $"{count} von {ChoiceWorkflow.MinimumCourses} Halbjahreskursen" + (CountWithoutSeminar ? " ohne SIA" : "") + (missing > 0 ? $" – noch {missing}" : " – Mindestzahl erreicht");
    }

    private void AddRestricted(StackPanel panel, ImmutableArray<CourseOffer> offers, string header) =>
        AddRestricted(panel, [.. offers.Select(o => (o, session.Availability(o).Explanation))], header);

    // Task cards pass their own explanation: it can be stricter than the general availability of the offer.
    private void AddRestricted(StackPanel panel, (CourseOffer Offer, string Explanation)[] offers, string header)
    {
        if (offers.Length == 0) return;
        var list = new StackPanel { Spacing = 4 };
        foreach (var offer in session.OrderOffers(offers.Select(x => x.Offer)))
            list.Children.Add(Text($"{OfferLabel(offer)}: {offers.First(x => x.Offer.Id == offer.Id).Explanation}", 12, color: Muted));
        panel.Children.Add(new Expander { Header = $"{header} ({offers.Length})", Content = list, HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = 12 });
    }

    private string OfferLabel(CourseOffer offer)
    {
        var type = offer.Type switch { CourseType.Lf => "LF", CourseType.Bf => "BF", CourseType.Elective => "Wahlfach", _ => "Seminarkurs" };
        var hours = offer.Schedule.Select(h => h.WeeklyHours).Distinct().ToArray();
        return $"{session.SubjectName(offer.SubjectId)} · {type}" + (offer.Variant == CourseVariant.Bilingual ? " · bilingual" : "")
            + $" · {string.Join("/", hours)} h · HJ {Semesters(offer.Schedule.Select(h => h.Semester))}" + CourseAnnotations.Suffix(offer);
    }

    private static string Semesters(IEnumerable<int> semesters)
    {
        var list = semesters.Order().ToArray();
        return list.Length > 2 && list[^1] - list[0] == list.Length - 1 ? $"{list[0]}–{list[^1]}" : string.Join(", ", list);
    }

    private static string ControlName(string prefix, string id) => prefix + "_" + id.Replace('-', '_');

    private static void CreateToggle(out ToggleButton toggle, bool exclusive, string name, string label, bool isChecked, string group)
    {
        toggle = exclusive ? new RadioButton { GroupName = group } : new CheckBox();
        toggle.Name = name; toggle.Content = label; toggle.IsChecked = isChecked;
    }

    private static StackPanel Step(string title, string hint)
    {
        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(Text(title, 22, FontWeight.Bold));
        panel.Children.Add(Text(hint, 14, color: Muted));
        return panel;
    }

    private static Border Panel(Control child) => new()
    { Child = child, Background = Card, CornerRadius = new CornerRadius(10), BorderBrush = Line, BorderThickness = new Thickness(1), Padding = new Thickness(18) };

    private static Border Option(Control child, bool selected) => new()
    {
        Child = child, Padding = new Thickness(10, 6), CornerRadius = new CornerRadius(6),
        BorderBrush = selected ? Accent : Line, BorderThickness = new Thickness(selected ? 1.5 : 1), Background = selected ? AccentSoft : Card
    };

    private static Border Notice(string text, IBrush background, IBrush foreground) => new()
    { Child = Text(text, 13, color: foreground), Background = background, CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 6) };

    private static Border Pill(string text, IBrush background, IBrush foreground) => new()
    { Child = Text(text, 12, FontWeight.SemiBold, foreground), Background = background, CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 3) };

    private static Border Badge(string text, IBrush background, IBrush foreground, string? tooltip = null)
    {
        var border = new Border
        { Child = Text(text, 10, FontWeight.SemiBold, foreground), Background = background, CornerRadius = new CornerRadius(3), Padding = new Thickness(4, 0), VerticalAlignment = VerticalAlignment.Center };
        if (!string.IsNullOrWhiteSpace(tooltip)) ToolTip.SetTip(border, tooltip);
        return border;
    }

    private static void Cell(Grid grid, string text, int row, int column, bool center = false)
    {
        var block = Text(text, 12, color: Muted);
        block.Margin = new Thickness(0, 0, 14, 2);
        if (center) { block.HorizontalAlignment = HorizontalAlignment.Center; block.Margin = new Thickness(0, 0, 0, 2); }
        Grid.SetRow(block, row); Grid.SetColumn(block, column); grid.Children.Add(block);
    }

    private async Task<bool> Confirm(string message)
    {
        var dialog = new Window { Title = "Ungespeicherte Änderungen", Width = 480, Height = 220, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, RequestedThemeVariant = ThemeVariant.Light, Background = Brushes.White, Foreground = Ink };
        dialog.Styles.Add(new StyleInclude(new Uri("avares://GsmKurswahl.StudentApp/")) { Source = new Uri("avares://GsmKurswahl.StudentApp/StudentStyles.axaml") });
        var panel = new StackPanel { Margin = new Thickness(22), Spacing = 18 };
        panel.Children.Add(Text(message, 16));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        var cancel = new Button { Content = "Abbrechen" }; var discard = new Button { Content = "Änderungen verwerfen" };
        cancel.Click += (_, _) => dialog.Close(false); discard.Click += (_, _) => dialog.Close(true);
        buttons.Children.Add(cancel); buttons.Children.Add(discard); panel.Children.Add(buttons); dialog.Content = panel;
        return await dialog.ShowDialog<bool>(this);
    }

    /// <summary>Shows the effects of a change before it is made; true = apply.</summary>
    private async Task<bool> ConfirmPreview(string title, ChoicePreview preview)
    {
        var dialog = new Window { Name = "ChangePreview", Title = "Auswirkungen der Änderung", Width = 560, SizeToContent = SizeToContent.Height, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, RequestedThemeVariant = ThemeVariant.Light, Background = Brushes.White, Foreground = Ink };
        dialog.Styles.Add(new StyleInclude(new Uri("avares://GsmKurswahl.StudentApp/")) { Source = new Uri("avares://GsmKurswahl.StudentApp/StudentStyles.axaml") });
        var panel = new StackPanel { Margin = new Thickness(22), Spacing = 10 };
        panel.Children.Add(Text(title, 16, FontWeight.SemiBold));
        panel.Children.Add(Text("Das ändert sich dadurch:", 13, color: Muted));
        var list = new StackPanel { Name = "PreviewLines", Spacing = 4 };
        foreach (var line in preview.Lines) list.Children.Add(Text("• " + line, 13));
        panel.Children.Add(list);
        panel.Children.Add(Text("Pflichtkurse ergänzt das Programm im nächsten Schritt. Gehe danach die weiteren Schritte erneut durch.", 12, color: Muted));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
        var cancel = new Button { Content = "Abbrechen", Name = "PreviewCancel" };
        var apply = new Button { Content = "Übernehmen", Name = "PreviewApply" };
        apply.Classes.Add("primary");
        cancel.Click += (_, _) => dialog.Close(false); apply.Click += (_, _) => dialog.Close(true);
        buttons.Children.Add(cancel); buttons.Children.Add(apply);
        panel.Children.Add(buttons); dialog.Content = panel;
        return await dialog.ShowDialog<bool>(this);
    }

    private async Task<bool> ConfirmClose()
    {
        if (session.LoadFailed) return await Confirm("Ungespeicherte Änderungen verwerfen und schließen?");
        var dialog = new Window { Title = "Ungespeicherte Änderungen", Width = 540, Height = 220, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, RequestedThemeVariant = ThemeVariant.Light, Background = Brushes.White, Foreground = Ink };
        dialog.Styles.Add(new StyleInclude(new Uri("avares://GsmKurswahl.StudentApp/")) { Source = new Uri("avares://GsmKurswahl.StudentApp/StudentStyles.axaml") });
        var panel = new StackPanel { Margin = new Thickness(22), Spacing = 18 };
        panel.Children.Add(Text("Du hast ungespeicherte Änderungen. Möchtest du vor dem Schließen speichern?", 16));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = "Abbrechen" };
        var discard = new Button { Content = "Änderungen verwerfen" };
        var saveClose = new Button { Content = "Speichern und schließen" };
        saveClose.Classes.Add("primary");
        cancel.Click += (_, _) => dialog.Close(false);
        discard.Click += (_, _) => dialog.Close(true);
        saveClose.Click += async (_, _) =>
        {
            saveClose.IsEnabled = false;
            try
            {
                await RunFileAction(() => session.SaveAsync());
                dialog.Close(string.IsNullOrEmpty(error.Text));
            }
            catch { dialog.Close(false); }
        };
        buttons.Children.Add(cancel); buttons.Children.Add(discard); buttons.Children.Add(saveClose);
        panel.Children.Add(buttons); dialog.Content = panel;
        return await dialog.ShowDialog<bool>(this);
    }

    private static IBrush Brush(string hex) => new SolidColorBrush(Color.Parse(hex));

    private static TextBlock Text(string value, double size, FontWeight? weight = null, IBrush? color = null)
    {
        var block = new TextBlock { Text = value.Replace("needs_review", "durch die Oberstufenberatung zu klären").Replace("profile_invalid", "Profil ungültig"), FontSize = size, FontWeight = weight ?? FontWeight.Normal, TextWrapping = TextWrapping.Wrap };
        if (color is not null) block.Foreground = color;
        return block;
    }
}
