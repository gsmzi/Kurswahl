using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;

namespace GsmKurswahl.TeacherApp;

/// <summary>
/// Protection of unsaved input on the page „Schülerbestand“: the student details are compared with the values they were
/// built with. Filters and search then leave them alone, and switching person, page or closing the window asks first.
/// </summary>
public sealed partial class TeacherWindow
{
    private sealed record InputState(Control Control, object? Value);
    private InputState[]? studentDetailSnapshot;

    private static object? InputValue(Control control) => control switch
    {
        TextBox t => t.Text ?? "",
        ToggleButton b => b.IsChecked,
        ComboBox c => c.SelectedIndex,
        CalendarDatePicker d => d.SelectedDate,
        _ => null
    };

    /// <summary>Remembers the initial values of all inputs of the student details just built.</summary>
    private void TrackStudentDetail() => studentDetailSnapshot =
        [.. detail.GetLogicalDescendants().OfType<Control>().Where(c => c is TextBox or ToggleButton or ComboBox or CalendarDatePicker).Select(c => new InputState(c, InputValue(c)))];

    /// <summary>
    /// True when an input differs from its initial value, or when an input was replaced (a section redraws itself after
    /// a change, e.g. the direct choice editing).
    /// </summary>
    private bool HasStudentDetailChanges() => studentDetailSnapshot is { } snapshot && personEditor.IsExpanded
        && snapshot.Any(s => !((ILogical)s.Control).IsAttachedToLogicalTree || !Equals(InputValue(s.Control), s.Value));

    /// <summary>A section was saved: the details are rebuilt from the stored state.</summary>
    private void StudentSaved()
    {
        studentDetailSnapshot = null;
        Refresh();
    }

    private async Task<bool> ConfirmLeaveStudentDetail()
    {
        if (!HasStudentDetailChanges()) return true;
        var name = selectedStudentId is { } id ? store?.Students().FirstOrDefault(s => s.Student.ExternalStudentId == id)?.Student.DisplayName ?? id : "";
        var answer = await AskUnsaved("UnsavedStudentDialog", $"Die Angaben zu {name} enthalten ungespeicherte Änderungen.",
            "Gespeichert wird je Bereich mit der zugehörigen Schaltfläche (z. B. „Vorbildung und Abgängerstatus speichern“). Verwerfen nimmt die Änderungen zurück.", allowSave: false);
        if (answer != UnsavedChoiceAnswer.Discard) return false;
        studentDetailSnapshot = null;
        return true;
    }

    /// <summary>Before the visible page is left or the window closes: unsaved input of the choice editor or the student details.</summary>
    private async Task<bool> ConfirmLeavePage() => visiblePage switch
    {
        "results" => await ConfirmLeaveChoiceEditor(),
        "people" => await ConfirmLeaveStudentDetail(),
        "import" => await ConfirmLeaveAbroad(),
        _ => true
    };

    private bool HasUnsavedPageInput() => visiblePage switch
    {
        "results" => choiceEditor?.HasUnsavedInput() == true,
        "people" => HasStudentDetailChanges(),
        "import" => AbroadChanges().Length > 0,
        _ => false
    };

    private enum UnsavedChoiceAnswer { Cancel, Discard, Save }
    private Task<UnsavedChoiceAnswer> AskUnsaved(string dialogName, string message, string explanation, bool allowSave)
    {
        var dialog = new Window { Name = dialogName, Title = "Ungespeicherte Änderungen", Width = 560, SizeToContent = SizeToContent.Height, CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Brushes.White, Foreground = Ink };
        var panel = new StackPanel { Margin = new Thickness(22), Spacing = 16 };
        panel.Children.Add(new TextBlock { Text = message, FontSize = 16, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new TextBlock { Text = explanation, Foreground = Muted, TextWrapping = TextWrapping.Wrap });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Right };
        var options = new List<(string Label, string Name, UnsavedChoiceAnswer Answer)> { ("Abbrechen", "UnsavedCancel", UnsavedChoiceAnswer.Cancel), ("Verwerfen", "UnsavedDiscard", UnsavedChoiceAnswer.Discard) };
        if (allowSave) options.Add(("Speichern", "UnsavedSave", UnsavedChoiceAnswer.Save));
        foreach (var (label, name, answer) in options)
        {
            var button = new Button { Content = label, Name = name };
            if (answer == UnsavedChoiceAnswer.Save) button.Classes.Add("primary");
            button.Click += (_, _) => dialog.Close(answer);
            buttons.Children.Add(button);
        }
        panel.Children.Add(buttons); dialog.Content = panel;
        return dialog.ShowDialog<UnsavedChoiceAnswer>(this);
    }
}
