using System.Collections.Immutable;
using GsmKurswahl.Application;
using GsmKurswahl.AdministrationStorage;
using GsmKurswahl.Domain;
using GsmKurswahl.Tests;

namespace GsmKurswahl.Storage.Tests;

/// <summary>Auslandsschüler (Klasse enthält „Ausland“, Nutzerentscheidung 14.12.2026); ausschließlich synthetische Personen.</summary>
public sealed class AbroadStudentTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "gsm-abroad-" + Guid.NewGuid());
    public AbroadStudentTests() => Directory.CreateDirectory(root);
    public void Dispose() { if (Directory.Exists(root)) Directory.Delete(root, true); }

    private static readonly ImportOrigin AsvOrigin = new("asv.xlsx", "hash-1", AsvStudentMapping, DateTimeOffset.UtcNow, "demo-beratung");
    private const string AsvStudentMapping = "asv-gsm-kurswahl-v1:map";

    private static StudentRecord Record(string id, string className, int year, PriorEducation prior, ImportOrigin? origin = null) => new(SchemaVersions.StudentRecord,
        new(Guid.NewGuid(), id, "Demo " + id, className, year, DepartureStatus.Active, prior) { FirstName = "Demo", LastName = id },
        "", className + "/" + id + ".Demo", false, 1, "demo-beratung", DateTimeOffset.UtcNow, origin);

    private static readonly PriorEducation Known = new(Knowledge.No, Knowledge.Yes, Knowledge.Yes, Knowledge.No, "KR", null) { ContinuedLanguages = ["E", "F"] };

    [Theory]
    [InlineData("Ausland", true)]
    [InlineData("10 Ausland", true)]
    [InlineData("AUSLAND-10", true)]
    [InlineData("10a", false)]
    [InlineData("", false)]
    public void ClassContainingAuslandMarksAbroadStudents(string className, bool expected) =>
        Assert.Equal(expected, AbroadStudents.IsAbroad(className));

    [Fact]
    public void ProfileChoiceSetsItalianAndImpConsistently()
    {
        var imp = AbroadStudents.WithProfile(PriorEducation.Unknown, AbroadStudents.Grade10Profile.Imp);
        Assert.Equal((Knowledge.No, Knowledge.Yes), (imp.ItalianProfile, imp.InformaticsImp));
        Assert.Equal(AbroadStudents.Grade10Profile.Imp, AbroadStudents.ProfileOf(imp));
        var other = AbroadStudents.WithProfile(imp, AbroadStudents.Grade10Profile.Other);
        Assert.Equal(AbroadStudents.Grade10Profile.Other, AbroadStudents.ProfileOf(other));
        Assert.Equal(AbroadStudents.Grade10Profile.Unknown, AbroadStudents.ProfileOf(AbroadStudents.WithProfile(other, AbroadStudents.Grade10Profile.Unknown)));
    }

    [Fact]
    public void AsvReimportKeepsHandEnteredClass10DataOfAbroadStudents()
    {
        using var store = SqliteAdministrationStore.CreateNew(Path.Combine(root, "a.db"));
        var imported = Record("demo-101", "10 Ausland", 2029, PriorEducation.Unknown, AsvOrigin);
        Assert.True(StudentImportService.Confirm(store, imported, null, true));
        var current = store.Students().Single();
        AbroadStudents.SavePrerequisites(store, current, Known, "demo-beratung");
        current = store.Students().Single();
        Assert.True(StudentImportService.HasManualCorrections(store, current));

        // A new ASV export again only carries the name: unknown values must not erase the hand-entered data.
        var again = imported with { Origin = AsvOrigin with { ContentHash = "hash-2" } };
        Assert.Equal("", StudentImportService.Differences(current, again));
        Assert.False(StudentImportService.Confirm(store, again, current.Version, true));
        Assert.Equal("KR", store.Students().Single().Student.Prerequisites.ReligionEthicsGrade10);

        // A known value from ASV still updates the record; the other hand-entered values stay.
        var withReligion = again with { Origin = AsvOrigin with { ContentHash = "hash-3" }, Student = again.Student with { Prerequisites = PriorEducation.Unknown with { ReligionEthicsGrade10 = "ER" } } };
        Assert.True(StudentImportService.Confirm(store, withReligion, current.Version, true));
        var after = store.Students().Single().Student.Prerequisites;
        Assert.Equal("ER", after.ReligionEthicsGrade10);
        Assert.Equal(Knowledge.Yes, after.InformaticsImp);
        Assert.Equal(["E", "F"], after.ContinuedLanguages.ToArray());
    }

    // The ASV list has no column for sport: importing it again must not take an entered exemption back.
    [Fact]
    public void AsvReimportKeepsAnEnteredSportExemption()
    {
        using var store = SqliteAdministrationStore.CreateNew(Path.Combine(root, "sport.db"));
        IReadOnlySet<string> columns = new HashSet<string>(["studentId", "lastName", "firstName", "class", "year", "italian", "bridge", "imp", "bilingual", "religion", "languages"]);
        var imported = Record("demo-301", "10a", 2029, Known, AsvOrigin);
        Assert.True(StudentImportService.Confirm(store, imported, null, true, columns));
        var current = store.Students().Single();
        store.SaveStudent(current with { Version = current.Version + 1, Student = current.Student with { Prerequisites = current.Student.Prerequisites with
            { SportExemptSemesters = [3, 4], PermanentSportExemption = Knowledge.No } } }, current.Version);
        current = store.Students().Single();
        var again = imported with { Origin = AsvOrigin with { ContentHash = "hash-2" }, Student = imported.Student with { ClassName = "10b" } };
        Assert.DoesNotContain("Sport", StudentImportService.Differences(current, again, columns));
        Assert.True(StudentImportService.Confirm(store, again, current.Version, true, columns));
        var after = store.Students().Single().Student;
        Assert.Equal("10b", after.ClassName); Assert.Equal([3, 4], after.Prerequisites.SportExemptSemesters!.Value.ToArray()); Assert.Equal(Knowledge.No, after.Prerequisites.PermanentSportExemption);
    }

    [Fact]
    public void AsvReimportWithProfileButWithoutSubjectsKeepsTheRestOfTheHandEntries()
    {
        // As in the real export: class „Auslandsaufenthalt“, profile IMP known, subject list empty.
        using var store = SqliteAdministrationStore.CreateNew(Path.Combine(root, "p.db"));
        var fromAsv = PriorEducation.Unknown with { ItalianProfile = Knowledge.No, InformaticsImp = Knowledge.Yes };
        Assert.True(StudentImportService.Confirm(store, Record("demo-111", "Auslandsaufenthalt", 2029, fromAsv, AsvOrigin), null, true));
        Assert.True(AbroadStudents.IsAbroad(store.Students().Single()));
        AbroadStudents.SavePrerequisites(store, store.Students().Single(), fromAsv with { ReligionEthicsGrade10 = "ETH", ContinuedLanguages = ["E", "L"], InformaticsBridge = Knowledge.No, ContinuousBilingual = Knowledge.No }, "demo-beratung");
        var current = store.Students().Single();
        var again = Record("demo-111", "Auslandsaufenthalt", 2029, fromAsv, AsvOrigin with { ContentHash = "hash-2" });
        Assert.Equal("", StudentImportService.Differences(current, again));
        Assert.False(StudentImportService.Confirm(store, again, current.Version, true));
        var p = store.Students().Single().Student.Prerequisites;
        Assert.Equal(("ETH", Knowledge.No, Knowledge.No, Knowledge.Yes), (p.ReligionEthicsGrade10, p.InformaticsBridge, p.ContinuousBilingual, p.InformaticsImp));
    }

    [Fact]
    public void AsvReimportOfRegularStudentsStillTakesUnknownValues()
    {
        using var store = SqliteAdministrationStore.CreateNew(Path.Combine(root, "r.db"));
        Assert.True(StudentImportService.Confirm(store, Record("demo-102", "10a", 2029, Known, AsvOrigin), null, true));
        var again = Record("demo-102", "10a", 2029, PriorEducation.Unknown, AsvOrigin with { ContentHash = "hash-2" });
        Assert.True(StudentImportService.Confirm(store, again, 1, true));
        Assert.Null(store.Students().Single().Student.Prerequisites.ReligionEthicsGrade10);
    }

    [Fact]
    public void PriorYearTakeoverFillsOnlyUnknownDataAndCarriesTheChoiceAfterConfirmation()
    {
        var catalog2028 = TestData.WorkflowCatalog with { GraduationYear = 2028, Version = "demo-2028-v1" };
        var catalog2029 = TestData.WorkflowCatalog with { Offers = TestData.WorkflowCatalog.Offers.RemoveAll(o => o.Id == "CH-BF") };
        using var previous = SqliteAdministrationStore.CreateNew(Path.Combine(root, "2028.db"));
        using var store = SqliteAdministrationStore.CreateNew(Path.Combine(root, "2029.db"));
        previous.SaveStudent(Record("demo-201", "10b", 2028, Known with { SportExemptSemesters = [] }), null);
        previous.SaveStudent(Record("demo-202", "10c", 2028, Known), null);
        var lastYear = TestData.Choice with
        {
            StudentId = "demo-201", GraduationYear = 2028, OfferVersion = catalog2028.Version,
            Selections = [TestData.Select(catalog2028.Offers.Single(o => o.Id == "D-LF")), TestData.Select(catalog2028.Offers.Single(o => o.Id == "CH-BF"))],
            PlannedOralSubjects = ["G"]
        };
        new TeacherSession(previous, catalog2028, "demo-beratung").Save(lastYear, null, RevisionSource.StudentSubmission, "Vorwahl 2028");

        // demo-201 is abroad and partially known (religion entered by hand); demo-203 is abroad without prior record;
        // demo-202 is a regular pupil with the same ID scheme and must not be touched.
        store.SaveStudent(Record("demo-201", "Ausland", 2029, PriorEducation.Unknown with { ReligionEthicsGrade10 = "ETH" }), null);
        store.SaveStudent(Record("demo-202", "10a", 2029, PriorEducation.Unknown), null);
        store.SaveStudent(Record("demo-203", "Ausland", 2029, PriorEducation.Unknown), null);

        var matches = AbroadStudents.PreviewPriorYear(store, 2029, previous);
        var match = Assert.Single(matches);
        Assert.Equal("demo-201", match.Current.Student.ExternalStudentId);
        Assert.True(match.TakesChoice);
        Assert.DoesNotContain("Religion/Ethik Kl. 10", match.FilledFields);
        Assert.Contains("IMP", match.FilledFields);
        Assert.Empty(store.History("demo-201")); // preview writes nothing

        Assert.Throws<InvalidOperationException>(() => AbroadStudents.ApplyPriorYear(store, catalog2029, matches, "demo-beratung", confirmed: false));
        var result = AbroadStudents.ApplyPriorYear(store, catalog2029, matches, "demo-beratung", confirmed: true);
        Assert.Equal((1, 1), (result.UpdatedRecords, result.CarriedChoices));
        Assert.Contains(result.Notes, n => n.Contains("CH-BF"));

        var updated = store.Students().Single(s => s.Student.ExternalStudentId == "demo-201");
        Assert.Equal("ETH", updated.Student.Prerequisites.ReligionEthicsGrade10); // known value of this year wins
        Assert.Equal(Knowledge.Yes, updated.Student.Prerequisites.InformaticsImp);
        Assert.Equal(["E", "F"], updated.Student.Prerequisites.ContinuedLanguages.ToArray());
        Assert.Equal(2, updated.Version);
        var revision = Assert.Single(store.History("demo-201"));
        Assert.Equal(RevisionSource.TeacherEdit, revision.Source);
        Assert.Equal(2029, revision.Snapshot.GraduationYear);
        Assert.Equal(["D-LF"], revision.Snapshot.Selections.Select(s => s.OfferId));
        Assert.Equal(["G"], revision.Snapshot.PlannedOralSubjects.ToArray());
        Assert.Contains("Abitur 2028", revision.Reason);
        Assert.Equal(PriorEducation.Unknown.ItalianProfile, store.Students().Single(s => s.Student.ExternalStudentId == "demo-202").Student.Prerequisites.ItalianProfile);
        Assert.Single(previous.History("demo-201")); // previous year unchanged

        // Repeating the takeover changes nothing and appends no further revision.
        var repeat = AbroadStudents.PreviewPriorYear(store, 2029, previous);
        Assert.False(Assert.Single(repeat).HasChanges);
        Assert.Equal((0, 0), (AbroadStudents.ApplyPriorYear(store, catalog2029, repeat, "demo-beratung", true) is var r ? (r.UpdatedRecords, r.CarriedChoices) : default));
        Assert.Single(store.History("demo-201"));
    }

    [Fact]
    public void PriorYearTakeoverRejectsStalePreview()
    {
        using var previous = SqliteAdministrationStore.CreateNew(Path.Combine(root, "p.db"));
        using var store = SqliteAdministrationStore.CreateNew(Path.Combine(root, "c.db"));
        previous.SaveStudent(Record("demo-301", "10b", 2028, Known), null);
        store.SaveStudent(Record("demo-301", "Ausland", 2029, PriorEducation.Unknown), null);
        var matches = AbroadStudents.PreviewPriorYear(store, 2029, previous);
        AbroadStudents.SavePrerequisites(store, store.Students().Single(), PriorEducation.Unknown with { ContinuousBilingual = Knowledge.Yes }, "demo-beratung");
        var result = AbroadStudents.ApplyPriorYear(store, TestData.WorkflowCatalog, matches, "demo-beratung", true);
        Assert.Equal(0, result.UpdatedRecords);
        Assert.Contains(result.Notes, n => n.Contains("Vorschau erneuern"));
        Assert.Equal(Knowledge.Unknown, store.Students().Single().Student.Prerequisites.InformaticsImp);
    }

    [Theory]
    [InlineData(OfferStatus.Planned)] // left out in step 1
    [InlineData(OfferStatus.Cancelled)]
    public void CarryOverReportsCoursesThatCannotBeChosenThisYear(OfferStatus status)
    {
        var catalog = TestData.WorkflowCatalog with { Offers = [.. TestData.WorkflowCatalog.Offers.Select(o => o.Id == "CH-BF" ? o with { Status = status } : o)] };
        var previous = TestData.Choice with { Selections = [new("CH-BF", "CH", CourseType.Bf, CourseVariant.Normal, [1, 2, 3, 4]), new("G-BF", "G", CourseType.Bf, CourseVariant.Normal, [1, 2, 3, 4])] };
        var (choice, dropped) = AbroadStudents.CarryOverChoice(previous, catalog, DateTimeOffset.UtcNow);
        Assert.Equal("G-BF", Assert.Single(choice.Selections).OfferId); Assert.Equal(["CH-BF"], dropped.ToArray());
    }

    [Fact]
    public void CarryOverDropsSemestersNoLongerScheduled()
    {
        var catalog = TestData.WorkflowCatalog;
        var geo = catalog.Offers.Single(o => o.Id == "GEO-BF");
        var previous = TestData.Choice with { Selections = [new("GEO-BF", "GEO", CourseType.Bf, CourseVariant.Normal, [1, 2, 3, 4])] };
        var (choice, dropped) = AbroadStudents.CarryOverChoice(previous, catalog, DateTimeOffset.UtcNow);
        Assert.Equal([3, 4], choice.Selections.Single().Semesters.ToArray());
        Assert.Equal(["GEO-BF HJ 1,2"], dropped.ToArray());
        Assert.Equal(geo.SubjectId, choice.Selections.Single().SubjectId);
        Assert.NotEqual(previous.DocumentId, choice.DocumentId);
    }
}
