using Windows.Media.Control;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Manager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;

static class Program
{
    static readonly string LogFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MuzikEkrani.log");

    [STAThread]
    static void Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); // window positions must be real pixels
        if (args is ["--test", var dir, ..]) { SelfTest(dir, live: args.Contains("live")); return; }

        using var once = new Mutex(true, "MuzikEkrani", out bool first);
        if (!first) return;
        File.WriteAllText(LogFile, "");

        using var stop = new CancellationTokenSource();
        var menu = new ContextMenuStrip();
        menu.Items.Add("Çıkış", null, (_, _) => Application.Exit());
        using var tray = new NotifyIcon { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!), Text = "Müzik Ekranı", ContextMenuStrip = menu, Visible = true };

        var worker = Task.Run(() => Loop(tray, stop.Token));
        Application.Run();
        stop.Cancel();
        worker.Wait(5000); // lets the panel receive its stop bytes
    }

    static async Task Loop(NotifyIcon tray, CancellationToken ct)
    {
        string lastError = "";
        var player = new NowPlaying();
        var youtube = new YouTubeWindow();
        Track? track = null;
        _ = Repeat(200, async () => track = await player.Get(youtube.Slider), ct);
        _ = Repeat(1000, () => { youtube.Locate(track is { IsYouTube: true } t ? t.Title : null); return Task.CompletedTask; }, ct);
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var lcd = new Lcd();
                Log("Bağlandı: " + lcd.Info);
                lastError = "";
                while (!ct.IsCancellationRequested)
                {
                    long start = Environment.TickCount64;
                    var t = track;
                    using var video = t is { IsYouTube: true, Playing: true } ? youtube.Grab(Screen.VideoSize) : null;
                    lcd.Send(Screen.Render(t, video));
                    int left = (video != null ? 33 : 200) - (int)(Environment.TickCount64 - start);
                    if (left > 0) await Task.Delay(left, CancellationToken.None);
                }
            }
            catch (Exception e)
            {
                var msg = e is UnauthorizedAccessException ? "Ekran başka bir programda açık. Ocypus Display'i kapat." : e.Message;
                if (msg != lastError)
                {
                    Log(e.ToString());
                    tray.ShowBalloonTip(5000, "Müzik Ekranı", msg, ToolTipIcon.Warning);
                }
                lastError = msg;
                await Task.Delay(2000, CancellationToken.None);
            }
        }
    }

    static async Task Repeat(int ms, Func<Task> work, CancellationToken ct)
    {
        string last = "";
        while (!ct.IsCancellationRequested)
        {
            try { await work(); }
            catch (Exception e) { if (e.Message != last) Log(e.ToString()); last = e.Message; }
            await Task.Delay(ms, CancellationToken.None);
        }
    }

    static readonly object LogLock = new();
    static void Log(string s) { lock (LogLock) File.AppendAllText(LogFile, $"{DateTime.Now:HH:mm:ss} {s}\r\n"); }

    /// Checks the logic and writes sample frames; with live, also what is playing right now.
    static void SelfTest(string dir, bool live)
    {
        Directory.CreateDirectory(dir);
        if (!Lcd.Packet(6).SequenceEqual(new byte[] { 0x55, 0xAA, 7, 0, 6, 0x0C, 1 })) throw new Exception("packet");
        using var cover = new Bitmap(300, 300);
        using (var g = Graphics.FromImage(cover))
        using (var back = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, 300, 300), Color.MediumVioletRed, Color.DarkOrange, 45f))
        {
            g.FillRectangle(back, 0, 0, 300, 300);
            g.FillEllipse(Brushes.MidnightBlue, 60, 60, 180, 180);
            g.FillEllipse(Brushes.Gold, 120, 120, 60, 60);
        }
        void Save(string n, Track? t)
        {
            var j = Screen.Render(t);
            if (j.Length > 75 * 1024) throw new Exception("frame too big");
            File.WriteAllBytes(Path.Combine(dir, n + ".jpg"), j);
        }
        Save("t1", new("Örnek Şarkı", "Örnek Sanatçı", cover, TimeSpan.FromSeconds(83), TimeSpan.FromSeconds(214), true));
        Save("t2", new("Çok Uzun Bir Şarkı Adı (feat. Başka Biri) - 2011 Yeniden Düzenlenmiş Sürüm", "Birinci Sanatçı, İkinci Sanatçı, Üçüncü Sanatçı", null, TimeSpan.Zero, TimeSpan.Zero, false));
        Save("t3", null);
        foreach (var (n, id, title) in new[] { ("spotify", "SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", "x"), ("apple", "AppleInc.AppleMusicWin_nzyj5cx40ttqa!App", "x"), ("youtube", "MSEdge", "~no window has this") })
            Save(n, new("Örnek Şarkı", "Örnek Sanatçı", cover, TimeSpan.FromSeconds(83), TimeSpan.FromSeconds(214), true, Icons.For(id, title)));

        void Check(bool ok, string what) { if (!ok) throw new Exception(what); }
        Check(Icons.For("MSEdge", "~no window has this") == Icons.YouTube, "background tab counts as YouTube");
        Check(Icons.IsYouTube("Şarkı", ["Şarkı - YouTube — Mozilla Firefox"]), "youtube tab");
        Check(!Icons.IsYouTube("Şarkı", ["Şarkı | SoundCloud - Microsoft Edge"]), "other site");
        Check(Screen.CoverArea(new(480, 360)) == new Rectangle(105, 45, 270, 270), "4:3 cover");
        Check(Screen.CoverArea(new(1280, 720)) == new Rectangle(280, 0, 720, 720), "16:9 cover");
        Check(NowPlaying.Pick([("a", false), ("b", true)], "a") == 1, "playing beats paused");
        Check(NowPlaying.Pick([("a", true), ("b", true)], "b") == 1, "stay on current");
        Check(NowPlaying.Pick([("a", false), ("b", false)], "b") == 1, "keep last when all paused");
        Check(NowPlaying.Pick([], "b") == -1, "none");
        Check(Winamp.Split("Sanatçı - Şarkı - Canlı") == ("Sanatçı", "Şarkı - Canlı"), "winamp artist and title");
        Check(Winamp.Split("a-b-c") == ("", "a-b-c"), "winamp title only");
        Check(Screen.VideoArea(new(10, 20, 1920, 1080)) == new Rectangle(250, 20, 1440, 1080), "16:9 fills the panel");
        Check(Screen.VideoArea(new(0, 0, 400, 1000)) == new Rectangle(0, 0, 400, 1000), "vertical video is not cut");

        TimeSpan S(double s) => TimeSpan.FromSeconds(s);
        var t0 = DateTime.UtcNow;
        var line = new Timeline();
        Check(line.Update("a", S(10), S(100), true, 1, (10, 100), t0) == (S(10), S(100)), "timeline normal");
        Check(line.Update("a", S(0), S(0), true, 1, (10, 100), t0 + S(2)) == (S(12), S(100)), "zero length keeps running");
        Check(line.Update("a", S(0), S(0), true, 1, (60, 100), t0 + S(3)) == (S(60), S(100)), "seek read from YouTube bar");
        Check(line.Update("a", S(0), S(0), true, 1, (60, 100), t0 + S(5)) == (S(62), S(100)), "stale bar ignored");
        Check(line.Update("a", S(0), S(0), false, 1, null, t0 + S(9)) == (S(62), S(100)), "paused stands still");
        Check(line.Update("b", S(0), S(0), true, 1, null, t0 + S(10)) == (S(0), S(0)), "new song resets");

        var now = live ? Task.Run(() => new NowPlaying().Get(null)).Result : null;
        if (live) Save("live", now);
        if (now is { IsYouTube: true })
        {
            var yt = new YouTubeWindow();
            Task.Run(() => yt.Locate(now.Title)).Wait();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Bitmap? shot = null;
            for (int i = 0; i < 20; i++) { shot?.Dispose(); shot = yt.Grab(Screen.VideoSize); }
            long grab = sw.ElapsedMilliseconds / 20;
            sw.Restart();
            byte[] frame = [];
            for (int i = 0; i < 20; i++) frame = Screen.Render(now, shot);
            File.WriteAllBytes(Path.Combine(dir, "video.jpg"), frame);
            File.WriteAllText(Path.Combine(dir, "video.txt"), $"slider={yt.Slider} shot={shot?.Size} grab={grab}ms render={sw.ElapsedMilliseconds / 20}ms bytes={frame.Length}");
        }
        File.WriteAllText(Path.Combine(dir, "ok.txt"), "OK");
    }
}

/// Reads "now playing" of any music program or browser from Windows, so no login or API key is needed.
sealed class NowPlaying
{
    Manager? _manager;
    string _coverKey = "";
    Image? _cover;
    DateTime _coverRetry, _coverSettled;
    string _lastApp = "";

    /// Index of the program to show: a playing one first, then the one already on screen.
    public static int Pick((string App, bool Playing)[] s, string last) =>
        Enumerable.Range(0, s.Length).OrderByDescending(i => s[i].Playing).ThenByDescending(i => s[i].App == last).FirstOrDefault(-1);

    static bool IsPlaying(Session s) => s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

    readonly Timeline _timeline = new();
    readonly Winamp _winamp = new();

    public async Task<Track?> Get((double Value, double Max)? slider)
    {
        _manager ??= await Manager.RequestAsync();
        try
        {
            var all = _manager.GetSessions().ToArray();
            var apps = all.Select(x => (x.SourceAppUserModelId, IsPlaying(x))).ToList();
            var winamp = _winamp.State();
            if (winamp is bool on) apps.Add((Winamp.App, on));
            int i = Pick(apps.ToArray(), _lastApp);
            if (i < 0) return null;
            if (i == all.Length)
            {
                _lastApp = Winamp.App;
                return await _winamp.Get(winamp == true);
            }
            var s = all[i];
            var app = _lastApp = s.SourceAppUserModelId;
            var p = await s.TryGetMediaPropertiesAsync();
            if (string.IsNullOrEmpty(p?.Title)) return null;

            var key = app + "\n" + p.Title + "\n" + p.Artist + "\n" + p.AlbumTitle;
            var now = DateTime.UtcNow;
            bool changed = key != _coverKey;
            // Programs publish the cover slightly after the title, so look again for a few seconds.
            if (changed || (now > _coverRetry && (_cover == null || now < _coverSettled)))
            {
                var cover = await LoadCover(p);
                if (changed || cover != null) _cover = cover; // not disposed: the drawing thread may still use the old one
                if (changed) _coverSettled = now.AddSeconds(5);
                _coverKey = key;
                _coverRetry = now.AddSeconds(1);
            }

            var t = s.GetTimelineProperties();
            bool playing = IsPlaying(s);
            // Windows only reports the position now and then; fill in the time since.
            double rate = s.GetPlaybackInfo().PlaybackRate is double r and > 0 ? r : 1;
            var reported = t.Position + (playing ? (DateTimeOffset.Now - t.LastUpdatedTime) * rate : TimeSpan.Zero);
            var (pos, length) = _timeline.Update(key, reported, t.EndTime, playing, rate, slider, now);
            // Apple Music reports "artist — album" as the artist.
            var artist = app.Contains("AppleMusic") ? p.Artist.Split(" — ")[0] : p.Artist;
            return new(p.Title, artist, _cover, pos, length, playing, Icons.For(app, p.Title));
        }
        catch (System.Runtime.InteropServices.COMException) { return null; } // program closed mid-read
    }

    static async Task<Image?> LoadCover(GlobalSystemMediaTransportControlsSessionMediaProperties p)
    {
        if (p.Thumbnail == null) return null;
        try
        {
            using var ras = await p.Thumbnail.OpenReadAsync();
            using var ms = new MemoryStream();
            await ras.AsStreamForRead().CopyToAsync(ms);
            using var img = Image.FromStream(ms);
            return new Bitmap(img);
        }
        catch { return null; } // a missing cover must not blank the screen
    }
}
