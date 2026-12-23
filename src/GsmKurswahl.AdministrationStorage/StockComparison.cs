using System.Security.Cryptography;
using System.Text;
using GsmKurswahl.Domain;

namespace GsmKurswahl.AdministrationStorage;

/// <summary>What one stock contains and another does not. Zero everywhere: nothing would be lost by keeping only the other.</summary>
public sealed record StockGap(int Choices, int MasterData, int Other, DateTimeOffset? LatestChoice)
{
    public bool IsEmpty => Choices + MasterData + Other == 0;
}

// Every row is append-only, so an older state of the same stock is always a subset of the newer one.
public sealed partial class SqliteAdministrationStore
{
    /// <summary>Rows of this stock that are missing in the other one. Persons deliberately deleted there do not count.</summary>
    public StockGap MissingIn(SqliteAdministrationStore other)
    {
        var deleted = other.Deletions().Select(d => d.InternalStudentId).ToHashSet();
        var forgotten = Students().Where(s => deleted.Contains(s.Student.Id)).Select(s => s.Student.ExternalStudentId).ToHashSet(StringComparer.Ordinal);
        int Missing(string table, string person, string content)
        {
            if (!ExistingTables.Contains(table)) return 0;
            static HashSet<string> Rows(SqliteAdministrationStore store, string sql, IReadOnlySet<string> without)
            {
                using var command = store.Command(sql); using var reader = command.ExecuteReader();
                var rows = new HashSet<string>(StringComparer.Ordinal);
                while (reader.Read())
                    if (!without.Contains(reader.GetString(0))) rows.Add(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(reader.GetString(1)))));
                return rows;
            }
            var sql = $"SELECT {person}, {content} FROM {table}";
            var mine = Rows(this, sql, forgotten);
            if (other.ExistingTables.Contains(table)) mine.ExceptWith(Rows(other, sql, new HashSet<string>()));
            return mine.Count;
        }
        var known = other.Students().SelectMany(s => other.History(s.Student.ExternalStudentId)).Select(r => r.Id).ToHashSet();
        var choices = Students().Where(s => !forgotten.Contains(s.Student.ExternalStudentId)).SelectMany(s => History(s.Student.ExternalStudentId)).Where(r => !known.Contains(r.Id)).ToArray();
        // Planning snapshots are rewritten when a person is deleted, so only their ID counts.
        return new(choices.Length, Missing("students", "id", "body"),
            Missing("reselections", "student", "body") + Missing(ClearanceTable, "student", "body") + Missing("planning_decisions", "''", "body")
                + Missing("planning_snapshots", "''", "id") + Missing("collected_files", "student", "body"),
            choices.Length == 0 ? null : choices.Max(c => c.ChangedAt));
    }
}
