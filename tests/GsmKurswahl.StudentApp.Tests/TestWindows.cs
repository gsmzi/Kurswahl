using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;

namespace GsmKurswahl.StudentApp.Tests;

/// <summary>Closes a window in tests; an unsaved-changes question that this raises is answered with „Verwerfen“.</summary>
internal static class TestWindows
{
    /// <summary>Answers the LF change preview with „Übernehmen“ (for tests about the resulting state).</summary>
    public static Task<bool> AcceptPreview(string title, GsmKurswahl.Application.ChoicePreview preview) => Task.FromResult(true);

    public static void CloseDiscarding(Window window)
    {
        window.Close();
        Dispatcher.UIThread.RunJobs();
        foreach (var dialog in window.OwnedWindows.ToArray())
        {
            if (dialog.GetLogicalDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "UnsavedDiscard") is { } discard)
                discard.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            else dialog.Close();
        }
        Dispatcher.UIThread.RunJobs();
    }
}
