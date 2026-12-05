using System.Text;
using System.Text.Json;
using GsmKurswahl.Domain;

namespace GsmKurswahl.Storage.Tests;

// Profile validation without certificate or SID requirement.
public sealed class ProfileReaderTests
{
    private static StudentProfile Profile => new(SchemaVersions.Profile, 3, "demo-001", "", 2029,
        DateTimeOffset.Parse("2026-01-01T12:00:00Z"), PriorEducation.Unknown with
        { InformaticsImp = Knowledge.Yes, ContinuousBilingual = Knowledge.Yes, ItalianProfile = Knowledge.Yes });

    private static ProfileContext Check(StudentProfile profile)
    {
        // The writer only emits the current version; other versions are produced textually for reader tests.
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(profile with { SchemaVersion = SchemaVersions.Profile }, JsonDocuments.Options)
            .Replace($"\"schemaVersion\": {SchemaVersions.Profile}", $"\"schemaVersion\": {profile.SchemaVersion}"));
        return new ProfileReader().Verify(bytes, "demo-001", 2029);
    }

    [Fact] public void ProfileBytesGrantOnlyVerifiedPrerequisites()
    {
        var result = Check(Profile);
        Assert.Equal(ProfileStatus.Verified, result.Status);
        Assert.Equal(3, result.Revision);
        Assert.Equal(Knowledge.Yes, result.Prerequisites.InformaticsImp);
        Assert.Equal(Knowledge.Unknown, result.Prerequisites.InformaticsBridge);
    }
    [Fact] public void DuplicateJsonFieldsAreRejected()
    {
        var json = Encoding.UTF8.GetBytes("{\"schemaVersion\":1,\"schemaVersion\":1}");
        AssertInvalid(new ProfileReader().Verify(json, "demo-001", 2029));
    }
    [Theory] [InlineData("student")] [InlineData("year")]
    [InlineData("schema")] [InlineData("revision")] [InlineData("future")] [InlineData("semesters")]
    public void InapplicableProfileIsRejected(string change)
    {
        var profile = change switch
        {
            "student" => Profile with { StudentId = "demo-002" },
            "year" => Profile with { GraduationYear = 2030 },
            "schema" => Profile with { SchemaVersion = 99 },
            "revision" => Profile with { ProfileRevision = 0 },
            "future" => Profile with { IssuedAt = DateTimeOffset.UtcNow.AddDays(1) },
            _ => Profile with { Prerequisites = Profile.Prerequisites with { SportExemptSemesters = [5] } }
        };
        AssertInvalid(Check(profile));
    }
    [Fact] public void MalformedFilesReturnInvalidWithoutThrowing() => AssertInvalid(
        new ProfileReader().Verify([1, 2], "demo-001", 2029));
    [Fact] public void MissingFilesDoNotCreateAnything()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Assert.Equal(ProfileStatus.Missing, new ProfileReader().Read(path, "demo-001", 2029).Status);
        Assert.False(Directory.Exists(path));
    }

    [Fact]
    public void ModerateClockDriftAndUuidStudentIdAreAccepted()
    {
        var uuid = "00000000-0000-0000-0000-000000000099";
        var profile = Profile with { StudentId = uuid, IssuedAt = DateTimeOffset.UtcNow.AddMinutes(30) };
        var result = new ProfileReader().Verify(JsonSerializer.SerializeToUtf8Bytes(profile, DocumentJson.Options), uuid, 2029);
        Assert.Equal(ProfileStatus.Verified, result.Status);
    }

    private static void AssertInvalid(ProfileContext result)
    {
        Assert.Equal(ProfileStatus.ProfileInvalid, result.Status);
        Assert.Equal(PriorEducation.Unknown, result.Prerequisites);
    }
}
