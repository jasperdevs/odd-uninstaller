namespace OddUninstaller.UI;

internal static partial class Parts
{
    /// <summary>Rows are one box with lines between them, as in GNOME and on a Mac.</summary>
    public static readonly bool SeparateRows = false;
    private const string Trash = "Trash";

    public static void Copy(string text) => _ = OddSnap.Toolkit.Clipboards.SetText(text);

    public const System.Windows.Automation.Peers.AutomationControlType RowType = System.Windows.Automation.Peers.AutomationControlType.Custom;
}
