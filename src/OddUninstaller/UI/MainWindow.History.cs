using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using OddSnap.Services;
using OddSnap.UI;
using OddUninstaller.Engine;
using Button = Wpf.Ui.Controls.Button;

namespace OddUninstaller.UI;

/// <summary>What was removed, with the button that puts it back.</summary>
public partial class MainWindow
{
    private readonly HashSet<string> _undoing = [];
    private readonly Dictionary<string, string> _undoResults = [];
    private readonly HashSet<string> _unfolded = [];
    private string? _keyboardAt;

    private void FillHistory()
    {
        HistoryList.Children.Clear();
        var entries = _engine.History.Load();
        if (entries.Count == 0)
        {
            var empty = new StackPanel { MaxWidth = 300, Margin = new Thickness(0, 120, 0, 24), HorizontalAlignment = System.Windows.HorizontalAlignment.Center };
            Parts.FillEmpty(empty, "Nothing removed yet", Parts.T("What you remove will appear here, and you can put it back."));
            HistoryList.Children.Add(empty);
            return;
        }

        DateTime now = _list.Now;
        foreach (var entry in entries)
            HistoryList.Children.Add(HistoryCard(entry, now));
        var hint = Parts.Text(Parts.T(Parts.SeparateRows ? "Folders and files can be put back as long as they are in the Recycle Bin. Forgetting an entry leaves them there." : "Folders and files can be put back as long as they are in the Trash. Forgetting an entry leaves them there."), Sizes.SmallText, quiet: true);
        hint.Margin = new Thickness(0, 12, 0, 0);
        HistoryList.Children.Add(hint);
    }

    /// <summary>Whether the app is among what can be put back. What an uninstaller took away stays gone.</summary>
    private static bool Itself(HistoryEntry entry) => entry.Source is AppSource.MacApp or AppSource.AppImage or AppSource.Portable || !entry.AppRemoved
        || entry.Items.Any(item => item.Kind == LeftoverKind.RegistryKey && item.Path.Contains(@"\CurrentVersion\Uninstall\", StringComparison.OrdinalIgnoreCase));

    private UIElement HistoryCard(HistoryEntry entry, DateTime now)
    {
        var removed = entry.Items.Where(item => item.Error is null).ToList();
        bool itself = entry.AppRemoved && Itself(entry); // then they are not only what was left of it
        string things = removed.Count switch { 0 => "", 1 => Parts.T(itself ? "1 item" : "1 leftover"), _ => LocalizationService.Format(itself ? "{0} items" : "{0} leftovers", removed.Count) };
        string when = Parts.Day(entry.When, now) + " " + entry.When.ToString("t", CultureInfo.CurrentCulture);
        var about = new TextBlock { Text = string.Join("  ·  ", new[] { entry.Version, when, things, removed.Count > 0 && removed.All(item => item.Restored) ? Parts.T(Itself(entry) ? "It was put back" : "Its leftovers were put back") : null }.Where(part => !string.IsNullOrEmpty(part))) };
        AutomationProperties.SetLiveSetting(about, AutomationLiveSetting.Polite);
        if (_undoing.Contains(entry.Id))
            about.Text = Parts.T("Putting it back...");
        else if (_undoResults.TryGetValue(entry.Id, out var result))
            about.Text += "\n" + result;

        var buttons = new List<UIElement>();
        if (UninstallEngine.CanUndo(entry))
        {
            var back = WindowParts.Answer("Put back", () => _ = UndoAsync(entry));
            back.IsEnabled = !_undoing.Contains(entry.Id);
            AutomationProperties.SetName(back, $"{Parts.T("Put back")} {entry.AppName}");
            buttons.Add(back);
        }

        bool open = _unfolded.Contains(entry.Id);
        if (entry.Items.Count > 0)
        {
            Button more = null!;
            more = Parts.IconButton("\uE70D", open ? "Hide details" : "Show details", () =>
            {
                if (!_unfolded.Remove(entry.Id))
                    _unfolded.Add(entry.Id);
                _keyboardAt = entry.Id;
                FillHistory();
            });
            // The page is made again, and the keyboard stays where it was.
            if (_keyboardAt == entry.Id)
            {
                _keyboardAt = null;
                more.Loaded += (_, _) => more.Focus();
            }

            if (open)
                more.RenderTransform = new System.Windows.Media.ScaleTransform(1, -1, 16, 16);
            buttons.Add(more);
        }

        buttons.Add(Parts.IconButton("\uE711", "Forget this entry", () =>
        {
            if (UninstallEngine.CanUndo(entry) && !Ask(LocalizationService.Format("Forget {0}?", entry.AppName), "It can't be put back from here after that. Registry keys and services are lost, because their backup goes too.", "Forget"))
                return;
            _engine.History.Forget(entry);
            FillHistory();
        }));
        var card = Parts.Card(this, entry.Items.Count > 0 && removed.Count > 0 && removed.All(item => item.Restored) ? "\uE777" : "\uE74D", entry.AppName, null, WindowParts.Row(8, [.. buttons]), about);
        if (!open)
            return card;

        var list = new StackPanel { Margin = new Thickness(44, 0, 16, 8) };
        foreach (var item in entry.Items)
        {
            var path = Parts.Text(ShortPath(item.Path), Sizes.SmallText);
            LocalizationService.SetIsLeftToRight(path, true);
            path.Margin = new Thickness(0, 8, 0, 0);
            list.Children.Add(path);
            string state = item.Error ?? (item.Restored ? "It was put back" : UninstallEngine.CanUndo(item) ? "Can be put back" : "Can't be put back");
            list.Children.Add(Parts.Text(Kind(item.Kind) + ". " + Parts.T(state), Sizes.SmallText, quiet: true));
        }

        var row = card.Child!;
        card.Child = null;
        card.Child = new StackPanel { Children = { row, list } };
        return card;
    }

    private async Task UndoAsync(HistoryEntry entry)
    {
        if (!_undoing.Add(entry.Id))
            return;
        _undoResults.Remove(entry.Id);
        ShowHistoryIfOpen();
        try
        {
            var failed = await Task.Run(() => _engine.UndoAsync(entry));
            if (failed.Count > 0)
                _undoResults[entry.Id] = LocalizationService.Format("{0} couldn't be put back.", failed.Count) + " " + Parts.T(failed[0].Error ?? "");
        }
        catch (Exception ex)
        {
            Services.Log.Error("history.undo", ex);
            _undoResults[entry.Id] = ex.Message;
        }

        _undoing.Remove(entry.Id);
        CloseIfAsked();
        ShowHistoryIfOpen();
        await LoadAppsAsync([]);
    }

    private void ShowHistoryIfOpen()
    {
        if (_currentTab == HistoryTab)
            FillHistory();
    }
}
