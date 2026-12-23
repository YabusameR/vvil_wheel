using System; using System.Net.WebSockets; using System.Text; using System.Threading; using System.Threading.Tasks;
static class T {
  static void Ok(bool b, string m) { if (!b) throw new Exception("FAILED: " + m); }
  static async Task Main() {
    Ok(Telemetry.Parse("1,NaN,0,0,0") == null && Telemetry.Parse("x") == null && Telemetry.Parse("1,5,0,10,0").Sat == 1, "parse");
    var k = new Tuning { Strength = 1, Center = 1, Road = 1 }; var m = new ForceModel(); double f = 0, prev = 0, max = 0, jump = 0; var r = new Random(1);
    for (int i = 0; i < 20000; i++) { var t = new Telemetry { Active = true, Sat = r.NextDouble() * 2 - 1, Detail = r.NextDouble() * 2 - 1, Speed = 60, Shake = 1 }; f = m.Step(t, r.NextDouble() * 2 - 1, k, 0.004); max = Math.Max(max, Math.Abs(f)); jump = Math.Max(jump, Math.Abs(f - prev)); prev = f; }
    Ok(max <= 0.8 + 1e-9, "limit " + max); Ok(jump <= 0.113, "slew " + jump);
    for (int i = 0; i < 200; i++) f = m.Step(null, 1, k, 0.004); Ok(Math.Abs(f) < 0.001, "fades to zero without telemetry");
    m = new ForceModel(); for (int i = 0; i < 100; i++) f = m.Step(new Telemetry { Active = true, Speed = 20 }, 0.5, new Tuning(), 0.004); Ok(f < 0, "wheel turned right is pulled left");
    m = new ForceModel(); for (int i = 0; i < 100; i++) f = m.Step(new Telemetry { Active = true, Speed = 20, Sat = 0.5 }, 0, new Tuning(), 0.004); Ok(f > 0.1, "sat sign");
    string got = null; int n = 0; var l = new GameLink { OnText = s => { got = s; n++; }, Status = () => "ハンコンにつながりました" }; l.Start(); var u = new Uri("ws://127.0.0.1:38765");
    using (var bad = new ClientWebSocket()) { bad.Options.SetRequestHeader("Origin", "https://evil.example"); bool refused = false; try { await bad.ConnectAsync(u, default); } catch (WebSocketException) { refused = true; } Ok(refused, "other origins refused"); }
    using (var ws = new ClientWebSocket()) { ws.Options.SetRequestHeader("Origin", GameLink.Origin); await ws.ConnectAsync(u, default);
      for (int i = 0; i < 300; i++) await ws.SendAsync(Encoding.ASCII.GetBytes("1,0.25,0," + i + ",0"), WebSocketMessageType.Text, true, default);
      var b = new byte[500]; var x = await ws.ReceiveAsync(b, default); Ok(Encoding.UTF8.GetString(b, 0, x.Count) == "ハンコンにつながりました", "status"); await Task.Delay(200); Ok(n == 300 && got.Contains("299") && l.Connected, "300 frames"); ws.Abort(); }
    await Task.Delay(300); Ok(!l.Connected && got == "0,0,0,0,0", "release on disconnect"); Console.WriteLine("core ok, max " + max.ToString("F2"));
  } }
