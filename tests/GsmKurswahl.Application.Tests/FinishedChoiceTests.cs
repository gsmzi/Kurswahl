using GsmKurswahl.Application;
using GsmKurswahl.Domain;
using GsmKurswahl.Rules;
using GsmKurswahl.Tests;

namespace GsmKurswahl.Application.Tests;

// „Fertig“ has to mean the same in both programs: the pupil program says so when nothing is left to do, the teacher
// program when no rule is violated. Otherwise a folder would be cleared while its pupil is still told to go on.
public class FinishedChoiceTests
{
    private static readonly string[] Complete = ["D-LF", "M-LF", "E-LF", "BIO-BF", "CH-BF", "G-BF", "BK-BF", "ETH-BF", "SP-BF", "GK-BF", "GEO-BF"];

    [Fact]
    public void PupilAndTeacherProgramAgreeOnWhatIsFinished()
    {
        var catalog = TestData.WorkflowCatalog; var random = new Random(20261226); var finished = 0; var open = 0;
        for (var i = 0; i < 600; i++)
        {
            var prior = PriorEducation.Unknown with { InformaticsImp = Knowledge.Yes, ReligionEthicsGrade10 = random.Next(2) == 0 ? "ETH" : null, SportExemptSemesters = random.Next(4) == 0 ? [3, 4] : null };
            var profile = new ProfileContext(ProfileStatus.Verified, prior);
            var offers = Complete.Where(_ => random.Next(14) != 0).Concat(random.Next(3) == 0 ? [catalog.Offers[random.Next(catalog.Offers.Length)].Id] : []).Distinct().ToArray();
            string[] oral = random.Next(4) switch { 0 => ["BIO", "GK"], 1 => ["G", "ETH"], 2 => ["BIO"], _ => ["BIO", "G"] };
            var choice = TestData.Choice with { OfferVersion = catalog.Version, RuleVersion = ChoiceValidator.Version, PlannedOralSubjects = [.. oral],
                Selections = [.. offers.Select(id => TestData.Select(catalog.Offers.Single(o => o.Id == id)))] };
            var validation = new ChoiceValidator().Validate(choice, catalog, profile);
            var todos = StudentReview.Todos(choice, catalog, profile, validation, ChoiceWorkflow.Tasks(choice, catalog, profile));
            Assert.True(todos.IsEmpty == (validation.Status != ReviewStatus.Invalid), string.Join(",", offers) + " | " + string.Join(",", oral) + " | " + string.Join(" / ", todos.Select(t => t.Text)));
            if (todos.IsEmpty) finished++; else open++;
        }
        Assert.InRange(finished, 20, 580); Assert.InRange(open, 20, 580);
    }
}
