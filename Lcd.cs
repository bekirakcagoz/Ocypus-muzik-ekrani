using System.IO.Ports;
using System.Text;
using Microsoft.Win32;

/// Ocypus LCD (USB 33C3:7789). Protocol as used by Ocypus Display 1.0.58.
sealed class Lcd : IDisposable
{
    const byte CmdInfo = 6, CmdLive = 17;
    readonly SerialPort _port;
    DateTime _lastLive;

    public string Info { get; }

    public Lcd()
    {
        // The panel stays silent unless DTR/RTS are asserted.
        _port = new SerialPort(FindPort(), 2_000_000) { DtrEnable = true, RtsEnable = true, WriteTimeout = 3000 };
        try
        {
            _port.Open();
            Thread.Sleep(500);
            _port.DiscardInBuffer();
            Write(Packet(CmdInfo));
            Info = ReadInfo();
        }
        catch { _port.Dispose(); throw; }
    }

    public void Send(byte[] jpeg)
    {
        // The panel leaves live mode unless this is repeated; the vendor app does it every 1.5 s.
        if (DateTime.UtcNow - _lastLive > TimeSpan.FromSeconds(1.5))
        {
            Write(Packet(CmdLive));
            _lastLive = DateTime.UtcNow;
        }
        Write(jpeg);
    }

    /// 55 AA | total length (LE16) | command | data | byte sum (LE16)
    public static byte[] Packet(byte cmd, params byte[] data)
    {
        int len = data.Length + 7;
        byte[] body = [0x55, 0xAA, (byte)len, (byte)(len >> 8), cmd, .. data];
        int sum = body.Sum(b => b);
        return [.. body, (byte)sum, (byte)(sum >> 8)];
    }

    void Write(byte[] b) => _port.Write(b, 0, b.Length);

    string ReadInfo()
    {
        var sb = new StringBuilder();
        var end = DateTime.UtcNow.AddSeconds(3);
        while (DateTime.UtcNow < end)
        {
            sb.Append(_port.ReadExisting());
            var s = sb.ToString();
            int a = s.IndexOf('{'), z = s.LastIndexOf('}');
            if (a >= 0 && z > a && s[a..(z + 1)] is var json && json.Count(c => c == '{') == json.Count(c => c == '}'))
                return json;
            Thread.Sleep(50);
        }
        throw new TimeoutException("Ekran yanıt vermedi.");
    }

    static string FindPort()
    {
        var active = SerialPort.GetPortNames();
        using var root = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\USB\VID_33C3&PID_7789");
        foreach (var id in root?.GetSubKeyNames() ?? [])
        {
            using var k = root!.OpenSubKey(id + @"\Device Parameters");
            if (k?.GetValue("PortName") is string p && active.Contains(p)) return p;
        }
        throw new IOException("Ocypus ekranı bulunamadı.");
    }

    public void Dispose()
    {
        try { Write([0xFF, 0xD9, 0xFF, 0xD9]); } catch { /* cable may already be gone */ }
        try { _port.Dispose(); } catch { }
    }
}
