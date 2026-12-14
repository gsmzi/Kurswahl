using GsmKurswahl.Domain;

namespace GsmKurswahl.Application;

public static class StudentImportService
{
    private static readonly string[] AsvGsmFields =
        ["studentId", "lastName", "firstName", "class", "year", "italian", "bridge", "imp", "bilingual", "religion", "languages"];

    private static IReadOnlySet<string>? EffectiveMappedFields(StudentRecord candidate, IReadOnlySet<string>? mappedFields) =>
        mappedFields ?? (candidate.Origin?.MappingVersion.StartsWith("asv-gsm-kurswahl-", StringComparison.Ordinal) == true
            ? AsvGsmFields.ToHashSet(StringComparer.Ordinal)
            : null);

    private static StudentRecord KeepResolvedDirectory(StudentRecord current, StudentRecord candidate)
    {
        var relative = candidate.HomeDirectory.Replace('\\', '/');
        if (Path.IsPathFullyQualified(current.HomeDirectory) && !Path.IsPathRooted(candidate.HomeDirectory)
            && ((relative.Length == 0 || (!relative.Split('/').Any(p => p is ".." or "." or "")
                    && current.HomeDirectory.Replace('\\', '/').EndsWith("/" + relative, StringComparison.OrdinalIgnoreCase)))
                || (current.MappingConfirmed && string.Equals(current.Student.ClassName, candidate.Student.ClassName, StringComparison.OrdinalIgnoreCase))))
            return candidate with { HomeDirectory = current.HomeDirectory };
        return candidate;
    }

    public static StudentRecord MergeForReimport(StudentRecord current, StudentRecord candidate, IReadOnlySet<string>? mappedFields = null)
    {
        var merged = MergeMappedFields(current, candidate, mappedFields);
        // Auslandsschüler: the export carries only the name; unknown import values never erase class-10 data
        // entered by hand or taken over from the previous year (known import values still update them).
        if (!AbroadStudents.IsAbroad(merged.Student.ClassName)) return merged;
        return merged with
        {
            Student = merged.Student with { Prerequisites = AbroadStudents.FillUnknown(merged.Student.Prerequisites, current.Student.Prerequisites) }
        };
    }

    private static StudentRecord MergeMappedFields(StudentRecord current, StudentRecord candidate, IReadOnlySet<string>? mappedFields)
    {
        var fields = EffectiveMappedFields(candidate, mappedFields);
        candidate = KeepResolvedDirectory(current, candidate);
        if (fields is null) return candidate;

        var incomingPrior = candidate.Student.Prerequisites;
        var currentPrior = current.Student.Prerequisites;
        var mergedPrior = new PriorEducation(
            fields.Contains("italian") ? incomingPrior.ItalianProfile : currentPrior.ItalianProfile,
            fields.Contains("bridge") ? incomingPrior.InformaticsBridge : currentPrior.InformaticsBridge,
            fields.Contains("imp") ? incomingPrior.InformaticsImp : currentPrior.InformaticsImp,
            fields.Contains("bilingual") ? incomingPrior.ContinuousBilingual : currentPrior.ContinuousBilingual,
            fields.Contains("religion") ? incomingPrior.ReligionEthicsGrade10 : currentPrior.ReligionEthicsGrade10,
            fields.Contains("sport") ? incomingPrior.SportExemptSemesters : currentPrior.SportExemptSemesters)
        {
            ContinuedLanguages = fields.Contains("languages") ? incomingPrior.ContinuedLanguages : currentPrior.ContinuedLanguages,
            ReligionEthicsPermission = fields.Contains("religionPermission") ? incomingPrior.ReligionEthicsPermission : currentPrior.ReligionEthicsPermission,
            ReligionEthicsExamPermission = fields.Contains("religionExamPermission") ? incomingPrior.ReligionEthicsExamPermission : currentPrior.ReligionEthicsExamPermission,
            PermanentSportExemption = fields.Contains("permanentSport") ? incomingPrior.PermanentSportExemption : currentPrior.PermanentSportExemption
        };
        var mergedStudent = candidate.Student with
        {
            Departure = fields.Contains("departure") ? candidate.Student.Departure : current.Student.Departure,
            Prerequisites = mergedPrior
        };
        return candidate with
        {
            Student = mergedStudent,
            WindowsUsername = fields.Contains("username") ? candidate.WindowsUsername : current.WindowsUsername
        };
    }

    public static string Differences(StudentRecord current, StudentRecord candidate, IReadOnlySet<string>? mappedFields = null) =>
        Compare(current, MergeForReimport(current, candidate, mappedFields));

    private static string Compare(StudentRecord current, StudentRecord candidate)
    {
        var differences = new List<string>();
        if (current.Student.DisplayName != candidate.Student.DisplayName
            || current.Student.FirstName != candidate.Student.FirstName
            || current.Student.LastName != candidate.Student.LastName) differences.Add("Name");
        if (current.Student.ClassName != candidate.Student.ClassName) differences.Add("Klasse");
        if (current.Student.GraduationYear != candidate.Student.GraduationYear) differences.Add("Jahrgang");
        if (current.Student.Departure != candidate.Student.Departure) differences.Add("Abgängerstatus");
        if (current.WindowsUsername != candidate.WindowsUsername) differences.Add("Konto");
        if (current.HomeDirectory != candidate.HomeDirectory) differences.Add("Ordner");
        if (System.Text.Json.JsonSerializer.Serialize(current.Student.Prerequisites, DocumentJson.Options) != System.Text.Json.JsonSerializer.Serialize(candidate.Student.Prerequisites, DocumentJson.Options)) differences.Add("Voraussetzungen");
        return string.Join(", ", differences);
    }
    public static bool HasManualCorrections(IAdministrationStore store, StudentRecord current)
    {
        if (current.Origin is null) return true;
        var history = store.StudentHistory(current.Student.ExternalStudentId);
        var imported = history.FirstOrDefault(h => h.Origin == current.Origin);
        // Raw comparison: a hand-entered value counts as correction even where an abroad record keeps it on reimport.
        return imported is not null && Compare(current, MergeMappedFields(current, imported, null)).Length > 0;
    }
    public static bool Confirm(IAdministrationStore store, StudentRecord candidate, int? expectedVersion, bool confirmed, IReadOnlySet<string>? mappedFields = null)
    {
        if (!confirmed) throw new InvalidOperationException("Stammdatenimport benötigt bestätigte Vorschau.");
        var incomingOrigin = candidate.Origin ?? throw new ArgumentException("Importherkunft fehlt.");
        var current = store.Students().SingleOrDefault(s => s.Student.ExternalStudentId == candidate.Student.ExternalStudentId);
        if (current is not null) candidate = MergeForReimport(current, candidate, mappedFields);
        if (current?.Version != expectedVersion) throw new InvalidOperationException("Stammdaten inzwischen geändert; Vorschau erneuern.");
        if (current?.Origin is { } origin && origin.ContentHash == incomingOrigin.ContentHash && origin.MappingVersion == incomingOrigin.MappingVersion) return false;
        if (current is not null && Differences(current, candidate, mappedFields).Length == 0) return false;
        store.SaveStudent(candidate with
        {
            Student = candidate.Student with { Id = current?.Student.Id ?? candidate.Student.Id },
            Version = (expectedVersion ?? 0) + 1,
            MappingConfirmed = current?.MappingConfirmed == true && current.WindowsUsername == candidate.WindowsUsername && current.HomeDirectory == candidate.HomeDirectory
        }, expectedVersion);
        return true;
    }
}
