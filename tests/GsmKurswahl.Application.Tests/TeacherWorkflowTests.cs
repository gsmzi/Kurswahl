using GsmKurswahl.Application;

namespace GsmKurswahl.Application.Tests;

public class TeacherWorkflowTests
{
    private static readonly DateOnly Today = new(2027, 3, 10);
    private static TeacherDashboard State(int students = 10, int choices = 0, int pending = 0, int once = 0, int choosing = 0, int collected = 0, int reselections = 0, int reviews = 0, int violations = 0, int abroad = 0, int unfinished = 0, bool mayChange = false) =>
        new(students, 0, 0, 0, once, choices, reselections, reviews, violations)
        { DeliveryPending = pending, DeliveredOnce = once, StillChoosing = choosing, Collected = collected, Abroad = abroad, Unfinished = unfinished, MayStillChange = mayChange };
    private static TeacherNextStep Next(TeacherDashboard s, bool pupilNetwork = false, DateOnly? deadline = null, int conflicts = 0) =>
        TeacherWorkflow.Next(s, conflicts, pupilNetwork, deadline, Today);

    [Fact] public void FollowsTheYearFromImportToPlanning()
    {
        Assert.Equal((2, TeacherTarget.Import), Pair(Next(State(students: 0))));
        var deliver = Next(State(pending: 10, choosing: 10));
        Assert.Equal((3, TeacherTarget.Distribution), Pair(deliver));
        Assert.Equal(TeacherTarget.OpenTransfer, deliver.SecondTarget); // the package may already be back
        Assert.Null(Next(State(pending: 10, choosing: 10), pupilNetwork: true).SecondTarget);
        Assert.Equal((4, TeacherTarget.Collection), Pair(Next(State(choices: 4, once: 10, choosing: 6), true, Today.AddDays(3))));
        Assert.Contains("Frist verlängern", Next(State(choices: 4, once: 10, choosing: 6), true, Today.AddDays(-1)).Text);
        Assert.Equal((5, TeacherTarget.BringBack), Pair(Next(State(choices: 10, once: 10, collected: 10), true)));
        Assert.Equal((6, TeacherTarget.Violations), Pair(Next(State(choices: 10, once: 10, collected: 10, violations: 2, reviews: 3))));
        Assert.Equal((6, TeacherTarget.Results), Pair(Next(State(choices: 10, once: 10, collected: 10, reviews: 3))));
        Assert.Equal((7, TeacherTarget.Reselections), Pair(Next(State(choices: 10, once: 10, collected: 10, reselections: 1, violations: 1))));
        Assert.Equal((7, TeacherTarget.Planning), Pair(Next(State(choices: 10, once: 10, collected: 10))));
        Assert.Equal(TeacherTarget.Conflicts, Next(State(choices: 10, once: 10), conflicts: 1).Target);
    }

    [Fact] public void ClearingIsNotSuggestedWhilePupilsMayStillChangeTheirChoice()
    {
        var all = State(choices: 10, once: 10);
        Assert.Equal(TeacherTarget.Collection, Next(all, true, Today).Target);
        Assert.Equal(TeacherTarget.FinalCollection, Next(all, true, Today.AddDays(-1)).Target);
        Assert.Equal(TeacherTarget.FinalCollection, Next(all, true).Target);
    }

    [Fact] public void ChangedFilesAreDistributedAgainWhileFinishedChoicesCanStillBeChanged()
    {
        // Everybody has chosen before the deadline; one pupil's prior education was corrected afterwards.
        var next = Next(State(choices: 10, once: 10, pending: 1, mayChange: true), true, Today.AddDays(5));
        Assert.Equal((3, TeacherTarget.Distribution), Pair(next)); Assert.Contains("Eine Person braucht neue Schülerdateien", next.Text);
        Assert.True(State(choices: 10, once: 10, mayChange: true).AnyoneChoosing);
    }

    [Fact] public void AdministrationNetworkSuggestsNothingThatNeedsThePupilsFolders()
    {
        var open = State(choices: 10, once: 10, reviews: 3);
        Assert.Equal(TeacherTarget.Planning, Next(open).SecondTarget);
        Assert.Equal(TeacherTarget.FinalCollection, TeacherWorkflow.Next(open, 0, false, null, Today, foldersReachable: true).SecondTarget); // everything on one computer
        // A state brought over during the choice is only for looking: some have not chosen, some are not finished, all are done early.
        foreach (var during in new[] { State(choices: 4, once: 10, choosing: 6), State(choices: 10, once: 10, unfinished: 3) })
        {
            var next = Next(during, deadline: Today.AddDays(3)); Assert.Equal(4, next.Step); Assert.Equal(TeacherTarget.OpenTransfer, next.SecondTarget);
            Assert.Contains("Eingesammelt wird im pädagogischen Netz", next.Text); Assert.NotEqual("Kurswahlen einsammeln", next.Action);
        }
        var early = Next(open, deadline: Today.AddDays(3));
        Assert.Equal((4, TeacherTarget.Collection), Pair(early)); Assert.Equal(TeacherTarget.OpenTransfer, early.SecondTarget); Assert.Contains("Ändern Sie hier noch nichts", early.Text);
    }

    [Fact] public void StartedChoicesAreNotCalledComplete()
    {
        var all = State(choices: 10, once: 10, unfinished: 3, violations: 3);
        foreach (var next in new[] { Next(all, true, Today.AddDays(-1)), Next(all, true, Today.AddDays(5)), Next(all, true), Next(all) })
        {
            Assert.Equal((4, TeacherTarget.Violations), Pair(next)); Assert.True(next.SecondTarget is TeacherTarget.Collection or TeacherTarget.OpenTransfer);
            Assert.Contains("3 Personen sind mit ihrer Wahl noch nicht fertig", next.Text); Assert.DoesNotContain("Alle Kurswahlen", next.Text);
        }
        var rest = State(choices: 10, once: 10, collected: 9, unfinished: 1, violations: 1);
        Assert.Equal(TeacherTarget.BringBack, Next(rest, true).SecondTarget); Assert.Equal(TeacherTarget.Planning, Next(rest).SecondTarget);
        Assert.Contains("davon 2 noch nicht fertig", Next(State(choices: 4, once: 10, choosing: 6, unfinished: 2), true).Text);
    }

    [Fact] public void PupilsAbroadDoNotBlockTheWorkflow()
    {
        // Two pupils abroad have no folder: nobody is choosing, their choices are entered by the advisers.
        var next = Next(State(choices: 8, once: 8, collected: 8, abroad: 2));
        Assert.Equal((6, TeacherTarget.MissingChoices), Pair(next)); Assert.Contains("Auslandsschüler", next.Text);
    }

    private static (int, TeacherTarget) Pair(TeacherNextStep s) => (s.Step, s.Target);
}
