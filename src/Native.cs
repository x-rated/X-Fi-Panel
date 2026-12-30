// Windows 11 interop: Mica, dark title bar, per-monitor DPI, composited text, system colors.
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using Microsoft.Win32;

static class Native {
    public const int WM_ERASEBKGND = 0x14, WM_PAINT = 0x0F, WM_SETTINGCHANGE = 0x1A, WM_SETICON = 0x80, WM_NCCALCSIZE = 0x83, WM_NCHITTEST = 0x84,
        WM_DPICHANGED = 0x02E0, WM_DWMCOLORIZATIONCOLORCHANGED = 0x0320;

    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int left, top, right, bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct MARGINS { public int left, right, top, bottom; }
    [StructLayout(LayoutKind.Sequential)]
    public struct PAINTSTRUCT {
        public IntPtr hdc; public int fErase; public RECT rcPaint; public int fRestore, fIncUpdate;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] rgbReserved;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFOHEADER {
        public int size, width, height; public short planes, bitCount;
        public int compression, sizeImage, xPels, yPels, clrUsed, clrImportant;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct DTTOPTS {
        public int dwSize, dwFlags, crText, crBorder, crShadow, iTextShadowType, ptX, ptY,
            iBorderSize, iFontPropId, iColorPropId, iStateId, fApplyOverlay, iGlowSize;
        public IntPtr pfnDrawTextCallback, lParam;
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr w, int attribute, ref int value, int size);
    [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr w, ref MARGINS margins);
    [DllImport("user32.dll")] public static extern IntPtr BeginPaint(IntPtr w, out PAINTSTRUCT ps);
    [DllImport("user32.dll")] public static extern bool EndPaint(IntPtr w, ref PAINTSTRUCT ps);
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr w);
    [DllImport("user32.dll")] public static extern uint GetDpiForSystem();
    [DllImport("user32.dll")] public static extern bool AdjustWindowRectExForDpi(ref RECT r, int style, bool menu, int exStyle, uint dpi);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr w, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr w, int msg, IntPtr wp, IntPtr lp);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr LoadImage(IntPtr instance, IntPtr name, uint type, int cx, int cy, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER info, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);
    [DllImport("gdi32.dll")] public static extern bool GdiFlush();
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr CreateFont(int height, int width, int escapement, int orientation, int weight, uint italic, uint underline,
        uint strikeOut, uint charSet, uint outPrecision, uint clipPrecision, uint quality, uint pitch, string face);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] public static extern IntPtr OpenThemeData(IntPtr w, string classes);
    [DllImport("uxtheme.dll")] public static extern int CloseThemeData(IntPtr theme);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    static extern int DrawThemeTextEx(IntPtr theme, IntPtr dc, int part, int state, string text, int length, int flags, ref RECT rect, ref DTTOPTS options);

    static void Set(IntPtr w, int attribute, int value) { DwmSetWindowAttribute(w, attribute, ref value, 4); }

    public static void Mica(IntPtr w, bool dark) {
        MARGINS all = new MARGINS(); all.left = all.right = all.top = all.bottom = -1;
        DwmExtendFrameIntoClientArea(w, ref all);
        Set(w, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, dark ? 1 : 0);
        Set(w, 38 /* DWMWA_SYSTEMBACKDROP_TYPE */, 2 /* Mica */);
    }

    // The icon compiled into the exe by /win32icon has resource id 32512.
    public static void SetIcons(IntPtr w, uint dpi) {
        for (int big = 0; big < 2; big++) {
            int size = (int)((big == 1 ? 32 : 16) * dpi / 96);
            IntPtr icon = LoadImage(GetModuleHandle(null), (IntPtr)32512, 1 /* IMAGE_ICON */, size, size, 0x8000 /* LR_SHARED */);
            if (icon != IntPtr.Zero) SendMessage(w, WM_SETICON, (IntPtr)big, icon);
        }
    }

    public static bool SystemDark() {
        object light = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", null);
        return light is int && (int)light == 0;
    }

    // Eight RGBA shades: Light3, Light2, Light1, accent, Dark1... WinUI fills with Light2 in dark mode and Dark1 in light mode.
    public static Color Accent(bool dark) {
        byte[] p = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Accent", "AccentPalette", null) as byte[];
        if (p == null || p.Length < 20) return dark ? Color.FromArgb(96, 205, 255) : Color.FromArgb(0, 95, 184);
        int at = dark ? 4 : 16;
        return Color.FromArgb(p[at], p[at + 1], p[at + 2]);
    }

    // Draws into a 32-bit premultiplied buffer and copies it to the window, so that Mica shows through transparent pixels.
    public static void Present(IntPtr target, int width, int height, Action<IntPtr, IntPtr> draw) {
        BITMAPINFOHEADER info = new BITMAPINFOHEADER();
        info.size = Marshal.SizeOf(typeof(BITMAPINFOHEADER)); info.width = width; info.height = -height; info.planes = 1; info.bitCount = 32;
        IntPtr dc = CreateCompatibleDC(target), bits;
        IntPtr bmp = CreateDIBSection(target, ref info, 0, out bits, IntPtr.Zero, 0);
        if (bmp != IntPtr.Zero) {
            IntPtr old = SelectObject(dc, bmp);
            draw(dc, bits);
            GdiFlush();
            BitBlt(target, 0, 0, width, height, dc, 0, 0, 0x00CC0020 /* SRCCOPY */);
            SelectObject(dc, old); DeleteObject(bmp);
        }
        DeleteDC(dc);
    }

    public static void Text(IntPtr theme, IntPtr dc, string text, IntPtr font, Color color, Rectangle r, int align) {
        DTTOPTS o = new DTTOPTS();
        o.dwSize = Marshal.SizeOf(typeof(DTTOPTS));
        o.dwFlags = 1 /* DTT_TEXTCOLOR */ | 0x2000 /* DTT_COMPOSITED */;
        o.crText = color.R | color.G << 8 | color.B << 16;
        RECT rc; rc.left = r.Left; rc.top = r.Top; rc.right = r.Right; rc.bottom = r.Bottom;
        IntPtr old = SelectObject(dc, font);
        // DT_VCENTER | DT_SINGLELINE | DT_NOPREFIX, align: 0 left, 1 center, 2 right
        DrawThemeTextEx(theme, dc, 0, 0, text, text.Length, 0x4 | 0x20 | 0x800 | align, ref rc, ref o);
        SelectObject(dc, old);
    }
}
