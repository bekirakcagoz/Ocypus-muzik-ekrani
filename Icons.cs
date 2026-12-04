using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

/// Icon of the program that is playing.
static class Icons
{
    static readonly Dictionary<string, Image?> Cache = [];
    public static readonly Image YouTube = DrawYouTube();

    public static bool IsBrowser(string appId) =>
        appId == "308046B0AF4A39CB" /* Firefox */ ||
        new[] { "edge", "chrome", "firefox", "opera", "brave", "vivaldi" }.Any(b => appId.Contains(b, StringComparison.OrdinalIgnoreCase));

    /// Browsers do not tell Windows which site is playing, so the window title decides.
    /// A background tab has no window title; YouTube is assumed there.
    public static bool IsYouTube(string title, IEnumerable<string> windows) =>
        windows.FirstOrDefault(w => w.Contains(title, StringComparison.OrdinalIgnoreCase)) is not string w
        || w.Contains("YouTube", StringComparison.OrdinalIgnoreCase);

    public static Image? For(string appId, string title) =>
        IsBrowser(appId) && IsYouTube(title, Windows().Select(w => w.Title)) ? YouTube : AppIcon(appId);

    /// Takes a Windows app id or the full path of an .exe.
    public static Image? AppIcon(string appId)
    {
        if (!Cache.TryGetValue(appId, out var img))
        {
            try { img = LoadAppIcon(appId); } catch { img = null; } // unknown program: no icon, the rest still shows
            Cache[appId] = img;
        }
        return img;
    }

    static Image LoadAppIcon(string appId)
    {
        var iid = typeof(IShellItemImageFactory).GUID;
        SHCreateItemFromParsingName(Path.IsPathFullyQualified(appId) ? appId : @"shell:AppsFolder\" + appId, 0, iid, out var factory);
        const int iconOnly = 4;
        Marshal.ThrowExceptionForHR(factory.GetImage(new Size(96, 96), iconOnly, out var h));
        try
        {
            // FromHbitmap drops transparency, so reread the same bits as premultiplied ARGB.
            using var rgb = Image.FromHbitmap(h);
            var d = rgb.LockBits(new Rectangle(Point.Empty, rgb.Size), ImageLockMode.ReadOnly, rgb.PixelFormat);
            try
            {
                using var argb = new Bitmap(d.Width, d.Height, d.Stride, PixelFormat.Format32bppPArgb, d.Scan0);
                return new Bitmap(argb);
            }
            finally { rgb.UnlockBits(d); }
        }
        finally { DeleteObject(h); }
    }

    static Image DrawYouTube()
    {
        var bmp = new Bitmap(96, 96);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var red = new SolidBrush(Color.FromArgb(255, 0, 0));
        using var path = Screen.Rounded(new Rectangle(1, 15, 94, 66), 18);
        g.FillPath(red, path);
        g.FillPolygon(Brushes.White, new Point[] { new(38, 33), new(38, 63), new(64, 48) });
        return bmp;
    }

    public static List<(nint Handle, string Title)> Windows()
    {
        var list = new List<(nint, string)>();
        EnumWindows((w, _) =>
        {
            var sb = new StringBuilder(512);
            if (IsWindowVisible(w) && GetWindowText(w, sb, sb.Capacity) > 0) list.Add((w, sb.ToString()));
            return true;
        }, 0);
        return list;
    }

    delegate bool EnumProc(nint hwnd, nint param);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, nint param);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(nint hwnd, StringBuilder s, int max);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint h);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    static extern void SHCreateItemFromParsingName(string path, nint ctx, in Guid iid, out IShellItemImageFactory item);

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(Size size, int flags, out nint hbitmap);
    }
}
