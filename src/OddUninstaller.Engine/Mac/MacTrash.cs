using System.Runtime.InteropServices;

namespace OddUninstaller.Engine.Mac;

/// <summary>The Trash of macOS, through Finder's own call, which also finds the right Trash on another drive.</summary>
public sealed class MacTrash(SystemPaths paths) : ITrash
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    [DllImport("/usr/lib/libSystem.dylib")] private static extern IntPtr dlopen(string path, int mode);
    [DllImport(ObjC)] private static extern IntPtr objc_getClass(string name);
    [DllImport(ObjC)] private static extern IntPtr sel_registerName(string name);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern IntPtr Send(IntPtr self, IntPtr selector);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern IntPtr Send(IntPtr self, IntPtr selector, IntPtr a);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern IntPtr SendText(IntPtr self, IntPtr selector, [MarshalAs(UnmanagedType.LPUTF8Str)] string a);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern byte SendTrash(IntPtr self, IntPtr selector, IntPtr url, ref IntPtr result, ref IntPtr error);
    [DllImport(ObjC)] private static extern IntPtr objc_autoreleasePoolPush();
    [DllImport(ObjC)] private static extern void objc_autoreleasePoolPop(IntPtr pool);

    private static IntPtr Name(string selector) => sel_registerName(selector);
    private static string? Text(IntPtr text) => text == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(Send(text, Name("UTF8String")));

    public string Move(string path)
    {
        // Tests have a Trash of their own.
        if (paths.Root != "/")
            return new FolderTrash(Path.Combine(paths.Home, ".Trash")).Move(path);
        dlopen("/System/Library/Frameworks/Foundation.framework/Foundation", 1);
        var pool = objc_autoreleasePoolPush();
        try
        {
            var text = SendText(objc_getClass("NSString"), Name("stringWithUTF8String:"), path);
            var url = Send(objc_getClass("NSURL"), Name("fileURLWithPath:"), text);
            var manager = Send(objc_getClass("NSFileManager"), Name("defaultManager"));
            IntPtr result = IntPtr.Zero, error = IntPtr.Zero;
            if (SendTrash(manager, Name("trashItemAtURL:resultingItemURL:error:"), url, ref result, ref error) == 0)
            {
                // 513: no permission to write there. An administrator has it.
                if (error != IntPtr.Zero && Send(error, Name("code")) == 513)
                    throw new UnauthorizedAccessException(path);
                throw new IOException(Text(error == IntPtr.Zero ? error : Send(error, Name("localizedDescription"))) ?? "macOS did not move it to the Trash.");
            }

            return Text(Send(result, Name("path"))) ?? throw new IOException("macOS did not say where it put it.");
        }
        finally
        {
            objc_autoreleasePoolPop(pool);
        }
    }

    public bool Holds(string keptAt) => Path.GetFullPath(keptAt).Split(Path.DirectorySeparatorChar) is var parts && (parts.Contains(".Trash") || parts.Contains(".Trashes"));

    public void Restore(string keptAt, string originalPath) => Moving.PutBack(keptAt, originalPath);
}
