using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Newtonsoft.Json.Linq;
namespace Mueen {
/// نافذة تعرض صفحة من ui وتتبادل معها الرسائل
class WebForm : Form {
  const string Host = "mueen.example"; static Task<CoreWebView2Environment> env; public readonly WebView2 Web = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(251, 252, 254) };
  readonly TaskCompletionSource<bool> ready = new TaskCompletionSource<bool>(); readonly string page; readonly Func<WebForm, string, JObject, Task<JToken>> handle; protected float Scale1 => Native.Scale(Anchor); public new Point Anchor; public int LineH = 24; protected readonly int W;
  public WebForm(string page, int w, Func<WebForm, string, JObject, Task<JToken>> handle) { this.page = page; this.handle = handle; W = w; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None; Location = new Point(-32000, -32000); Text = "مُعين"; Controls.Add(Web); }
  public Action Dead;
  public async Task Start(string root, string user) {
    var h = Handle; env = env ?? CoreWebView2Environment.CreateAsync(null, Path.Combine(user, "web")); await Web.EnsureCoreWebView2Async(await env); var c = Web.CoreWebView2; var s = c.Settings;
    s.AreDevToolsEnabled = s.AreDefaultContextMenusEnabled = s.IsZoomControlEnabled = s.IsStatusBarEnabled = s.AreBrowserAcceleratorKeysEnabled = false; try { s.IsNonClientRegionSupportEnabled = true; } catch (NotImplementedException) { } catch (InvalidCastException) { }
    c.SetVirtualHostNameToFolderMapping(Host, Path.Combine(root, "ui"), CoreWebView2HostResourceAccessKind.DenyCors);
    c.NavigationStarting += (o, e) => { if (!e.Uri.StartsWith("https://" + Host + "/", StringComparison.Ordinal)) e.Cancel = true; }; c.NewWindowRequested += (o, e) => e.Handled = true;
    c.ProcessFailed += (o, e) => { Log.Write("web", new Exception(e.ProcessFailedKind.ToString())); if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited) Dead?.Invoke(); else if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited || e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessUnresponsive) { Hide(); c.Reload(); } };
    c.WebMessageReceived += async (o, e) => { var m = JObject.Parse(e.WebMessageAsJson); JToken r; var op = (string)m["op"]; if (op == "ready") { ready.TrySetResult(true); r = null; } else if (op == "resize") { Fit((int)m["args"]["h"]); r = null; } else try { r = await handle(this, op, m["args"] as JObject ?? new JObject()); } catch (Exception x) { Log.Write(op, x); r = new JObject { ["error"] = "fail", ["message"] = "حدث خطأ. أعد المحاولة." }; }
      Web.CoreWebView2?.PostWebMessageAsJson(new JObject { ["id"] = m["id"], ["r"] = r ?? new JObject() }.ToString(Newtonsoft.Json.Formatting.None)); };
    c.Navigate("https://" + Host + "/" + page); if (await Task.WhenAny(ready.Task, Task.Delay(60000)) != ready.Task) throw new TimeoutException(page);
  }
  /// النافذة المخفية لا تأخذ من الجهاز إلا القليل. ولا تنام، حتى تفتح فورًا
  /** ظاهرة أمام صاحبها، لا مصغّرة */ public bool Up => Visible && WindowState != FormWindowState.Minimized;
  protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); Ease(); }
  protected void Ease() { var c = Web.CoreWebView2; if (c == null) return; try { c.MemoryUsageTargetLevel = Up ? CoreWebView2MemoryUsageTargetLevel.Normal : CoreWebView2MemoryUsageTargetLevel.Low; } catch (Exception x) when (x is NotImplementedException || x is InvalidOperationException || x is System.Runtime.InteropServices.COMException) { } }
  public void Send(string ev, JToken d) => Web.CoreWebView2?.PostWebMessageAsJson(new JObject { ["event"] = ev, ["data"] = d }.ToString(Newtonsoft.Json.Formatting.None));
  /// تحت سطر الكتابة، أو فوقه إن لم يتسع المكان
  /// السطر تحرك بالتمرير: تتحرك معه
  public void Follow(Point p, int line) { Anchor = p; LineH = Math.Max(16, line); placed = Point.Empty; if (high > 0) Fit(high); } int high;
  protected virtual void Fit(int h) {
    high = h; if (!Up) return; var area = Screen.FromPoint(Anchor).WorkingArea; int g = (int)(10 * Scale1), w = Math.Min((int)(W * Scale1), area.Width - 2 * g), hh = Math.Min((int)Math.Ceiling(h * Scale1), (int)(area.Height * .8));
    int x = Math.Max(area.Left + g, Math.Min(Anchor.X - w + (int)(60 * Scale1), area.Right - w - g)), below = Anchor.Y + LineH + g, y = below + hh <= area.Bottom ? below : Anchor.Y - g - hh >= area.Top ? Anchor.Y - g - hh : Math.Max(area.Top, area.Bottom - hh - g);
    if (moved) { x = Left; y = Math.Max(area.Top, Math.Min(Top, area.Bottom - hh)); } Bounds = new Rectangle(x, y, w, hh); placed = new Point(x, y);
  }
  Point placed; bool moved => placed != Point.Empty && Location != placed && Location.X > -30000; public void Reset() { placed = Point.Empty; Location = new Point(-32000, -32000); Size = new Size((int)(W * Scale1), (int)(300 * Scale1)); }
  [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int size);
  protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); int round = 2; try { DwmSetWindowAttribute(Handle, 33, ref round, 4); } catch (TypeLoadException) { } } // لا أثر له في ويندوز ١٠
  protected override void OnFormClosing(FormClosingEventArgs e) { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); } base.OnFormClosing(e); }
}
/// نافذة مُعين: لها أيقونة في شريط المهام وتُصغَّر إليه، ولا تظهر في أعلى الشاشة إلا حين يطلبها صاحبها
class AppForm : WebForm {
  public Action Ask, Left1; bool going; int tall = 190;
  public AppForm(Icon icon, Func<WebForm, string, JObject, Task<JToken>> h) : base("panel.html", 480, h) { ShowInTaskbar = true; Icon = icon; MinimizeBox = true; TopMost = false; Size = new Size(480, 190); }
  protected override bool ShowWithoutActivation => true;
  protected override CreateParams CreateParams { get { var p = base.CreateParams; p.Style |= 0x20000 | 0x80000; return p; } } // زر التصغير وقائمة النافذة، فيعمل النقر على أيقونتها في الشريط
  /// تبقى أيقونتها في الشريط ولا تظهر
  public void Rest() { going = true; try { WindowState = FormWindowState.Minimized; if (!Visible) Show(); } finally { going = false; } Ease(); }
  public void Raise(Rectangle area) {
    going = true; try { Anchor = new Point(area.Left + area.Width / 2, area.Top + 1); var b = Spot(area, tall); if (kept.HasValue) b.Location = kept.Value; if (WindowState == FormWindowState.Minimized) { WindowState = FormWindowState.Normal; } Bounds = b; if (!Visible) Show(); Bounds = b; last = b.Location; } finally { going = false; } Ease();
  }
  Point? kept; Point last; Rectangle Spot(Rectangle a, int h) { int w = Math.Min((int)(W * Scale1), a.Width - 20), hh = Math.Min((int)Math.Ceiling(h * Scale1), (int)(a.Height * .68)); return new Rectangle(a.Left + (a.Width - w) / 2, a.Top + (int)(10 * Scale1), w, hh); }
  protected override void Fit(int h) { if (h < 60) return; tall = h; if (!Up) return; var a = Screen.FromPoint(Anchor).WorkingArea; var b = Spot(a, h); if (Location != last) { kept = Location; } if (kept.HasValue) b.Location = new Point(Math.Max(a.Left, Math.Min(kept.Value.X, a.Right - b.Width)), Math.Max(a.Top, Math.Min(kept.Value.Y, a.Bottom - b.Height))); Bounds = b; last = b.Location; if (kept.HasValue) kept = b.Location; }
  protected override void WndProc(ref Message m) { if (m.Msg == 0x112) { int c = (int)m.WParam & 0xFFF0; if (c == 0xF120) { Ask?.Invoke(); return; } if (c == 0xF020) { Left1?.Invoke(); return; } if (c == 0xF030) return; } base.WndProc(ref m); }
  protected override void OnResize(EventArgs e) { base.OnResize(e); if (!going && WindowState == FormWindowState.Normal && Visible && Left <= -30000) Ask?.Invoke(); }
}
/// بطاقة الاقتراح وبطاقة الكلام: لا تأخذ التركيز من الوورد أبدًا
class ChipForm : WebForm {
  public ChipForm(string page, Func<WebForm, string, JObject, Task<JToken>> h) : base(page, 430, h) { }
  protected override bool ShowWithoutActivation => true;
  protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80; return p; } } // NOACTIVATE | TOOLWINDOW
  protected override void WndProc(ref Message m) { if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; } base.WndProc(ref m); } // MA_NOACTIVATE
}
static class Log { public static string File; public static void Write(string w, Exception e) { try { System.IO.File.AppendAllText(File, DateTime.Now.ToString("s") + " " + w + " " + e + "\r\n"); } catch (IOException) { } catch (UnauthorizedAccessException) { } } }
}
