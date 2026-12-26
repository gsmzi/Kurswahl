using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using GsmKurswahl.Application;
using GsmKurswahl.Domain;

namespace GsmKurswahl.TeacherApp;

/// <summary>
/// Kontrollansicht im Importschritt: zeigt alle übernommenen Schülerdatensätze des Jahrgangs mit den
/// importierten Angaben, damit sie vor dem Verteilen geprüft werden können. Reine Anzeige; Korrekturen
/// laufen über die vorhandenen Schülerdetails.
/// </summary>
public sealed partial class TeacherWindow
{
    private readonly StackPanel importReviewRows = new() { Name = "ImportReviewRows", Spacing = 0 };
    private readonly TextBlock importReviewSummary = new() { Name = "ImportReviewSummary", TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold };
    private readonly TextBlock importReviewGaps = new() { Name = "ImportReviewGaps", TextWrapping = TextWrapping.Wrap };
    private readonly TextBox importReviewFilter = new() { Name = "ImportReviewFilter", Watermark = "Name, Klasse oder Schüler-ID", MinWidth = 260 };
    // Index 0: all, 1: any unknown entry, then one field each (same order as ReviewFields).
    private readonly ComboBox importReviewGapFilter = new()
    {
        Name = "ImportReviewGapFilter", MinWidth = 240, SelectedIndex = 0,
        ItemsSource = new[] { "Alle Datensätze", "Nur mit unbekannten Angaben", "Profil unbekannt", "Bilingual unbekannt", "Religion/Ethik unbekannt", "Sprachen unbekannt", "Brückenkurs unbekannt", "Wahlordner fehlt" }
    };
    private static readonly string[] ReviewFields = ["Profil", "bilingual", "Religion/Ethik", "Sprachen", "Brückenkurs", "Wahlordner"];
    private const string AnyGap = "*";
    private readonly ScrollViewer importReviewScroll = new() { Name = "ImportReviewScroll", MaxHeight = 460 };
    // The record last opened from the review: return target and starting point for „Nächster unvollständiger Datensatz“.
    private string? importReviewReturnId;
    private Expander? importReviewExpander;
    private static readonly IBrush GapBrush = Brush.Parse("#FAEEDA");
    private static readonly IBrush GapInk = Brush.Parse("#785311");

    /// <summary>One displayed record: the cell texts and which cells carry no information.</summary>
    public sealed record ImportReviewLine(string StudentId, string Name, string ClassName, string Profile, string Bilingual,
        string Religion, string Languages, string Bridge, string Folder, IReadOnlySet<string> Gaps)
    {
        /// <summary>Never a gap: without an entry nobody is exempt.</summary>
        public string Sport { get; init; } = "keine";
        public bool IsSportExempt => Sport != "keine";
    }

    public static ImportReviewLine ReviewLine(StudentRecord record)
    {
        var p = record.Student.Prerequisites;
        var gaps = new HashSet<string>(StringComparer.Ordinal);
        string profile;
        if (p.ItalianProfile == Knowledge.Yes && p.InformaticsImp == Knowledge.Yes) profile = "Italienisch + IMP";
        else if (p.ItalianProfile == Knowledge.Yes) profile = "Italienisch";
        else if (p.InformaticsImp == Knowledge.Yes) profile = "IMP";
        else if (p.ItalianProfile == Knowledge.No && p.InformaticsImp == Knowledge.No) profile = "weder I noch IMP";
        else { profile = "Unbekannt"; gaps.Add("Profil"); }
        var bilingual = FormatKnowledge(p.ContinuousBilingual);
        if (p.ContinuousBilingual == Knowledge.Unknown) gaps.Add("bilingual");
        var religion = p.ReligionEthicsGrade10 switch
        {
            "ETH" => "Ethik", "ER" => "Ev. Religion", "KR" => "Kath. Religion", null or "" => "Unbekannt", var other => other
        };
        if (string.IsNullOrEmpty(p.ReligionEthicsGrade10)) gaps.Add("Religion/Ethik");
        var languages = p.ContinuedLanguages.IsEmpty ? "–" : string.Join(", ", p.ContinuedLanguages);
        if (p.ContinuedLanguages.IsEmpty) gaps.Add("Sprachen");
        var bridge = FormatKnowledge(p.InformaticsBridge);
        if (p.InformaticsBridge == Knowledge.Unknown) gaps.Add("Brückenkurs");
        // Abroad pupils are not distributed and get no folder; that is no gap.
        var abroad = AbroadStudents.IsAbroad(record);
        var folder = record.HomeDirectory.Length > 0 ? record.HomeDirectory : abroad ? "– (Ausland, kein Ordner)" : "–";
        if (record.HomeDirectory.Length == 0 && !abroad) gaps.Add("Wahlordner");
        if (record.HasLeft()) gaps.Clear(); // nobody needs anything from a confirmed leaver any more
        return new(record.Student.ExternalStudentId, record.Student.DisplayName, record.Student.ClassName, profile, bilingual, religion, languages, bridge, folder, gaps) { Sport = FormatSport(p) };
    }

    private static Grid ReviewGrid(params Control[] cells)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("2*,55,1.1*,75,1.2*,75,95,100,1.7*,90"), Margin = new Thickness(8, 6) };
        for (var i = 0; i < cells.Length; i++) { Grid.SetColumn(cells[i], i); grid.Children.Add(cells[i]); }
        return grid;
    }

    private Control BuildImportReview()
    {
        var content = new StackPanel { Spacing = 8 };
        content.Children.Add(new TextBlock
        {
            Text = "Hier sehen Sie alle übernommenen Datensätze dieses Jahrgangs so, wie sie gespeichert sind. Orange markierte Angaben sind unbekannt und werden später als „fachlich zu klären“ gewertet. Über „Öffnen“ können Sie Vorbildung, Sportbefreiung, Ordner und Abgängerstatus eintragen; zurück geht es über „Zur Einrichtung“.",
            Foreground = Muted, TextWrapping = TextWrapping.Wrap, FontSize = 13
        });
        content.Children.Add(importReviewSummary);
        content.Children.Add(importReviewGaps);
        var filters = new WrapPanel { Orientation = Orientation.Horizontal };
        importReviewFilter.Margin = new Thickness(0, 0, 12, 4);
        importReviewGapFilter.Margin = new Thickness(0, 0, 12, 4);
        var nextGap = Compact(Button("Nächster unvollständiger Datensatz →", Leaving(OpenNextIncomplete),
            "Öffnet den nächsten Datensatz mit unbekannter Angabe (gemäß Auswahl links) in den Schülerdetails."));
        nextGap.Name = "ImportReviewNextGapInList"; nextGap.VerticalAlignment = VerticalAlignment.Center;
        filters.Children.Add(importReviewFilter); filters.Children.Add(importReviewGapFilter); filters.Children.Add(nextGap);
        content.Children.Add(filters);
        importReviewFilter.TextChanged += (_, _) => RenderImportReview();
        importReviewGapFilter.SelectionChanged += (_, _) => RenderImportReview();
        content.Children.Add(new Border
        {
            Background = SoftAccent,
            Child = ReviewGrid(Text("Name"), Text("Klasse"), Text("Profil"), Text("Bilingual"), Text("Religion/Ethik Kl. 10"), Text("Sprachen"), Text("Brückenkurs"), Text("Sport befreit"), Text("Wahlordner"), Text(""))
        });
        // Header above, rows in their own scroll area: the column titles stay visible while scrolling.
        importReviewScroll.Content = importReviewRows;
        content.Children.Add(importReviewScroll);
        importReviewExpander = new Expander
        {
            Name = "ImportReviewExpander", Header = "Übernommene Schülerdatensätze kontrollieren", IsExpanded = false,
            HorizontalAlignment = HorizontalAlignment.Stretch, Content = content
        };
        return importReviewExpander;
    }

    private void RenderImportReview()
    {
        RenderAbroadStudents();
        importReviewRows.Children.Clear();
        if (session is null || store is null || importReviewExpander is null) return;
        var records = store.Students().Where(s => s.Student.GraduationYear == session.Catalog.GraduationYear)
            .OrderBy(s => s.Student.ClassName, StringComparer.CurrentCulture)
            .ThenBy(s => s.Student.SortName().Last, StringComparer.CurrentCulture)
            .ThenBy(s => s.Student.SortName().First, StringComparer.CurrentCulture)
            .ThenBy(s => s.Student.ExternalStudentId, StringComparer.Ordinal)
            .ToArray();
        importReviewExpander.IsVisible = records.Length > 0;
        importReviewExpander.Header = $"Übernommene Schülerdatensätze kontrollieren ({records.Length})";
        var lines = records.Select(ReviewLine).ToArray();
        var classes = lines.GroupBy(l => l.ClassName).Select(g => $"{(g.Key.Length == 0 ? "ohne Klasse" : g.Key)}: {g.Count()}");
        importReviewSummary.Text = $"{records.Length} Schüler · {string.Join(" · ", classes)}";
        // Prior education and folders are reported separately; abroad pupils without folder are expected.
        var educationFields = ReviewFields.Where(f => f != "Wahlordner").ToArray();
        var gapCounts = educationFields.Select(field => (Field: field, Count: lines.Count(l => l.Gaps.Contains(field)))).Where(x => x.Count > 0).ToArray();
        var withoutFolder = lines.Count(l => l.Gaps.Contains("Wahlordner"));
        var abroadWithoutFolder = records.Count(r => r.HomeDirectory.Length == 0 && AbroadStudents.IsAbroad(r));
        var parts = new List<string>
        {
            gapCounts.Length == 0 ? "✓ Vorbildung: Profil, bilingualer Zug, Religion/Ethik, Sprachen und Brückenkurs bei allen angegeben"
                : "Unbekannte Vorbildung: " + string.Join(" · ", gapCounts.Select(x => $"{x.Field} {x.Count}×")) + $" (in {lines.Count(l => l.Gaps.Any(educationFields.Contains))} Datensätzen)",
            withoutFolder == 0 ? "✓ Wahlordner bei allen zu verteilenden Personen" : $"Ohne Wahlordner: {withoutFolder}"
        };
        var exempt = lines.Where(l => l.IsSportExempt).ToArray();
        parts.Add("Sportbefreiung: ohne Eintrag gilt „keine“ · eingetragen: " + (exempt.Length == 0 ? "niemand" : string.Join("; ", exempt.Take(6).Select(l => $"{l.Name} ({l.Sport})")) + (exempt.Length > 6 ? $" und {exempt.Length - 6} weitere" : "")));
        if (abroadWithoutFolder > 0) parts.Add($"Auslandsschüler ohne Wahlordner: {abroadWithoutFolder} (werden nicht verteilt, kein Handlungsbedarf)");
        importReviewGaps.Text = string.Join("\n", parts);
        importReviewGaps.Foreground = gapCounts.Length == 0 && withoutFolder == 0 ? SuccessInk : GapInk;

        var term = importReviewFilter.Text?.Trim() ?? "";
        var shown = 0;
        foreach (var line in lines)
        {
            if (term.Length > 0 && !$"{line.Name} {line.ClassName} {line.StudentId}".Contains(term, StringComparison.OrdinalIgnoreCase)) continue;
            if (!MatchesGapFilter(line)) continue;
            shown++;
            Control Cell(string text, string? field = null)
            {
                var block = Text(text);
                if (field is null || !line.Gaps.Contains(field)) return block;
                block.Foreground = GapInk; block.FontWeight = FontWeight.SemiBold;
                return new Border { Background = GapBrush, CornerRadius = new CornerRadius(4), Padding = new Thickness(4, 1), HorizontalAlignment = HorizontalAlignment.Left, Child = block };
            }
            var id = line.StudentId;
            var open = Compact(Button("Öffnen", Leaving(() => OpenFromImportReview(id)), "Schülerdetails öffnen, um Vorbildung, Wahlordner oder Abgängerstatus zu korrigieren. Von dort geht es zurück an dieselbe Stelle."));
            open.Name = "ImportReviewOpen_" + id;
            var row = ReviewGrid(Cell(line.Name), Cell(line.ClassName), Cell(line.Profile, "Profil"), Cell(line.Bilingual, "bilingual"), Cell(line.Religion, "Religion/Ethik"),
                Cell(line.Languages, "Sprachen"), Cell(line.Bridge, "Brückenkurs"), Cell(line.Sport), Cell(line.Folder, "Wahlordner"), open);
            row.Name = "ImportReviewRow_" + id;
            ToolTip.SetTip(row, $"Schüler-ID {id}\n" + Describe(records.First(r => r.Student.ExternalStudentId == id)));
            importReviewRows.Children.Add(new Border { BorderBrush = Brush.Parse("#E4E6EE"), BorderThickness = new Thickness(0, 0, 0, 1), Child = row,
                Background = id == importReviewReturnId ? HighlightAccent : Brushes.Transparent });
        }
        if (shown == 0)
            importReviewRows.Children.Add(new TextBlock { Text = "Kein Datensatz passt zu diesen Filtern.", Foreground = Muted, Margin = new Thickness(8, 12) });
    }

    private string? SelectedGapField() => importReviewGapFilter.SelectedIndex switch { <= 0 => null, 1 => AnyGap, var i => ReviewFields[i - 2] };
    private bool MatchesGapFilter(ImportReviewLine line) => SelectedGapField() switch
    {
        null => true, AnyGap => line.Gaps.Count > 0, var field => line.Gaps.Contains(field)
    };

    /// <summary>Records of the year in display order that are incomplete according to the chosen filter (any gap if none is chosen).</summary>
    private ImportReviewLine[] IncompleteLines()
    {
        if (session is null || store is null) return [];
        var field = SelectedGapField() ?? AnyGap;
        return [.. store.Students().Where(s => s.Student.GraduationYear == session.Catalog.GraduationYear)
            .OrderBy(s => s.Student.ClassName, StringComparer.CurrentCulture)
            .ThenBy(s => s.Student.SortName().Last, StringComparer.CurrentCulture)
            .ThenBy(s => s.Student.SortName().First, StringComparer.CurrentCulture)
            .ThenBy(s => s.Student.ExternalStudentId, StringComparer.Ordinal)
            .Select(ReviewLine).Where(l => field == AnyGap ? l.Gaps.Count > 0 : l.Gaps.Contains(field))];
    }

    private void OpenFromImportReview(string studentId)
    {
        importReviewReturnId = studentId;
        OpenStudent(studentId);
    }

    private void OpenNextIncomplete()
    {
        var lines = IncompleteLines();
        var index = importReviewReturnId is null ? -1 : Array.FindIndex(lines, l => l.StudentId == importReviewReturnId);
        // The current record may have become complete in the meantime: continue after its position in the full order.
        if (index < 0 && importReviewReturnId is not null && session is not null && store is not null)
        {
            var order = store.Students().Where(s => s.Student.GraduationYear == session.Catalog.GraduationYear)
                .OrderBy(s => s.Student.ClassName, StringComparer.CurrentCulture).ThenBy(s => s.Student.SortName().Last, StringComparer.CurrentCulture)
                .ThenBy(s => s.Student.SortName().First, StringComparer.CurrentCulture).ThenBy(s => s.Student.ExternalStudentId, StringComparer.Ordinal)
                .Select(s => s.Student.ExternalStudentId).ToList();
            var position = order.IndexOf(importReviewReturnId);
            var next = lines.FirstOrDefault(l => order.IndexOf(l.StudentId) > position);
            if (next is not null) { OpenFromImportReview(next.StudentId); return; }
        }
        else if (index + 1 < lines.Length) { OpenFromImportReview(lines[index + 1].StudentId); return; }
        SetStatus(lines.Length == 0 ? "Keine unvollständigen Datensätze." : "Keine weiteren unvollständigen Datensätze nach diesem.", FeedbackKind.Info);
    }

    /// <summary>Back from the student details to the review, at the row of the record just edited.</summary>
    private void ReturnToImportReview()
    {
        ShowPage("import");
        OpenImportReview();
        var id = importReviewReturnId;
        Dispatcher.UIThread.Post(() =>
        {
            if (importReviewRows.Children.OfType<Border>().FirstOrDefault(b => (b.Child as Grid)?.Name == "ImportReviewRow_" + id) is { } row) row.BringIntoView();
        }, DispatcherPriority.Background);
    }

    /// <summary>Bar above the student details when the record was opened from the review.</summary>
    private Control? ImportReviewReturnBar(string studentId)
    {
        if (importReviewReturnId != studentId) return null;
        var bar = new WrapPanel { Name = "ImportReviewReturnBar", Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        var back = Compact(Button("← Zurück zur Importkontrolle", Leaving(ReturnToImportReview), "Zur Kontrollansicht an die Zeile dieses Datensatzes."));
        back.Name = "ImportReviewBack"; back.Margin = new Thickness(0, 0, 8, 0);
        var next = Compact(Button("Nächster unvollständiger Datensatz →", Leaving(OpenNextIncomplete), "Öffnet den nächsten Datensatz mit unbekannter Angabe."));
        next.Name = "ImportReviewNextGap";
        bar.Children.Add(back); bar.Children.Add(next);
        return bar;
    }

    /// <summary>Opens the review with only incomplete records (used by the work list on the overview).</summary>
    private void OpenImportReviewIncomplete()
    {
        ShowPage("import");
        importReviewGapFilter.SelectedIndex = 1;
        OpenImportReview();
    }

    private void OpenImportReview()
    {
        if (importReviewExpander is null) return;
        RenderImportReview();
        Reveal(importReviewExpander);
    }
}
