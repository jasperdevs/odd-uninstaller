namespace OddUninstaller.UI;

internal static partial class Parts
{
    /// <summary>Rows are cards with a little space between them, as in Windows' Settings.</summary>
    public static readonly bool SeparateRows = true;
    private const string Trash = "Recycle Bin";

    public static void Copy(string text)
    {
        // Another program can have it open just now.
        try { System.Windows.Clipboard.SetDataObject(text, copy: true); }
        catch (System.Runtime.InteropServices.COMException ex) { OddUninstaller.Services.Log.Error("clipboard", ex); }
    }

    public const System.Windows.Automation.Peers.AutomationControlType RowType = System.Windows.Automation.Peers.AutomationControlType.ListItem;
}
