using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;
using Newtonsoft.Json.Linq;
namespace Mueen {
static class Program {
  [STAThread] static int Main(string[] a) {
    var root = AppDomain.CurrentDomain.BaseDirectory; var user = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Mueen"); Directory.CreateDirectory(user); Log.File = Path.Combine(user, "log.txt");
    if (a.Contains("--check")) return Check(root, user);
    int af = Array.IndexOf(a, "--after"); if (af >= 0 && af + 1 < a.Length && int.TryParse(a[af + 1], out var old)) try { using (var p = Process.GetProcessById(old)) p.WaitForExit(8000); } catch (ArgumentException) { }
    using (var one = new Mutex(true, "Mueen.One", out bool first)) using (var wake = new EventWaitHandle(false, EventResetMode.AutoReset, "Mueen.Wake")) {
      if (!first) { wake.Set(); return 0; }
      Application.EnableVisualStyles(); Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException); Application.ThreadException += (o, e) => Log.Write("ui", e.Exception);
      string v = null; try { v = CoreWebView2Environment.GetAvailableBrowserVersionString(); } catch (WebView2RuntimeNotFoundException) { }
      if (string.IsNullOrEmpty(v)) { if (MessageBox.Show("يحتاج مُعين إلى مكوّن WebView2 المجاني من مايكروسوفت. هل تفتح صفحة تنزيله؟", "مُعين", MessageBoxButtons.YesNo, MessageBoxIcon.Information, 0, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign) == DialogResult.Yes) Process.Start("https://developer.microsoft.com/microsoft-edge/webview2/#download-section"); return 1; }
      Application.Run(new Main1(root, user, wake, a.Contains("--quiet"))); return 0;
    }
  }
  static int Check(string root, string user) { try { var t = new WordThread(); var s = new Assistant(Path.Combine(root, "data"), Path.Combine(root, "prompts"), Path.Combine(user, "claude"), new Settings(), new WordLink(t.Get, t.Run)); s.Loading.Wait(); var r = (JArray)s.Do("quran", new JObject { ["q"] = "ان مع العسر يسرا" }).Result; var h = (JArray)s.Do("hadith", new JObject { ["q"] = "انما الاعمال بالنيات" }).Result; var o = s.Do("open", new JObject()).Result; File.WriteAllText(Path.Combine(user, "check.txt"), r[0]["ref"] + "\n" + h[0]["ref"] + "\nword=" + o["word"] + "\near=" + Ear.Probe(Path.Combine(root, "data", "silero_vad.onnx"))); return 0; } catch (Exception e) { File.WriteAllText(Path.Combine(user, "check.txt"), e.ToString()); return 1; } }
}
class Main1 : ApplicationContext {
  class Keys1 : NativeWindow { public Action<int> Hit; public Keys1() { CreateHandle(new CreateParams()); } protected override void WndProc(ref Message m) { if (m.Msg == 0x312) Hit?.Invoke((int)m.WParam); base.WndProc(ref m); } }
  readonly string root, user; readonly Settings set; readonly WordThread th = new WordThread(); readonly WordLink word; Assistant asst; readonly ChipForm chip, voice; Ear ear; Talker talk; DateTime used = DateTime.UtcNow, seen = DateTime.UtcNow; bool warm; readonly WebForm panel; readonly NotifyIcon tray; readonly System.Windows.Forms.Timer tick; readonly Keys1 keys = new Keys1();
  bool hot, busy, ready; IntPtr wordWnd; string pulse = "", lastPara; int lastBase = -1; bool typed, holding, dying; DateTime quiet; readonly SynchronizationContext ui;
  public Main1(string root, string user, EventWaitHandle wake, bool quietStart) {
    this.root = root; this.user = user; var sf = Path.Combine(user, "settings.json"); bool firstRun = !File.Exists(sf); set = Settings.Load(sf); if (firstRun) set.Save(); word = new WordLink(th.Get, th.Run); chip = new ChipForm("chip.html", Handle); voice = new ChipForm("voice.html", Handle); panel = new WebForm("panel.html", 560, Handle); chip.Dead = voice.Dead = panel.Dead = Restart; ui = SynchronizationContext.Current;
    word.OnFocus = () => ui.Post(_ => { if (wordWnd != IntPtr.Zero) Native.SetForegroundWindow(wordWnd); }, null);
    var m = new ContextMenuStrip { RightToLeft = RightToLeft.Yes, Font = new Font("Segoe UI", 12) }; m.Items.Add("افتح مُعين", null, (o, e) => Open(null)); m.Items.Add("اكتب بالكلام", null, (o, e) => Key(2)); m.Items.Add("الإعدادات", null, (o, e) => Open(new JObject { ["tab"] = "set" })); m.Items.Add("إغلاق البرنامج", null, (o, e) => { tray.Visible = false; ExitThread(); });
    tray = new NotifyIcon { Icon = new Icon(Path.Combine(root, "app.ico")), Text = "مُعين: F9 للبحث، F8 للكتابة بالكلام", Visible = true, ContextMenuStrip = m }; tray.MouseClick += (o, e) => { if (e.Button == MouseButtons.Left) Open(null); }; keys.Hit = Key;
    tick = new System.Windows.Forms.Timer { Interval = 300 }; tick.Tick += Tick; ThreadPool.RegisterWaitForSingleObject(wake, (o, t) => ui.Post(_ => Open(null), null), null, -1, false); Boot(firstRun, quietStart);
  }
  async void Key(int id) {
    if (id == 1) { if (panel.Visible && Form.ActiveForm == panel) ClosePanel(); else Open(null); return; } if (!ready) return; used = DateTime.UtcNow;
    try { await talk.Key(); } catch (Exception e) { Log.Write("talk", e); }
  }
  /// ما يصل من الكلام: إلى بطاقته، أو إلى خانة السؤال
  void Say(bool toPanel, string ev, JToken d) => ui.Post(async _ => {
    if (toPanel) { panel.Send(ev, d); return; } if (ev != "voice") { voice.Send(ev, d); return; }
    if ((string)d["state"] == "off") { voice.Hide(); return; } d["size"] = set.Size; if (!voice.Visible) { chip.Hide(); if (panel.Visible) ClosePanel(); var s = await Task.Run(() => word.Read(false)); Place(voice, s); voice.Show(); } voice.Send(ev, d);
  }, null);
  /// توقف مكوّن العرض كله: نبدأ من جديد بهدوء
  void Restart() { if (dying) return; dying = true; tray.Visible = false; Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--quiet --after " + Process.GetCurrentProcess().Id) { UseShellExecute = false }); ExitThread(); }
  /// تبقى البطاقة لحظة بعد النقرة حتى لا تقع النقرة الثانية في الوورد
  async void HideSoon() { holding = true; await Task.Delay(SystemInformation.DoubleClickTime); chip.Hide(); holding = false; }
  async void Boot(bool first, bool quietStart) {
    try { asst = await Task.Run(() => new Assistant(Path.Combine(root, "data"), Path.Combine(root, "prompts"), Path.Combine(user, "claude"), set, word)); ear = new Ear(new EarModel(Path.Combine(user, "voice"), Native.Memory() < 7), Path.Combine(root, "data", "silero_vad.onnx")); talk = new Talker(ear, ear.Model, new Mic(), (op, a) => Task.Run(() => asst.Do(op, a))) { Send = Say, Open = d => ui.Post(_ => Open(d), null), Idle = () => used = DateTime.UtcNow }; await chip.Start(root, user); await voice.Start(root, user); await panel.Start(root, user); ready = true; Startup(); tick.Start(); if (first) Open(new JObject { ["tab"] = "set" }); else if (!quietStart) Open(null); }
    catch (Exception e) { Log.Write("boot", e); MessageBox.Show("لم يبدأ مُعين. التفاصيل في الملف:\n" + Log.File, "مُعين"); ExitThread(); }
  }
  void Startup() { using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")) if (set.Startup) k.SetValue("Mueen", "\"" + Application.ExecutablePath + "\" --quiet"); else k.DeleteValue("Mueen", false); }
  // ---------- المراقبة: كل ثلث ثانية وفقط حين يكون الوورد أمامه
  async void Tick(object o, EventArgs e) {
    var fg = Native.GetForegroundWindow(); bool w = Native.IsWord(fg), mine = Form.ActiveForm != null; if (w) wordWnd = Native.WordWnd = fg;
    bool on = w || mine || talk.Active; if (on != hot) { hot = on; if (on) { hot = Native.RegisterHotKey(keys.Handle, 1, 0x4000, 0x78); Native.RegisterHotKey(keys.Handle, 2, 0x4000, 0x77); } else { Native.UnregisterHotKey(keys.Handle, 1); Native.UnregisterHotKey(keys.Handle, 2); } }
    var t0 = DateTime.UtcNow; if (w) { seen = t0; if (!warm && ear.Model.Ready && !ear.Model.Light) { warm = true; var _ = Task.Run(() => { try { ear.Warm(); } catch (Exception x) { Log.Write("warm", x); } }); } } // نجهّز السماع السريع والوورد مفتوح
    if (!talk.Active && t0 - used > TimeSpan.FromMinutes(5)) { used = DateTime.MaxValue; var _ = Task.Run(() => ear.Rest(false)); } if (!talk.Active && warm && t0 - seen > TimeSpan.FromMinutes(5)) { warm = false; var _ = Task.Run(() => ear.Rest()); }
    if (holding) return; if (!w) { if (chip.Visible && !mine) chip.Hide(); return; } if (busy || !set.Auto || panel.Visible || voice.Visible) return; busy = true;
    try {
      var p = await Task.Run(() => word.Pulse()); if (p == null) return;
      if (p != pulse) { // تحرك المؤشر: كتابة أم نقرة؟
        pulse = p; quiet = DateTime.UtcNow; var s = await Task.Run(() => word.Read(false)); if (s == null) return; bool same = s.Base == lastBase; if (same && s.Para != lastPara) typed = true; else if (!same) typed = false; if (chip.Visible && (!same || s.Para != lastPara)) chip.Hide(); lastBase = s.Base; lastPara = s.Para; return;
      }
      if (!typed || (DateTime.UtcNow - quiet).TotalMilliseconds < 900) return; typed = false;
      var r = await Task.Run(() => { var s = word.Read(false); return s == null ? null : Tuple.Create(s, asst.Look(s)); }); if (r?.Item2 == null || !Native.IsWord(Native.GetForegroundWindow())) return;
      var d = r.Item2; d["size"] = set.Size; d["uthmani"] = set.Uthmani; Place(chip, r.Item1); if (!chip.Visible) chip.Show(); chip.Send("suggest", d);
    } catch (Exception x) { Log.Write("tick", x); } finally { busy = false; }
  }
  static void Place(WebForm f, Snap s) { if (s != null && (s.X != 0 || s.Y != 0)) { f.Anchor = new Point(s.X, s.Y); f.LineH = Math.Max(16, s.H); } else { var a = Screen.FromPoint(Cursor.Position).WorkingArea; f.Anchor = new Point(a.Left + a.Width / 2 + 250, a.Top + a.Height / 5); f.LineH = 0; } f.Reset(); }
  async void Open(JObject d) { if (!ready) return; var s = await Task.Run(() => word.Read(false)); Place(panel, s); panel.Show(); Native.Front(panel.Handle); panel.Activate(); panel.Web.Focus(); chip.Hide(); panel.Send("open", d ?? new JObject()); }
  void ClosePanel() { panel.Hide(); if (wordWnd != IntPtr.Zero) Native.SetForegroundWindow(wordWnd); }
  async Task<JToken> Handle(WebForm f, string op, JObject a) {
    var ok = new JObject { ["ok"] = true };
    switch (op) {
      case "close": ClosePanel(); return ok;
      case "more": Open(new JObject { ["tab"] = a["type"], ["q"] = a["q"] }); return ok;
      case "url": { var u = (string)a["url"]; if (Uri.TryCreate(u, UriKind.Absolute, out var x) && (x.Scheme == "https" || x.Scheme == "http")) { panel.TopMost = false; Process.Start(new ProcessStartInfo(x.AbsoluteUri) { UseShellExecute = true }); panel.TopMost = true; panel.Hide(); } return ok; }
      case "link": Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + Path.Combine(root, "link.ps1") + "\"") { UseShellExecute = true }); return ok;
      case "talkhide": voice.Hide(); return ok;
      case "accept": case "dismiss": { holding = true; var r = await Task.Run(() => asst.Do(op, a)); typed = false; HideSoon(); if (r["error"] != null) tray.ShowBalloonTip(4000, "مُعين", (string)r["message"], ToolTipIcon.Info); return r; }
      case "set": { var r = await Task.Run(() => asst.Do(op, a)); Startup(); return r; }
      default: { if (op.StartsWith("talk") || op.StartsWith("mic")) { used = DateTime.UtcNow; var r = await talk.Do(op, a); if (r != null) return r; } return await Task.Run(() => asst.Do(op, a)); }
    }
  }
  protected override void ExitThreadCore() { tick.Stop(); if (hot) { Native.UnregisterHotKey(keys.Handle, 1); Native.UnregisterHotKey(keys.Handle, 2); } base.ExitThreadCore(); }
}
}
