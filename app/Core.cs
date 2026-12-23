// ハンコンや画面に触らない部分(力の計算と、ゲームとの通信)。Linux でもテストできるように分けてある
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

/// <summary>ゲームから1フレームに1回届く値。</summary>
public sealed class Telemetry
{
    public bool Active; public double Sat, Detail, Speed, Shake;

    /// <summary>"1,sat,detail,speed,shake" を読む。おかしな値なら null。</summary>
    public static Telemetry Parse(string s)
    {
        var p = (s ?? "").Split(',');
        if (p.Length != 5) return null;
        var v = new double[5];
        for (int i = 0; i < 5; i++)
            if (!double.TryParse(p[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i]) || double.IsNaN(v[i]) || double.IsInfinity(v[i])) return null;
        return new Telemetry { Active = v[0] == 1, Sat = Clamp(v[1], -1, 1), Detail = Clamp(v[2], -1, 1), Speed = Clamp(v[3], 0, 150), Shake = Clamp(v[4], 0, 1) };
    }
    public static double Clamp(double v, double lo, double hi) { return v < lo ? lo : v > hi ? hi : v; }
}

public sealed class Tuning
{
    public double Strength = 0.5, Center = 0.25, Road = 0.5, Damper = 0.3;
}

/// <summary>ハンドルに出す力を決める。正の値 = 右へ回す力。戻り値は -1〜1。</summary>
public sealed class ForceModel
{
    public const double Limit = 0.8;   // 設定が最大でも、ハンコンの最大の力の8割まで
    double smooth, output, phase;

    public double Step(Telemetry t, double wheel, Tuning k, double dt)
    {
        double want = 0;
        if (t != null && t.Active)
        {
            double moving = Math.Min(1, t.Speed / 6);
            want = t.Sat * 0.9 + t.Detail * 0.5 * k.Road;
            want -= Telemetry.Clamp(wheel * 2.5, -1, 1) * k.Center * (0.3 + 0.7 * moving);
        }
        smooth += (want - smooth) * Math.Min(1, dt * 80);
        double f = Telemetry.Clamp(smooth, -1, 1) * k.Strength;
        if (t != null && t.Active && t.Shake > 0)
        {
            phase += dt * 2 * Math.PI * Telemetry.Clamp(8 + t.Speed * 0.6, 8, 32);
            f += (Math.Sin(phase) * 0.7 + Math.Sin(phase * 0.37) * 0.3) * t.Shake * k.Road * 0.35 * k.Strength;
        }
        f = Telemetry.Clamp(f, -1, 1) * Limit;
        // 急に大きな力が出ないように、変化の速さを抑える(0から最大まで約0.03秒)
        double step = dt * 28;
        output += Telemetry.Clamp(f - output, -step, step);
        return output;
    }
}

/// <summary>自分のPCのゲーム画面とだけつながる、小さな WebSocket サーバー。</summary>
public sealed class GameLink
{
    public const int Port = 38765;
    public const string Origin = "https://cfx-nui-vvil_wheel";
    public Action<string> OnText = delegate { };
    public Func<string> Status = () => "";
    public volatile bool Connected;
    TcpListener listener;

    public void Start()
    {
        listener = new TcpListener(IPAddress.Loopback, Port);
        listener.Start();
        new Thread(Accept) { IsBackground = true }.Start();
    }
    public void Stop() { try { listener.Stop(); } catch { } }

    void Accept()
    {
        while (true)
        {
            TcpClient c;
            try { c = listener.AcceptTcpClient(); } catch { return; }
            new Thread(() => { using (c) { try { c.NoDelay = true; Talk(c.GetStream()); } catch (Exception) { } } }) { IsBackground = true }.Start();
        }
    }

    void Talk(NetworkStream s)
    {
        s.ReadTimeout = 5000;
        s.WriteTimeout = 2000;
        var head = new StringBuilder();
        while (head.Length < 8192)
        {
            int b = s.ReadByte();
            if (b < 0) return;
            head.Append((char)b);
            if (b == '\n' && head.ToString().EndsWith("\r\n\r\n")) break;
        }
        var h = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in head.ToString().Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries))
        {
            int i = line.IndexOf(':');
            if (i > 0) h[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
        }
        // ほかのWebページやアプリからの接続は断る
        if (!h.TryGetValue("Origin", out var origin) || origin != Origin || !h.TryGetValue("Sec-WebSocket-Key", out var key))
        {
            var no = Encoding.ASCII.GetBytes("HTTP/1.1 403 Forbidden\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
            s.Write(no, 0, no.Length);
            return;
        }
        string accept;
        using (var sha = SHA1.Create()) accept = Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
        var ok = Encoding.ASCII.GetBytes("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: " + accept + "\r\n\r\n");
        s.Write(ok, 0, ok.Length);
        Connected = true;
        try
        {
            var next = DateTime.UtcNow;
            while (true)
            {
                int op = Frame(s, out var body);
                if (op == 8) return;
                if (op == 9) Send(s, 10, body);
                if (op == 1) OnText(Encoding.UTF8.GetString(body));
                if (DateTime.UtcNow >= next) { next = DateTime.UtcNow.AddSeconds(1); Send(s, 1, Encoding.UTF8.GetBytes(Status())); }
            }
        }
        finally { Connected = false; OnText("0,0,0,0,0"); }
    }

    static byte[] Take(Stream s, int n)
    {
        var b = new byte[n];
        for (int at = 0; at < n;) { int r = s.Read(b, at, n - at); if (r <= 0) throw new IOException("closed"); at += r; }
        return b;
    }

    static int Frame(Stream s, out byte[] body)
    {
        var h = Take(s, 2);
        int len = h[1] & 127;
        if ((h[0] & 128) == 0 || (h[1] & 128) == 0 || len == 127) throw new IOException("unsupported frame");
        if (len == 126) { var e = Take(s, 2); len = e[0] << 8 | e[1]; }
        if (len > 4096) throw new IOException("too long");
        var mask = Take(s, 4);
        body = Take(s, len);
        for (int i = 0; i < len; i++) body[i] ^= mask[i % 4];
        return h[0] & 15;
    }

    static void Send(Stream s, int op, byte[] body)
    {
        if (body.Length > 1000) return;
        var h = body.Length < 126 ? new[] { (byte)(128 | op), (byte)body.Length } : new[] { (byte)(128 | op), (byte)126, (byte)(body.Length >> 8), (byte)body.Length };
        var all = new byte[h.Length + body.Length];
        h.CopyTo(all, 0); body.CopyTo(all, h.Length);
        s.Write(all, 0, all.Length);
    }
}
