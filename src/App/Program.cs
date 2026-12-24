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
      bool quiet = a.Contains("--quiet"); if (!first) { if (!quiet) wake.Set(); return 0; } // بدء هادئ ثانٍ لا يفتح شيئًا
      Application.EnableVisualStyles(); Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException); Application.ThreadException += (o, e) => Log.Write("ui", e.Exception);
      string v = null; try { v = CoreWebView2Environment.GetAvailableBrowserVersionString(); } catch (WebView2RuntimeNotFoundException) { }
      if (string.IsNullOrEmpty(v)) { if (!quiet && MessageBox.Show("يحتاج مُعين إلى مكوّن WebView2 المجاني من مايكروسوفت. هل تفتح صفحة تنزيله؟", "مُعين", MessageBoxButtons.YesNo, MessageBoxIcon.Information, 0, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign) == DialogResult.Yes) Process.Start("https://developer.microsoft.com/microsoft-edge/webview2/#download-section"); return 1; }
      Application.Run(new Main1(root, user, wake, quiet)); return 0;
    }
  }
  static int Check(string root, string user) { try { var t = new WordThread(); var s = new Assistant(Path.Combine(root, "data"), Path.Combine(root, "prompts"), Path.Combine(user, "claude"), new Settings(), new WordLink(t.Get, t.Run)); s.Loading.Wait(); var r = (JArray)s.Do("quran", new JObject { ["q"] = "ان مع العسر يسرا" }).Result; var h = (JArray)s.Do("hadith", new JObject { ["q"] = "انما الاعمال بالنيات" }).Result; var o = s.Do("open", new JObject()).Result; File.WriteAllText(Path.Combine(user, "check.txt"), r[0]["ref"] + "\n" + h[0]["ref"] + "\nword=" + o["word"] + "\near=" + Ear.Probe(Path.Combine(root, "data", "silero_vad.onnx"))); return 0; } catch (Exception e) { File.WriteAllText(Path.Combine(user, "check.txt"), e.ToString()); return 1; } }
}
/// يبدأ مع الجهاز ساكنًا: لا نافذة ولا رسالة، ولا يحمّل شيئًا حتى يُفتح الوورد أو يُضغط الزر
/// ميزة الكلام في برنامج كلود (Quick write). ليس لها إلا زرها على لوحة المفاتيح، ولا تقبله إلا من يد صاحبه
static class QuickWrite {
  static bool Desktop(Process p) { try { var f = p.MainModule.FileName; return f.IndexOf("WindowsApps\\Claude_", StringComparison.OrdinalIgnoreCase) >= 0 || f.IndexOf("AnthropicClaude", StringComparison.OrdinalIgnoreCase) >= 0; } catch (System.ComponentModel.Win32Exception) { return false; } catch (InvalidOperationException) { return false; } }
  public static bool Running { get { var l = Process.GetProcessesByName("claude"); try { return l.Any(Desktop); } finally { foreach (var p in l) p.Dispose(); } } }
  public static bool Owns(uint pid) { try { using (var p = Process.GetProcessById((int)pid)) return p.ProcessName.Equals("claude", StringComparison.OrdinalIgnoreCase); } catch (ArgumentException) { return false; } catch (InvalidOperationException) { return false; } }
  public static void Open() { try { Process.Start(new ProcessStartInfo("claude://") { UseShellExecute = true }); } catch (System.ComponentModel.Win32Exception) { Process.Start(new ProcessStartInfo("https://claude.ai/download") { UseShellExecute = true }); } }
}
class Main1 : ApplicationContext {
  class Keys1 : NativeWindow { public Action<int> Hit; public Keys1() { CreateHandle(new CreateParams()); } protected override void WndProc(ref Message m) { if (m.Msg == 0x312) Hit?.Invoke((int)m.WParam); base.WndProc(ref m); } }
  readonly string root, user; readonly Settings set; readonly WordThread th = new WordThread(); readonly WordLink word; readonly NotifyIcon tray; readonly System.Windows.Forms.Timer tick; readonly Keys1 keys = new Keys1(); readonly SynchronizationContext ui; readonly Linker linker; readonly bool first;
  Assistant asst; ChipForm chip, voice, tourCard; readonly AppForm panel; Ear ear; readonly EarModel model; Talker talk; Tour tour; JObject update; DateTime used = DateTime.UtcNow, seen = DateTime.UtcNow, asked = DateTime.MinValue, passed; bool warm, loading, broken, ready, hot, busy, holding, dying; Action pend;
  IntPtr wordWnd; string pulse = "", lastPara, k1 = "F9"; int lastBase = -1; IntPtr hook; Native.Seen onFront;
  public Main1(string root, string user, EventWaitHandle wake, bool quietStart) {
    this.root = root; this.user = user; var sf = Path.Combine(user, "settings.json"); first = !File.Exists(sf); set = Settings.Load(sf); if (first) set.Save(); word = new WordLink(th.Get, th.Run); linker = new Linker(Path.Combine(user, "claude")); new Control().CreateControl(); ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
    word.OnFocus = () => ui.Post(_ => { if (wordWnd != IntPtr.Zero) Native.SetForegroundWindow(wordWnd); }, null);
    var m = new ContextMenuStrip { RightToLeft = RightToLeft.Yes, Font = new Font("Segoe UI", 12) }; m.Items.Add("افتح مُعين", null, (o, e) => Open(null)); m.Items.Add("تكلّم", null, (o, e) => Talk()); m.Items.Add("جولة تعريفية", null, (o, e) => When(StartTour)); m.Items.Add("الإعدادات", null, (o, e) => Open(new JObject { ["tab"] = "set" })); m.Items.Add("إغلاق البرنامج", null, (o, e) => { tray.Visible = false; ExitThread(); });
    tray = new NotifyIcon { Icon = new Icon(Path.Combine(root, "app.ico")), Text = "مُعين جاهز. اضغط هنا لفتحه", Visible = true, ContextMenuStrip = m }; tray.MouseClick += (o, e) => { if (e.Button == MouseButtons.Left) Open(null); }; keys.Hit = _ => Key(); Startup();
    panel = new AppForm(tray.Icon, Handle) { Ask = () => Open(null), Left1 = ClosePanel, Dead = Restart }; onFront = (a, b, h, c, d, e, f) => Fronted(h); hand.Tick += Hand; hook = Native.SetWinEventHook(3, 3, IntPtr.Zero, onFront, 0, 0, 0);
    model = new EarModel(Path.Combine(user, "voice"), Native.Memory() < 7); var _ = Fetch();
    tick = new System.Windows.Forms.Timer { Interval = 1000 }; tick.Tick += Tick; tick.Start(); ThreadPool.RegisterWaitForSingleObject(wake, (o, t) => ui.Post(_ => Open(null), null), null, -1, false); if (quietStart) panel.Rest(); else Open(null);
  }
  /// بعد التثبيت: ينزّل ملف الكلام الصغير بهدوء، ويعيد المحاولة إن انقطع. سماعة الجهاز كاملة لمن اختارها وحده
  async Task Fetch() {
    try { await Task.Delay(30000); while (!dying) { bool all = set.Voice == "device"; if (all ? model.Ready : model.LiveReady) return; if (!Native.Metered()) await Task.Run(() => model.Get(CancellationToken.None, !all)); if (all ? model.Ready : model.LiveReady) return; await Task.Delay(TimeSpan.FromMinutes(30)); } } catch (Exception e) { Log.Write("voice", e); }
  }
  /// ينفذ الآن إن كان جاهزًا، وإلا حمّل ثم نفّذ آخر ما طُلب
  void When(Action f) { if (ready) { f(); return; } pend = f; if (moment == null) { moment = new Moment(); moment.Show(); moment.Refresh(); } Load(); }
  Moment moment;
  /// أول فتح قد يأخذ ثواني: كلمة صغيرة تقول إن الضغطة وصلت
  class Moment : Form {
    public Moment() { var k = Native.Scale(Cursor.Position); FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None; BackColor = Color.FromArgb(0x1b, 0x3a, 0x73); Size = new Size((int)(320 * k), (int)(72 * k)); var a = Screen.FromPoint(Cursor.Position).WorkingArea; Location = new Point(a.Left + (a.Width - Width) / 2, a.Top + a.Height / 5); Controls.Add(new Label { Dock = DockStyle.Fill, Text = "لحظة، أجهّز مُعين…", RightToLeft = RightToLeft.Yes, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.FromArgb(0xec, 0xd9, 0xa8), Font = new Font("Segoe UI", 24 * (float)k, FontStyle.Regular, GraphicsUnit.Pixel) }); }
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000080; return p; } }
  }
  async void Load() {
    if (loading || ready) return; loading = true; try {
      chip = new ChipForm("chip.html", Handle); voice = new ChipForm("voice.html", Handle); tourCard = new ChipForm("tour.html", Handle); chip.Dead = voice.Dead = tourCard.Dead = Restart;
      var shown = panel.Start(root, user); asst = await Task.Run(() => new Assistant(Path.Combine(root, "data"), Path.Combine(root, "prompts"), Path.Combine(user, "claude"), set, word)); ear = new Ear(model, Path.Combine(root, "data", "silero_vad.onnx")); talk = new Talker(ear, ear.Model, new Mic(), (op, a) => Task.Run(() => asst.Do(op, a))) { Send = Say, Open = d => ui.Post(_ => Open(d), null), Idle = () => used = DateTime.UtcNow };
      tour = new Tour(asst, word, word, d => ui.Post(_ => TourSay(d), null), (d, s) => ui.Post(_ => Suggest(d, s), null), () => ui.Post(_ => chip.Hide(), null));
      await shown; await Task.WhenAll(chip.Start(root, user), voice.Start(root, user), tourCard.Start(root, user)); ready = true; moment?.Close(); moment = null; var p = pend; pend = null; p?.Invoke();
    } catch (Exception e) { Log.Write("boot", e); moment?.Close(); moment = null; loading = false; broken = true; if (pend == null) return; pend = null; MessageBox.Show("لم يبدأ مُعين. التفاصيل في الملف:\n" + Log.File, "مُعين"); }
  }
  // ---------- الأزرار: تعمل والوورد أمامه فقط، فلا تعارض برنامجًا آخر
  bool Take(out string name) { name = "F9"; if (set.Keys == 0 && Native.RegisterHotKey(keys.Handle, 1, 0x4000, 0x78)) return true; name = "Ctrl + Alt + F9"; return Native.RegisterHotKey(keys.Handle, 1, 0x4003, 0x78); }
  void Hot(bool on) { if (on == hot) return; hot = on; if (on) { if (!Take(out k1)) Log.Write("keys", new Exception(k1)); } else Native.UnregisterHotKey(keys.Handle, 1); }
  /// انتقل صاحب الجهاز إلى نافذة أخرى: الزر يعمل فورًا في الوورد، ولا نغطي ما سواه
  void Fronted(IntPtr h) {
    if (dying || h == IntPtr.Zero) return; bool w = Native.IsWord(h); Native.GetWindowThreadProcessId(h, out var pid); bool mine = pid == me; if (w) wordWnd = Native.WordWnd = h; Hot(w || mine);
    if (w || mine) { if (under) { under = false; foreach (var f in new WebForm[] { panel, voice }) if (f != null && f.Up) Native.Above(f.Handle); } if (w && tick.Interval != 300) tick.Interval = 300; return; }
    if (holds) return; if (chip != null && chip.Visible) chip.Hide(); if (under) return; under = true; foreach (var f in new WebForm[] { panel, voice }) if (f != null && f.Up) Native.Behind(f.Handle, h);
  }
  bool under; static readonly uint me = (uint)Process.GetCurrentProcess().Id;
  async void Key() {
    if (ready && panel.Up && Form.ActiveForm == panel) { ClosePanel(); return; } if (DateTime.UtcNow - passed < TimeSpan.FromSeconds(1)) return;
    if (k1 == "F9" && Native.IsWord(Native.GetForegroundWindow())) { var own = Task.Run(() => word.OwnsF9()); if (await Task.WhenAny(own, Task.Delay(400)) == own && own.Result) { passed = DateTime.UtcNow; Native.UnregisterHotKey(keys.Handle, 1); Native.Tap(0x78); await Task.Delay(250); if (hot) Take(out k1); return; } } // المؤشر في فهرس أو حقل: الزر للوورد يحدّثه
    Open(null);
  }
  // ---------- الكلام عبر برنامج كلود: يكتب ما يسمعه في خانة مُعين
  void Talk() => Open(new JObject { ["tab"] = "ask", ["talk"] = true });
  JObject Armed() { if (!QuickWrite.Running) return new JObject { ["error"] = "app", ["message"] = "برنامج كلود غير مفتوح على هذا الجهاز." }; panel.Activate(); panel.Web.Focus(); return new JObject { ["ok"] = true }; }
  readonly System.Windows.Forms.Timer hand = new System.Windows.Forms.Timer { Interval = 60 }; bool holds;
  /// فحص الصوت: هل المايك موصول ويرسل صوتًا؟ وهل برنامج كلود مفتوح؟ يسمع أقل من ثانيتين ولا يحفظ شيئًا
  JObject SoundCheck() {
    float top = 0; string mic = "ok"; var m = new Mic(); try { m.Start(x => { foreach (var v in x) top = Math.Max(top, Math.Abs(v)); }); Thread.Sleep(1500); if (top < .0005f) mic = "silent"; } catch (MicError e) { mic = e.Message; } finally { m.Stop(); }
    return new JObject { ["mic"] = mic, ["claude"] = QuickWrite.Running, ["voice"] = set.Voice, ["live"] = model.LiveReady, ["ready"] = model.Ready };
  }
  readonly Mic eye = new Mic();
  /// يظهر كلامه وهو يتكلم إن كانت سماعة الجهاز منزّلة. النص الذي يُعتمد هو ما يكتبه كلود
  void Peek(bool on) { if (!ready || !ear.Model.LiveReady || talk.Active) return; used = DateTime.UtcNow; var _ = Task.Run(() => { try { if (on) { ear.Start(t => { if (holds) ui.Post(x => panel.Send("peek", t), null); }); eye.Start(ear.Feed); } else { eye.Stop(); ear.Cancel(); } } catch (MicError) { ear.Cancel(); } catch (Exception e) { Log.Write("peek", e); } }); }
  /// صاحب الجهاز يضغط Ctrl الأيمن ليسمعه كلود: نريه أننا انتبهنا. نسأل عن الزر ونافذتنا أمامه فقط
  void Hand(object o, EventArgs e) { bool now = panel.Up && set.Voice == "claude" && Native.Down(0xA3) && (holds || Form.ActiveForm == panel); if (now != holds) { holds = now; panel.Send("hold", now); Peek(now); } if (!panel.Up) hand.Stop(); }
  /// ما يصل من الكلام: إلى بطاقته، أو إلى خانة السؤال
  void Say(bool toPanel, string ev, JToken d) => ui.Post(async _ => {
    if (toPanel) { panel.Send(ev, d); return; } if (ev != "voice") { voice.Send(ev, d); return; }
    if ((string)d["state"] == "off") { voice.Hide(); return; } d["size"] = set.Size; if (!voice.Visible) { chip.Hide(); if (panel.Up) ClosePanel(); var s = await Task.Run(() => word.Read(false)); Place(voice, s); voice.Show(); } voice.Send(ev, d);
  }, null);
  /// يبدأ من جديد بهدوء: عند عطل مكوّن العرض، أو بعد إغلاق الوورد ليعيد الذاكرة إلى الجهاز
  void Restart() { if (dying) return; dying = true; tray.Visible = false; Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--quiet --after " + Process.GetCurrentProcess().Id) { UseShellExecute = false }); ExitThread(); }
  /// تبقى البطاقة لحظة بعد النقرة حتى لا تقع النقرة الثانية في الوورد
  async void HideSoon() { holding = true; await Task.Delay(SystemInformation.DoubleClickTime); chip.Hide(); holding = false; lost = null; }
  void Startup() { using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")) if (set.Startup) k.SetValue("Mueen", "\"" + Application.ExecutablePath + "\" --quiet"); else k.DeleteValue("Mueen", false); }
  static bool WordOpen() { var p = Process.GetProcessesByName("WINWORD"); foreach (var x in p) x.Dispose(); return p.Length > 0; }
  // ---------- المراقبة: ثلاث مرات في الثانية والوورد أمامه، ومرة في الثانية بغير ذلك
  async void Tick(object o, EventArgs e) {
    var fg = Native.GetForegroundWindow(); bool w = Native.IsWord(fg), mine = Form.ActiveForm != null; if (w) wordWnd = Native.WordWnd = fg; bool talking = ready && talk.Active;
    Hot(w || mine); int pace = w || mine || talking ? 300 : 1000; if (tick.Interval != pace) tick.Interval = pace; var t0 = DateTime.UtcNow; if (w) seen = t0; if (!ready) { if (w && !broken) Load(); return; }
    if (w && !warm && set.Voice == "device" && ear.Model.LiveReady && !ear.Model.Light) { warm = true; var _ = Task.Run(() => { try { ear.Warm(); } catch (Exception x) { Log.Write("warm", x); } }); } // نجهّز السماع السريع والوورد مفتوح
    if (!talking && !holds && t0 - used > TimeSpan.FromMinutes(set.Voice == "device" ? 5 : 1)) { used = DateTime.MaxValue; bool all = set.Voice != "device"; var _ = Task.Run(() => { ear.Rest(all); if (all) GC.Collect(); }); } if (!talking && warm && t0 - seen > TimeSpan.FromMinutes(5)) { warm = false; var _ = Task.Run(() => ear.Rest()); }
    if (!w && !mine && !talking && !panel.Up && !tour.On && t0 - seen > TimeSpan.FromMinutes(20)) { seen = t0; if (!WordOpen()) { Restart(); return; } }
    if (w && set.Updates && update == null && t0 - asked > TimeSpan.FromHours(24)) { asked = t0; var _ = Task.Run(async () => update = await Updater.Check(typeof(Main1).Assembly.GetName().Version)); }
    if (holding || tour.On) return; if (!w) { if (chip.Visible && !mine) chip.Hide(); if (!mine) lost = null; return; } if (Native.Pressed(0x20)) spaced = true; if (Native.Pressed(1)) { clicked = true; spaced = false; }
    if (busy || !set.Auto || panel.Up || voice.Visible) return; if (!chip.Visible && lost == null && Native.Idle() < 600) return; busy = true; // لا نسأل الوورد شيئًا وصاحبه يكتب، فلا تثقل الكتابة
    try {
      var p = await Task.Run(() => word.Pulse()); if (p == null) return;
      if (p == pulse) { // لم يكتب شيئًا، لكنه قد يمرر الصفحة: البطاقة تتبع سطرها، وتغيب إن غاب، وتعود معه
        if (!chip.Visible && lost == null) return; var at = await Task.Run(() => word.Spot()); if (holding) return; if (at == null || !Screen.FromHandle(wordWnd).WorkingArea.Contains(at[0], at[1])) { if (chip.Visible) { chip.Hide(); lost = shown; } return; }
        if (lost != null) { var back = lost; lost = null; back.Item2.X = at[0]; back.Item2.Y = at[1]; back.Item2.H = at[2]; Suggest(back.Item1, back.Item2); } else if (Math.Abs(chip.Anchor.X - at[0]) + Math.Abs(chip.Anchor.Y - at[1]) > 3) chip.Follow(new Point(at[0], at[1]), at[2]); return; }
      pulse = p; lost = null;
      var r = await Task.Run(() => { var s = word.Read(false); if (s == null) return null; bool same = s.Base == lastBase && s.Doc == lastDoc, wrote = same ? s.Para != lastPara : spaced && !clicked; return Tuple.Create(s, wrote, same); }); if (r == null) return; var now = r.Item1;
      if (chip.Visible && (!r.Item3 || now.Para != lastPara)) chip.Hide(); if (Native.Idle() < 500) { pulse = ""; if (r.Item3 && !r.Item2) lastPara = now.Para; return; } // عاد إلى الكتابة أثناء السؤال
      lastBase = now.Base; lastDoc = now.Doc; lastPara = now.Para; spaced = clicked = false; if (!r.Item2) return;
      var card = await Task.Run(() => asst.Look(now)); if (card == null || !Native.IsWord(Native.GetForegroundWindow())) return; Suggest(card, now);
    } catch (Exception x) { Log.Write("tick", x); } finally { busy = false; }
  }
  bool spaced, clicked; string lastDoc;
  Tuple<JObject, Snap> shown, lost;
  void Suggest(JObject d, Snap s) { shown = Tuple.Create(d, s); lost = null; d["size"] = set.Size; d["uthmani"] = set.Uthmani; Place(chip, s); if (!chip.Visible) chip.Show(); chip.Send("suggest", d); }
  static void Place(WebForm f, Snap s) { if (s != null && (s.X != 0 || s.Y != 0)) { f.Anchor = new Point(s.X, s.Y); f.LineH = Math.Max(16, s.H); } else { var a = Screen.FromPoint(Cursor.Position).WorkingArea; f.Anchor = new Point(a.Left + a.Width / 2 + 250, a.Top + a.Height / 5); f.LineH = 0; } f.Reset(); }
  void Open(JObject d) => When(() => {
    if (tour.On) return; set.Opens++; set.Save(); chip.Hide(); var at = wordWnd != IntPtr.Zero ? Screen.FromHandle(wordWnd) : Screen.FromPoint(Cursor.Position);
    panel.Raise(at.WorkingArea); Native.Above(panel.Handle); under = false; Native.Front(panel.Handle); panel.Activate(); panel.Web.Focus(); hand.Start(); if (set.Voice == "claude" && model.LiveReady) { used = DateTime.UtcNow; var _ = Task.Run(() => { try { ear.Warm(); } catch (Exception e) { Log.Write("warm", e); } }); } panel.Send("open", d ?? new JObject());
  });
  /// يعود إلى أيقونته في الشريط، ويعود التركيز إلى الوورد
  void ClosePanel() { bool back = Form.ActiveForm == panel; panel.Rest(); if (back && wordWnd != IntPtr.Zero) Native.SetForegroundWindow(wordWnd); }
  // ---------- الجولة: بطاقتها في أسفل الشاشة بعيدًا عن الكتابة
  void StartTour() { if (tour.On) return; panel.Rest(); set.Toured = true; set.Save(); var _ = Task.Run(async () => { try { await tour.Begin(); } catch (Exception e) { Log.Write("tour", e); tour.End(false); } }); }
  void TourSay(JObject d) { if ((string)d["state"] == "off") { tourCard.Hide(); return; } d["size"] = set.Size; if (!tourCard.Visible) { var a = Screen.FromPoint(Cursor.Position).WorkingArea; tourCard.Anchor = new Point(a.Left + a.Width / 2 + (int)(200 * Native.Scale(a.Location)), a.Bottom); tourCard.LineH = 0; tourCard.Reset(); tourCard.Show(); } tourCard.Send("tour", d); }
  async Task<JToken> Handle(WebForm f, string op, JObject a) {
    var ok = new JObject { ["ok"] = true };
    switch (op) {
      case "close": ClosePanel(); return ok; case "quit": ClosePanel(); panel.Hide(); return ok;
      case "hold": return Armed(); case "soundcheck": return await Task.Run(() => SoundCheck()); case "micset": Process.Start(new ProcessStartInfo("ms-settings:sound") { UseShellExecute = true }); return ok; case "claudeapp": QuickWrite.Open(); return ok; case "talk": voice.Hide(); Talk(); return ok;
      case "more": Open(new JObject { ["tab"] = a["type"], ["q"] = a["q"] }); return ok;
      case "url": { var u = (string)a["url"]; if (Uri.TryCreate(u, UriKind.Absolute, out var x) && (x.Scheme == "https" || x.Scheme == "http")) { Process.Start(new ProcessStartInfo(x.AbsoluteUri) { UseShellExecute = true }); if ((bool?)a["stay"] != true) panel.Rest(); } return ok; }
      case "link": linker.Start(); return ok; case "linkstate": return linker.State; case "linkcode": linker.Code((string)a["code"]); return ok; case "linkstop": linker.Stop(); return ok;
      case "tour": StartTour(); return ok; case "tournext": { var _ = Task.Run(async () => { try { await tour.Next(); } catch (Exception e) { Log.Write("tour", e); tour.End(false); } }); return ok; } case "tourstop": tour.End((bool?)a["close"] == true); tourCard.Hide(); return ok;
      case "open": { var r = await Task.Run(() => asst.Do(op, a)); r["keys"] = new JArray(k1); r["update"] = update?["version"]; return r; }
      case "update": { if (update == null) return ok; var file = await Updater.Fetch(update, Path.Combine(user, "update")); if (file == null) return new JObject { ["error"] = "net", ["message"] = "لم يكتمل التنزيل. أعد المحاولة بعد قليل." }; Process.Start(new ProcessStartInfo(file, "/S") { UseShellExecute = false }); return ok; }
      case "talkhide": voice.Hide(); return ok;
      case "accept": case "dismiss": { holding = true; var r = await Task.Run(() => asst.Do(op, a)); HideSoon(); if (r["error"] != null && !tour.On) tray.ShowBalloonTip(4000, "مُعين", (string)r["message"], ToolTipIcon.Info); return r; }
      case "set": { var r = await Task.Run(() => asst.Do(op, a)); Startup(); if (a["Keys"] != null) { Hot(false); Hot(true); } return r; }
      default: { if (op.StartsWith("talk") || op.StartsWith("mic") || op.StartsWith("voice") || op == "compose") { used = DateTime.UtcNow; var r = await talk.Do(op, a); if (r != null) return r; } return await Task.Run(() => asst.Do(op, a)); }
    }
  }
  protected override void ExitThreadCore() { tick.Stop(); hand.Stop(); eye.Stop(); Native.UnhookWinEvent(hook); Hot(false); linker.Stop(); if (tour != null && tour.On) tour.End(false); base.ExitThreadCore(); }
}
}
