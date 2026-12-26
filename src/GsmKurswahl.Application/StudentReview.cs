using System.Collections.Immutable;
using GsmKurswahl.Domain;
using GsmKurswahl.Rules;

namespace GsmKurswahl.Application;

/// <summary>One entry of „Das musst du noch tun“ in the pupil's overview, with the step that fixes it.</summary>
public sealed record ReviewTodo(string Text, int? TargetStep);

/// <summary>
/// Pupil-facing wording of the overview: what is still missing, in the pupil's words, and where to fix it. The findings
/// come unchanged from the rule check; this only words them for pupils. Mirrored in web/Kurswahltest (parity test).
/// </summary>
public static class StudentReview
{
    private static readonly string[] GeneralRuleIds = ["PROFILE-TRUST"];

    public static ImmutableArray<ReviewTodo> Todos(CourseChoice choice, OfferCatalog catalog, ProfileContext profile, ValidationResult validation, ImmutableArray<ChoiceTask> tasks)
    {
        var progress = ChoiceWorkflow.CoursesForMinimum(choice, profile);
        var onlyCountMissing = progress < ChoiceWorkflow.MinimumCourses && choice.Selections.Count(x => x.Type == CourseType.Lf) == 3;
        var open = tasks.Where(t => !t.IsSatisfied).Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
        var oralOpen = validation.Messages.Any(m => m.Rule.Id == "PLAN-ORAL" && m.Rule.Severity == ReviewStatus.Invalid);
        // The same gap is reported by the rule check and by the open decision; pupils get one line for it. A finding for
        // single semesters is more precise than the decision and therefore replaces it.
        bool SameGap(RuleMessage m, string subject, string task) => m.Rule.Id == "AGVO-REQUIRED" && m.SubjectIds.Contains(subject) && open.Contains(task);
        bool Repeated(RuleMessage m) => (SameGap(m, "BK", "PLAN-AREA-ART") || SameGap(m, "ETH", "PLAN-AREA-RELIGION")) && m.Semesters.Length == 4
            || m.Rule.Id == "AGVO-LANGUAGE-SCIENCE" && (open.Contains("PLAN-AREA-LANGUAGE") || open.Contains("PLAN-AREA-SCIENCE") || open.Contains("PLAN-AREA-BREADTH"))
            || m.Rule.Id == "AGVO-EXAM" && oralOpen;
        var preciseReligion = validation.Messages.Any(m => SameGap(m, "ETH", "PLAN-AREA-RELIGION") && m.Semesters.Length < 4);
        var raw = validation.Messages.Where(m => m.Rule.Severity == ReviewStatus.Invalid && !(onlyCountMissing && m.Rule.Id == "AGVO-COURSES") && !Repeated(m))
            .Select(m => new ReviewTodo(Wording(m, catalog), TargetStep(m, choice)))
            .Concat(tasks.Where(t => !t.IsSatisfied && !(preciseReligion && t.Id == "PLAN-AREA-RELIGION")).Select(t => new ReviewTodo($"Noch zu entscheiden: {t.Title}.", 3)))
            .Concat(progress < ChoiceWorkflow.MinimumCourses ? [new ReviewTodo(MissingCourses(ChoiceWorkflow.MinimumCourses - progress), 4)] : Array.Empty<ReviewTodo>());
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return [.. raw.Where(t => seen.Add(t.Text))];
    }

    /// <summary>Points the advisers clarify (not wrong, not missing). The hours hint only makes sense for a finished choice.</summary>
    public static ImmutableArray<string> Clarifications(OfferCatalog catalog, ValidationResult validation, bool unfinished = false) =>
        [.. validation.Messages.Where(m => m.Rule.Severity != ReviewStatus.Invalid && !GeneralRuleIds.Contains(m.Rule.Id) && !(unfinished && m.Rule.Id == "PLAN-HOURS"))
            .Select(m => Clarification(m, catalog)).Distinct()];

    private static string Clarification(RuleMessage message, OfferCatalog catalog)
    {
        switch (message.Rule.Id)
        {
            case "PLAN-HOURS" when message.Explanation.Split(' ') is ["Durchschnitt", var hours, ..]:
                return $"Du hast im Durchschnitt {hours} Wochenstunden; üblich sind etwa 32. Das ist kein Fehler.";
            case "AGVO-SPORT" when message.Explanation.StartsWith("Sportbefreiung und Ersatzbedarf", StringComparison.Ordinal):
                return "In den Schuldaten steht noch nicht, ob du vom Sport befreit bist.";
            case "AGVO-SPORT" when message.Explanation.StartsWith("Dauerhafte Sportbefreiung ohne Angabe", StringComparison.Ordinal):
                return "In den Schuldaten steht noch nicht, in welchen Halbjahren du vom Sport befreit bist.";
            case "AGVO-LANGUAGE-REVIEW" when !message.SubjectIds.IsEmpty:
                return $"In den Schuldaten steht noch nicht, seit wann du {Names(message.SubjectIds, catalog)} lernst. Für die Kursstufe brauchst du Unterricht spätestens ab Klasse 8.";
            case "AGVO-LANGUAGE-REVIEW":
                return "Es ist noch nicht bestätigt, ob deine Fremdsprache oder Informatik für den Pflichtbereich zählt.";
            default:
                return PlainText(message.Explanation, catalog);
        }
    }

    public static string MissingCourses(int missing) => missing == 1
        ? $"Dir fehlt noch ein Halbjahreskurs bis zur Mindestzahl von {ChoiceWorkflow.MinimumCourses}."
        : $"Dir fehlen noch {missing} Halbjahreskurse bis zur Mindestzahl von {ChoiceWorkflow.MinimumCourses}.";

    /// <summary>The rule finding in the pupil's words; unknown findings keep the rule text (with subject names).</summary>
    public static string Wording(RuleMessage message, OfferCatalog catalog)
    {
        var subjects = Names(message.SubjectIds, catalog);
        switch (message.Rule.Id)
        {
            case "AGVO-REQUIRED" when !message.SubjectIds.IsEmpty:
                return $"Dir fehlt noch {subjects} {Semesters(message.Semesters)}.";
            case "AGVO-LANGUAGE-SCIENCE":
                return "Du brauchst in allen vier Halbjahren eine Fremdsprache, eine Naturwissenschaft (Biologie, Chemie oder Physik) und dazu eine zweite Fremdsprache oder eine zweite Naturwissenschaft.";
            case "PLAN-ORAL" when message.Explanation.Contains("Zwei verschiedene", StringComparison.Ordinal):
                return "Plane zwei verschiedene mündliche Prüfungsfächer.";
            case "PLAN-ORAL" when message.Explanation.Contains("passt nicht", StringComparison.Ordinal):
                return "Deine mündlichen Prüfungsfächer passen nicht mehr zu deinen Leistungsfächern. Wähle sie bitte neu.";
            case "PLAN-ORAL" when message.Explanation.Contains("müssen abgedeckt sein", StringComparison.Ordinal):
                return "Deine mündlichen Prüfungsfächer passen noch nicht: Zusammen mit den Leistungsfächern müssen Deutsch, Mathematik und alle drei Aufgabenfelder abgedeckt sein.";
            case "AGVO-LF":
                return "Wähle genau drei verschiedene Leistungsfächer. Mindestens zwei davon müssen Deutsch, Mathematik, eine geeignete fortgeführte Fremdsprache oder Biologie, Chemie bzw. Physik sein.";
            case "AGVO-COURSES":
                return "Dir fehlen noch Kurse: Du brauchst 12 Halbjahreskurse in deinen Leistungsfächern und mindestens 30 weitere Kurse. Der Seminarkurs zählt dabei nur mit seinen zwei Halbjahren.";
            case "AGVO-EXAM":
                return "Mit deiner aktuellen Wahl ist noch keine passende Kombination für die mündlichen Prüfungen möglich. Zusammen mit den Leistungsfächern müssen Deutsch, Mathematik und alle Aufgabenfelder abgedeckt sein.";
            // The rule text does not name the course; pupils have to know which one to change.
            case "OFFER-SELECTION" when !message.SubjectIds.IsEmpty:
                return message.Explanation.StartsWith("Dieses Angebot", StringComparison.Ordinal) ? $"{subjects} wird so nicht mehr angeboten. Wähle den Kurs ab und bei Bedarf einen anderen."
                    : $"Deine Belegung in {subjects} passt nicht mehr zum Fachangebot. Wähle den Kurs ab und dann neu.";
            case "PREREQUISITE-NO" when !message.SubjectIds.IsEmpty:
                return $"{subjects}: {message.Explanation}";
            case "SUBJECT-DUPLICATE" when !message.SubjectIds.IsEmpty:
                return $"Du hast {subjects} doppelt gewählt. Behalte nur einen der Kurse.";
            case "GSM-RELIGION-EXCLUSIVE":
                return "Du kannst nur eines der Fächer Ethik, Evangelische Religion und Katholische Religion belegen. Entscheide dich für genau eines.";
            case "AGVO-SEMESTERS" when !message.SubjectIds.IsEmpty:
            {
                var rest = message.Explanation.IndexOf(". ", StringComparison.Ordinal) is var dot and > 0 ? message.Explanation[(dot + 2)..] : "";
                return $"Wähle bei {subjects} HJ 1 und 2 bzw. HJ 3 und 4 jeweils zusammen." + (rest.Length > 0 ? " " + rest : "");
            }
            default:
                return PlainText(message.Explanation, catalog);
        }
    }

    /// <summary>The step where the pupil can put it right; null if only the advisers can.</summary>
    public static int? TargetStep(RuleMessage message, CourseChoice choice) => message.Rule.Id switch
    {
        // A course that cannot stay as it is: advanced courses are changed in step 1, all others in step 4.
        "OFFER-SELECTION" or "PREREQUISITE-NO" or "SUBJECT-DUPLICATE" => choice.Selections.Any(s => s.Type == CourseType.Lf && message.SubjectIds.Contains(s.SubjectId)) ? 1 : 4,
        "AGVO-LF" or "PLAN-LF" => 1,
        "PLAN-ORAL" or "AGVO-EXAM" => 2,
        "GSM-RELIGION-EXCLUSIVE" or "AGVO-RELIGION" or "AGVO-LANGUAGE-SCIENCE" or "GSM-RELIGION-CONFESSION" or "AGVO-LANGUAGE-REVIEW" or "AGVO-REQUIRED" => 3,
        "AGVO-COURSES" or "AGVO-SPORT-REPLACEMENT" or "AGVO-SEMESTERS" or "GSM-GK-CONTINUITY" or "GSM-VKM-CONTINUITY" or "PLAN-MIN-COURSES" => 4,
        _ => null
    };

    /// <summary>Rule ids are for the advisers; pupils read subject names.</summary>
    public static string PlainText(string text, OfferCatalog catalog)
    {
        var colon = text.IndexOf(": ", StringComparison.Ordinal);
        if (colon > 0 && colon < 28 && text[..colon].All(c => char.IsUpper(c) || char.IsDigit(c) || c == '-')) text = text[(colon + 2)..];
        foreach (var subject in catalog.Subjects.OrderByDescending(x => x.Id.Length))
            if (text.StartsWith(subject.Id + " ", StringComparison.Ordinal) || text.StartsWith(subject.Id + ":", StringComparison.Ordinal))
            { text = subject.Name + text[subject.Id.Length..]; break; }
        return text;
    }

    private static string Names(ImmutableArray<string> subjectIds, OfferCatalog catalog)
    {
        var names = subjectIds.Select(id => catalog.Subjects.FirstOrDefault(s => s.Id == id)?.Name ?? id).ToArray();
        return names.Length switch { 0 => "", 1 => names[0], _ => string.Join(", ", names[..^1]) + " oder " + names[^1] };
    }

    /// <summary>„in allen vier Halbjahren“, „in HJ 3 und 4“, „in HJ 1–3“ …</summary>
    public static string Semesters(ImmutableArray<int> semesters)
    {
        var s = semesters.Distinct().Order().ToArray();
        if (s.SequenceEqual([1, 2, 3, 4])) return "in allen vier Halbjahren";
        if (s.Length == 0) return "";
        if (s.Length == 1) return $"in HJ {s[0]}";
        if (s.Length >= 3 && s[^1] - s[0] == s.Length - 1) return $"in HJ {s[0]}–{s[^1]}";
        return "in HJ " + string.Join(", ", s[..^1]) + " und " + s[^1];
    }
}
