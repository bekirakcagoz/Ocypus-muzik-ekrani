using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Windows.Storage;
using Windows.Storage.FileProperties;

/// Winamp does not report what it plays to Windows, so its own window messages are asked instead.
sealed class Winamp
{
    public const string App = "Winamp";
    const int IsPlaying = 104, OutputTime = 105, ListPos = 125, FileName = 214, ListTitle = 213;

    nint _window;
    string _key = "", _title = "", _artist = "", _exe = "";
    Image? _cover;

    /// Null when Winamp is closed or stopped, otherwise whether it plays (true) or is paused.
    public bool? State()
    {
        _window = FindWindow("Winamp v1.x", null);
        return _window == 0 ? null : Ask(0, IsPlaying) switch { 1 => true, 3 => false, _ => null };
    }

    /// The current song; call State first.
    public async Task<Track?> Get(bool playing)
    {
        int index = (int)Ask(0, ListPos);
        string file = Read(Ask(index, FileName)), listed = Read(Ask(index, ListTitle));
        if (file == "" && listed == "") return null;
        if (file + "\n" + listed is var key && key != _key)
        {
            var (title, artist, cover) = await Tags(file);
            (_artist, _title) = title != "" ? (artist, title) : Split(listed != "" ? listed : Path.GetFileNameWithoutExtension(file));
            _cover = cover; // the old one is not disposed: the drawing thread may still use it
            GetWindowThreadProcessId(_window, out int pid);
            using (var p = Process.GetProcessById(pid)) _exe = p.MainModule?.FileName ?? "";
            _key = key;
        }
        // Internet radio has no length (-1).
        var pos = TimeSpan.FromMilliseconds(Math.Max(0, (int)Ask(0, OutputTime)));
        var length = TimeSpan.FromSeconds(Math.Max(0, (int)Ask(1, OutputTime)));
        return new(_title, _artist, _cover, pos, length, playing, Icons.AppIcon(_exe));
    }

    /// Winamp lists songs as "artist - title".
    public static (string Artist, string Title) Split(string s) =>
        s.Split(" - ", 2) is [var artist, var title] ? (artist.Trim(), title.Trim()) : ("", s);

    static async Task<(string Title, string Artist, Image? Cover)> Tags(string path)
    {
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(path);
            var tags = await file.Properties.GetMusicPropertiesAsync();
            Image? cover = null;
            using (var t = await file.GetThumbnailAsync(ThumbnailMode.MusicView, 600))
                if (t is { Type: ThumbnailType.Image }) // otherwise it is only the icon of the file type
                {
                    using var ms = new MemoryStream();
                    await t.AsStreamForRead().CopyToAsync(ms);
                    using var img = Image.FromStream(ms);
                    cover = new Bitmap(img);
                }
            return (tags.Title.Trim(), tags.Artist.Trim(), cover);
        }
        catch { return ("", "", null); } // internet radio, or a file Windows cannot read: Winamp's own title is shown
    }

    nint Ask(int value, int question)
    {
        const int user = 0x400, abortIfHung = 2;
        return SendMessageTimeout(_window, user, value, question, abortIfHung, 500, out nint answer) == 0 ? 0 : answer;
    }

    /// Winamp answers text questions with an address in its own (32-bit) memory.
    string Read(nint answer)
    {
        long address = (uint)answer;
        if (address <= 1) return "";
        GetWindowThreadProcessId(_window, out int pid);
        const int vmRead = 0x10;
        nint process = OpenProcess(vmRead, false, pid);
        if (process == 0) return "";
        try
        {
            var text = new StringBuilder();
            var buffer = new byte[512];
            while (text.Length < 4096)
            {
                // Never across a page border: the next page may not be readable.
                int size = (int)Math.Min(buffer.Length, 4096 - address % 4096);
                if (!ReadProcessMemory(process, (nint)address, buffer, size, out _)) break;
                var part = Encoding.Unicode.GetString(buffer, 0, size);
                int end = part.IndexOf('\0');
                text.Append(end < 0 ? part : part[..end]);
                if (end >= 0) break;
                address += size;
            }
            return text.ToString();
        }
        finally { CloseHandle(process); }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindow(string cls, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint SendMessageTimeout(nint hwnd, int msg, nint w, nint l, int flags, int ms, out nint result);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(nint hwnd, out int pid);
    [DllImport("kernel32.dll")] static extern nint OpenProcess(int access, bool inherit, int pid);
    [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(nint process, nint address, byte[] buffer, nint size, out nint read);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(nint handle);
}
