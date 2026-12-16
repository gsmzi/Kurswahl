using System.Collections.Immutable;
using GsmKurswahl.Domain;
using GsmKurswahl.Rules;
using GsmKurswahl.Tests;

namespace GsmKurswahl.Application.Tests;

public class StudentReviewTests
{
    private static readonly OfferCatalog Catalog = TestData.WorkflowCatalog with
    {
        Subjects = [.. TestData.WorkflowCatalog.Subjects.Select(s => s.Id switch { "G" => s with { Name = "Geschichte" }, "BK" => s with { Name = "Bildende Kunst" }, "MU" => s with { Name = "Musik" }, "SP" => s with { Name = "Sport" }, _ => s })]
    };
    private static readonly RuleDefinition Required = new("AGVO-REQUIRED", "Pflicht", "Test", "Test", "1", ReviewStatus.Invalid);

    private static RuleMessage Message(RuleDefinition rule, string[] subjects, int[] semesters, string text) => new(rule, [.. subjects], [.. semesters], text, "");

    [Theory]
    [InlineData(new[] { "G" }, new[] { 1, 2, 3, 4 }, "Dir fehlt noch Geschichte in allen vier Halbjahren.")]
    [InlineData(new[] { "SP" }, new[] { 3, 4 }, "Dir fehlt noch Sport in HJ 3 und 4.")]
    [InlineData(new[] { "SP" }, new[] { 2 }, "Dir fehlt noch Sport in HJ 2.")]
    [InlineData(new[] { "SP" }, new[] { 1, 2, 3 }, "Dir fehlt noch Sport in HJ 1–3.")]
    [InlineData(new[] { "BK", "MU" }, new[] { 1, 2, 3, 4 }, "Dir fehlt noch Bildende Kunst oder Musik in allen vier Halbjahren.")]
    public void MissingRequiredCoursesNameSubjectAndSemesters(string[] subjects, int[] semesters, string expected) =>
        Assert.Equal(expected, StudentReview.Wording(Message(Required, subjects, semesters, "G: Pflichtbelegung fehlt."), Catalog));

    [Fact]
    public void UnknownFindingsKeepTheRuleTextWithSubjectNames()
    {
        var rule = new RuleDefinition("GSM-GK-CONTINUITY", "Test", "Test", "Test", "1", ReviewStatus.Invalid);
        Assert.Equal("Geschichte wird weiter belegt.", StudentReview.Wording(Message(rule, ["G"], [1], "G wird weiter belegt."), Catalog));
    }

    [Fact]
    public void SemesterPairingKeepsTheExceptionSentences()
    {
        var rule = new RuleDefinition("AGVO-SEMESTERS", "Test", "Test", "Test", "1", ReviewStatus.Invalid);
        Assert.Equal("Wähle bei Geschichte HJ 1 und 2 bzw. HJ 3 und 4 jeweils zusammen. Ausnahme bleibt.",
            StudentReview.Wording(Message(rule, ["G"], [1], "HJ 1+2 zusammen. Ausnahme bleibt."), Catalog));
    }

    [Fact]
    public void TodosOfAChoiceWithOnlyLfNameMissingCoursesWithSteps()
    {
        var choice = TestData.Choice with { Selections = [.. new[] { "D-LF", "M-LF", "E-LF" }.Select(id => TestData.Select(Catalog.Offers.Single(o => o.Id == id)))] };
        var profile = new ProfileContext(ProfileStatus.Verified, PriorEducation.Unknown);
        var validation = new ChoiceValidator().Validate(choice, Catalog, profile);
        var todos = StudentReview.Todos(choice, Catalog, profile, validation, ChoiceWorkflow.Tasks(choice, Catalog, profile));
        Assert.Contains(new ReviewTodo("Dir fehlt noch Geschichte in allen vier Halbjahren.", 3), todos);
        Assert.Contains(todos, t => t.Text.StartsWith("Dir fehlen noch ") && t.Text.EndsWith(" Halbjahreskurse bis zur Mindestzahl von 42.") && t.TargetStep == 4);
        Assert.DoesNotContain(todos, t => t.Text.Contains("Pflichtbelegung fehlt") || t.Text.Contains("(Schritt"));
        Assert.Equal(todos.Length, todos.Select(t => t.Text).Distinct().Count());
    }

    [Fact]
    public void OneMissingCourseIsSingular() =>
        Assert.Equal("Dir fehlt noch ein Halbjahreskurs bis zur Mindestzahl von 42.", StudentReview.MissingCourses(1));
}
