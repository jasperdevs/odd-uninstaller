using System.Runtime.InteropServices;

namespace OddSnap;

public partial class App
{
    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int processId);

    static partial void UseTerminal()
    {
        // A program with windows starts without a terminal, even when it was started from one. Output that goes into a file
        // or another program is connected already and stays that way.
        AttachConsole(-1);
    }

    static partial void OnSetup(Velopack.VelopackApp setup) => setup
        .OnAfterInstallFastCallback(_ => OddUninstaller.Services.TerminalCommand.Try(on: true))
        .OnBeforeUninstallFastCallback(_ =>
        {
            OddUninstaller.Services.TerminalCommand.Try(on: false);
            OddUninstaller.Services.FileMenu.Leave();
        });

    static partial void FindStore(ref OddUninstaller.Engine.Windows.IStoreApps? store) => store = new OddUninstaller.Services.StoreApps();
}
