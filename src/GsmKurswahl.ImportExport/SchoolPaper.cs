using SkiaSharp;

namespace GsmKurswahl.ImportExport;

/// <summary>Shared offline A4 stationery distilled from GSM_Vorlage_Dokumente.docx.</summary>
internal sealed class SchoolPaper : IDisposable
{
    private readonly MemoryStream output = new();
    private readonly SKDocument document;
    private readonly SKPaint text, bold, muted, line, fill;
    private readonly SKTypeface regularFace, boldFace, narrowFace;
    private readonly SKImage logo;
    private SKCanvas canvas = null!;
    private readonly int year;
    private string context;
    private string reportTitle = "";
    private float y;
    private int page, sheetPage;
    private bool finished;
    private const float Left = 70.9f, Width = 453.5f, Bottom = 799;
    public SchoolPaper(string context, int year)
    {
        this.context = context; this.year = year;
        document = SKDocument.CreatePdf(output, new SKDocumentPdfMetadata { Title = context, Author = "Gymnasium bei St. Michael", Creator = "GSM-Kurswahl" });
        regularFace = SKTypeface.FromFamilyName("Arial");
        boldFace = SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold);
        narrowFace = SKTypeface.FromFamilyName("Arial Narrow", SKFontStyle.Bold);
        text = new() { Typeface = regularFace, TextSize = 9.5f, IsAntialias = true, Color = SKColors.Black };
        bold = new() { Typeface = boldFace, TextSize = 11, IsAntialias = true, Color = SKColors.Black };
        muted = new() { Typeface = regularFace, TextSize = 8, IsAntialias = true, Color = new SKColor(80, 80, 80) };
        line = new() { Color = new SKColor(170, 170, 170), StrokeWidth = .5f };
        fill = new() { Color = new SKColor(240, 240, 240) };
        using var source = SchoolAssets.OpenLogoStream();
        // Keep the original JPEG encoding: bitmap re-encoding changes this logo's blue in Skia PDFs.
        logo = SKImage.FromEncodedData(source);
        NewPage();
    }
    private void NewPage()
    {
        if (page > 0) document.EndPage();
        canvas = document.BeginPage(595.28f, 841.89f); page++; sheetPage++; canvas.Clear(SKColors.White);
        using var theme = new SKPaint { Typeface = narrowFace, TextSize = 22, Color = SKColors.Black, IsAntialias = true };
        canvas.DrawText("Kurswahl", Left, 77, theme);
        theme.TextSize = 10;
        canvas.DrawText("Oberstufenberatung · " + DateTime.Now.ToString("dd.MM.yyyy"), Left, 91, theme);
        using var imagePaint = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true };
        const float logoWidth = 148.54f, logoTop = 56.7f;
        var logoHeight = logoWidth * logo.Height / logo.Width;
        canvas.DrawImage(logo, new SKRect(Left + Width - logoWidth, logoTop, Left + Width, logoTop + logoHeight), imagePaint);
        var footer = $"Abitur {year} · {context}";
        var footerRows = Wrap(footer, muted, Width - 65).Take(2).ToArray();
        for (var i = 0; i < footerRows.Length; i++) canvas.DrawText(footerRows[i], Left, 817 + i * 10, muted);
        canvas.DrawText("Seite " + sheetPage, Left + Width - 42, 817, muted);
        y = 134;
        if (reportTitle.Length > 0) Title(reportTitle);
    }
    /// <summary>Starts a new page for the next person or list; the page number starts again, so sheets can be handed out singly.</summary>
    public void StartStudent(string label) { context = label; reportTitle = ""; sheetPage = 0; NewPage(); }
    public void Ensure(float height) { if (y + height > Bottom) NewPage(); }
    public void Title(string value)
    {
        reportTitle = value;
        using var title = new SKPaint { Typeface = boldFace, TextSize = 14, IsAntialias = true, Color = SKColors.Black };
        var rows = Wrap(value, title, Width - 20).ToArray();
        var height = Math.Max(31.2f, rows.Length * 18 + 12);
        using var border = new SKPaint { Color = SKColors.Black, StrokeWidth = .6f, Style = SKPaintStyle.Stroke };
        canvas.DrawRect(Left, y, Width, height, border);
        for (var i = 0; i < rows.Length; i++) canvas.DrawText(rows[i], Left + (Width - title.MeasureText(rows[i])) / 2, y + 21 + i * 18, title);
        y += height + 19;
    }
    public void Heading(string value) { Ensure(55); y += 6; Paragraph(value, false, bold); }
    public void Bullet(string heading, string body, string? options = null)
    {
        Ensure(42);
        using var subBold = new SKPaint { Typeface = boldFace, TextSize = text.TextSize, IsAntialias = true, Color = SKColors.Black };
        foreach (var row in Wrap("• " + heading, subBold, Width))
        {
            Ensure(subBold.TextSize + 3);
            canvas.DrawText(row, Left, y, subBold);
            y += subBold.TextSize + 3;
        }
        foreach (var row in Wrap(body, text, Width - 10))
        {
            Ensure(text.TextSize + 3.5f);
            canvas.DrawText(row, Left + 10, y, text);
            y += text.TextSize + 3.5f;
        }
        if (!string.IsNullOrWhiteSpace(options))
        {
            foreach (var row in Wrap(options, muted, Width - 10))
            {
                Ensure(muted.TextSize + 3.5f);
                canvas.DrawText(row, Left + 10, y, muted);
                y += muted.TextSize + 3.5f;
            }
        }
        y += 4;
    }
    public void Paragraph(string value, bool small = false, SKPaint? paint = null)
    {
        paint ??= small ? muted : text;
        foreach (var row in Wrap(value, paint, Width))
        {
            Ensure(paint.TextSize + 4); canvas.DrawText(row, Left, y, paint); y += paint.TextSize + 4;
        }
        y += 5;
    }
    public void Numbered(int number, string heading, string body)
    {
        Ensure(44);
        canvas.DrawText(number + ".", Left, y, bold);
        foreach (var row in Wrap(heading, bold, Width - 22)) { Ensure(bold.TextSize + 4); canvas.DrawText(row, Left + 22, y, bold); y += bold.TextSize + 4; }
        foreach (var row in Wrap(body, text, Width - 22)) { Ensure(text.TextSize + 4); canvas.DrawText(row, Left + 22, y, text); y += text.TextSize + 4; }
        y += 7;
    }
    /// <summary>Empty table to fill in by hand; always kept on one page together with <paramref name="keepBelow"/>.</summary>
    public void EntryTable(string[] headers, float[] proportions, int rows, float keepBelow)
    {
        const float headerHeight = 20, rowHeight = 27;
        Ensure(headerHeight + rows * rowHeight + 12 + keepBelow);
        var widths = proportions.Select(w => w * Width / proportions.Sum()).ToArray();
        var top = y - 9; var bottom = top + headerHeight + rows * rowHeight;
        using var frame = new SKPaint { Color = new SKColor(120, 120, 120), StrokeWidth = .6f, Style = SKPaintStyle.Stroke };
        canvas.DrawRect(Left, top, Width, headerHeight, fill);
        canvas.DrawRect(Left, top, Width, bottom - top, frame);
        var x = Left;
        for (var c = 0; c < headers.Length; c++)
        {
            canvas.DrawText(headers[c], x + 4, top + 13.5f, text);
            if (c > 0) canvas.DrawLine(x, top, x, bottom, frame);
            x += widths[c];
        }
        for (var r = 0; r < rows; r++) canvas.DrawLine(Left, top + headerHeight + r * rowHeight, Left + Width, top + headerHeight + r * rowHeight, frame);
        y = bottom + 16;
    }
    public void Signature()
    {
        Ensure(60); y += 28;
        canvas.DrawLine(Left, y, Left + 130, y, line);
        canvas.DrawLine(Left + 170, y, Left + Width, y, line);
        canvas.DrawText("Ort, Datum", Left, y + 14, muted);
        canvas.DrawText("Unterschrift Schülerin / Schüler", Left + 170, y + 14, muted); y += 32;
    }
    public void Table(string[] headers, string[][] rows, float[] proportions)
    {
        if (headers.Length != proportions.Length || rows.Any(r => r.Length != headers.Length)) throw new ArgumentException("Ungültige Drucktabelle.");
        var widths = proportions.Select(w => w * Width / proportions.Sum()).ToArray();
        var headerCells = headers.Select((v, i) => Wrap(v, text, widths[i] - 10).ToArray()).ToArray();
        var headerHeight = Math.Max(24, headerCells.Max(c => c.Length) * 13 + 10);
        void Header()
        {
            canvas.DrawRect(Left, y - 11, Width, headerHeight, fill);
            float x = Left;
            for (var c = 0; c < headers.Length; c++)
            {
                for (var l = 0; l < headerCells[c].Length; l++) canvas.DrawText(headerCells[c][l], x + 5, y + l * 13, text);
                x += widths[c];
            }
            y += headerHeight;
        }
        Ensure(headerHeight + 30); Header();
        foreach (var row in rows)
        {
            var cells = row.Select((v, i) => Wrap(v, text, widths[i] - 10).ToArray()).ToArray();
            var count = Math.Max(1, cells.Max(c => c.Length));
            var offset = 0;
            while (offset < count)
            {
                var height = Math.Max(20, (count - offset) * 13 + 7);
                if (y + height > Bottom && y > 240) { NewPage(); Header(); }
                var lines = Math.Min(count - offset, Math.Max(1, (int)((Bottom - y - 7) / 13)));
                float x = Left;
                for (var c = 0; c < cells.Length; c++)
                {
                    for (var l = 0; l < lines && offset + l < cells[c].Length; l++) canvas.DrawText(cells[c][offset + l], x + 5, y + l * 13, text);
                    x += widths[c];
                }
                y += Math.Max(20, lines * 13 + 7);
                canvas.DrawLine(Left, y - 12, Left + Width, y - 12, line);
                offset += lines;
                if (offset < count) { NewPage(); Header(); }
            }
        }
        y += 7;
    }
    private static IEnumerable<string> Wrap(string value, SKPaint paint, float width)
    {
        foreach (var paragraph in value.Replace("\r", "").Split('\n'))
        {
            var current = "";
            foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var candidate = current.Length == 0 ? word : current + " " + word;
                if (paint.MeasureText(candidate) <= width) { current = candidate; continue; }
                if (current.Length > 0) { yield return current; current = ""; }
                foreach (var rune in word.EnumerateRunes())
                {
                    if (current.Length > 0 && paint.MeasureText(current + rune) > width) { yield return current; current = ""; }
                    current += rune;
                }
            }
            if (current.Length > 0) yield return current;
        }
    }
    public byte[] Finish() { document.EndPage(); document.Close(); finished = true; return output.ToArray(); }
    public void Dispose()
    {
        if (!finished) { document.EndPage(); document.Close(); }
        document.Dispose(); output.Dispose(); logo.Dispose();
        text.Dispose(); bold.Dispose(); muted.Dispose(); line.Dispose(); fill.Dispose();
        regularFace.Dispose(); boldFace.Dispose(); narrowFace.Dispose();
    }
}
