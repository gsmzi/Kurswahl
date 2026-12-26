using System.Collections.Immutable;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using GsmKurswahl.AdministrationStorage;
using GsmKurswahl.Application;
using GsmKurswahl.Domain;

namespace GsmKurswahl.TeacherApp;

/// <summary>
/// Auslandsschüler im Importschritt (Klasse enthält „Ausland“): Klasse-10-Angaben kompakt von Hand nachtragen,
/// Kurswahl im Raster erfassen und – sobald der Vorjahrgang in dieser Jahrgangsverwaltung geführt wird – Angaben
/// und Vorjahreswahl nach Vorschau und Bestätigung von dort übernehmen. Fachlogik in <see cref="AbroadStudents"/>.
/// </summary>
public sealed partial class TeacherWindow
{
    private readonly StackPanel abroadRows = new() { Name = "AbroadRows", Spacing = 8 };
    private readonly StackPanel abroadPriorYear = new() { Name = "AbroadPriorYear", Spacing = 6 };
    private readonly TextBlock abroadSummary = new() { Name = "AbroadSummary", TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold };
    private Expander? abroadExpander;
    private bool abroadExpandedOnce;
    // Unsaved inputs of each card. Every redraw (saving another card, automatic collection, import) reads them first
    // and puts them back into the new card, as long as the stored record has not changed in between.
    private readonly Dictionary<string, Func<AbroadInput>> abroadInputs = new(StringComparer.Ordinal);
    // Per card: stored record and the prerequisites the inputs currently describe (for „Alle Änderungen speichern“).
    private readonly Dictionary<string, Func<(StudentRecord Record, PriorEducation Updated)>> abroadEdits = new(StringComparer.Ordinal);
    private readonly Button abroadSaveAll = new() { Name = "AbroadSaveAll", Content = "Alle Änderungen speichern", IsEnabled = false, Margin = new Thickness(0, 0, 0, 4) };
    private sealed record AbroadInput(int RecordVersion, object? Profile, object? Bilingual, object? Religion, string Languages, object? Bridge, LanguageEntry Entry);

    private sealed record ProfileItem(AbroadStudents.Grade10Profile Value, string Label) { public override string ToString() => Label; }
    private static readonly ProfileItem[] ProfileItems =
    [
        new(AbroadStudents.Grade10Profile.Unknown, "Unbekannt"), new(AbroadStudents.Grade10Profile.Italian, "Italienisch"),
        new(AbroadStudents.Grade10Profile.Imp, "IMP"), new(AbroadStudents.Grade10Profile.Other, "anderes Profil (z. B. NWT)")
    ];

    private Control BuildAbroadStudents()
    {
        var content = new StackPanel { Spacing = 10 };
        content.Children.Add(new TextBlock
        {
            Text = $"Personen, deren Klasse „{AbroadStudents.ClassMarker}“ enthält, waren im Vorjahr in Klasse 10 und haben dort bereits gewählt. " +
                   "Der ASV-Export enthält für sie nur den Namen. Tragen Sie die Klasse-10-Angaben hier nach und erfassen Sie die Kurswahl im Raster, " +
                   "sobald die Rückmeldung per Mail vorliegt. Ein erneuter Import überschreibt diese Angaben nicht mit „unbekannt“.",
            Foreground = Muted, TextWrapping = TextWrapping.Wrap, FontSize = 13
        });
        content.Children.Add(abroadSummary);
        abroadSaveAll.Classes.Add("primary");
        ToolTip.SetTip(abroadSaveAll, "Speichert die Angaben aller Karten mit ungespeicherten Änderungen, je Person als neuer Stand.");
        abroadSaveAll.Click += (_, _) => { ClearError(); try { SaveAllAbroad(); } catch (Exception ex) { SetError(ex.Message); } };
        content.Children.Add(abroadSaveAll);
        content.Children.Add(abroadPriorYear);
        content.Children.Add(abroadRows);
        abroadExpander = new Expander
        {
            Name = "AbroadExpander", Header = "Auslandsschüler: Klasse-10-Angaben nachtragen", IsExpanded = false, IsVisible = false,
            HorizontalAlignment = HorizontalAlignment.Stretch, Content = content
        };
        return abroadExpander;
    }

    private StudentRecord[] AbroadRecords() => store is null || session is null ? [] :
        [.. store.Students().Where(s => s.Student.GraduationYear == session.Catalog.GraduationYear && AbroadStudents.IsAbroad(s))
            .OrderBy(s => s.Student.SortName().Last, StringComparer.CurrentCulture)
            .ThenBy(s => s.Student.SortName().First, StringComparer.CurrentCulture)
            .ThenBy(s => s.Student.ExternalStudentId, StringComparer.Ordinal)];

    private void RenderAbroadStudents()
    {
        var pending = abroadInputs.ToDictionary(p => p.Key, p => p.Value(), StringComparer.Ordinal);
        abroadInputs.Clear(); abroadEdits.Clear();
        abroadRows.Children.Clear(); abroadPriorYear.Children.Clear();
        if (abroadExpander is null) return;
        var records = AbroadRecords();
        abroadExpander.IsVisible = records.Length > 0;
        if (records.Length == 0) return;
        var lines = records.Select(ReviewLine).ToArray();
        var open = lines.Count(l => l.Gaps.Except(["Wahlordner"]).Any());
        var staying = records.Where(r => !r.HasLeft()).ToArray(); var leavers = records.Length - staying.Length;
        abroadExpander.Header = $"Auslandsschüler: Klasse-10-Angaben nachtragen ({staying.Length})";
        if (!abroadExpandedOnce && open > 0) { abroadExpander.IsExpanded = true; abroadExpandedOnce = true; }
        var withoutChoice = staying.Count(r => store!.History(r.Student.ExternalStudentId).Length == 0);
        abroadSummary.Text = $"{staying.Length} Auslandsschüler · {open} mit unbekannten Klasse-10-Angaben · {withoutChoice} ohne erfasste Kurswahl"
            + (leavers == 0 ? "" : $" · nicht mitgezählt: {(leavers == 1 ? "1 bestätigter Abgänger" : $"{leavers} bestätigte Abgänger")}");
        abroadSummary.Foreground = open > 0 ? GapInk : SuccessInk;
        RenderPriorYearOffer();
        foreach (var record in records) abroadRows.Children.Add(AbroadCard(record, pending.GetValueOrDefault(record.Student.ExternalStudentId)));
        UpdateAbroadSaveAll();
    }

    private (StudentRecord Record, PriorEducation Updated)[] AbroadChanges() =>
        [.. abroadEdits.Values.Select(edit => edit()).Where(e => AbroadStudents.ChangedFields(e.Record.Student.Prerequisites, e.Updated).Length > 0)];

    private void UpdateAbroadSaveAll()
    {
        var count = AbroadChanges().Length;
        abroadSaveAll.IsEnabled = count > 0;
        abroadSaveAll.Content = count > 0 ? $"Alle Änderungen speichern ({count})" : "Alle Änderungen speichern";
    }

    /// <summary>Saves every card with changed inputs; a record changed elsewhere in the meantime is skipped and named.</summary>
    private bool SaveAllAbroad()
    {
        var changes = AbroadChanges();
        if (changes.Length == 0) { SetStatus("Keine ungespeicherten Änderungen bei den Auslandsschülern.", FeedbackKind.Info); return true; }
        var skipped = new List<string>();
        foreach (var (record, updated) in changes)
        {
            var current = store!.Students().Single(s => s.Student.ExternalStudentId == record.Student.ExternalStudentId);
            if (current.Version != record.Version) { skipped.Add(record.Student.DisplayName); continue; }
            AbroadStudents.SavePrerequisites(store!, current, updated, Actor);
        }
        Refresh();
        var saved = changes.Length - skipped.Count;
        if (skipped.Count > 0)
        {
            SetStatus($"{saved} von {changes.Length} Datensätzen gespeichert. Inzwischen anderweitig geändert und nicht gespeichert: {string.Join(", ", skipped)}. Bitte dort erneut eingeben.", FeedbackKind.Warning);
            return false;
        }
        SetStatus($"Klasse-10-Angaben von {saved} {(saved == 1 ? "Person" : "Personen")} gespeichert. Die Kurswahlen werden damit neu geprüft.", FeedbackKind.Success);
        return true;
    }

    private async Task<bool> ConfirmLeaveAbroad()
    {
        if (AbroadChanges().Length == 0) return true;
        switch (await AskUnsaved("UnsavedAbroadDialog", "Bei Auslandsschülern gibt es ungespeicherte Klasse-10-Angaben.",
            "Speichern legt je Person einen neuen Stand an. Verwerfen nimmt die Eingaben zurück.", allowSave: true))
        {
            case UnsavedChoiceAnswer.Save: return SaveAllAbroad();
            case UnsavedChoiceAnswer.Discard: abroadInputs.Clear(); abroadEdits.Clear(); RenderAbroadStudents(); return true;
            default: return false;
        }
    }

    private Control AbroadCard(StudentRecord record, AbroadInput? pending = null)
    {
        var id = record.Student.ExternalStudentId;
        var p = record.Student.Prerequisites;
        var line = ReviewLine(record);
        var hasChoice = store!.History(id).LastOrDefault();
        var stack = new StackPanel { Spacing = 6 };
        stack.Children.Add(new TextBlock { Text = $"{record.Student.DisplayName} · {record.Student.ClassName} · Schüler-ID {id}", FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        var gaps = line.Gaps.Where(g => g != "Wahlordner").ToArray();
        var state = new TextBlock
        {
            Name = "AbroadState_" + id, TextWrapping = TextWrapping.Wrap, FontSize = 12,
            Text = (gaps.Length == 0 ? "✓ Klasse-10-Angaben vollständig" : "Unbekannt: " + string.Join(", ", gaps)) + " · " +
                   (hasChoice is null ? "noch keine Kurswahl erfasst" : "Kurswahl erfasst (" + FormatRevisionSource(hasChoice.Source) + ", " + hasChoice.ChangedAt.ToLocalTime().ToString("dd.MM.yyyy") + ")"),
            Foreground = gaps.Length == 0 ? SuccessInk : GapInk
        };
        stack.Children.Add(state);

        var profile = new ComboBox { Name = "AbroadProfile_" + id, ItemsSource = ProfileItems, SelectedItem = ProfileItems.Single(i => i.Value == AbroadStudents.ProfileOf(p)), Width = 150 };
        var bilingual = EnumBox("AbroadBilingual_" + id, p.ContinuousBilingual, FormatKnowledge, 110);
        var relItems = new[] { new SubjectItem(null, "Unbekannt"), new SubjectItem("ETH", "Ethik"), new SubjectItem("ER", "Ev. Religion"), new SubjectItem("KR", "Kath. Religion") };
        var religion = new ComboBox { Name = "AbroadReligion_" + id, ItemsSource = relItems, SelectedItem = relItems.FirstOrDefault(i => i.Id == p.ReligionEthicsGrade10) ?? relItems[0], Width = 140 };
        var languages = new TextBox { Name = "AbroadLanguages_" + id, Text = string.Join(", ", p.ContinuedLanguages), Watermark = "z. B. E, F", Width = 110 };
        var bridge = EnumBox("AbroadBridge_" + id, p.InformaticsBridge, FormatKnowledge, 110);
        ToolTip.SetTip(profile, "Profilfach der Klasse 10. Italienisch schaltet BF Italienisch frei und kommt als „I“ mit zu den Sprachen; IMP schaltet BF Informatik frei.");
        ToolTip.SetTip(bilingual, "Durchgängiger bilingualer Bildungsgang; Voraussetzung für Biologie bilingual.");
        ToolTip.SetTip(religion, "Besuchtes Fach Religion/Ethik in Klasse 10.");
        ToolTip.SetTip(languages, "Alle fortgeführten Fremdsprachen als Fachkürzel, getrennt durch Komma (z. B. E, F, L).");
        ToolTip.SetTip(bridge, "Informatik-Brückenkurs in Klasse 10 besucht.");
        bool Italian() => profile.SelectedItem is ProfileItem { Value: AbroadStudents.Grade10Profile.Italian };
        var entry = new LanguageEntry(Italian(), languages.Text);
        if (pending is not null && pending.RecordVersion == record.Version)
        {
            profile.SelectedItem = pending.Profile; bilingual.SelectedItem = pending.Bilingual; religion.SelectedItem = pending.Religion;
            bridge.SelectedItem = pending.Bridge;
            // Knows whether „I“ was deleted on purpose. The new card takes the cursor away, so this counts as leaving the field.
            entry = pending.Entry; languages.Text = entry.Entered(Italian(), pending.Languages);
        }
        abroadInputs[id] = () => new AbroadInput(record.Version, profile.SelectedItem, bilingual.SelectedItem, religion.SelectedItem, languages.Text ?? "", bridge.SelectedItem, entry with { });
        var languageNote = ItalianWithProfile(profile, Italian, languages, entry);
        PriorEducation Updated(PriorEducation basis) => AbroadStudents.WithProfile(basis, ((ProfileItem)profile.SelectedItem!).Value) with
        {
            ContinuousBilingual = (Knowledge)bilingual.SelectedItem!,
            ReligionEthicsGrade10 = ((SubjectItem)religion.SelectedItem!).Id,
            ContinuedLanguages = LanguageEntry.Parse(entry.Completed(Italian(), languages.Text)),
            InformaticsBridge = (Knowledge)bridge.SelectedItem!
        };
        abroadEdits[id] = () => (record, Updated(record.Student.Prerequisites));
        var dirty = new TextBlock { Name = "AbroadDirty_" + id, Text = "● Ungespeicherte Änderungen", FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = Brush.Parse("#854F0B") };
        void UpdateDirty()
        {
            dirty.IsVisible = AbroadStudents.ChangedFields(record.Student.Prerequisites, Updated(record.Student.Prerequisites)).Length > 0;
            UpdateAbroadSaveAll();
        }
        dirty.IsVisible = AbroadStudents.ChangedFields(record.Student.Prerequisites, Updated(record.Student.Prerequisites)).Length > 0;
        foreach (var box in new[] { profile, bilingual, religion, bridge }) box.SelectionChanged += (_, _) => UpdateDirty();
        languages.TextChanged += (_, _) => UpdateDirty();
        stack.Children.Add(dirty);

        var editors = new WrapPanel { Orientation = Orientation.Horizontal };
        void Field(string label, Control control)
        {
            var cell = new StackPanel { Spacing = 2, Margin = new Thickness(0, 0, 12, 4) };
            cell.Children.Add(new TextBlock { Text = label, FontSize = 12, Foreground = Muted });
            cell.Children.Add(control);
            editors.Children.Add(cell);
        }
        Field("Profil Kl. 10", profile); Field("Bilingual", bilingual); Field("Religion/Ethik Kl. 10", religion); Field("Sprachen", languages); Field("Brückenkurs", bridge);
        stack.Children.Add(editors); stack.Children.Add(languageNote);

        var actions = new WrapPanel { Orientation = Orientation.Horizontal };
        var save = Primary(Compact(Button("Angaben speichern", () =>
        {
            var current = store!.Students().Single(s => s.Student.ExternalStudentId == id);
            if (current.Version != record.Version) throw new InvalidOperationException("Datensatz inzwischen geändert. Ansicht wurde aktualisiert; bitte erneut eingeben.");
            var updated = Updated(current.Student.Prerequisites);
            if (AbroadStudents.ChangedFields(current.Student.Prerequisites, updated).Length == 0) { SetStatus(record.Student.DisplayName + ": keine Änderung.", FeedbackKind.Info); return; }
            AbroadStudents.SavePrerequisites(store!, current, updated, Actor);
            Refresh();
            SetStatus(record.Student.DisplayName + ": Klasse-10-Angaben gespeichert. Die Kurswahl wird damit neu geprüft.", FeedbackKind.Success);
        }, "Speichert die Angaben als neuen Stand des Datensatzes (mit Bearbeiter und Zeitpunkt).")));
        save.Name = "AbroadSave_" + id; save.Margin = new Thickness(0, 0, 10, 0);
        var choice = Compact(Button(hasChoice is null ? "Kurswahl erfassen →" : "Kurswahl bearbeiten →", Leaving(() => { choiceSelectedId = id; ShowResults(); }),
            "Öffnet die Person in der Halbjahresansicht unter „Kurswahlen bearbeiten“, um die per Mail abgestimmte Wahl einzutragen."));
        choice.Name = "AbroadChoice_" + id; choice.Margin = new Thickness(0, 0, 10, 0);
        var details = Compact(Button("Alle Details", Leaving(() => OpenStudent(id)), "Schülerdetails mit allen Angaben (Sportbefreiung, Freigaben, Abgängerstatus, Ordner) und Historie."));
        details.Name = "AbroadDetails_" + id;
        actions.Children.Add(save); actions.Children.Add(choice); actions.Children.Add(details);
        stack.Children.Add(actions);
        return new Border
        {
            Name = "AbroadCard_" + id, BorderBrush = gaps.Length == 0 ? Brush.Parse("#E4E6EE") : Brush.Parse("#C48723"), BorderThickness = new Thickness(gaps.Length == 0 ? 1 : 4, 1, 1, 1),
            CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 8), Child = stack
        };
    }

    private TeacherYear? PriorYear() => session is null || workspace is null ? null
        : workspace.Document.Years.SingleOrDefault(y => y.Catalog.GraduationYear == session.Catalog.GraduationYear - 1);

    private void RenderPriorYearOffer()
    {
        var prior = PriorYear();
        if (prior is null)
        {
            abroadPriorYear.Children.Add(new TextBlock
            {
                Name = "AbroadPriorYearMissing", Foreground = Muted, TextWrapping = TextWrapping.Wrap, FontSize = 12,
                Text = $"Abitur {session!.Catalog.GraduationYear - 1} wird in dieser Jahrgangsverwaltung nicht geführt; deshalb bitte von Hand nachtragen. " +
                       "Sobald der Vorjahrgang hier vorhanden ist, lassen sich Angaben und Kurswahl über die Schüler-ID von dort übernehmen."
            });
            return;
        }
        var button = Compact(Button($"Aus Abitur {prior.Catalog.GraduationYear} übernehmen …", ShowPriorYearPreview,
            "Sucht die Auslandsschüler über ihre Schüler-ID im Vorjahrgang und zeigt vor der Übernahme, was ergänzt wird."));
        button.Name = "AbroadPriorYearPreview"; button.HorizontalAlignment = HorizontalAlignment.Left;
        abroadPriorYear.Children.Add(button);
    }

    private void ShowPriorYearPreview()
    {
        Ready();
        var prior = PriorYear() ?? throw new InvalidOperationException("Vorjahrgang nicht vorhanden.");
        ImmutableArray<AbroadStudents.PriorYearMatch> matches;
        try
        {
            using var previous = new SqliteAdministrationStore(prior.DatabasePath);
            matches = AbroadStudents.PreviewPriorYear(store!, session!.Catalog.GraduationYear, previous);
        }
        catch (IOException ex) { throw new InvalidOperationException($"Verwaltungsdatei für Abitur {prior.Catalog.GraduationYear} ist nicht lesbar oder gerade geöffnet: {ex.Message}"); }
        abroadPriorYear.Children.Clear();
        var box = new StackPanel { Spacing = 4 };
        var useful = matches.Where(m => m.HasChanges).ToArray();
        var abroadCount = AbroadRecords().Length;
        box.Children.Add(new TextBlock
        {
            Name = "AbroadPriorYearSummary", FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap,
            Text = $"Vorschau Abitur {prior.Catalog.GraduationYear}: {matches.Length} von {abroadCount} Auslandsschülern über die Schüler-ID gefunden, {useful.Length} mit übernehmbaren Daten."
        });
        foreach (var m in matches)
        {
            var parts = new List<string>();
            if (m.FilledFields.Length > 0) parts.Add("ergänzt: " + string.Join(", ", m.FilledFields));
            if (m.TakesChoice) parts.Add("Kurswahl vom " + m.PreviousChoice!.ChangedAt.ToLocalTime().ToString("dd.MM.yyyy") + " wird als Lehreränderung übernommen");
            else if (m.PreviousChoice is not null) parts.Add("Kurswahl bereits erfasst – bleibt unverändert");
            box.Children.Add(Text($"• {m.Current.Student.DisplayName}: " + (parts.Count == 0 ? "nichts zu ergänzen" : string.Join(" · ", parts))));
        }
        var cancel = Compact(Button("Abbrechen", () => RenderAbroadStudents()));
        cancel.Name = "AbroadPriorYearCancel"; cancel.Margin = new Thickness(0, 0, 10, 0);
        var actions = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        if (useful.Length > 0)
        {
            var apply = Primary(Compact(Button("Übernahme bestätigen", () =>
            {
                var result = AbroadStudents.ApplyPriorYear(store!, session!.Catalog, useful, Actor, confirmed: true);
                Refresh();
                SetStatus($"Aus Abitur {prior.Catalog.GraduationYear}: {result.UpdatedRecords} Datensätze ergänzt, {result.CarriedChoices} Kurswahlen übernommen." +
                    (result.Notes.Length > 0 ? " Hinweise: " + string.Join(" · ", result.Notes) : " Änderungswünsche der Schüler anschließend im Raster eintragen."),
                    result.Notes.Length > 0 ? FeedbackKind.Warning : FeedbackKind.Success);
            }, "Bekannte Angaben bleiben; nur unbekannte werden ergänzt. Eine Vorjahreswahl wird nur übernommen, wenn noch keine Wahl erfasst ist.")));
            apply.Name = "AbroadPriorYearApply"; apply.Margin = new Thickness(0, 0, 10, 0);
            actions.Children.Add(apply);
        }
        actions.Children.Add(cancel);
        box.Children.Add(actions);
        abroadPriorYear.Children.Add(new Border { Background = SoftAccent, CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 8), Child = box });
    }
}
