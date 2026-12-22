using GsmKurswahl.Domain;

namespace GsmKurswahl.ImportExport;

/// <summary>Wording shared by the PDF and the Word version of the follow-up sheet, so both say the same.</summary>
internal static class ReselectionText
{
    public const string EntryHeading = "Hier trägst du deine neue Wahl ein";
    public const string EntryHelp = "Je Fach eine Zeile. Kursart: LF = Leistungsfach, BF = Basisfach, WF = Wahlfach. Die Halbjahre (HJ) ankreuzen. Nur wenn das neue Fach ein anderes ersetzen soll, das alte Fach rechts eintragen.";
    public static readonly string[] EntryColumns = ["Neues Fach", "Kursart", "HJ 1", "HJ 2", "HJ 3", "HJ 4", "ersetzt bisheriges Fach"];
    public const string RemainingHeading = "Deine übrigen Kurse (bleiben so, wenn du nichts änderst)";

    public static string ReasonHeading(ReselectionPrintItem item) => item.Removed.Length > 0 ? "Warum eine Nachwahl nötig ist"
        : NothingWrong(item) ? "Warum du diesen Bogen bekommst" : "Warum eine Nachwahl oder Korrektur nötig ist";

    public static string Reason(ReselectionPrintItem item) => item.Removed.Length == 1 ? "Folgender gewählter Kurs kann leider nicht angeboten werden:"
        : item.Removed.Length > 1 ? "Folgende gewählte Kurse können leider nicht angeboten werden:"
        : NothingWrong(item) ? "Deine Kurswahl erfüllt nach der automatischen Prüfung alle Pflichtbedingungen. Die Oberstufenberatung hat trotzdem eine Nachwahl für dich vorgemerkt. Frage nach, wenn du nicht weißt, worum es geht."
        : "Deine bisherige Kurswahl ist noch nicht vollständig oder enthält Punkte, die du ändern musst.";

    public static string TaskHeading(ReselectionPrintItem item) => item.Removed.Length > 0 ? "Was du jetzt neu wählen musst" : "Was du jetzt ergänzen oder ändern musst";

    /// <summary>The summary note only follows a cancelled course; otherwise the reason above already says it.</summary>
    public static string? Note(ReselectionPrintItem item) => item.Removed.Length > 0 && item.Steps.Length == 0 && item.Notes.Length == 0 && !string.IsNullOrWhiteSpace(item.SummaryNote) ? item.SummaryNote : null;

    public static string Return(ReselectionPrintItem item) => item.Deadline is { } d
        ? $"Gib diesen Bogen bis zum {d:dd.MM.yyyy} unterschrieben bei der Oberstufenberatung ab."
        : "Gib diesen Bogen unterschrieben bei der Oberstufenberatung ab, spätestens am: ____________________";
    public const string Afterwards = "Die Oberstufenberatung prüft deine neue Wahl und meldet sich, falls etwas nicht passt.";

    private static bool NothingWrong(ReselectionPrintItem item) => item.Removed.Length == 0 && item.Steps.Length == 0 && item.Notes.Length == 0;
}
