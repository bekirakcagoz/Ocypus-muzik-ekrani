using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Automation;

/// Finds the YouTube player in the browser window and copies its picture.
sealed class YouTubeWindow
{
    record Spot(nint Window, Rectangle Video);

    volatile Spot? _spot;
    volatile object? _slider; // boxed (double Value, double Max)
    readonly Grabber _grabber = new();
    ulong _lastHash;
    DateTime _lastChange = DateTime.UtcNow;

    /// Position YouTube's own progress bar shows, in seconds.
    public (double Value, double Max)? Slider => ((double, double)?)_slider;

    /// Looks the player up again; call about once a second, off the drawing thread.
    public void Locate(string? title)
    {
        Spot? spot = null;
        object? slider = null;
        var window = title == null ? 0 : Icons.Windows().FirstOrDefault(w => w.Title.Contains(title, StringComparison.OrdinalIgnoreCase) && w.Title.Contains("YouTube")).Handle;
        if (window != 0)
        {
            try
            {
                var root = AutomationElement.FromHandle(window);
                var video = Find(root, "video-stream html5-main-video");
                var page = root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document));
                if (video != null && !IsIconic(window))
                {
                    var v = video.Current.BoundingRectangle;
                    var visible = v;
                    if (page != null) visible.Intersect(page.Current.BoundingRectangle);
                    // Scrolled mostly out of view: the cover is nicer than a sliver.
                    if (!visible.IsEmpty && visible.Width * visible.Height > v.Width * v.Height * 0.7)
                        spot = new(window, new((int)visible.X, (int)visible.Y, (int)visible.Width, (int)visible.Height));
                }
                if (Find(root, "ytp-progress-bar")?.TryGetCurrentPattern(RangeValuePattern.Pattern, out var p) == true)
                {
                    var r = ((RangeValuePattern)p).Current;
                    if (r.Maximum > 0) slider = (r.Value, r.Maximum);
                }
            }
            catch (Exception e) when (e is ElementNotAvailableException or COMException or InvalidOperationException or TimeoutException) { } // page is changing; next look will do
        }
        _spot = spot;
        _slider = slider;
    }

    static AutomationElement? Find(AutomationElement root, string cssClass) =>
        root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ClassNameProperty, cssClass));

    /// Current video picture, or null when it is not visible or has stopped changing.
    public Bitmap? Grab(Size max)
    {
        if (_spot is not { } s || IsIconic(s.Window)) return null;
        var bmp = _grabber.Copy(s.Window, Screen.VideoArea(s.Video), max);
        if (bmp == null) return null;
        var now = DateTime.UtcNow;
        var hash = Hash(bmp);
        if (hash != _lastHash) { _lastHash = hash; _lastChange = now; }
        // Browsers stop painting a fully covered window, which would leave a frozen picture.
        if (now - _lastChange < TimeSpan.FromSeconds(3)) return bmp;
        bmp.Dispose();
        return null;
    }

    static ulong Hash(Bitmap b)
    {
        var d = b.LockBits(new(Point.Empty, b.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        try
        {
            ulong h = 14695981039346656037;
            for (int i = 0, n = d.Height * d.Stride; i < n; i += 28) h = (h ^ (uint)Marshal.ReadInt32(d.Scan0, i)) * 1099511628211;
            return h;
        }
        finally { b.UnlockBits(d); }
    }

    [DllImport("user32.dll")] static extern bool IsIconic(nint hwnd);
}

/// Copies part of a window, also when other windows are in front of it.
sealed class Grabber
{
    Bitmap? _full;

    public Bitmap? Copy(nint window, Rectangle screenArea, Size max)
    {
        if (!GetWindowRect(window, out var r)) return null;
        var size = new Size(r.Right - r.Left, r.Bottom - r.Top);
        if (size.Width <= 0 || size.Height <= 0) return null;
        screenArea.Intersect(Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom));
        if (screenArea.Width < 16 || screenArea.Height < 16) return null;
        if (_full?.Size != size) { _full?.Dispose(); _full = new(size.Width, size.Height, PixelFormat.Format32bppRgb); }

        double k = Math.Min((double)max.Width / screenArea.Width, (double)max.Height / screenArea.Height);
        var small = new Bitmap((int)Math.Max(1, Math.Round(screenArea.Width * k)), (int)Math.Max(1, Math.Round(screenArea.Height * k)), PixelFormat.Format32bppRgb);

        bool ok;
        using (var gf = Graphics.FromImage(_full!))
        using (var gs = Graphics.FromImage(small))
        {
            nint src = gf.GetHdc(), dst = gs.GetHdc();
            const uint renderFullContent = 2; // needed for GPU-drawn browser windows
            const int halftone = 4, srcCopy = 0xCC0020;
            ok = PrintWindow(window, src, renderFullContent);
            SetStretchBltMode(dst, halftone);
            ok = ok && StretchBlt(dst, 0, 0, small.Width, small.Height, src, screenArea.X - r.Left, screenArea.Y - r.Top, screenArea.Width, screenArea.Height, srcCopy);
            gs.ReleaseHdc(dst);
            gf.ReleaseHdc(src);
        }
        if (ok) return small;
        small.Dispose();
        return null;
    }

    struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint hwnd, out Rect r);
    [DllImport("user32.dll")] static extern bool PrintWindow(nint hwnd, nint dc, uint flags);
    [DllImport("gdi32.dll")] static extern int SetStretchBltMode(nint dc, int mode);
    [DllImport("gdi32.dll")] static extern bool StretchBlt(nint d, int x, int y, int w, int h, nint s, int sx, int sy, int sw, int sh, int rop);
}

/// Keeps the progress bar alive: browsers can report a length of zero, for example after seeking.
sealed class Timeline
{
    string _key = "";
    TimeSpan _pos, _length;
    DateTime _last;
    double? _slider;

    public (TimeSpan Position, TimeSpan Length) Update(string key, TimeSpan pos, TimeSpan length, bool playing, double rate, (double Value, double Max)? slider, DateTime now)
    {
        if (key != _key) { _key = key; _pos = _length = TimeSpan.Zero; _slider = null; }
        else if (playing) _pos += (now - _last) * rate;
        _last = now;

        // YouTube only refreshes its bar while the controls are visible, so only a change counts.
        if (length > TimeSpan.Zero) (_pos, _length) = (pos, length);
        else if (slider is { } s && s.Value != _slider) (_pos, _length) = (TimeSpan.FromSeconds(s.Value), TimeSpan.FromSeconds(s.Max));
        if (slider is { } seen) _slider = seen.Value;

        if (_pos > _length) _pos = _length;
        if (_pos < TimeSpan.Zero) _pos = TimeSpan.Zero;
        return (_pos, _length);
    }
}
