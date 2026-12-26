using System.Collections.Immutable;

namespace GsmKurswahl.Application;

/// <summary>
/// The continued languages of one person while the advisers type them. Nutzerentscheidung 26.12.2026: Italian starts at the
/// GSM in class 8, so whoever enters the Italian profile by hand gets „I“ among the languages, too. It is visible and can be
/// deleted for an exception, e.g. somebody who joined later. The rules stay as they are: only the entry „I“ confirms the
/// language, the profile alone does not.
/// </summary>
public sealed record LanguageEntry
{
    private const string Italian = "I";
    private bool decided; // „I“ was entered once or is missing on purpose: never enter it a second time
    private bool added;   // by the program, so it goes again together with the profile

    /// <summary>A stored list counts as decided: opening a person changes nothing.</summary>
    public LanguageEntry(bool italianProfile, string? stored) => decided = italianProfile && !Parse(stored).IsEmpty;

    public static ImmutableArray<string> Parse(string? text) =>
        [.. (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(s => s.ToUpperInvariant()).Distinct()];

    /// <summary>
    /// What the text stands for right now; changes nothing. No language at all stays „unknown“: „I“ alone would say that
    /// French and Latin were never taught, and lock both.
    /// </summary>
    public string Completed(bool italian, string? text)
    {
        var languages = Parse(text);
        return !italian || decided || languages.IsEmpty || languages.Contains(Italian) ? text ?? "" : string.Join(", ", languages.Add(Italian));
    }

    /// <summary>The languages have been typed.</summary>
    public string Entered(bool italian, string? text)
    {
        var result = Completed(italian, text);
        if (result != (text ?? "")) added = true;
        if (italian) decided = !Parse(result).IsEmpty;
        return result;
    }

    /// <summary>Another profile has been chosen: enters „I“, or takes it back if it was entered here.</summary>
    public string ProfileChanged(bool italian, string? text)
    {
        decided = false;
        if (italian) return Entered(true, text);
        var languages = Parse(text); var takeBack = added && languages.Contains(Italian); added = false;
        return takeBack ? string.Join(", ", languages.Remove(Italian)) : text ?? "";
    }

    /// <summary>The sentence below the field; empty when there is nothing to explain.</summary>
    public string Note(bool italian, string? text)
    {
        if (!italian) return "";
        var languages = Parse(text);
        if (languages.IsEmpty) return "Bitte die Fremdsprachen eintragen, z. B. „E, F“. „I“ für Italienisch ergänzt das Programm dann selbst.";
        if (languages.Contains(Italian)) return added ? "„I“ ist ergänzt, weil das Profil Italienisch gewählt ist. So zählt Italienisch als fortgeführte Fremdsprache. Trifft das nicht zu, z. B. bei einem Einstieg nach Klasse 8, löschen Sie es hier wieder." : "";
        return decided ? "Ohne „I“ zählt Italienisch bei dieser Person nicht als fortgeführte Fremdsprache. Der Kurs bleibt wählbar." : "";
    }
}
