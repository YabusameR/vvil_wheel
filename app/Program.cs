using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using SharpDX.DirectInput;

/// <summary>ハンコンに力を出す部分(DirectInput)。すべて専用のスレッドで動かす。</summary>
sealed class WheelDriver
{
    public readonly Tuning Tune = new Tuning();
    public volatile string State = "準備中";
    public volatile bool Reversed;
    public volatile Telemetry Last;
    long lastAt;
    readonly IntPtr window;
    readonly object gate = new object();
    Guid wanted; bool change, probe; volatile bool run = true;
    Thread thread;
    public Action<bool, string> ProbeDone = delegate { };

    public WheelDriver(IntPtr w) { window = w; }
    public void Feed(string s) { var t = Telemetry.Parse(s); if (t != null) { Last = t; Interlocked.Exchange(ref lastAt, Stopwatch.GetTimestamp()); } }
    public void Select(Guid g) { lock (gate) { wanted = g; change = true; } }
    public void Probe() { lock (gate) probe = true; }
    public void Start() { thread = new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.AboveNormal }; thread.Start(); }
    public void Stop() { run = false; thread?.Join(1500); }

    public static List<DeviceInstance> List()
    {
        using (var di = new DirectInput())
            return di.GetDevices(DeviceClass.GameControl, DeviceEnumerationFlags.AttachedOnly | DeviceEnumerationFlags.ForceFeedback).ToList();
    }

    static EffectParameters Base(TypeSpecificParameters p) => new EffectParameters
    { Duration = -1, Flags = EffectFlags.Cartesian | EffectFlags.ObjectOffsets, Gain = 10000, TriggerButton = -1, Axes = new[] { 0 }, Directions = new[] { 1 }, Parameters = p };

    static ConditionSet Damp(double v)
    {
        int c = (int)(Telemetry.Clamp(v, 0, 1) * 10000);
        return new ConditionSet { Conditions = new[] { new Condition { PositiveCoefficient = c, NegativeCoefficient = c, PositiveSaturation = 10000, NegativeSaturation = 10000 } } };
    }

    void Loop()
    {
        DirectInput di = null; Joystick dev = null; Effect force = null, damper = null;
        var model = new ForceModel();
        int sent = int.MinValue; double sentDamp = -1; long retry = 0;
        Action close = () =>
        {
            try { if (force != null) { force.SetParameters(new EffectParameters { Parameters = new ConstantForce { Magnitude = 0 } }, EffectParameterFlags.TypeSpecificParameters); force.Stop(); } } catch { }
            try { damper?.Stop(); } catch { }
            try { force?.Dispose(); damper?.Dispose(); dev?.Unacquire(); dev?.Dispose(); } catch { }
            force = null; damper = null; dev = null; sent = int.MinValue; sentDamp = -1;
        };
        var clock = Stopwatch.StartNew(); double before = 0;
        while (run)
        {
            Thread.Sleep(4);
            double now = clock.Elapsed.TotalSeconds, dt = Math.Min(0.05, now - before); before = now;
            try
            {
                Guid id; bool doProbe;
                lock (gate) { id = wanted; if (change) { change = false; close(); retry = 0; } doProbe = probe; probe = false; }
                if (id == Guid.Empty) { State = "ハンコンを選んでください"; if (doProbe) ProbeDone(false, "先にハンコンを選んでください。"); continue; }
                if (dev == null)
                {
                    if (doProbe) ProbeDone(false, "ハンコンにつながっていません。");
                    if (clock.ElapsedMilliseconds < retry) continue;
                    retry = clock.ElapsedMilliseconds + 2000;
                    if (di == null) di = new DirectInput();
                    dev = new Joystick(di, id);
                    dev.SetCooperativeLevel(window, CooperativeLevel.Exclusive | CooperativeLevel.Background);
                    try { dev.Properties.AutoCenter = false; } catch { }
                    dev.Acquire();
                    force = new Effect(dev, EffectGuid.ConstantForce, Base(new ConstantForce { Magnitude = 0 }));
                    force.Start();
                    // ダンパー(重さ)は、対応していないハンコンもある
                    try { damper = new Effect(dev, EffectGuid.Damper, Base(Damp(0))); damper.Start(); } catch { damper = null; }
                    State = "ハンコンにつながりました";
                }
                dev.Poll();
                double x = (dev.GetCurrentState().X - 32767.5) / 32767.5;
                if (doProbe) { Direction(dev, force); before = clock.Elapsed.TotalSeconds; sent = int.MinValue; continue; }
                bool live = (Stopwatch.GetTimestamp() - Interlocked.Read(ref lastAt)) / (double)Stopwatch.Frequency < 0.25;
                var t = live ? Last : null;
                double f = model.Step(t, x, Tune, dt);
                int m = (int)(f * 10000) * (Reversed ? -1 : 1);
                if (m != sent) { force.SetParameters(new EffectParameters { Parameters = new ConstantForce { Magnitude = m } }, EffectParameterFlags.TypeSpecificParameters); sent = m; }
                double d = t != null && t.Active ? Tune.Damper * (t.Speed < 3 ? 1.0 : 0.5) : 0;
                if (damper != null && Math.Abs(d - sentDamp) > 0.03) { damper.SetParameters(new EffectParameters { Parameters = Damp(d) }, EffectParameterFlags.TypeSpecificParameters); sentDamp = d; }
            }
            catch (Exception e)
            {
                State = "つながりません（2秒ごとに試します）: " + e.Message.Split('\n')[0].Trim();
                Program.Log(e.ToString());
                close();
                retry = clock.ElapsedMilliseconds + 2000;
            }
        }
        close();
        di?.Dispose();
    }

    // 弱い力をかけて、ハンドルがどちらへ動くかを見る。大きく動いたら、すぐやめる
    void Direction(Joystick dev, Effect force)
    {
        Func<int> at = () => { dev.Poll(); return dev.GetCurrentState().X; };
        Action<int> push = v => force.SetParameters(new EffectParameters { Parameters = new ConstantForce { Magnitude = v } }, EffectParameterFlags.TypeSpecificParameters);
        push(0);
        Thread.Sleep(200);
        int start = at(), moved = 0;
        try
        {
            foreach (int power in new[] { 1200, 2000, 3000 })
            {
                push(power);
                for (int i = 0; i < 40 && Math.Abs(moved) < 700; i++) { Thread.Sleep(10); moved = at() - start; }
                if (Math.Abs(moved) >= 700) break;
            }
        }
        finally { push(0); }
        if (Math.Abs(moved) < 700) { ProbeDone(false, "ハンドルが動きませんでした。手を離して、もう一度試してください。ハンコンの電源と、付属ソフトの力の設定も確かめてください。"); return; }
        Reversed = moved < 0;
        ProbeDone(true, "力の向きを確かめました。");
    }
}

sealed class MainForm : Form
{
    readonly ComboBox devices = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 270 };
    readonly Label state = new Label { AutoSize = false, Width = 430, Height = 48 };
    readonly Label game = new Label { AutoSize = false, Width = 430, Height = 24 };
    readonly CheckBox reverse = new CheckBox { Text = "力の向きを逆にする", AutoSize = true };
    readonly WheelDriver driver; readonly GameLink link = new GameLink();
    readonly Dictionary<string, string> saved = Settings.Load();
    List<DeviceInstance> found = new List<DeviceInstance>();
    bool filling;

    public MainForm()
    {
        Text = "VVIL Wheel"; FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Yu Gothic UI", 10f); ClientSize = new Size(470, 500); StartPosition = FormStartPosition.CenterScreen;
        driver = new WheelDriver(Handle);
        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(14) };
        Controls.Add(flow);
        var top = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0) };
        var again = new Button { Text = "探し直す", AutoSize = true };
        top.Controls.Add(new Label { Text = "ハンコン", AutoSize = true, Margin = new Padding(3, 7, 6, 0) }); top.Controls.Add(devices); top.Controls.Add(again);
        flow.Controls.Add(top); flow.Controls.Add(state); flow.Controls.Add(game);
        Slider(flow, "力の強さ", "strength", driver.Tune.Strength, v => driver.Tune.Strength = v);
        Slider(flow, "まっすぐに戻る力", "center", driver.Tune.Center, v => driver.Tune.Center = v);
        Slider(flow, "路面の振動", "road", driver.Tune.Road, v => driver.Tune.Road = v);
        Slider(flow, "ハンドルの重さ", "damper", driver.Tune.Damper, v => driver.Tune.Damper = v);
        var test = new Button { Text = "力の向きを自動で確かめる", AutoSize = true };
        flow.Controls.Add(test); flow.Controls.Add(reverse);
        flow.Controls.Add(new Label { Text = "ゲーム中は、この画面を開いたままにしてください（最小化できます）。", AutoSize = true, Margin = new Padding(3, 10, 3, 0) });

        reverse.Checked = driver.Reversed = Settings.Get(saved, "reversed", 0) == 1;
        reverse.CheckedChanged += (s, e) => { driver.Reversed = reverse.Checked; Save("reversed", reverse.Checked ? "1" : "0"); };
        again.Click += (s, e) => Fill();
        devices.SelectedIndexChanged += (s, e) =>
        {
            if (filling || devices.SelectedIndex < 0) return;
            Save("device", found[devices.SelectedIndex].InstanceGuid.ToString());
            driver.Select(found[devices.SelectedIndex].InstanceGuid);
        };
        test.Click += (s, e) =>
        {
            if (MessageBox.Show(this, "ハンドルが自動で少し動きます。\nハンドルから手を離し、まわりに物がないことを確かめてください。", "力の向き", MessageBoxButtons.OKCancel) == DialogResult.OK) { test.Enabled = false; driver.Probe(); }
        };
        driver.ProbeDone = (ok, text) => BeginInvoke((Action)(() => { test.Enabled = true; if (ok) reverse.Checked = driver.Reversed; MessageBox.Show(this, text, "力の向き"); }));
        var timer = new System.Windows.Forms.Timer { Interval = 500 };
        timer.Tick += (s, e) => { state.Text = driver.State; game.Text = link.Connected ? "ゲーム: つながっています" : "ゲーム: つながっていません（ゲーム内の /wheel でハンコンを使う設定に）"; };
        timer.Start();
        link.OnText = driver.Feed;
        link.Status = () => driver.State;
        Shown += (s, e) =>
        {
            driver.Start();
            try { link.Start(); } catch (Exception x) { Program.Log(x.ToString()); MessageBox.Show(this, "ゲームとの通信を始められませんでした。\n" + x.Message, "VVIL Wheel"); }
            Fill();
        };
        FormClosing += (s, e) => { link.Stop(); driver.Stop(); };
    }

    void Save(string k, string v) { saved[k] = v; Settings.Save(saved); }

    void Slider(Control to, string label, string key, double start, Action<double> set)
    {
        double v = Settings.Get(saved, key, start);
        v = Telemetry.Clamp(v, 0, 1);
        var row = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0) };
        var bar = new TrackBar { Minimum = 0, Maximum = 100, TickFrequency = 10, Width = 230, Value = (int)Math.Round(v * 100) };
        var num = new Label { Text = bar.Value + "%", Width = 50, Margin = new Padding(3, 8, 3, 0) };
        row.Controls.Add(new Label { Text = label, Width = 130, Margin = new Padding(3, 8, 3, 0) }); row.Controls.Add(bar); row.Controls.Add(num);
        set(v);
        bar.ValueChanged += (s, e) => { num.Text = bar.Value + "%"; set(bar.Value / 100.0); Save(key, (bar.Value / 100.0).ToString(CultureInfo.InvariantCulture)); };
        to.Controls.Add(row);
    }

    void Fill()
    {
        filling = true;
        try { found = WheelDriver.List(); } catch (Exception e) { found = new List<DeviceInstance>(); Program.Log(e.ToString()); }
        devices.Items.Clear();
        foreach (var d in found) devices.Items.Add(d.InstanceName.Trim('\0', ' '));
        saved.TryGetValue("device", out var last);
        int i = found.FindIndex(d => d.InstanceGuid.ToString() == last);
        if (i < 0 && found.Count == 1) i = 0;
        devices.SelectedIndex = i;
        filling = false;
        driver.Select(i >= 0 ? found[i].InstanceGuid : Guid.Empty);
        if (found.Count == 0) MessageBox.Show(this, "力を出せるハンコンが見つかりません。\n電源とUSBを確かめ、メーカーの付属ソフトを入れてから「探し直す」を押してください。", "VVIL Wheel");
    }
}

static class Settings
{
    public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VvilWheel");
    static string FilePath => Path.Combine(Dir, "settings.txt");
    public static Dictionary<string, string> Load()
    {
        var d = new Dictionary<string, string>();
        try { foreach (var l in File.ReadAllLines(FilePath)) { int i = l.IndexOf('='); if (i > 0) d[l.Substring(0, i)] = l.Substring(i + 1); } } catch { }
        return d;
    }
    public static double Get(Dictionary<string, string> d, string k, double or) => d.TryGetValue(k, out var s) && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : or;
    public static void Save(Dictionary<string, string> d)
    {
        try { Directory.CreateDirectory(Dir); File.WriteAllLines(FilePath, d.Select(x => x.Key + "=" + x.Value)); } catch { }
    }
}

static class Program
{
    static string last = ""; 
    public static void Log(string s)
    {
        if (s == last) return;
        last = s;
        try
        {
            Directory.CreateDirectory(Settings.Dir);
            var f = Path.Combine(Settings.Dir, "log.txt");
            if (File.Exists(f) && new FileInfo(f).Length > 200000) File.Delete(f);
            File.AppendAllText(f, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + s + "\r\n");
        }
        catch { }
    }

    [DllImport("winmm.dll")] static extern int timeBeginPeriod(int ms);

    [STAThread]
    static void Main()
    {
        using (var one = new Mutex(true, "VvilWheel", out bool first))
        {
            if (!first) { MessageBox.Show("VVIL Wheel は、もう動いています。", "VVIL Wheel"); return; }
            timeBeginPeriod(1);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
