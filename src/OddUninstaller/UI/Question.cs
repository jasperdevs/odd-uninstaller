using System.Windows;
using System.Windows.Media;
using OddSnap.UI;
using Button = Wpf.Ui.Controls.Button;

namespace OddUninstaller.UI;

/// <summary>
/// OddSnap's dialog, with two things it does not have: a message with only one button, and a dangerous question where
/// Cancel has the keyboard, so that Enter alone never removes anything.
/// </summary>
internal static class Question
{
    public static bool Ask(Window owner, string title, string message, string yes, string no, bool danger) =>
        danger ? Show(owner, title, message, yes, no) : ThemedConfirmDialog.Confirm(owner, title, message, yes, no, danger: false);

    public static void Tell(Window owner, string title, string message) => Show(owner, title, message, null, "Close");

    private static bool Show(Window owner, string title, string message, string? yes, string no)
    {
        var dialog = ThemedConfirmDialog.Create(title, message, yes ?? "", no);
        if (owner.IsVisible)
            dialog.Owner = owner;
        dialog.Loaded += (_, _) => Prepare(dialog, hasYes: yes is not null);
        dialog.ShowDialog();
        return dialog.Confirmed;
    }

    internal static void Prepare(Window dialog, bool hasYes)
    {
        var answers = Buttons(dialog).ToList();
        foreach (var answer in answers.Where(answer => !answer.IsCancel))
        {
            answer.IsDefault = false;
            if (!hasYes)
                answer.Visibility = Visibility.Collapsed;
        }

        if (answers.Find(answer => answer.IsCancel) is { } cancel)
        {
            cancel.IsDefault = true;
            cancel.Focus();
        }
    }

    private static IEnumerable<Button> Buttons(DependencyObject root)
    {
        if (root is Button button)
            yield return button;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var inner in Buttons(VisualTreeHelper.GetChild(root, i)))
                yield return inner;
    }
}
