using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using GsmKurswahl.AdministrationStorage;
using GsmKurswahl.Application;
using GsmKurswahl.Domain;
using Microsoft.Data.Sqlite;

namespace GsmKurswahl.Storage.Tests;

// Nutzerauftrag 23.12.2026: settle yellow hints with a reason. The frozen database was written by version 1.0.33 before the
// table existed (never change it); demo-001 is exempt from sports in HJ 3+4 and has enough replacement courses.
public sealed class HintClearingTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "gsm-hints-" + Guid.NewGuid());
    private readonly string path;
    private readonly OfferCatalog catalog;
    public HintClearingTests()
    {
        Directory.CreateDirectory(root); path = Path.Combine(root, "verwaltung.db");
        File.Copy(Frozen(), path);
        catalog = JsonDocuments.ReadCatalog(File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(Frozen())!, "..", "..", "..", "..", "samples", "fachangebot-demo.json")));
    }
    public void Dispose() { SqliteConnection.ClearAllPools(); Directory.Delete(root, true); }
    private static string Frozen([CallerFilePath] string source = "") => Path.Combine(Path.GetDirectoryName(source)!, "Compatibility", "legacy", "administration-v1.sqlite");
    private long Version()
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()); connection.Open();
        using var command = connection.CreateCommand(); command.CommandText = "PRAGMA user_version"; return (long)command.ExecuteScalar()!;
    }
    private TeacherSession Session(SqliteAdministrationStore store) => new(store, catalog, "demo-beratung");
    private static TeacherState One(TeacherSession session) => session.Overview().Single(s => s.Record.Student.ExternalStudentId == "demo-001");
    private static string Hint(TeacherState state) => Assert.Single(ChoiceOverview.Hints(state.Validation));

    [Fact]
    public void DatabaseInFormat1StaysUntouchedUntilTheFirstHintIsSettled()
    {
        var before = SHA256.HashData(File.ReadAllBytes(path));
        using (var store = new SqliteAdministrationStore(path))
        {
            Assert.Equal(2, store.Students().Length); Assert.Empty(store.HintClearances());
            Assert.Equal(ReviewStatus.NeedsReview, One(Session(store)).Validation!.Status);
        }
        Assert.Equal(before, SHA256.HashData(File.ReadAllBytes(path))); Assert.Equal(1, Version());

        ChoiceRevision revision;
        using (var store = new SqliteAdministrationStore(path))
        {
            var session = Session(store); var state = One(session); revision = state.Active!;
            session.SettleHint(state, Hint(state), "Umfang mit Schulleitung geklärt");
            Assert.Equal("Demo Nachwahl", store.Reselection("demo-002").Note);
        }
        Assert.Equal(2, Version());
        using (var store = new SqliteAdministrationStore(path))
        {
            var state = One(Session(store));
            Assert.Equal(revision.Id, state.Active!.Id); Assert.Single(store.History("demo-001"));
            Assert.Equal(ReviewStatus.Valid, state.Validation!.Status);
            var cleared = Assert.Single(state.ClearedHints);
            Assert.Equal(("AGVO-SPORT", "Umfang mit Schulleitung geklärt", "demo-beratung"), (cleared.RuleId, cleared.Reason, cleared.Actor));
        }
        using var raw = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()); raw.Open();
        foreach (var sql in new[] { "DELETE FROM hint_clearances", "UPDATE hint_clearances SET body='{}'" })
        { using var command = raw.CreateCommand(); command.CommandText = sql; Assert.Throws<SqliteException>(() => command.ExecuteNonQuery()); }
    }

    [Fact]
    public void ClearanceEndsWithAnyChangeOfChoiceOrPriorEducationAndReturnsWithTheSameState()
    {
        using var store = new SqliteAdministrationStore(path); var session = Session(store);
        var state = One(session); session.SettleHint(state, Hint(state), "Besprochen");
        var original = One(session).Active!;
        // An unrelated course already counts as a change: the clearance was given for exactly the state that was discussed.
        var changed = original.Snapshot with { Selections = [.. original.Snapshot.Selections.Select(s => s.OfferId == "BK-BF" ? s with { OfferId = "MU-BF", SubjectId = "MU" } : s)] };
        var next = session.Save(changed, original.Id, RevisionSource.TeacherEdit, "Demo Tausch");
        Assert.Equal(ReviewStatus.NeedsReview, One(session).Validation!.Status); Assert.Empty(One(session).ClearedHints);
        session.Save(original.Snapshot, next.Id, RevisionSource.TeacherEdit, "Demo zurück");
        Assert.Equal(ReviewStatus.Valid, One(session).Validation!.Status);

        var record = One(session).Record;
        store.SaveStudent(record with { Version = 2, Student = record.Student with { Prerequisites = record.Student.Prerequisites with { SportExemptSemesters = [1, 2, 3, 4] } } }, 1);
        Assert.Empty(One(session).ClearedHints);
    }

    [Fact]
    public void ReopenedHintCountsAgainAndKeepsItsHistory()
    {
        using var store = new SqliteAdministrationStore(path); var session = Session(store);
        var state = One(session); session.SettleHint(state, Hint(state), "Besprochen");
        Assert.Equal(0, session.Overview().Count(s => s.Validation?.Status == ReviewStatus.NeedsReview));
        Assert.Single(ChoiceOverview.Apply(session.Overview(), new(State: ChoiceStateFilter.HintsCleared)));
        state = One(session); session.ReopenHint(state, state.ClearedHints[0]);
        Assert.Equal(ReviewStatus.NeedsReview, One(session).Validation!.Status);
        Assert.Equal([true, false], store.HintClearances().Select(h => h.Cleared));
        Assert.Equal("Besprochen", store.HintClearances()[0].Reason);
    }

    [Fact]
    public void ViolationsMissingInformationAndEmptyReasonsCannotBeSettled()
    {
        using var store = new SqliteAdministrationStore(path); var session = Session(store);
        var state = One(session);
        Assert.Throws<ArgumentException>(() => session.SettleHint(state, Hint(state), "  "));
        Assert.Throws<InvalidOperationException>(() => session.SettleHint(state, "anderer Text", "Besprochen"));
        // The same choice for a person without any statement about the prior education: unknown stays unknown.
        var unknown = session.Overview().Single(s => s.Record.Student.ExternalStudentId == "demo-002");
        session.Save(state.Active!.Snapshot with { DocumentId = Guid.NewGuid(), StudentId = "demo-002" }, null, RevisionSource.TeacherEdit, "Demo");
        unknown = session.Overview().Single(s => s.Record.Student.ExternalStudentId == "demo-002");
        var open = session.Judge(unknown.Active!.Snapshot, unknown.Record).Open;
        Assert.NotEmpty(open); Assert.All(open.Where(h => h.Text.Contains("unbekannt") || h.Text.Contains("bestätigt")), h => Assert.True(h.NeedsInformation));
        foreach (var hint in open.Where(h => h.NeedsInformation))
            Assert.Contains("fehlt eine Angabe", Assert.Throws<InvalidOperationException>(() => session.SettleHint(unknown, hint.Text, "Besprochen")).Message);
        foreach (var violation in ChoiceOverview.Violations(unknown.Validation))
            Assert.Throws<InvalidOperationException>(() => session.SettleHint(unknown, violation, "Besprochen"));
        Assert.Empty(store.HintClearances());
    }

    [Fact]
    public void OutdatedViewCannotSettleAndDeletedPersonLeavesNoClearance()
    {
        using var store = new SqliteAdministrationStore(path); var session = Session(store);
        var outdated = One(session); var hint = Hint(outdated);
        session.Save(outdated.Active!.Snapshot, outdated.Active.Id, RevisionSource.TeacherEdit, "Demo neu gespeichert");
        Assert.Throws<InvalidOperationException>(() => session.SettleHint(outdated, hint, "Besprochen"));
        var state = One(session); session.SettleHint(state, hint, "Besprochen");
        store.DeleteStudent("demo-001", state.Record.Student.Id, "demo-beratung", "Schulwechsel");
        Assert.Empty(store.HintClearances());
    }

    [Fact]
    public void ReligionChangeWithoutOralExamCanBeSettledWithoutAFalseStatement()
    {
        using var store = new SqliteAdministrationStore(path); var session = Session(store);
        var record = One(session).Record;
        store.SaveStudent(record with { Version = 2, Student = record.Student with { Prerequisites = record.Student.Prerequisites with { ReligionEthicsGrade10 = "KR", ReligionEthicsPermission = Knowledge.Yes, SportExemptSemesters = [] } } }, 1);
        var state = One(session);
        var hint = Assert.Single(session.Judge(state.Active!.Snapshot, state.Record).Open, h => h.Text.Contains("Abmeldung vom Religionsunterricht"));
        Assert.False(hint.NeedsInformation);
        session.SettleHint(state, hint.Text, "Abmeldung liegt vor, keine mündliche Prüfung in Ethik");
        Assert.DoesNotContain(session.Judge(state.Active.Snapshot, state.Record).Open, h => h.Text == hint.Text);
    }
}
