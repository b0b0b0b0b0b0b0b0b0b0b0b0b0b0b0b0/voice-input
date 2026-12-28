using System.Runtime.InteropServices;

namespace VoiceInput.Desktop.Linux;

static class X11
{
    const string Lib = "libX11.so.6";

    [StructLayout(LayoutKind.Sequential)]
    struct Attributes
    {
        public nint BackgroundPixmap;
        public nuint BackgroundPixel;
        public nint BorderPixmap;
        public nuint BorderPixel;
        public int BitGravity, WinGravity, BackingStore;
        public nuint BackingPlanes, BackingPixel;
        public int SaveUnder;
        public nint EventMask, NoPropagate;
        public int OverrideRedirect;
        public nint Colormap, Cursor;
    }

    [DllImport(Lib)]
    public static extern nint XOpenDisplay(string? name);
    [DllImport(Lib)]
    public static extern int XCloseDisplay(nint display);
    [DllImport(Lib)]
    public static extern int XSync(nint display, bool discard);
    [DllImport(Lib)]
    public static extern byte XKeysymToKeycode(nint display, nuint symbol);
    [DllImport(Lib)]
    static extern int XChangeWindowAttributes(nint display, nint window, nuint mask, ref Attributes attributes);
    [DllImport(Lib)]
    static extern int XRaiseWindow(nint display, nint window);
    [DllImport("libXtst.so.6")]
    public static extern int XTestFakeKeyEvent(nint display, uint key, bool down, nuint delay);
    [DllImport("libXext.so.6")]
    static extern void XShapeCombineRectangles(nint display, nint window, int kind, int x, int y, nint rects, int count, int operation, int ordering);

    public static void Unmanaged(nint display, nint window, bool clickThrough)
    {
        var attributes = new Attributes { OverrideRedirect = 1 };
        XChangeWindowAttributes(display, window, 1 << 9, ref attributes);
        if (clickThrough)
            XShapeCombineRectangles(display, window, 2, 0, 0, 0, 0, 0, 0);
        XSync(display, false);
    }

    public static void Raise(nint display, nint window)
    {
        XRaiseWindow(display, window);
        XSync(display, false);
    }
}
