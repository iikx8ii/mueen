using System; using System.Collections.Generic; using System.Diagnostics; using System.IO; using System.Linq; using System.Net; using System.Security.Cryptography; using System.Threading; using System.Threading.Tasks; using Mueen;
/// ear <المجلد> <مجلد النموذج> <ملفات wav>: يسمع الملفات كأنها من المايك. fetch: يختبر التنزيل على خادم محلي
static class EarTest {
  public static float[] Wav(string f) { var b = File.ReadAllBytes(f); int i = 12; while (System.Text.Encoding.ASCII.GetString(b, i, 4) != "data") i += 8 + BitConverter.ToInt32(b, i + 4); int n = Math.Min(BitConverter.ToInt32(b, i + 4), b.Length - i - 8) / 2; return Enumerable.Range(0, n).Select(k => BitConverter.ToInt16(b, i + 8 + k * 2) / 32768f).ToArray(); }
  public static async Task<string> Hear(Ear e, float[] x, bool live, Action<string> log) {
    e.Heard = log; e.Start(); for (int i = 0; i < x.Length; i += 1600) { e.Feed(x.Skip(i).Take(1600).ToArray()); if (live) await Task.Delay(100); } var sw = Stopwatch.StartNew(); var t = await e.Stop(); log?.Invoke($"== بعد التوقف بـ {sw.ElapsedMilliseconds}ms: {t}"); return t;
  }
  public static async Task<int> Run(string root, string[] a) {
    var e = new Ear(new EarModel(a[0]), root + "/data/silero_vad.onnx"); Console.WriteLine("المحرك: " + Ear.Probe(root + "/data/silero_vad.onnx")); long m0 = Process.GetCurrentProcess().WorkingSet64; var s0 = Stopwatch.StartNew(); e.Warm(); Console.WriteLine($"تجهيز السريع {s0.ElapsedMilliseconds}ms، {(Process.GetCurrentProcess().WorkingSet64 - m0) >> 20}MB"); foreach (var f in a.Skip(1)) { var sw = Stopwatch.StartNew(); await Hear(e, Wav(f), true, t => Console.WriteLine($"{sw.ElapsedMilliseconds,6} {t}")); }
    var quiet = new float[16000 * 3]; Console.WriteLine("صمت: «" + await Hear(e, quiet, false, null) + "»"); var rnd = new Random(1); Console.WriteLine("ضجيج: «" + await Hear(e, quiet.Select(_ => (float)(rnd.NextDouble() - .5) * .1f).ToArray(), false, null) + "»");
    e.Start(); e.Feed(Wav(a[1])); e.Cancel(); Console.WriteLine("بعد الإلغاء: «" + await e.Stop() + "»"); Console.WriteLine($"الذاكرة {Process.GetCurrentProcess().WorkingSet64 >> 20}MB"); e.Rest(); return 0;
  }
  public static async Task<int> Fetch() {
    int bad = 0; void T(string n, bool ok, string d = "") { Console.WriteLine((ok ? "  نجح  " : "**فشل** ") + n + (ok ? "" : " <<" + d + ">>")); if (!ok) bad++; }
    var dir = Path.Combine(Path.GetTempPath(), "mueen-fetch"); if (Directory.Exists(dir)) Directory.Delete(dir, true); Directory.CreateDirectory(dir + "/src/m"); File.WriteAllBytes(dir + "/src/m/a.bin", RandomNumberGenerator.GetBytes(3 << 20)); Process.Start("tar", $"-cjf \"{dir}/m.tar.bz2\" -C \"{dir}/src\" m").WaitForExit(); var data = File.ReadAllBytes(dir + "/m.tar.bz2"); var sha = Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
    Pack K(string n) => new Pack { Name = n, Url = "http://localhost:8124/" + n, Sha = sha, Size = data.Length };
    int cut = data.Length / 2; long from = -1; bool hurt = false; var l = new HttpListener(); l.Prefixes.Add("http://localhost:8124/"); l.Start(); _ = Task.Run(async () => { while (true) { var c = await l.GetContextAsync(); var rg = c.Request.Headers["Range"]; int s = rg == null ? 0 : int.Parse(rg[6..^1]); if (s > 0) from = s; if (s > 0) c.Response.StatusCode = 206; var b = data[s..]; if (hurt) b[10] ^= 1; try { if (cut > 0) { c.Response.OutputStream.Write(b, 0, cut); cut = 0; c.Response.OutputStream.Flush(); c.Response.Abort(); } else { c.Response.OutputStream.Write(b); c.Response.Close(); } } catch (Exception) { } } });
    var m = new EarModel(dir + "/v", false, K("a"), K("b")); await m.Get(default); T("انقطاع الإنترنت: رسالة، والجزء محفوظ", !m.Ready && m.Error != "" && new FileInfo(dir + "/v/a.part").Length > 0, m.Error); long had = new FileInfo(dir + "/v/a.part").Length;
    await m.Get(default); T("يكمل من حيث توقف", m.Ready && from == had && File.ReadAllBytes(m.Dir(0) + "/a.bin").SequenceEqual(File.ReadAllBytes(dir + "/src/m/a.bin")) && !File.Exists(dir + "/v/a.part"), m.Error + from + "/" + had);
    hurt = true; var m2 = new EarModel(dir + "/w", false, K("a")); await m2.Get(default); T("ملف تالف: يُرفض ويُحذف", !m2.Ready && m2.Error.Contains("تالف") && !File.Exists(dir + "/w/a.part"), m2.Error); Directory.Delete(dir, true); return bad;
  }
}
