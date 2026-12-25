using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using OddSnap.Services;
using OddSnap.UI;
using OddUninstaller.Services;
using ComboBox = System.Windows.Controls.ComboBox;
using ToggleSwitch = Wpf.Ui.Controls.ToggleSwitch;

namespace OddUninstaller.UI;

/// <summary>Settings, what the app is, and its updates.</summary>
public partial class MainWindow
{
    private ToggleSwitch Switch(bool on, Action<bool> changed)
    {
        var toggle = new ToggleSwitch { IsChecked = on };
        toggle.Checked += (_, _) => Changed(true);
        toggle.Unchecked += (_, _) => Changed(false);
        return toggle;

        void Changed(bool value)
        {
            changed(value);
            _settings.Save();
        }
    }

    private void FillSettings()
    {
        SettingsList.Children.Clear();
        SettingsList.Children.Add(WindowParts.Heading("Removing", first: true));
        SettingsList.Children.Add(Parts.Card(this, "\uE74F", Parts.T("Quiet uninstallers"), Parts.T("Uninstallers that can work without questions are told to. When you remove several apps at once, they always are."), Switch(_settings.QuietUninstallers, on => _settings.QuietUninstallers = on)));

        SettingsList.Children.Add(WindowParts.Heading("Appearance"));
        var languages = LanguagesInTheApp();
        if (languages.Count > 1)
        {
            var language = new ComboBox { MinWidth = 180 };
            language.Items.Add(new ComboBoxItem { Content = Parts.T("Same as the system"), Tag = "auto" });
            foreach (var (code, name) in languages)
                language.Items.Add(new ComboBoxItem { Content = name, Tag = code });
            language.SelectedIndex = Math.Max(0, languages.FindIndex(one => one.Code == _settings.Language) + 1);
            language.SelectionChanged += (_, _) =>
            {
                if (language.SelectedItem is ComboBoxItem { Tag: string code })
                    UseLanguage(code);
            };
            SettingsList.Children.Add(Parts.Card(this, "\uF2B7", Parts.T("Language"), null, language));
        }

        var scales = new ComboBox { MinWidth = 100 };
        double[] sizes = [0.8, 0.9, 1, 1.1, 1.25, 1.4];
        foreach (var size in sizes)
            scales.Items.Add(new ComboBoxItem { Content = size.ToString("P0", CultureInfo.CurrentCulture), Tag = size });
        scales.SelectedIndex = Array.FindIndex(sizes, size => Math.Abs(size - UiScale.Current) < 0.01);
        scales.SelectionChanged += (_, _) =>
        {
            if (scales.SelectedItem is not ComboBoxItem { Tag: double size })
                return;
            _settings.UiScale = size;
            _settings.Save();
            UiScale.Set(size);
        };
        SettingsList.Children.Add(Parts.Card(this, "\uE8D2", Parts.T("Size of the interface"), Parts.T("How large text and buttons are, on top of the setting of the system."), scales));
        SettingsList.Children.Add(Parts.Card(this, "\uE945", Parts.T("No animations"), Parts.T("Pages and menus are there at once."), Switch(_settings.DisableAnimations, on => Motion.Disabled = _settings.DisableAnimations = on)));

#if WINDOWS
        SettingsList.Children.Add(Parts.Card(this, "\uE700", Parts.T("In the right-click menu"), Parts.T("Right-click a program or its shortcut to remove it. Windows 11 has it under Show more options."), MenuSwitch()));
#endif
        if (TerminalCommand.IsPossible)
        {
            SettingsList.Children.Add(WindowParts.Heading("Terminal"));
            SettingsList.Children.Add(Parts.Card(this, "\uE756", Parts.T("Use in the terminal"), Parts.T(OperatingSystem.IsMacOS() ? "Type odduninstaller in any new terminal. This can add a line to the file .zprofile." : "Type odduninstaller in any new terminal."), CommandSwitch()));
        }

        SettingsList.Children.Add(WindowParts.Heading("Updates"));
        SettingsList.Children.Add(Parts.Card(this, "\uE895", Parts.T("Look for updates"), Parts.T("Asks GitHub for the number of the newest version when the app opens. Nothing else is sent."), Switch(_settings.CheckForUpdates, on => _settings.CheckForUpdates = on)));
        SettingsList.Children.Add(Parts.Card(this, "\uE789", Parts.T("Show what is new"), Parts.T("Gets the news of the version from GitHub, once after an update."), Switch(_settings.ShowNewsAfterUpdate, on => _settings.ShowNewsAfterUpdate = on)));
    }

#if WINDOWS
    private FrameworkElement MenuSwitch() => Switch(FileMenu.IsOn, on =>
    {
        try
        {
            FileMenu.Set(on);
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Log.Error("menu", ex);
            Tell("It couldn't be changed", ex.Message);
        }
    });
#endif

    /// <summary>The switch says what is so, also when the system did not let it be changed.</summary>
    private FrameworkElement CommandSwitch() => Switch(TerminalCommand.IsOn, on =>
    {
        try
        {
            TerminalCommand.Set(on);
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Log.Error("terminal", ex);
            Tell("It couldn't be changed", ex.Message);
        }
    });

    /// <summary>English, and every language that has a file.</summary>
    private static List<(string Code, string Name)> LanguagesInTheApp() => [.. LocalizationService.Languages
        .Where(one => LocalizationService.HasInterfaceTranslations(one.Code)).Select(one => (one.Code, one.NativeName))];

    private void UseLanguage(string code)
    {
        _settings.Language = code;
        _settings.Save();
        LocalizationService.ApplyCurrentCulture(code);
        LocalizationService.ApplyTo(this, code);
        FillSort();
        FillSources();
        ShowApps(toTop: false);
        // The combo box that was just used is on this page.
        Dispatcher.BeginInvoke(() => ShowPage(forward: true));
    }

    // About

    private string? _newer;
    private readonly TextBlock _updateLine = new() { Text = "" };
    private bool _updating;

    private void FillAbout()
    {
        AboutList.Children.Clear();
        AboutList.Children.Add(WindowParts.Heading("Updates", first: true));
        var button = _newer is null ? WindowParts.Answer("Look for updates", () => _ = CheckForUpdatesAsync(said: true)) : Updates.CanInstall ? WindowParts.Answer("Update", () => _ = UpdateAsync(), does: true) : WindowParts.Answer("Open the website", () => OpenLink(Updates.Website), does: true);
        button.IsEnabled = !_updating;
        // The line stays the same one, so that it can say how far the update is.
        (_updateLine.Parent as System.Windows.Controls.Panel)?.Children.Remove(_updateLine);
        AutomationProperties.SetLiveSetting(_updateLine, AutomationLiveSetting.Polite);
        if (_updateLine.Text.Length == 0)
            _updateLine.Text = LocalizationService.Format("Version {0}", Updates.Version);
        AboutList.Children.Add(Parts.Card(this, "\uE895", _newer is null ? "OddUninstaller" : Parts.T("There is a newer version"), null, button, _updateLine));

        AboutList.Children.Add(WindowParts.Heading("Help"));
        AboutList.Children.Add(Parts.Card(this, "\uE838", Parts.T("Data folder"), ShortPath(AppPaths.Data), WindowParts.Answer("Open", OpenDataFolder)));
        AboutList.Children.Add(WindowParts.Heading("Links"));
        AboutList.Children.Add(Link("\uE943", "GitHub", Updates.Repository, "The source code. Report a bug here."));
        AboutList.Children.Add(Link("\uE8BD", "Discord", Updates.Discord, "Ask a question or talk to others."));
        AboutList.Children.Add(Link("\uE774", "Website", Updates.Website));
        AboutList.Children.Add(Link("\uE8D7", "License: GNU General Public License, version 3", Updates.Repository + "/blob/main/LICENSE"));
        // The end of the page, as in the other apps of the family.
        var end = new StackPanel { Margin = new Thickness(0, 32, 0, 8), HorizontalAlignment = System.Windows.HorizontalAlignment.Center, Children = { new System.Windows.Controls.Image { Source = Parts.Logo, Width = 48, Height = 48, Margin = new Thickness(0, 0, 0, 8) } } };
        foreach (var line in new[] { Parts.Text("OddUninstaller " + Updates.Version), Parts.Text(Parts.T("Free and open source uninstaller"), Sizes.SmallText, quiet: true) })
        {
            line.TextAlignment = TextAlignment.Center;
            end.Children.Add(line);
        }

        AboutList.Children.Add(end);
    }

    private Border Link(string glyph, string title, string address, string? about = null) => Parts.Card(this, glyph == "\uE774" ? "\uE8A7" : glyph, Parts.T(title), about is not null ? Parts.T(about) : address.Replace("https://", "").TrimEnd('/'), WindowParts.Answer("Open", () => OpenLink(address)));

    private static void OpenLink(string address)
    {
        try
        {
            using var started = Process.Start(new ProcessStartInfo(address) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Error("link", ex);
        }
    }

    private static void OpenDataFolder()
    {
        System.IO.Directory.CreateDirectory(AppPaths.Data);
        OpenLink(AppPaths.Data);
    }

#if WINDOWS
    private static void OfferCommand() { } // Setup did it.
#else
    /// <summary>On a Mac without Homebrew the terminal has to be told where to look, and that is in a file of the person.</summary>
    private void OfferCommand()
    {
        if (_settings.IsNew && TerminalCommand.IsPossible && TerminalCommand.ChangesProfile && Ask("Use OddUninstaller in the terminal?", "It adds a line to the file .zprofile, so that every new terminal knows odduninstaller. You can change it in the settings.", "Use it", danger: false))
            TerminalCommand.Try(on: true);
    }
#endif

    // News

    private async Task LookForNewsAsync()
    {
        OfferCommand();
        if (_settings.CheckForUpdates)
            await CheckForUpdatesAsync(said: false);
        if (_settings.IsNew)
        {
            // Nobody updated: they are here for the first time.
            _settings.LastNewsSeen = Updates.Version;
            _settings.Save();
        }
        else if (_settings.LastNewsSeen != Updates.Version && _settings.ShowNewsAfterUpdate)
            await ShowNewsAsync();
    }

    private async Task ShowNewsAsync()
    {
        try
        {
            if (await Updates.NotesAsync(_closing.Token) is not { Length: > 0 } notes)
                return;
            _settings.LastNewsSeen = Updates.Version;
            _settings.Save();
            NewsWindow.Create(notes).Show();
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException or System.IO.IOException)
        {
            // Next time, when there is a network.
        }
    }

    private async Task CheckForUpdatesAsync(bool said)
    {
        try
        {
            if (said)
                _updateLine.Text = Parts.T("Looking for updates...");
            _newer = await Updates.CheckAsync(_closing.Token);
            _updateLine.Text = _newer is null ? LocalizationService.Format("Version {0}", Updates.Version) + (said ? ". " + Parts.T("This is the newest one.") : "") : LocalizationService.Format("Version {0} is here. This is {1}.", _newer, Updates.Version);
        }
        catch (Exception ex)
        {
            // Velopack throws many kinds, and none of them may matter to somebody who only wants to remove an app.
            Log.Write("INFO", "updates.check", ex.Message, null);
            if (said)
                _updateLine.Text = Parts.T("It couldn't look for updates.") + " " + ex.Message;
        }

        // A dot would need explaining. The entry in the menu says it.
        AboutTab.Content = Parts.T(_newer is null ? "About" : "Update available");
        if (_currentTab == AboutTab)
            ShowPage(forward: true);
        MenuChanged();
    }

    private async Task UpdateAsync()
    {
        if (_updating)
            return;
        if (_removal is not null || _asking)
        {
            _updateLine.Text = Parts.T("It can be updated when the apps are removed.");
            return;
        }

        _updating = true;
        FillAbout();
        try
        {
            await Updates.InstallAsync(done => Dispatcher.BeginInvoke(() => _updateLine.Text = LocalizationService.Format("Downloading... {0}%", done)), _closing.Token);
        }
        catch (Exception ex)
        {
            Log.Error("updates.install", ex);
            _updateLine.Text = Parts.T("The update did not work.") + " " + ex.Message;
        }

        _updating = false;
        FillAbout();
    }
}
