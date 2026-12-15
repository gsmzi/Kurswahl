using System.Collections.Immutable;
using GsmKurswahl.Domain;
using GsmKurswahl.Tests;

namespace GsmKurswahl.Application.Tests;

public class ChoiceChangesTests
{
    private static readonly OfferCatalog Catalog = TestData.WorkflowCatalog;
    private static CourseSelection Sel(string offerId, params int[] semesters)
    {
        var offer = Catalog.Offers.Single(o => o.Id == offerId);
        return TestData.Select(offer) with { Semesters = semesters.Length == 0 ? offer.Schedule.Select(s => s.Semester).ToImmutableArray() : [.. semesters] };
    }

    [Fact]
    public void UnchangedChoiceHasNoChangesAndNoProposal()
    {
        var choice = TestData.Choice with { Selections = [Sel("D-LF"), Sel("G-BF")], PlannedOralSubjects = ["G"] };
        Assert.Empty(ChoiceChanges.Describe(choice, choice with { Selections = [Sel("G-BF"), Sel("D-LF")] }, Catalog));
        Assert.Equal("", ChoiceChanges.ReasonProposal(choice, choice, Catalog));
    }

    [Fact]
    public void AddedRemovedAndPartlyChangedCoursesAreListedAlphabetically()
    {
        var stored = TestData.Choice with { Selections = [Sel("D-LF"), Sel("G-BF"), Sel("CH-BF")], PlannedOralSubjects = ["G"] };
        var working = stored with { Selections = [Sel("D-LF"), Sel("CH-BF", 1, 2), Sel("MU-BF", 1, 2, 3)], PlannedOralSubjects = [] };
        Assert.Equal(
            ["CH BF: HJ 3–4 entfernt", "G BF entfernt", "MU BF hinzugefügt (HJ 1–3)", "Mündliche Prüfungsfächer: keine"],
            ChoiceChanges.Describe(stored, working, Catalog).ToArray());
        Assert.Equal("CH BF: HJ 3–4 entfernt; G BF entfernt; MU BF hinzugefügt (HJ 1–3); Mündliche Prüfungsfächer: keine",
            ChoiceChanges.ReasonProposal(stored, working, Catalog));
    }

    [Fact]
    public void SemestersAddedAndRemovedInOneCourseAreBothNamed()
    {
        var stored = TestData.Choice with { Selections = [Sel("CH-BF", 1, 2)] };
        var working = stored with { Selections = [Sel("CH-BF", 2, 4)] };
        Assert.Equal(["CH BF: HJ 4 hinzugefügt, HJ 1 entfernt"], ChoiceChanges.Describe(stored, working, Catalog).ToArray());
    }
}
