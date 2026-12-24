using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
namespace Mueen {
public class ClaudeError : Exception { public readonly string Code; public ClaudeError(string code, string msg) : base(msg) { Code = code; } }
/// يشغّل كلود المثبت على الجهاز بحساب صاحبه
public class Claude {
  readonly string prompts, work; readonly Settings set; public Claude(string prompts, string work, Settings set) { this.prompts = prompts; this.work = work; this.set = set; }
  static bool Win => Path.DirectorySeparatorChar == '\\';
  public static string Find() {
    var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); var c = new List<string>();
    if (Win) { c.Add(Path.Combine(home, ".local", "bin", "claude.exe")); c.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm", "claude.cmd")); }
    foreach (var d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)) if (d.Trim() != "") try { foreach (var n in Win ? new[] { "claude.exe", "claude.cmd" } : new[] { "claude" }) c.Add(Path.Combine(d.Trim('"', ' '), n)); } catch (ArgumentException) { }
    return c.FirstOrDefault(File.Exists);
  }
  ProcessStartInfo Info(string args) {
    var exe = Find(); if (exe == null) throw new ClaudeError("missing", "كلود غير مثبت على هذا الجهاز. افتح الإعدادات واضغط «ربط كلود».");
    Directory.CreateDirectory(work); bool cmd = exe.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase);
    return new ProcessStartInfo { FileName = cmd ? "cmd.exe" : exe, Arguments = cmd ? "/d /s /c \"\"" + exe + "\" " + args + "\"" : args, UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, WorkingDirectory = work };
  }
  async Task<string> Run(string args, string input, int sec, CancellationToken ct, Action<JObject> line) {
    using (var p = new Process { StartInfo = Info(args) }) {
      try { p.Start(); } catch (System.ComponentModel.Win32Exception) { throw new ClaudeError("fail", "لم يعمل كلود على هذا الجهاز. افتح الإعدادات واضغط «ربط كلود»."); }
      var err = p.StandardError.ReadToEndAsync(); var all = new StringBuilder(); bool late = false;
      void Kill() { try { if (!p.HasExited) { if (Win) Process.Start(new ProcessStartInfo("taskkill", "/T /F /PID " + p.Id) { CreateNoWindow = true, UseShellExecute = false }); else p.Kill(); } } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } }
      using (ct.Register(Kill)) using (new Timer(_ => { late = true; Kill(); }, null, sec * 1000, -1)) {
        var b = new UTF8Encoding(false).GetBytes(input ?? ""); try { await p.StandardInput.BaseStream.WriteAsync(b, 0, b.Length); p.StandardInput.Close(); } catch (IOException) { } string l; // أُغلق كلود مبكرًا: رسالته تُقرأ بعد قليل
        while ((l = await p.StandardOutput.ReadLineAsync()) != null) { all.AppendLine(l); if (line != null && l.StartsWith("{")) try { line(JObject.Parse(l)); } catch (Newtonsoft.Json.JsonException) { } }
        p.WaitForExit();
      }
      ct.ThrowIfCancellationRequested(); if (late) throw new ClaudeError("slow", "تأخر الرد. تأكد من الإنترنت ثم أعد المحاولة.");
      if (all.Length == 0) throw new ClaudeError("fail", "لم يستجب كلود. " + (await err).Trim().Split('\n')[0]); return all.ToString();
    }
  }
  string Args(string prompt, string model, string effort, string tools, string allow, string mcp) =>
    "-p --output-format stream-json --verbose --no-session-persistence --setting-sources \"\" --strict-mcp-config" + (mcp == null ? "" : " --mcp-config \"" + mcp + "\"") +
    " --tools \"" + tools + "\"" + (allow == "" ? "" : " --allowedTools \"" + allow + "\"") + " --model " + model + " --effort " + effort + " --system-prompt-file \"" + Path.Combine(prompts, prompt) + "\"";
  /// يعيد الرد ونصوص نتائج الأدوات، لنتحقق بها من كل نص منقول
  async Task<(string text, List<string> evidence)> Ask(string args, string input, int sec, CancellationToken ct, Action<string> tool) {
    string text = null; bool bad = false; var ev = new List<string>();
    await Run(args, input, sec, ct, d => {
      var t = (string)d["type"];
      if (t == "assistant") { foreach (var c in d["message"]?["content"] as JArray ?? new JArray()) if ((string)c["type"] == "tool_use") tool?.Invoke((string)c["name"]); }
      else if (t == "user") { if (d["message"]?["content"] is JArray a) foreach (var c in a) if ((string)c["type"] == "tool_result") { if (c["content"] is JArray parts) foreach (var x in parts) { var s = (string)x["text"]; if (s != null) ev.Add(s); } else ev.Add(c["content"]?.ToString() ?? ""); } }
      else if (t == "result") { text = (string)d["result"] ?? ""; bad = (bool?)d["is_error"] == true; }
    });
    if (text == null) throw new ClaudeError("fail", "انقطع الرد قبل أن يكتمل. أعد المحاولة.");
    if (bad) {
      if (Regex.IsMatch(text, "log ?in|authenticat|API key|OAuth|credential", RegexOptions.IgnoreCase)) throw new ClaudeError("login", "حساب كلود غير مسجل على هذا الجهاز. افتح الإعدادات واضغط «ربط كلود».");
      if (Regex.IsMatch(text, "limit", RegexOptions.IgnoreCase)) throw new ClaudeError("limit", "بلغ حساب كلود حد الاستخدام. جرّب بعد قليل. البحث في القرآن والحديث يعمل بدونه.");
      throw new ClaudeError("fail", "لم يستطع كلود الرد الآن. أعد المحاولة بعد قليل.");
    }
    return (text, ev);
  }
  static JToken Json(string s, char o, char c) { int a = s.IndexOf(o), b = s.LastIndexOf(c); if (a < 0 || b <= a) throw new ClaudeError("fail", "وصل رد غير مفهوم. أعد المحاولة."); try { return JToken.Parse(s.Substring(a, b - a + 1)); } catch (Newtonsoft.Json.JsonException) { throw new ClaudeError("fail", "وصل رد غير مفهوم. أعد المحاولة."); } }
  public async Task<(JObject res, List<string> evidence)> Research(string q, CancellationToken ct, Action<string> status) {
    Directory.CreateDirectory(work); var mcp = Path.Combine(work, "shamela.json");
    File.WriteAllText(mcp, new JObject { ["mcpServers"] = new JObject { ["shamela"] = new JObject { ["type"] = "http", ["url"] = set.ShamelaUrl } } }.ToString());
    var r = await Ask(Args("ask.txt", set.Model, "low", "WebSearch", "WebSearch,mcp__shamela", mcp), q, 120, ct, t => status(t.Contains("shamela") ? "أبحث في المكتبة الشاملة" : t == "WebSearch" ? "أبحث في الشبكة" : "أبحث"));
    var j = Json(r.text, '{', '}') as JObject ?? new JObject(); return (j, r.evidence);
  }
  public async Task<JArray> Proof(string text, CancellationToken ct) { var r = await Ask(Args("proof.txt", set.Model, "low", "", "", null), text, 90, ct, null); return Json(r.text, '[', ']') as JArray ?? new JArray(); }
  /// كلام المؤلف ← ما يُكتب. لا أدوات هنا، والنصوص المنقولة يجلبها البرنامج
  public async Task<JObject> Dictate(string said, string said2, string before, CancellationToken ct) { var r = await Ask(Args("dictate.txt", set.Model, "low", "", "", null), new JObject { ["said"] = said, ["said2"] = said2, ["before"] = before }.ToString(), 90, ct, null); return Json(r.text, '{', '}') as JObject ?? new JObject(); }
  public async Task<string> Status() {
    if (Find() == null) return "missing"; try { var s = await Run("auth status", "", 20, CancellationToken.None, null); return (bool?)(Json(s, '{', '}')["loggedIn"]) == true ? "ok" : "login"; } catch (ClaudeError) { return "login"; } }
}
public class Settings {
  public bool Auto = true, Uthmani = true, Footnote = true, Startup = true, Updates = true; public int Size = 1, Opens, Keys; public bool Toured, Simple = true; public string Model = "opus", Style = "short", Voice = "claude", /** ما يُفعل بالكلام بعد انتهائه: write أو ask */ Act = "write", ShamelaUrl = "https://qurangallery.com/mcp/shamela"; string file;
  public static Settings Load(string f) { Settings s = null; try { if (File.Exists(f)) s = Newtonsoft.Json.JsonConvert.DeserializeObject<Settings>(File.ReadAllText(f)); } catch (Newtonsoft.Json.JsonException) { } s = s ?? new Settings(); s.file = f; return s; }
  public void Save() { if (file == null) return; Directory.CreateDirectory(Path.GetDirectoryName(file)); File.WriteAllText(file, Newtonsoft.Json.JsonConvert.SerializeObject(this)); }
}
}
