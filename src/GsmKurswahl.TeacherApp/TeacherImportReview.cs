using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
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
    private readonly CheckBox importReviewGapsOnly = new() { Name = "ImportReviewGapsOnly", Content = "Nur Datensätze mit unbekannten Angaben" };
    private Expander? importReviewExpander;
    private static readonly IBrush GapBrush = Brush.Parse("#FAEEDA");
    private static readonly IBrush GapInk = Brush.Parse("#785311");

    /// <summary>One displayed record: the cell texts and which cells carry no information.</summary>
    internal sealed record ImportReviewLine(string StudentId, string Name, string ClassName, string Profile, string Bilingual,
        string Religion, string Languages, string Bridge, string Folder, IReadOnlySet<string> Gaps);

    internal static ImportReviewLine ReviewLine(StudentRecord record)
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
        var folder = record.HomeDirectory.Length == 0 ? "–" : record.HomeDirectory;
        if (record.HomeDirectory.Length == 0) gaps.Add("Wahlordner");
        return new(record.Student.ExternalStudentId, record.Student.DisplayName, record.Student.ClassName, profile, bilingual, religion, languages, bridge, folder, gaps);
    }

    private static Grid ReviewGrid(params Control[] cells)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("2*,60,1.3*,70,1.1*,80,80,2*,90"), Margin = new Thickness(8, 6) };
        for (var i = 0; i < cells.Length; i++) { Grid.SetColumn(cells[i], i); grid.Children.Add(cells[i]); }
        return grid;
    }

    private Control BuildImportReview()
    {
        var content = new StackPanel { Spacing = 8 };
        content.Children.Add(new TextBlock
        {
            Text = "Hier sehen Sie alle übernommenen Datensätze dieses Jahrgangs so, wie sie gespeichert sind. Orange markierte Angaben sind unbekannt und werden später als „fachlich zu klären“ gewertet. Über „Öffnen“ können Sie Vorbildung, Ordner und Abgängerstatus korrigieren; zurück geht es über „Zur Einrichtung“.",
            Foreground = Muted, TextWrapping = TextWrapping.Wrap, FontSize = 13
        });
        content.Children.Add(importReviewSummary);
        content.Children.Add(importReviewGaps);
        var filters = new WrapPanel { Orientation = Orientation.Horizontal };
        importReviewFilter.Margin = new Thickness(0, 0, 12, 4);
        importReviewGapsOnly.VerticalAlignment = VerticalAlignment.Center;
        filters.Children.Add(importReviewFilter); filters.Children.Add(importReviewGapsOnly);
        content.Children.Add(filters);
        importReviewFilter.TextChanged += (_, _) => RenderImportReview();
        importReviewGapsOnly.IsCheckedChanged += (_, _) => RenderImportReview();
        content.Children.Add(new Border
        {
            Background = SoftAccent,
            Child = ReviewGrid(Text("Name"), Text("Klasse"), Text("Profil"), Text("Bilingual"), Text("Religion/Ethik Kl. 10"), Text("Sprachen"), Text("Brückenkurs"), Text("Wahlordner"), Text(""))
        });
        content.Children.Add(importReviewRows);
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
        var gapCounts = new[] { "Profil", "bilingual", "Religion/Ethik", "Sprachen", "Brückenkurs", "Wahlordner" }
            .Select(field => (Field: field, Count: lines.Count(l => l.Gaps.Contains(field)))).Where(x => x.Count > 0).ToArray();
        importReviewGaps.Text = gapCounts.Length == 0
            ? "✓ Bei allen Datensätzen sind Profil, bilingualer Zug, Religion/Ethik, Sprachen, Brückenkurs und Wahlordner angegeben."
            : "Unbekannt: " + string.Join(" · ", gapCounts.Select(x => $"{x.Field} {x.Count}×")) + $" (in {lines.Count(l => l.Gaps.Count > 0)} Datensätzen)";
        importReviewGaps.Foreground = gapCounts.Length == 0 ? SuccessInk : GapInk;

        var term = importReviewFilter.Text?.Trim() ?? "";
        var shown = 0;
        foreach (var line in lines)
        {
            if (term.Length > 0 && !$"{line.Name} {line.ClassName} {line.StudentId}".Contains(term, StringComparison.OrdinalIgnoreCase)) continue;
            if (importReviewGapsOnly.IsChecked == true && line.Gaps.Count == 0) continue;
            shown++;
            Control Cell(string text, string? field = null)
            {
                var block = Text(text);
                if (field is null || !line.Gaps.Contains(field)) return block;
                block.Foreground = GapInk; block.FontWeight = FontWeight.SemiBold;
                return new Border { Background = GapBrush, CornerRadius = new CornerRadius(4), Padding = new Thickness(4, 1), HorizontalAlignment = HorizontalAlignment.Left, Child = block };
            }
            var id = line.StudentId;
            var open = Compact(Button("Öffnen", () => OpenStudent(id), "Schülerdetails öffnen, um Vorbildung, Wahlordner oder Abgängerstatus zu korrigieren."));
            open.Name = "ImportReviewOpen_" + id;
            var row = ReviewGrid(Cell(line.Name), Cell(line.ClassName), Cell(line.Profile, "Profil"), Cell(line.Bilingual, "bilingual"), Cell(line.Religion, "Religion/Ethik"),
                Cell(line.Languages, "Sprachen"), Cell(line.Bridge, "Brückenkurs"), Cell(line.Folder, "Wahlordner"), open);
            row.Name = "ImportReviewRow_" + id;
            ToolTip.SetTip(row, $"Schüler-ID {id}\n" + Describe(records.First(r => r.Student.ExternalStudentId == id)));
            importReviewRows.Children.Add(new Border { BorderBrush = Brush.Parse("#E4E6EE"), BorderThickness = new Thickness(0, 0, 0, 1), Child = row });
        }
        if (shown == 0)
            importReviewRows.Children.Add(new TextBlock { Text = "Kein Datensatz passt zu diesen Filtern.", Foreground = Muted, Margin = new Thickness(8, 12) });
    }

    private void OpenImportReview()
    {
        if (importReviewExpander is null) return;
        RenderImportReview();
        importReviewExpander.IsExpanded = true;
        importReviewExpander.BringIntoView();
    }
}
