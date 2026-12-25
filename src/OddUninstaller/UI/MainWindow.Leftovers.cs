using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using OddSnap.Services;
using OddSnap.UI;
using OddUninstaller.Engine;
using ProgressBar = System.Windows.Controls.ProgressBar;
using TextBox = Wpf.Ui.Controls.TextBox;

namespace OddUninstaller.UI;

/// <summary>What is left of apps that are gone already, whoever removed them.</summary>
public partial class MainWindow
{
    /// <summary>A search is running. It takes the place of the page, as a removal does.</summary>
    private bool _looking;
    /// <summary>The search that the page waits for. One that something else took the place of has nothing to say any more.</summary>
    private object? _look;

    private void FillLeftovers()
    {
        LeftoversList.Children.Clear();
        LeftoversList.Children.Add(Lead("Apps that were removed with something else, or just deleted, leave things behind."));
        LeftoversList.Children.Add(Parts.Card(this, "\uE721", Parts.T("Look for all of them"), Parts.T("Finds shortcuts, startup entries, services, settings, and folders of apps that are gone."), WindowParts.Answer("Look", () => _ = LookForGoneAsync(null), does: true)));
        var name = new TextBox { PlaceholderText = Parts.T("Name of the app"), Height = Sizes.ControlHeight, FontSize = Sizes.Text, Width = _narrow == true ? 160 : 220 };
        AutomationProperties.SetName(name, Parts.T("Name of the app"));
        var look = WindowParts.Answer("Look", () => _ = LookForGoneAsync(name.Text));
        AutomationProperties.SetName(look, Parts.T("Look for this app"));
        look.IsEnabled = false;
        name.TextChanged += (_, _) => look.IsEnabled = Engine.Names.Key(name.Text).Length > 1;
        name.KeyDown += (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Enter || !look.IsEnabled)
                return;
            e.Handled = true;
            _ = LookForGoneAsync(name.Text);
        };
        LeftoversList.Children.Add(Parts.Card(this, "\uE8AC", Parts.T("Look for one app"), Parts.T("Finds everything that has the name of an app you removed earlier."), WindowParts.Row(8, name, look), below: _narrow == true));
    }

    /// <param name="name">Only that app, or all when it is null.</param>
    internal async Task LookForGoneAsync(string? name)
    {
        if (IsUpdating() || !MakeRoom())
            return;

        LeaveDetailsQuietly();
        _looking = true;
        _removalTab = LeftoversTab;
        _removalTitle = Parts.T("Looking for leftovers...");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        _look = stop;
        ShowStep([new ProgressBar { IsIndeterminate = true, Height = 4, Margin = new Thickness(0, 4, 0, 16) }, Parts.Text(Parts.T("This only looks. Nothing is changed."), quiet: true)], null, WindowParts.Answer("Stop", stop.Cancel));
        Open(LeftoversTab);
        try
        {
            var (installed, found) = await Task.Run(async () =>
            {
                // Always the list of now: what was installed since the last time is not gone.
                var all = await _engine.ListAsync(stop.Token);
                if (name is null)
                    return (all, await _engine.FindGoneAsync(all, stop.Token));
                return (all, await _engine.FindGoneAsync(name, all, stop.Token) is { } one ? one.Leftovers.Count > 0 ? [one] : [] : (IReadOnlyList<(InstalledApp, IReadOnlyList<Leftover>)>?)null);
            }, stop.Token);
            if (_look != stop)
                return;
            stop.Token.ThrowIfCancellationRequested();
            _looking = false;
            if (found is null)
            {
                _removalTitle = Parts.T("It is still installed");
                ShowStep([Lead(LocalizationService.Format("{0} is in the list of apps. Remove it there, and what it leaves behind is found too.", name!))], null, WindowParts.Answer("Back", LeaveRemoval), WindowParts.Answer("Show it", () =>
                {
                    LeaveRemoval();
                    SearchBox.Text = name!;
                    Open(AppsTab);
                }, does: true));
            }
            else if (found.Count == 0)
            {
                _removalTitle = Parts.T("Nothing found");
                ShowStep([Lead(name is null ? "Nothing leads to an app that is gone." : LocalizationService.Format("Nothing here has the name {0}.", name))], null, WindowParts.Answer("Back", LeaveRemoval, does: true));
            }
            else
            {
                _installed = installed;
                _removal = new Removal(_engine, found) { MayClose = (_, _, _) => Task.FromResult(false) };
                ShowLeftovers([.. _removal.Items]);
            }
        }
        catch (OperationCanceledException)
        {
            if (_look != stop)
                return;
            _looking = false;
            if (!_closing.IsCancellationRequested)
                LeaveRemoval();
        }
        catch (Exception ex)
        {
            Services.Log.Error("leftovers", ex);
            if (_look != stop)
                return;
            _looking = false;
            _removalTitle = Parts.T("It stopped in the middle");
            ShowStep([Parts.Card(this, "\uE7BA", Parts.T("This is what happened"), ex.Message, null)], null, WindowParts.Answer("Back", LeaveRemoval, does: true));
        }
    }
}
