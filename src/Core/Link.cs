using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
namespace Mueen {
/// ربط كلود من داخل مُعين: يثبّته من موقع Anthropic إن لم يوجد، ثم يفتح صفحة الدخول. لا نافذة سوداء
public class Linker {
  readonly string work; Process p; string step = "", url = "", msg = ""; int turn; public string Exe; /** للاختبار */
  public Linker(string work) { this.work = work; }
  static bool Win => Path.DirectorySeparatorChar == '\\';
  public JObject State => new JObject { ["step"] = step, ["url"] = url, ["message"] = msg };
  public void Start() { if (step == "install" || step == "login") return; int my = ++turn; url = msg = ""; step = "install"; Task.Run(() => Go(my)); }
  public void Stop() { turn++; step = ""; Kill(); }
  /// بعض المتصفحات تعرض رمزًا بدل أن تعود وحدها، فيُلصق هنا
  public void Code(string c) { c = Regex.Replace(c ?? "", "\\s", ""); if (c == "" || step != "login") return; try { p?.StandardInput.WriteLine(c); p?.StandardInput.Flush(); } catch (IOException) { } catch (InvalidOperationException) { } }
  void Kill() { var x = p; p = null; try { if (x != null && !x.HasExited) { if (Win) Process.Start(new ProcessStartInfo("taskkill", "/T /F /PID " + x.Id) { CreateNoWindow = true, UseShellExecute = false }); else x.Kill(); } } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } }
  static ProcessStartInfo Quiet(string f, string a, string dir) => new ProcessStartInfo(f, a) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, WorkingDirectory = dir };
  int Run(ProcessStartInfo i, int my, int minutes, Action<string> line) {
    using (var x = new Process { StartInfo = i }) { DataReceivedEventHandler h = (o, e) => { if (e.Data != null) line(e.Data); }; x.OutputDataReceived += h; x.ErrorDataReceived += h; x.Start(); p = x; x.BeginOutputReadLine(); x.BeginErrorReadLine(); if (my != turn) Kill(); if (!x.WaitForExit(minutes * 60000)) { Kill(); return -1; } x.WaitForExit(); return x.ExitCode; }
  }
  void Fail(int my, string m) { if (my != turn) return; step = "error"; msg = m; }
  void Go(int my) {
    try {
      Directory.CreateDirectory(work); var exe = Exe ?? Claude.Find();
      if (exe == null) { if (!Win) { Fail(my, "ثبّت كلود أولًا."); return; } Run(Quiet("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"$ProgressPreference='SilentlyContinue'; Invoke-RestMethod https://claude.ai/install.ps1 | Invoke-Expression\"", work), my, 15, _ => { }); exe = Claude.Find(); if (my != turn) return; if (exe == null) { Fail(my, "لم يكتمل تنزيل كلود. تأكد من الإنترنت ثم أعد المحاولة."); return; } }
      if (my != turn) return; step = "login"; bool cmd = exe.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase);
      int c = Run(Quiet(cmd ? "cmd.exe" : exe, cmd ? "/d /s /c \"\"" + exe + "\" auth login\"" : "auth login", work), my, 15, l => { var m = Regex.Match(l, "https://\\S+"); if (m.Success && url == "") url = m.Value; }); if (my != turn) return;
      if (c == 0) step = "done"; else Fail(my, "لم يكتمل الدخول. اضغط «ربط كلود» وأعد المحاولة.");
    } catch (System.ComponentModel.Win32Exception) { Fail(my, "منع الجهاز تشغيل كلود. جرّب مرة أخرى، أو اطلب مساعدة من صاحب الجهاز."); } catch (Exception e) when (e is IOException || e is InvalidOperationException) { Fail(my, "تعذر الربط. أعد المحاولة."); } finally { if (my == turn) p = null; }
  }
}
}
