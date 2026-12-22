using GsmKurswahl.Domain;

namespace GsmKurswahl.ImportExport;

/// <summary>Direct offline PDF export. All rule decisions are supplied by the application.</summary>
public static class ControlSheet
{
    public static byte[] Render(CourseChoice choice, OfferCatalog catalog, ProfileContext profile,
        ValidationResult validation, IEnumerable<SemesterSummary> summaries, IEnumerable<ExamOption> exams)
    {
        using var pdf = new SchoolPaper("Kontrollbogen · " + (string.IsNullOrWhiteSpace(profile.DisplayName) ? choice.StudentId : profile.DisplayName + " · Klasse " + profile.ClassName), choice.GraduationYear);
        pdf.Title("Kontrollbogen zu deiner Kurswahl");
        pdf.Paragraph(string.IsNullOrWhiteSpace(profile.DisplayName) ? "Schüler-ID: " + choice.StudentId
            : profile.DisplayName + " · Klasse " + profile.ClassName);
        // The stored time is UTC; pupils read the clock on the wall.
        pdf.Paragraph($"Stand deiner Wahl: {choice.UpdatedAt.ToLocalTime():dd.MM.yyyy, HH:mm} Uhr");
        pdf.Paragraph("Dieser Ausdruck ist für deine Unterlagen; du musst ihn nicht abgeben. Es zählt die Wahl, die du im Programm gespeichert hast. Sie ist vorläufig, bis die Oberstufenberatung sie geprüft hat.");
        // What is still missing comes first; the plan below is only the reference.
        var hasPlanOralInvalid = validation.Messages.Any(m => m.Rule.Id == "PLAN-ORAL" && m.Rule.Severity == ReviewStatus.Invalid);
        var filtered = validation.Messages
            .Where(m => !PlainDocumentText.ShouldSuppressInDocument(m, choice) && !(m.Rule.Id == "AGVO-EXAM" && hasPlanOralInvalid))
            .ToArray();
        var toCorrect = filtered.Where(m => m.Rule.Severity == ReviewStatus.Invalid)
            .Select(m => PlainDocumentText.FormatMessage(m, catalog, choice))
            .Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.Ordinal).ToArray();
        var toClarify = filtered.Where(m => m.Rule.Severity != ReviewStatus.Invalid)
            .Select(m => PlainDocumentText.FormatMessage(m, catalog, choice))
            .Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.Ordinal).ToArray();
        if (toCorrect.Length == 0 && toClarify.Length == 0)
        {
            pdf.Heading("Nichts mehr zu tun");
            pdf.Paragraph("Die automatische Prüfung hat nichts gefunden, was fehlt. Die Oberstufenberatung prüft deine Wahl noch abschließend.");
        }
        else
        {
            if (toCorrect.Length > 0)
            {
                pdf.Heading("Das musst du noch tun");
                foreach (var item in toCorrect)
                    pdf.Paragraph("• " + item);
            }
            if (toClarify.Length > 0)
            {
                pdf.Heading("Das klärt die Oberstufenberatung mit dir");
                foreach (var item in toClarify)
                    pdf.Paragraph("• " + item);
            }
        }
        pdf.Heading("Deine Belegung nach Halbjahren");
        pdf.Paragraph("HJ = Halbjahr. Die Zahl ist die Stundenzahl pro Woche; ein Strich heißt: in diesem Halbjahr nicht gewählt.", true);
        var rows = choice.Selections.OrderBy(s => s.Type).ThenBy(s => Name(s.SubjectId), StringComparer.CurrentCulture).Select(s =>
        {
            var offer = catalog.Offers.FirstOrDefault(o => o.Id == s.OfferId);
            return new[] { Name(s.SubjectId) + (s.Variant == CourseVariant.Bilingual ? " bilingual" : "") + CourseAnnotations.Suffix(offer),
                PlainDocumentText.FormatCourseTypeFull(s.Type), Hours(1), Hours(2), Hours(3), Hours(4) };
            string Hours(int h) => s.Semesters.Contains(h) ? offer?.Schedule.FirstOrDefault(x => x.Semester == h)?.WeeklyHours.ToString() ?? "?" : "-";
        }).ToArray();
        pdf.Table(["Fach und Hinweise", "Kursart", "HJ 1", "HJ 2", "HJ 3", "HJ 4"], rows, [215, 80, 48, 48, 48, 48]);
        pdf.Heading("Kurse und Wochenstunden");
        var totals = summaries.OrderBy(s => s.Semester).ToArray();
        pdf.Table(new[] { "Übersicht" }.Concat(totals.Select(s => "HJ " + s.Semester)).ToArray(),
            [new[] { "Kurse" }.Concat(totals.Select(s => s.CourseCount.ToString())).ToArray(), new[] { "Wochenstunden" }.Concat(totals.Select(s => s.WeeklyHours.ToString())).ToArray()],
            new[] { 235f }.Concat(totals.Select(_ => 60f)).ToArray());
        var total = choice.Selections.Sum(s => s.Semesters.Length);
        pdf.Paragraph($"Insgesamt {total} Kurse; du brauchst mindestens 42. Ein Kurs ist ein Fach in einem Halbjahr.", true);
        pdf.Heading("Deine geplanten mündlichen Prüfungsfächer");
        pdf.Paragraph(choice.PlannedOralSubjects.IsEmpty ? "Noch keine geplant."
            : string.Join(" und ", choice.PlannedOralSubjects.Select(Name)) + ". Das ist nur eine Planung; verbindlich legst du sie erst in der Kursstufe fest.");
        var options = exams.ToArray();
        if (options.Length > 0)
            pdf.Paragraph("Mit deinen Kursen möglich (vorläufig): " + string.Join("; ", options.Select(o => Name(o.First) + " und " + Name(o.Second))) + ".", true);
        var status = profile.Status switch { ProfileStatus.Verified => "geladen", ProfileStatus.ProfileInvalid => "ungültig", ProfileStatus.Missing => "fehlt", _ => "ungeprüft" };
        pdf.Paragraph($"Für Rückfragen: Schüler-ID {choice.StudentId} · Speicherstand {choice.Revision} · Fachangebot {choice.OfferVersion} · persönliches Profil {status}{(profile.Revision is { } rev ? " (" + rev + ")" : "")}", true);
        return pdf.Finish();
        string Name(string id) => catalog.Subjects.FirstOrDefault(s => s.Id == id)?.Name ?? id;
    }
}
