using System.Runtime.InteropServices;

namespace OddSnap;

public partial class App
{
    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int processId);

    [DllImport("kernel32.dll")]
    private static extern nint GetStdHandle(int which);

    static partial void UseTerminal()
    {
        // Output that goes into a file or another program is connected already.
        bool redirected = GetStdHandle(-11) is not (0 or -1);
        if (!redirected && AttachConsole(-1))
            Console.SetOut(new System.IO.StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
        else
            Console.OutputEncoding = new System.Text.UTF8Encoding(false);
    }

    static partial void FindStore(ref OddUninstaller.Engine.Windows.IStoreApps? store) => store = new OddUninstaller.Services.StoreApps();
}
