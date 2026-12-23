using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using GsmKurswahl.Domain;
using GsmKurswahl.Rules;

namespace GsmKurswahl.Application;

/// <summary>A yellow hint as shown to the teacher. Missing master data has to be entered, not settled.</summary>
public sealed record OpenHint(string Text, bool NeedsInformation);

/// <summary>
/// Settling yellow hints (Nutzerauftrag 23.12.2026). This is no rule: the check itself stays unchanged, a settled hint
/// only no longer counts as open. Violations can never be settled, and unknown stays unknown: a hint that exists only
/// because a statement is missing disappears by entering it. A settlement holds for exactly one state of choice and
/// prior education; any change opens the hint again.
/// </summary>
public static class HintClearing
{
    public sealed record Judgement(ValidationResult Validation, ImmutableArray<HintClearance> Cleared, ImmutableArray<OpenHint> Open);

    public static ILookup<string, HintClearance> ByPerson(IEnumerable<HintClearance> entries) => entries.ToLookup(e => e.StudentId, StringComparer.Ordinal);

    public static Judgement Apply(ValidationResult validation, CourseChoice choice, StudentRecord record, OfferCatalog catalog, IEnumerable<HintClearance> entriesOfPerson)
    {
        var last = new Dictionary<string, HintClearance>(StringComparer.Ordinal);
        foreach (var entry in entriesOfPerson) last[entry.Basis] = entry;
        var cleared = ImmutableArray.CreateBuilder<HintClearance>(); var open = ImmutableArray.CreateBuilder<OpenHint>();
        var remaining = ImmutableArray.CreateBuilder<RuleMessage>();
        var bases = Bases(validation, choice, record, catalog);
        foreach (var message in validation.Messages)
        {
            if (message.Rule.Severity != ReviewStatus.Invalid)
            {
                var missing = NeedsInformation(message, choice, record.Student.Prerequisites);
                if (!missing && last.TryGetValue(bases[message], out var entry) && entry.Cleared) { cleared.Add(entry); continue; }
                if (!open.Any(o => o.Text == message.Explanation)) open.Add(new(message.Explanation, missing));
            }
            remaining.Add(message);
        }
        var status = remaining.Any(m => m.Rule.Severity == ReviewStatus.Invalid) ? ReviewStatus.Invalid : remaining.Count > 0 ? ReviewStatus.NeedsReview : ReviewStatus.Valid;
        return new(new(status, remaining.ToImmutable()), cleared.ToImmutable(), open.ToImmutable());
    }

    /// <summary>New entries that settle every open hint with this text.</summary>
    public static ImmutableArray<HintClearance> Settle(ValidationResult validation, CourseChoice choice, StudentRecord record, OfferCatalog catalog, string text, string reason, string actor)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("Bitte kurz eintragen, was geklärt wurde.");
        var messages = validation.Messages.Where(m => m.Rule.Severity != ReviewStatus.Invalid && m.Explanation == text).ToArray();
        if (messages.Length == 0) throw new InvalidOperationException("Dieser Hinweis besteht nicht mehr; Ansicht erneuern.");
        if (messages.Any(m => NeedsInformation(m, choice, record.Student.Prerequisites)))
            throw new InvalidOperationException("Hier fehlt eine Angabe. Bitte bei der Person eintragen, dann verschwindet der Hinweis.");
        var bases = Bases(validation, choice, record, catalog); var now = DateTimeOffset.UtcNow;
        return [.. messages.Select(m => new HintClearance(1, Guid.NewGuid(), choice.StudentId, bases[m], m.Rule.Id, m.Explanation, true, reason.Trim(), actor, now))];
    }

    /// <summary>True if the hint only says that a statement about the person is missing.</summary>
    public static bool NeedsInformation(RuleMessage message, CourseChoice choice, PriorEducation prior) => message.Rule.Id switch
    {
        "PROFILE-TRUST" or "AGVO-LANGUAGE-REVIEW" => true,
        "PREREQUISITE-UNKNOWN" => !message.SubjectIds.Contains("SP") || SportUnknown(choice, prior),
        "AGVO-SPORT" => SportUnknown(choice, prior),
        "AGVO-RELIGION" => prior.ReligionEthicsGrade10 is not ("ER" or "KR" or "ETH"),
        _ => false
    };
    private static bool SportUnknown(CourseChoice choice, PriorEducation prior) => prior.SportExemptSemesters is null
        || prior.PermanentSportExemption == Knowledge.Unknown && choice.Selections.Any(s => s.SubjectId == "SP" && s.Type == CourseType.Lf);

    // Everything the check looks at, written out field by field: a new field elsewhere must not silently open or keep hints.
    private static Dictionary<RuleMessage, string> Bases(ValidationResult validation, CourseChoice choice, StudentRecord record, OfferCatalog catalog)
    {
        var p = record.Student.Prerequisites;
        static string List(IEnumerable<int>? values) => values is null ? "?" : string.Join(",", values.Order());
        var context = string.Join("|",
            string.Join(";", choice.Selections.OrderBy(s => s.OfferId, StringComparer.Ordinal).Select(s => s.OfferId + ":" + List(s.Semesters))),
            string.Join(",", choice.PlannedOralSubjects.Order(StringComparer.Ordinal)),
            string.Join(",", ChoiceValidator.Summarize(choice, catalog).Select(s => s.WeeklyHours)),
            p.ItalianProfile, p.InformaticsBridge, p.InformaticsImp, p.ContinuousBilingual, p.ReligionEthicsGrade10 ?? "?",
            List(p.SportExemptSemesters), string.Join(",", p.ContinuedLanguages.Order(StringComparer.Ordinal)),
            p.ReligionEthicsPermission, p.ReligionEthicsExamPermission, p.PermanentSportExemption);
        var result = new Dictionary<RuleMessage, string>(ReferenceEqualityComparer.Instance);
        foreach (var rule in validation.Messages.Where(m => m.Rule.Severity != ReviewStatus.Invalid).GroupBy(m => m.Rule.Id))
        {
            var position = 0; // one rule may report several hints for the same choice; their order is fixed
            foreach (var message in rule)
                result[message] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{message.Rule.Id}|{message.Rule.Version}|{position++}|{context}")));
        }
        return result;
    }
}
