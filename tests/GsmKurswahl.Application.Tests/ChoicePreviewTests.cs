using GsmKurswahl.Domain;
using GsmKurswahl.Rules;
using GsmKurswahl.Tests;

namespace GsmKurswahl.Application.Tests;

public class ChoicePreviewTests
{
    private sealed class NoStore : IChoiceStore
    {
        public Task<StoredChoice?> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult<StoredChoice?>(null);
        public Task<StoredChoice> SaveAsync(CourseChoice choice, string? expectedToken, CancellationToken cancellationToken = default) => Task.FromResult(new StoredChoice(choice, "1"));
    }

    private static StudentSession Session()
    {
        var session = new StudentSession(TestData.WorkflowCatalog, "demo-001", new NoStore());
        foreach (var lf in new[] { "D-LF", "M-LF", "W-LF" }) session.SetSelection(lf, [1, 2, 3, 4]);
        session.SetSelection("E-BF", [1, 2, 3, 4]);
        return session;
    }

    [Fact]
    public void PreviewDescribesTheEffectsWithoutChangingTheSession()
    {
        var session = Session();
        var before = session.Choice; var dirty = session.IsDirty; var message = session.LfChangeMessage;
        var changed = 0; session.Changed += () => changed++;

        var preview = session.Preview("W-LF", []);

        Assert.NotNull(preview);
        Assert.Same(before, session.Choice);
        Assert.Equal((dirty, message, 0), (session.IsDirty, session.LfChangeMessage, changed));
        Assert.Contains("W LF entfernt", preview!.Changes);
        Assert.True(preview.HasSideEffects);
        Assert.Equal(ChoiceWorkflow.CoursesForMinimum(before, session.Profile), preview.CoursesBefore);
        Assert.Equal(preview.CoursesBefore - 4, preview.CoursesAfter);
        // Without LF Wirtschaft, GK and GEO are needed in both semesters of their year again.
        Assert.Equal(["GK in HJ 1 und 2", "GEO in HJ 3 und 4"], preview.NowRequired.ToArray());
        Assert.Equal(preview.Totals, preview.Lines[^1]);
    }

    [Fact]
    public void PromotingABasicCourseToLfNamesTheRemovedBasicCourse()
    {
        var session = Session();
        session.SetSelection("W-LF", []);
        var preview = session.Preview("E-LF", [1, 2, 3, 4])!;
        Assert.Equal(["E BF entfernt", "E LF hinzugefügt (HJ 1–4)"], preview.Changes.ToArray());
        Assert.Equal(preview.CoursesBefore, preview.CoursesAfter);
        // The real selection afterwards gives the same result as the preview.
        var expected = preview.CoursesAfter;
        session.SetSelection("E-LF", [1, 2, 3, 4]);
        Assert.Equal(expected, ChoiceWorkflow.CoursesForMinimum(session.Choice, session.Profile));
    }

    [Fact]
    public void RefusedSelectionHasNoPreview()
    {
        var session = Session();
        Assert.Null(session.Preview("CH-LF", [1, 2, 3, 4]));
    }
}
