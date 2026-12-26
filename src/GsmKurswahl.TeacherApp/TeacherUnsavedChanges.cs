using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;

namespace GsmKurswahl.TeacherApp;

/// <summary>
/// Protection of unsaved input. Three places hold input until it is saved: the choice editor, the details of a person and
/// the cards of the pupils abroad. Every way that leads off such a page asks first (see <see cref="Leaving"/>), and so does
/// closing the window. A test clicks every button with unsaved input, so a new way cannot be forgotten.
/// </summary>
public sealed partial class TeacherWindow
{
    private sealed record InputState(Control Control, object? Value);
    private InputState[]? studentDetailSnapshot;
    // Sections of the person's details that can be saved right from the question.
    private readonly List<(Control Section, Func<bool> Save)> studentDetailSections = [];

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

    private Control[] ChangedStudentInputs() => studentDetailSnapshot is not { } snapshot ? []
        : [.. snapshot.Where(s => !Equals(InputValue(s.Control), s.Value)).Select(s => s.Control)];
    private bool HasStudentDetailChanges() => ChangedStudentInputs().Length > 0;

    /// <summary>A section was saved: the details are rebuilt from the stored state.</summary>
    private void StudentSaved()
    {
        studentDetailSnapshot = null;
        Refresh();
    }

    private async Task<bool> ConfirmLeaveStudentDetail()
    {
        var changed = ChangedStudentInputs();
        if (changed.Length == 0) return true;
        var name = selectedStudentId is { } id ? store?.Students().FirstOrDefault(s => s.Student.ExternalStudentId == id)?.Student.DisplayName ?? id : "";
        var save = studentDetailSections.FirstOrDefault(s => changed.All(c => s.Section.IsLogicalAncestorOf(c))).Save;
        switch (await AskUnsaved("UnsavedStudentDialog", $"Die Angaben zu {name} enthalten ungespeicherte Änderungen.",
            save is not null ? "Speichern übernimmt sie als neuen Stand. Verwerfen nimmt sie zurück."
                : "Gespeichert wird je Bereich mit der zugehörigen Schaltfläche (z. B. „Vorbildung und Abgängerstatus speichern“). Verwerfen nimmt die Änderungen zurück.", allowSave: save is not null))
        {
            case UnsavedChoiceAnswer.Save: return save!();
            case UnsavedChoiceAnswer.Discard: studentDetailSnapshot = null; return true;
            default: return false;
        }
    }
    private bool Succeeds(Action save)
    {
        try { save(); return true; }
        catch (Exception ex) { SetError(ex.Message); return false; }
    }

    /// <summary>Before the visible page is left or the window closes. All three places are asked, whatever page is visible.</summary>
    private async Task<bool> ConfirmLeavePage() => await ConfirmLeaveChoiceEditor() && await ConfirmLeaveStudentDetail() && await ConfirmLeaveAbroad();
    private bool HasUnsavedInput() => choiceEditor?.HasUnsavedInput() == true || HasStudentDetailChanges() || AbroadChanges().Length > 0;

    /// <summary>For every button that leads off the current page.</summary>
    private Func<Task> Leaving(Action show) => async () => { if (await ConfirmLeavePage()) show(); };

    /// <summary>Another year or stock is opened: input of the previous one must not reappear there.</summary>
    private void ForgetInput()
    {
        studentDetailSnapshot = null; studentDetailSections.Clear(); choiceEditor = null; choiceSelectedId = null; hintNotes.Clear(); abroadInputs.Clear(); abroadEdits.Clear();
    }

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
