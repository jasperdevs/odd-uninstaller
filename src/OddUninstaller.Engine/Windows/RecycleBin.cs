using System.Runtime.InteropServices;

namespace OddUninstaller.Engine.Windows;

/// <summary>
/// The Recycle Bin. Windows deletes for good what does not fit in it, or on drives without one. This asks before each
/// item whether it would, and then leaves it where it is.
/// </summary>
public sealed class RecycleBin : ITrash
{
    private const uint Silent = 0x4, NoConfirmation = 0x10, AllowUndo = 0x40, NoErrorUi = 0x400, NoConnectedElements = 0x2000, EarlyFailure = 0x00100000, RecycleOnDelete = 0x00080000;
    private const uint RecycleIfPossible = 0x80;
    private const int Abort = unchecked((int)0x80004004);

    [DllImport("shell32", CharSet = CharSet.Unicode, PreserveSig = false)]
    [return: MarshalAs(UnmanagedType.Interface)]
    private static extern IShellItem SHCreateItemFromParsingName(string path, IntPtr bind, [MarshalAs(UnmanagedType.LPStruct)] Guid type);

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(IntPtr bind, [MarshalAs(UnmanagedType.LPStruct)] Guid handler, [MarshalAs(UnmanagedType.LPStruct)] Guid type, out IntPtr result);
        void GetParent(out IShellItem parent);
        void GetDisplayName(uint kind, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        void GetAttributes(uint mask, out uint attributes);
        void Compare(IShellItem other, uint hint, out int order);
    }

    [ComImport, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOperation
    {
        uint Advise(IFileOperationProgressSink sink);
        void Unadvise(uint cookie);
        void SetOperationFlags(uint flags);
        void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string message);
        void SetProgressDialog(IntPtr dialog);
        void SetProperties(IntPtr properties);
        void SetOwnerWindow(IntPtr window);
        void ApplyPropertiesToItem(IShellItem item);
        void ApplyPropertiesToItems(IntPtr items);
        void RenameItem(IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string name, IFileOperationProgressSink? sink);
        void RenameItems(IntPtr items, [MarshalAs(UnmanagedType.LPWStr)] string name);
        void MoveItem(IShellItem item, IShellItem to, [MarshalAs(UnmanagedType.LPWStr)] string? name, IFileOperationProgressSink? sink);
        void MoveItems(IntPtr items, IShellItem to);
        void CopyItem(IShellItem item, IShellItem to, [MarshalAs(UnmanagedType.LPWStr)] string? name, IFileOperationProgressSink? sink);
        void CopyItems(IntPtr items, IShellItem to);
        void DeleteItem(IShellItem item, IFileOperationProgressSink? sink);
        void DeleteItems(IntPtr items);
        void NewItem(IShellItem to, uint attributes, [MarshalAs(UnmanagedType.LPWStr)] string name, [MarshalAs(UnmanagedType.LPWStr)] string? template, IFileOperationProgressSink? sink);
        [PreserveSig] int PerformOperations();
        [return: MarshalAs(UnmanagedType.Bool)] bool GetAnyOperationsAborted();
    }

    [ComImport, Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOperationProgressSink
    {
        [PreserveSig] int StartOperations();
        [PreserveSig] int FinishOperations(int result);
        [PreserveSig] int PreRenameItem(uint flags, IntPtr item, IntPtr name);
        [PreserveSig] int PostRenameItem(uint flags, IntPtr item, IntPtr name, int result, IntPtr made);
        [PreserveSig] int PreMoveItem(uint flags, IntPtr item, IntPtr to, IntPtr name);
        [PreserveSig] int PostMoveItem(uint flags, IntPtr item, IntPtr to, IntPtr name, int result, IntPtr made);
        [PreserveSig] int PreCopyItem(uint flags, IntPtr item, IntPtr to, IntPtr name);
        [PreserveSig] int PostCopyItem(uint flags, IntPtr item, IntPtr to, IntPtr name, int result, IntPtr made);
        [PreserveSig] int PreDeleteItem(uint flags, IntPtr item);
        [PreserveSig] int PostDeleteItem(uint flags, IntPtr item, int result, IntPtr made);
        [PreserveSig] int PreNewItem(uint flags, IntPtr to, IntPtr name);
        [PreserveSig] int PostNewItem(uint flags, IntPtr to, IntPtr name, IntPtr template, uint attributes, int result, IntPtr made);
        [PreserveSig] int UpdateProgress(uint total, uint done);
        [PreserveSig] int ResetTimer();
        [PreserveSig] int PauseTimer();
        [PreserveSig] int ResumeTimer();
    }

    /// <summary>Says no when Windows would delete for good, and notes where the item went.</summary>
    private sealed class Watcher : IFileOperationProgressSink
    {
        public string? KeptAt { get; private set; }
        public bool WouldBeGone { get; private set; }
        public int Result { get; private set; }

        public int PreDeleteItem(uint flags, IntPtr item)
        {
            if ((flags & RecycleIfPossible) != 0)
                return 0;
            WouldBeGone = true;
            return Abort;
        }

        public int PostDeleteItem(uint flags, IntPtr item, int result, IntPtr made)
        {
            Result = result;
            // Reports come for what is inside of a folder too. The last one is the folder.
            if (result >= 0 && made != IntPtr.Zero)
            {
                ((IShellItem)Marshal.GetObjectForIUnknown(made)).GetDisplayName(0x80058000, out var path); // SIGDN_FILESYSPATH
                KeptAt = path;
            }

            return 0;
        }

        public int StartOperations() => 0;
        public int FinishOperations(int result) => 0;
        public int PreRenameItem(uint flags, IntPtr item, IntPtr name) => 0;
        public int PostRenameItem(uint flags, IntPtr item, IntPtr name, int result, IntPtr made) => 0;
        public int PreMoveItem(uint flags, IntPtr item, IntPtr to, IntPtr name) => 0;
        public int PostMoveItem(uint flags, IntPtr item, IntPtr to, IntPtr name, int result, IntPtr made) => 0;
        public int PreCopyItem(uint flags, IntPtr item, IntPtr to, IntPtr name) => 0;
        public int PostCopyItem(uint flags, IntPtr item, IntPtr to, IntPtr name, int result, IntPtr made) => 0;
        public int PreNewItem(uint flags, IntPtr to, IntPtr name) => 0;
        public int PostNewItem(uint flags, IntPtr to, IntPtr name, IntPtr template, uint attributes, int result, IntPtr made) => 0;
        public int UpdateProgress(uint total, uint done) => 0;
        public int ResetTimer() => 0;
        public int PauseTimer() => 0;
        public int ResumeTimer() => 0;
    }

    public string Move(string path)
    {
        string? keptAt = null;
        Exception? problem = null;
        // The shell wants a thread of this kind, which the ones in the background are not.
        var thread = new Thread(() =>
        {
            try { keptAt = MoveHere(path); }
            catch (Exception ex) { problem = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (problem is not null)
            throw problem as IOException ?? new IOException(problem.Message, problem);
        return keptAt!;
    }

    private static string MoveHere(string path)
    {
        var operation = (IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3ad05575-8857-4850-9277-11b85bdb8e09"))!)!;
        try
        {
            operation.SetOperationFlags(Silent | NoConfirmation | AllowUndo | NoErrorUi | NoConnectedElements | EarlyFailure | RecycleOnDelete);
            var watcher = new Watcher();
            operation.DeleteItem(SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(IShellItem).GUID), watcher);
            int result = operation.PerformOperations();
            if (watcher.WouldBeGone)
                throw new IOException("It does not fit in the Recycle Bin.");
            if (result < 0 || watcher.Result < 0 || operation.GetAnyOperationsAborted() || Files.Exists(path))
                throw new IOException(Explain(result < 0 ? result : watcher.Result));
            return watcher.KeptAt ?? throw new IOException("Windows did not say where it put it.");
        }
        finally
        {
            Marshal.FinalReleaseComObject(operation);
        }
    }

    private static string Explain(int result) => (uint)result switch
    {
        0x80070020 or 0x80270026 or 0x80270027 => "Something is still using it.",
        0x80070005 or 0x80270022 or 0x80270021 => "Windows does not allow it.",
        _ => "Windows did not move it to the Recycle Bin.",
    };

    public bool Holds(string keptAt) => Path.IsPathFullyQualified(keptAt) && Path.GetFullPath(keptAt) is var path && path.StartsWith(Path.GetPathRoot(path) + @"$Recycle.Bin\", StringComparison.OrdinalIgnoreCase);

    public void Restore(string keptAt, string originalPath)
    {
        // When somebody else gave the password of an administrator, it is in the Recycle Bin of that person. Looking into
        // that one says that it needs an administrator, instead of that the file is gone.
        if (!Files.Exists(keptAt) && Path.GetDirectoryName(keptAt) is { } bin && Directory.Exists(bin))
            _ = Directory.EnumerateFileSystemEntries(bin).Any();
        Moving.PutBack(keptAt, originalPath);
        // Beside each $R... there is an $I... with where it came from.
        string name = Path.GetFileName(keptAt);
        if (name.StartsWith("$R", StringComparison.OrdinalIgnoreCase))
            try { File.Delete(Path.Combine(Path.GetDirectoryName(keptAt)!, "$I" + name[2..])); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
