using System.Runtime.InteropServices;

namespace VoiceInput.Desktop.Mac;

static class ObjC
{
    const string Lib = "/usr/lib/libobjc.A.dylib";

    [DllImport(Lib)]
    static extern nint objc_getClass(string name);
    [DllImport(Lib)]
    static extern nint sel_registerName(string name);
    [DllImport(Lib)]
    static extern nint objc_autoreleasePoolPush();
    [DllImport(Lib)]
    static extern void objc_autoreleasePoolPop(nint pool);
    [DllImport(Lib, EntryPoint = "objc_msgSend")]
    static extern nint Send(nint target, nint selector);
    [DllImport(Lib, EntryPoint = "objc_msgSend")]
    static extern nint Send(nint target, nint selector, nint a);
    [DllImport(Lib, EntryPoint = "objc_msgSend")]
    static extern nint Send(nint target, nint selector, nint a, nint b);
    [DllImport(Lib, EntryPoint = "objc_msgSend")]
    static extern void SendFlag(nint target, nint selector, [MarshalAs(UnmanagedType.I1)] bool a);

    public static nint Class(string name) => objc_getClass(name);
    public static nint Call(nint target, string name) => Send(target, sel_registerName(name));
    public static nint Call(nint target, string name, nint a) => Send(target, sel_registerName(name), a);
    public static nint Call(nint target, string name, nint a, nint b) => Send(target, sel_registerName(name), a, b);
    public static void Flag(nint target, string name, bool a) => SendFlag(target, sel_registerName(name), a);
    public static bool Can(nint target, string name) => (Call(target, "respondsToSelector:", sel_registerName(name)) & 0xff) != 0;

    public static nint Text(string value)
    {
        var bytes = Marshal.StringToCoTaskMemUTF8(value);
        try
        {
            return Call(Class("NSString"), "stringWithUTF8String:", bytes);
        }
        finally
        {
            Marshal.FreeCoTaskMem(bytes);
        }
    }

    public static Pool Autorelease() => new(objc_autoreleasePoolPush());

    public readonly struct Pool(nint pool) : IDisposable
    {
        public void Dispose() => objc_autoreleasePoolPop(pool);
    }
}
