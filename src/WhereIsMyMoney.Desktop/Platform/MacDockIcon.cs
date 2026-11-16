using System;
using System.IO;
using System.Runtime.InteropServices;
using Avalonia.Platform;

namespace WhereIsMyMoney.Desktop.Platform;

internal static class MacDockIcon
{
    private const string IconUri = "avares://WhereIsMyMoney.Desktop/Assets/AppIcon/app-icon-1024.png";
    private const string ObjC    = "/usr/lib/libobjc.dylib";

    public static void Apply()
    {
        if (!OperatingSystem.IsMacOS()) return;

        var buffer = IntPtr.Zero;
        try
        {
            byte[] bytes;
            using (var stream = AssetLoader.Open(new Uri(IconUri)))
            using (var memory = new MemoryStream())
            {
                stream.CopyTo(memory);
                bytes = memory.ToArray();
            }

            buffer = Marshal.AllocHGlobal(bytes.Length);
            Marshal.Copy(bytes, 0, buffer, bytes.Length);

            var data  = objc_msgSend(objc_getClass("NSData"), sel_registerName("dataWithBytes:length:"), buffer, (nuint)bytes.Length);
            var image = objc_msgSend(objc_msgSend(objc_getClass("NSImage"), sel_registerName("alloc")), sel_registerName("initWithData:"), data);
            var app   = objc_msgSend(objc_getClass("NSApplication"), sel_registerName("sharedApplication"));
            objc_msgSend(app, sel_registerName("setApplicationIconImage:"), image);
        }
        catch (Exception)
        {
            // The Dock icon is cosmetic; a failed native call must not stop the app.
        }
        finally
        {
            if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
        }
    }

    [DllImport(ObjC)]
    private static extern IntPtr objc_getClass(string name);

    [DllImport(ObjC)]
    private static extern IntPtr sel_registerName(string name);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr objc_msgSend(IntPtr receiver, IntPtr selector);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr objc_msgSend(IntPtr receiver, IntPtr selector, IntPtr arg);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr objc_msgSend(IntPtr receiver, IntPtr selector, IntPtr arg1, nuint arg2);
}
