using System.Collections.Immutable;

namespace GsmKurswahl.Domain;

// Independent, versioned protected administrative records; never included in pupil choices.
// WindowsUsername is the school account (folder suggestion and profile); HomeDirectory the confirmed personal folder.
public sealed record StudentRecord(int SchemaVersion, AdministrativeStudent Student, string WindowsUsername,
    string HomeDirectory, bool MappingConfirmed, int Version, string Actor,
    DateTimeOffset ChangedAt, ImportOrigin? Origin);
public static class Departures
{
    /// <summary>
    /// Confirmed leaver: the stored choice stays, but nobody waits for this person any more – no files, no reminder, no
    /// reselection, no course list. Not a property of the stored record, so the file format stays as it is.
    /// </summary>
    public static bool HasLeft(this StudentRecord record) => record.Student.Departure == DepartureStatus.ConfirmedDeparture;
}
public sealed record TeacherState(StudentRecord Record, ChoiceRevision? Active, ValidationResult? Validation,
    bool RequiresReselection, DateTimeOffset? ReselectionDeadline, string Note)
{
    public bool HasLeft => Record.HasLeft();
    // Hints the counselling team has settled for exactly this choice and prior education; no longer part of Validation.
    public ImmutableArray<HintClearance> ClearedHints { get; init; } = [];
}
// Append-only: a yellow hint was settled with a reason (Cleared) or opened again. Basis fingerprints the choice, the prior
// education and the rule it was given for; as soon as one of them changes, the clearance no longer applies.
public sealed record HintClearance(int SchemaVersion, Guid Id, string StudentId, string Basis, string RuleId, string Message,
    bool Cleared, string Reason, string Actor, DateTimeOffset At);
public sealed record DistributionEntry(Guid Id, string StudentId, int ProfileRevision, DateTimeOffset At,
    string Status, string Detail);
// The exact bytes written to the pupil folder; a redistribution compares against them.
public sealed record IssuedProfile(StudentProfile Profile, byte[] ProfileBytes);
// Byte-exact archive of pupil files before they are removed from a pupil folder.
public sealed record CollectedFile(int SchemaVersion, Guid Id, string StudentId, DateTimeOffset At, string Actor,
    string FileName, string Sha256, byte[] Content);
public sealed record DeliveredFile(string Path, string Sha256);
// Files the teacher app itself copied into a pupil folder; only unchanged copies are removed again.
public sealed record ProgramDelivery(int SchemaVersion, Guid Id, string StudentId, DateTimeOffset At, string Directory,
    ImmutableArray<DeliveredFile> Files);
// Deletion log without name or school ID; only the internal key, so a deletion stays traceable but not personal.
public sealed record StudentDeletion(int SchemaVersion, Guid Id, Guid InternalStudentId, DateTimeOffset At, string Actor,
    string Reason, int RemovedRows, int UpdatedPlanningSnapshots);
public interface IHintClearanceStore
{
    /// <summary>All entries in the order they were written; the last one per person and basis counts.</summary>
    ImmutableArray<HintClearance> HintClearances();
    /// <summary>Fails if the active choice or the master data changed since the page was shown.</summary>
    void AppendHintClearances(IReadOnlyCollection<HintClearance> entries, Guid expectedActive, int expectedStudentVersion);
}
public interface IAdministrationStore : IDisposable
{
    ImmutableArray<StudentRecord> Students();
    ImmutableArray<StudentRecord> StudentHistory(string studentId);
    void SaveStudent(StudentRecord record, int? expectedVersion);
    ImmutableArray<ChoiceRevision> History(string studentId);
    void Append(ChoiceRevision revision, Guid? expectedActive);
    void SetReselection(string studentId, bool required, DateTimeOffset? deadline, string note);
    (bool Required, DateTimeOffset? Deadline, string Note) Reselection(string studentId);
    IssuedProfile? LatestProfile(string studentId);
    void SaveProfile(IssuedProfile profile);
    void LogDistribution(DistributionEntry entry);
    ImmutableArray<DistributionEntry> DistributionLog();
}

// Layout below the pupil's home folder, shared by distribution (teacher) and the delivered pupil program:
// Kurswahl/<launcher>, Kurswahl/Programm/..., Kurswahl/Daten/{profil,fachangebot,aktuell}.json.
// Pure path composition; no file system access in Domain.
public static class StudentFolderLayout
{
    public const string RootFolder = "Kurswahl";
    public const string DataFolder = "Daten";
    public const string ProgramFolder = "Programm";
    public const string LauncherFile = "Kurswahl starten oder weiterführen.bat";
    public const string LauncherContent = "@echo off\r\nrem GSM-Kurswahl: startet das Schuelerprogramm mit dem persoenlichen Wahlordner.\r\n"
        + "start \"\" \"%~dp0" + ProgramFolder + "\\GsmKurswahl.StudentApp.exe\" --wahlordner \"%~dp0" + DataFolder + "\"\r\n";
    public static string Root(string home) => Path.Combine(home, RootFolder);
    public static string Data(string home) => Path.Combine(home, RootFolder, DataFolder);
    public static string Program(string home) => Path.Combine(home, RootFolder, ProgramFolder);
    public static string Launcher(string home) => Path.Combine(home, RootFolder, LauncherFile);
}
