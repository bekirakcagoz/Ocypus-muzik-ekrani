using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

record Track(string Title, string Artist, Image? Cover, TimeSpan Position, TimeSpan Length, bool Playing, Image? Icon = null)
{
    public bool IsYouTube => Icon == Icons.YouTube;
}

static class Screen
{
    // The vendor app sends 576x432 to this 640x480 panel, which scales it up.
    const float Scale = 0.9f;
    static readonly ImageCodecInfo Jpeg = ImageCodecInfo.GetImageEncoders().First(c => c.MimeType == "image/jpeg");
    static readonly Color Green = Color.FromArgb(30, 215, 96), Grey = Color.FromArgb(190, 255, 255, 255);

    public static readonly Size VideoSize = new((int)(640 * Scale), (int)(480 * Scale));

    public static byte[] Render(Track? t, Image? video = null)
    {
        using var bmp = new Bitmap((int)(640 * Scale), (int)(480 * Scale), PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            g.ScaleTransform(Scale, Scale);
            g.Clear(Color.FromArgb(14, 16, 20));
            if (t == null) DrawClock(g);
            else if (video != null) DrawVideo(g, video);
            else DrawTrack(g, t);
        }
        // The vendor app keeps frames for this firmware under 75 KB.
        for (long q = 92; ; q -= 8)
        {
            using var ms = new MemoryStream();
            using var p = new EncoderParameters(1) { Param = { [0] = new EncoderParameter(Encoder.Quality, q) } };
            bmp.Save(ms, Jpeg, p);
            if (ms.Length <= 75 * 1024 || q <= 20) return ms.ToArray();
        }
    }

    static void DrawVideo(Graphics g, Image video)
    {
        g.Clear(Color.Black);
        g.ResetTransform(); // the picture already has its final size
        g.DrawImageUnscaled(video, (VideoSize.Width - video.Width) / 2, (VideoSize.Height - video.Height) / 2);
    }

    /// Part of the video to show: the sides of a 16:9 picture are cut to fill the 4:3 panel.
    /// Other shapes keep at least three quarters of their width and get black bars instead.
    public static Rectangle VideoArea(Rectangle v)
    {
        int w = Math.Min(v.Width, Math.Max((v.Height * 4 + 2) / 3, v.Width * 3 / 4));
        return new(v.X + (v.Width - w) / 2, v.Y, w, v.Height);
    }

    static void DrawTrack(Graphics g, Track t)
    {
        if (t.Cover != null) DrawBackdrop(g, t.Cover);

        var box = new Rectangle(28, 44, 290, 290);
        using (var path = Rounded(box, 16))
        {
            var state = g.Save();
            g.SetClip(path, CombineMode.Intersect);
            if (t.Cover != null) g.DrawImage(t.Cover, box, CoverArea(t.Cover.Size), GraphicsUnit.Pixel);
            else { using var b = new SolidBrush(Color.FromArgb(45, 50, 58)); g.FillRectangle(b, box); Text(g, "♪", 130, FontStyle.Regular, Grey, box, 1, true); }
            g.Restore(state);
        }

        if (t.Icon != null) g.DrawImage(t.Icon, new Rectangle(560, 14, 52, 52));

        float h = Text(g, t.Title, 40, FontStyle.Bold, Color.White, new RectangleF(338, 76, 280, 170), 3);
        Text(g, t.Artist, 28, FontStyle.Regular, Grey, new RectangleF(338, 76 + h + 12, 280, 80), 2);

        DrawProgress(g, t, 376);
    }

    static void DrawProgress(Graphics g, Track t, int y)
    {
        var bar = new Rectangle(28, y, 584, 10);
        int ty = y + 24;
        double f = t.Length > TimeSpan.Zero ? Math.Clamp(t.Position / t.Length, 0, 1) : 0;
        if (t.Length > TimeSpan.Zero)
            using (var b = new SolidBrush(Color.FromArgb(80, 255, 255, 255))) using (var p = Rounded(bar, 5)) g.FillPath(b, p);
        if (f * bar.Width >= 10)
            using (var b = new SolidBrush(Green)) using (var p = Rounded(bar with { Width = (int)(f * bar.Width) }, 5)) g.FillPath(b, p);

        if (t.Length > TimeSpan.Zero)
        {
            Text(g, Time(t.Position), 26, FontStyle.Regular, Color.White, new RectangleF(26, ty, 140, 40), 1);
            using var sf = new StringFormat { Alignment = StringAlignment.Far };
            using var font = new Font("Segoe UI", 26, GraphicsUnit.Pixel);
            g.DrawString(Time(t.Length), font, Brushes.White, new RectangleF(474, ty, 140, 40), sf);
        }
        Text(g, t.Playing ? DateTime.Now.ToString("HH:mm") : "Duraklatıldı", 26, FontStyle.Regular, Grey, new RectangleF(220, ty, 200, 40), 1, true);
    }

    /// Largest centred square. YouTube's 4:3 thumbnails carry black bars around a 16:9 picture; those are cut first.
    public static Rectangle CoverArea(Size s)
    {
        int h = s.Width * 3 == s.Height * 4 ? s.Width * 9 / 16 : s.Height;
        int side = Math.Min(s.Width, h);
        return new((s.Width - side) / 2, (s.Height - side) / 2, side, side);
    }

    static void DrawClock(Graphics g)
    {
        Text(g, DateTime.Now.ToString("HH:mm"), 150, FontStyle.Bold, Color.White, new RectangleF(0, 90, 640, 210), 1, true);
        Text(g, DateTime.Now.ToString("d MMMM dddd", new System.Globalization.CultureInfo("tr-TR")), 36, FontStyle.Regular, Grey, new RectangleF(0, 310, 640, 60), 1, true);
    }

    // Shrinking to a few pixels and stretching back is a cheap blur.
    static void DrawBackdrop(Graphics g, Image cover)
    {
        using var tiny = new Bitmap(8, 8);
        using (var tg = Graphics.FromImage(tiny))
        {
            tg.InterpolationMode = InterpolationMode.HighQualityBicubic;
            tg.DrawImage(cover, 0, 0, 8, 8);
        }
        g.DrawImage(tiny, new Rectangle(-120, -200, 880, 880));
        using var dark = new SolidBrush(Color.FromArgb(150, 0, 0, 0));
        g.FillRectangle(dark, -1, -1, 642, 482);
    }

    static float Text(Graphics g, string s, float px, FontStyle style, Color color, RectangleF r, int lines, bool center = false)
    {
        // Shrink until the longest word fits, otherwise GDI+ splits it mid-word.
        for (; px > 20; px -= 2)
        {
            using var probe = new Font("Segoe UI", px, style, GraphicsUnit.Pixel);
            if (s.Split(' ').Max(w => g.MeasureString(w, probe).Width) <= r.Width) break;
        }
        using var font = new Font("Segoe UI", px, style, GraphicsUnit.Pixel);
        using var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.LineLimit };
        if (center) { sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center; }
        else r.Height = Math.Min(r.Height, font.GetHeight(g) / Scale * lines + 4);
        using var b = new SolidBrush(color);
        g.DrawString(s, font, b, r, sf);
        return g.MeasureString(s, font, r.Size, sf).Height;
    }

    static string Time(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");

    public static GraphicsPath Rounded(Rectangle r, int rad)
    {
        var p = new GraphicsPath();
        int d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}
