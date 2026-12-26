using GsmKurswahl.Domain;

namespace GsmKurswahl.ImportExport;

/// <summary>
/// One printable page for all pupils: where the folder is, how to choose, what happens afterwards. Contains no personal
/// data. <paramref name="Folder"/> is the way to the class folders as pupils see it, e.g. „M: → Allgemein“.
/// </summary>
public sealed record PupilLeafletData(int GraduationYear, string Folder, DateOnly? Deadline, IReadOnlyList<(string Term, string Meaning)> Glossary);

public static class PupilLeaflet
{
    public static byte[] Render(PupilLeafletData data)
    {
        using var pdf = new SchoolPaper("Merkblatt zur Kurswahl", data.GraduationYear);
        pdf.Title("So wählst du deine Kurse für die Kursstufe");
        pdf.Heading(data.Deadline is { } d ? $"Abgabetermin: {d:dd.MM.yyyy}" : "Abgabetermin: ____________________");
        pdf.Paragraph("Nimm dir Zeit. Du kannst jederzeit aufhören und später an einem Schulrechner weitermachen. Bist du vom Sport befreit? Dann melde dich vor der Wahl bei der Oberstufenberatung.");
        pdf.Numbered(1, "Ordner öffnen", (data.Folder.Length > 0 ? $"Melde dich an einem Schulrechner an und öffne im Explorer: {data.Folder} → deine Klasse → dein eigener Ordner" : "Melde dich an einem Schulrechner an und öffne im Klassenverzeichnis deinen eigenen Ordner") + $" → „{StudentFolderLayout.RootFolder}“.");
        pdf.Numbered(2, "Programm starten", $"Doppelklicke auf „{Path.GetFileNameWithoutExtension(StudentFolderLayout.LauncherFile)}“. Prüfe oben, ob dein Name dort steht. Steht dort ein anderer Name, schließe das Programm und melde dich bei der Oberstufenberatung.");
        pdf.Numbered(3, "In fünf Schritten wählen", "Leistungsfächer, mündliche Prüfungsfächer, Pflichtbereiche, weitere Kurse, Überblick. Das Programm zeigt rechts deinen Plan und sagt dir, was noch fehlt.");
        pdf.Numbered(4, "Überblick prüfen und speichern", "Im Überblick darf unter „Das musst du noch tun“ nichts mehr stehen. Punkte unter „Das klärt die Oberstufenberatung mit dir“ sind kein Fehler von dir. Klicke auf „Speichern“. Steht oben neben „GSM-Kurswahl“ jetzt „Gespeichert · wird von der Oberstufenberatung eingesammelt“, bist du fertig und kannst das Programm schließen. Bei „noch nicht fertig“ fehlt noch etwas.");
        pdf.Numbered(5, "Fertig – du musst nichts abgeben", "Die Oberstufenberatung sammelt deine gespeicherte Wahl nach dem Abgabetermin ein. Bis dahin kannst du sie jederzeit ändern. Danach ist der Ordner leer; das ist richtig so.");
        pdf.Heading("Was passiert danach?");
        pdf.Paragraph("Die Oberstufenberatung prüft deine Wahl und plant die Kurse. Kommt ein Kurs nicht zustande, bekommst du einen Bogen zur Nachwahl.");
        pdf.Heading("Was bedeuten die Begriffe?");
        foreach (var (term, meaning) in data.Glossary) pdf.Paragraph(term + ": " + meaning, true);
        pdf.Paragraph("Fragen? Wende dich an die Oberstufenberatung.");
        return pdf.Finish();
    }
}
