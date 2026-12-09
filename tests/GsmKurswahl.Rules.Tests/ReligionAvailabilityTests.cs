using GsmKurswahl.Domain;
using GsmKurswahl.Tests;

namespace GsmKurswahl.Rules.Tests;

// GSM-Nutzerfestlegungen 11.11.2026 und 09.12.2026: kein Wechsel ER <-> KR gegenüber Klasse 10;
// nach Ethik in Klasse 10 sind beide Religionsfächer wählbar, Ethik bleibt frei.
public class ReligionAvailabilityTests
{
    [Theory]
    [InlineData("ER", "ER", true)]
    [InlineData("ER", "KR", false)]
    [InlineData("KR", "ER", false)]
    [InlineData("KR", "KR", true)]
    [InlineData("ETH", "ER", true)]
    [InlineData("ETH", "KR", true)]
    [InlineData("ER", "ETH", true)]
    [InlineData("KR", "ETH", true)]
    [InlineData("ETH", "ETH", true)]
    [InlineData(null, "ETH", true)]
    public void ConfirmedGradeTenSubjectDeterminesAvailability(string? grade10, string subject, bool allowed)
    {
        var profile = new ProfileContext(ProfileStatus.Verified, PriorEducation.Unknown with
        { ReligionEthicsGrade10 = grade10, ReligionEthicsPermission = Knowledge.Yes, ReligionEthicsExamPermission = Knowledge.Yes });
        var offer = TestData.Offer(subject + "-BF", subject);
        var result = new ChoiceValidator().GetAvailability(offer, profile);
        Assert.Equal(allowed, result.CanSelect);
        if (!allowed) Assert.Equal(ReviewStatus.Invalid, result.Status);
    }

    [Theory]
    [InlineData(ProfileStatus.Verified, null)]
    [InlineData(ProfileStatus.Missing, "KR")]
    [InlineData(ProfileStatus.Unverified, "KR")]
    [InlineData(ProfileStatus.ProfileInvalid, "KR")]
    public void UnknownOrUntrustedSubjectAllowsReligionWithReview(ProfileStatus status, string? grade10)
    {
        var profile = new ProfileContext(status, PriorEducation.Unknown with { ReligionEthicsGrade10 = grade10, ReligionEthicsPermission = Knowledge.Yes });
        foreach (var subject in new[] { "ER", "KR" })
        {
            var offer = TestData.Offer(subject + "-BF", subject);
            var result = new ChoiceValidator().GetAvailability(offer, profile);
            Assert.True(result.CanSelect);
            Assert.Equal(ReviewStatus.NeedsReview, result.Status);
            var catalog = TestData.WorkflowCatalog with { Subjects = TestData.WorkflowCatalog.Subjects.Add(new(subject, subject)), Offers = TestData.WorkflowCatalog.Offers.Add(offer) };
            var choice = TestData.Choice with { Selections = [TestData.Select(offer)] };
            var message = Assert.Single(new ChoiceValidator().Validate(choice, catalog, profile).Messages
                .Where(m => m.Rule.Id == "PREREQUISITE-UNKNOWN"));
            Assert.Equal(ReviewStatus.NeedsReview, message.Rule.Severity);
            Assert.Contains(subject, ChoiceWorkflow.OralCandidates(choice, catalog, profile));
            var task = ChoiceWorkflow.Tasks(choice, catalog, profile).Single(t => t.Id == "PLAN-AREA-RELIGION");
            Assert.Contains(offer.Id, task.OptionOfferIds);
            Assert.True(task.IsSatisfied);
        }
        Assert.True(new ChoiceValidator().GetAvailability(TestData.Offer("ETH-BF", "ETH"), profile).CanSelect);
    }

    [Theory]
    [InlineData("ER", "KR")]
    [InlineData("KR", "ER")]
    public void StoredMismatchingReligionIsReportedAndNeverProposed(string grade10, string subject)
    {
        var profile = new ProfileContext(ProfileStatus.Verified, PriorEducation.Unknown with
        { ReligionEthicsGrade10 = grade10, ReligionEthicsPermission = Knowledge.Yes, ReligionEthicsExamPermission = Knowledge.Yes });
        var offer = TestData.Offer(subject + "-BF", subject);
        var catalog = TestData.WorkflowCatalog with { Subjects = TestData.WorkflowCatalog.Subjects.Add(new(subject, subject)), Offers = TestData.WorkflowCatalog.Offers.Add(offer) };
        var choice = TestData.Choice with { Selections = [TestData.Select(offer)] };
        var before = choice.Selections;
        var result = new ChoiceValidator().Validate(choice, catalog, profile);
        var message = Assert.Single(result.Messages.Where(m => m.Rule.Id == "GSM-RELIGION-CONFESSION"));
        Assert.Equal(ReviewStatus.Invalid, message.Rule.Severity);
        Assert.Equal(new[] { subject }, message.SubjectIds);
        Assert.Equal(new[] { 1, 2, 3, 4 }, message.Semesters);
        Assert.DoesNotContain(subject, ChoiceWorkflow.OralCandidates(choice, catalog, profile));
        var task = ChoiceWorkflow.Tasks(choice, catalog, profile).Single(t => t.Id == "PLAN-AREA-RELIGION");
        Assert.DoesNotContain(offer.Id, task.OptionOfferIds);
        Assert.Contains(task.Restricted, r => r.OfferId == offer.Id);
        Assert.False(task.IsSatisfied);
        Assert.Equal(before, choice.Selections);
    }

    [Theory]
    [InlineData("ER")]
    [InlineData("KR")]
    public void EthicsInGradeTenOffersBothReligionsWithReregistrationAndAssessmentHint(string subject)
    {
        // AGVO § 11 Abs. 2, § 21 Abs. 2 Nr. 4; KOE 2026 Kap. 3.3 regelt nur Religion -> Ethik, Kap. 8.6.3 die Überprüfung.
        var profile = new ProfileContext(ProfileStatus.Verified, PriorEducation.Unknown with
        { ReligionEthicsGrade10 = "ETH", ReligionEthicsPermission = Knowledge.Unknown, ReligionEthicsExamPermission = Knowledge.Unknown });
        var er = TestData.Offer("ER-BF", "ER"); var kr = TestData.Offer("KR-BF", "KR"); var eth = TestData.Offer("ETH-BF", "ETH");
        var catalog = TestData.WorkflowCatalog with
        {
            Subjects = [.. TestData.WorkflowCatalog.Subjects.Where(s => s.Id is not ("ER" or "KR" or "ETH")), new("ER", "Evangelische Religion"), new("KR", "Katholische Religion"), new("ETH", "Ethik")],
            Offers = [.. TestData.WorkflowCatalog.Offers.Where(o => o.Id is not ("ER-BF" or "KR-BF" or "ETH-BF")), er, kr, eth]
        };
        var task = ChoiceWorkflow.Tasks(TestData.Choice, catalog, profile).Single(t => t.Id == "PLAN-AREA-RELIGION");
        Assert.Equal(new[] { "ER-BF", "ETH-BF", "KR-BF" }, task.OptionOfferIds.Order());
        Assert.Empty(task.Restricted);

        var offer = subject == "ER" ? er : kr;
        var choice = TestData.Choice with { Selections = [TestData.Select(offer)] };
        var result = new ChoiceValidator().Validate(choice, catalog, profile);
        Assert.DoesNotContain(result.Messages, m => m.Rule.Id is "GSM-RELIGION-CONFESSION" or "PREREQUISITE-UNKNOWN");
        var hint = Assert.Single(result.Messages.Where(m => m.Rule.Id == "AGVO-RELIGION"));
        Assert.Equal(ReviewStatus.NeedsReview, hint.Rule.Severity);
        Assert.Contains("Ummeldung vom Ethik- zum Religionsunterricht", hint.Explanation);
        Assert.Contains("Feststellungsprüfung", hint.Explanation);
        Assert.Contains(subject, ChoiceWorkflow.OralCandidates(choice, catalog, profile));
        var planned = choice with { PlannedOralSubjects = [subject] };
        Assert.Equal(subject, AcademicRules.AssessmentSubject(planned, profile));
        Assert.Contains("Du planst Religion mündlich", new ChoiceValidator().Validate(planned, catalog, profile).Messages.Single(m => m.Rule.Id == "AGVO-RELIGION").Explanation);

        // Wechsel Ethik -> Religion erst während der Kursstufe: keines der Fächer mit vier Kursen, daher nicht mündlich.
        var midway = TestData.Choice with { Selections = [TestData.Select(eth) with { Semesters = [1, 2] }, TestData.Select(offer) with { Semesters = [3, 4] }] };
        Assert.Contains(new ChoiceValidator().Validate(midway, catalog, profile).Messages,
            m => m.Rule.Id == "AGVO-RELIGION" && m.Explanation.StartsWith("Wechsel während der Kursstufe (ETH -> " + subject + "): Die Ummeldung"));
    }

    [Fact]
    public void ExamDenialBlocksSwitchedReligionOralCandidateButKeepsGrade10Subject()
    {
        var profile = new ProfileContext(ProfileStatus.Verified, PriorEducation.Unknown with
        {
            ReligionEthicsGrade10 = "KR",
            ReligionEthicsPermission = Knowledge.Yes,
            ReligionEthicsExamPermission = Knowledge.No
        });
        var kr = TestData.Offer("KR-BF", "KR");
        var eth = TestData.Offer("ETH-BF", "ETH");
        var catalog = TestData.WorkflowCatalog with
        {
            Subjects = [.. TestData.WorkflowCatalog.Subjects.Where(s => s.Id is not ("KR" or "ETH")), new("KR", "Katholische Religionslehre"), new("ETH", "Ethik")],
            Offers = [.. TestData.WorkflowCatalog.Offers.Where(o => o.Id is not ("KR-BF" or "ETH-BF")), kr, eth]
        };
        var withKr = TestData.Choice with { Selections = [TestData.Select(kr)] };
        var withEth = TestData.Choice with { Selections = [TestData.Select(eth)] };
        Assert.Contains("KR", ChoiceWorkflow.OralCandidates(withKr, catalog, profile));
        Assert.DoesNotContain("ETH", ChoiceWorkflow.OralCandidates(withEth, catalog, profile));
    }
}
