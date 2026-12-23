using System.Collections.Immutable;
using GsmKurswahl.Domain;

namespace GsmKurswahl.AdministrationStorage;

// Settled hints (schema 2), append-only like everything else in the protected stock.
public sealed partial class SqliteAdministrationStore
{
    private const string ClearanceTable = "hint_clearances";
    private const string Schema2 = """
        CREATE TABLE hint_clearances (seq INTEGER PRIMARY KEY, student TEXT NOT NULL, body TEXT NOT NULL);
        CREATE INDEX hint_clearances_student ON hint_clearances(student);
        """;

    public ImmutableArray<HintClearance> HintClearances()
    {
        if (schema < 2) return [];
        var rows = Read<HintClearance>("SELECT body FROM hint_clearances ORDER BY seq");
        if (rows.Any(r => r.SchemaVersion != 1)) throw new InvalidDataException("Unbekannte Version einer Klärung.");
        return rows;
    }

    public void AppendHintClearances(IReadOnlyCollection<HintClearance> entries, Guid expectedActive, int expectedStudentVersion)
    {
        if (entries.Count == 0 || entries.Select(e => e.StudentId).Distinct(StringComparer.Ordinal).Count() != 1
            || entries.Any(e => e.SchemaVersion != 1 || e.Id == Guid.Empty || string.IsNullOrWhiteSpace(e.StudentId) || string.IsNullOrWhiteSpace(e.Basis)
                || string.IsNullOrWhiteSpace(e.RuleId) || string.IsNullOrWhiteSpace(e.Actor) || string.IsNullOrWhiteSpace(e.Reason)))
            throw new ArgumentException("Ungültige Klärung.");
        var student = entries.First().StudentId;
        var upgrade = schema < 2;
        using (var tx = db.BeginTransaction())
        {
            if (History(student).LastOrDefault()?.Id != expectedActive) throw new InvalidOperationException("Wahl wurde inzwischen geändert; Ansicht erneuern.");
            if (Convert.ToInt32(Scalar("SELECT MAX(version) FROM students WHERE id=$p0", student) is long version ? version : 0) != expectedStudentVersion)
                throw new InvalidOperationException("Stammdaten wurden inzwischen geändert; Ansicht erneuern.");
            // Explicit upgrade 1 -> 2 with the first settled hint: adds one table, touches no existing row, all or nothing.
            if (upgrade) Execute(Schema2 + "PRAGMA user_version=2;");
            foreach (var entry in entries) Execute("INSERT INTO hint_clearances(student,body) VALUES($p0,$p1)", entry.StudentId, Json(entry));
            tx.Commit();
        }
        if (!upgrade) return;
        schema = 2;
        CreateAppendOnlyTriggers();
    }
}
