using System.Windows.Media;
using System.Windows.Threading;
using OddUninstaller.Engine;

namespace OddUninstaller.Services;

/// <summary>The icons of apps. They are read in the background, one after the other, and kept while the window is open.</summary>
internal sealed partial class AppIcons(Dispatcher window)
{
    private readonly Dictionary<string, ImageSource?> _known = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Action<ImageSource?>> _waiting = new(StringComparer.Ordinal);
    private readonly Stack<InstalledApp> _next = [];
    private bool _reading;

    /// <summary>For tests and pictures: icons that are not read from a file.</summary>
    public Func<InstalledApp, ImageSource?>? Instead { get; init; }

    /// <summary>Calls back on the thread of the window, at once when it is known.</summary>
    public void Get(InstalledApp app, Action<ImageSource?> show)
    {
        if (Instead is not null)
        {
            show(Instead(app));
            return;
        }

        if (_known.TryGetValue(app.Id, out var picture))
        {
            show(picture);
            return;
        }

        if (!_waiting.ContainsKey(app.Id))
            _next.Push(app); // what came into view last is what is looked at
        _waiting[app.Id] = show;
        if (!_reading)
            _ = ReadAsync();
    }

    private async Task ReadAsync()
    {
        _reading = true;
        while (_next.TryPop(out var app))
        {
            ImageSource? picture = null;
            try
            {
                picture = await Task.Run(() => Read(app));
            }
            catch (Exception ex)
            {
                // An icon is somebody else's file and may be anything. Without one there is the letter.
                Log.Write("INFO", "icons", $"{app.Name}: {ex.Message}", null);
            }

            await window.InvokeAsync(() =>
            {
                if (app.Name == "OddUninstaller")
                    picture ??= UI.Parts.Logo; // an AppImage can't be looked into
                _known[app.Id] = picture;
                if (_waiting.Remove(app.Id, out var show) && picture is not null)
                    show(picture);
            });
        }

        _reading = false;
    }

    private static partial ImageSource? Read(InstalledApp app);
}
