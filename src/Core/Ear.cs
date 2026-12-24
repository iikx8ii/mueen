using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SherpaOnnx;
namespace Mueen {
/// يحوّل الصوت إلى نص على الجهاز نفسه. الصوت يبقى في الذاكرة ولا يُحفظ ولا يُرسل.
/// سماعان معًا: سريع يُظهر الكلمة فور نطقها، وأدق يصل بعد كل وقفة
public class Ear {
  const int Rate = 16000, Win = 512; readonly EarModel model; public EarModel Model => model; readonly string vadFile; OfflineRecognizer rec; OnlineRecognizer fast; readonly object gate = new object(), gate2 = new object(); Session now;
  public Ear(EarModel model, string vadFile) { this.model = model; this.vadFile = vadFile; }
  /// النص كله حتى الآن. يُستدعى من خيط آخر
  public Action<string> Heard; /** ما سمعه السريع في آخر مرة */ public string Second = ""; /** أقصى انتظار للسماع الأدق بعد التوقف */ public int Patience = 8000;
  class Session { public Action<string> Peek; public readonly BlockingCollection<float[]> In = new BlockingCollection<float[]>(), Live = new BlockingCollection<float[]>(); public volatile bool Dead; public volatile string Text = ""; public Task<string> Work; public Task Show; public readonly ManualResetEventSlim Up = new ManualResetEventSlim(); public void End() { In.CompleteAdding(); Live.CompleteAdding(); } }
  /// peek: معاينة فورية بالسريع وحده، وكلود هو الذي يسمع فعلًا
  public void Start(Action<string> peek = null) { Cancel(); var s = new Session { Peek = peek }; s.Show = Task.Factory.StartNew(() => Stream(s), TaskCreationOptions.LongRunning); s.Work = Task.Factory.StartNew(() => Listen(s), TaskCreationOptions.LongRunning); now = s; }
  public void Feed(float[] x) { var s = now; if (s != null && !s.In.IsAddingCompleted) try { s.In.Add(x); s.Live.Add(x); } catch (InvalidOperationException) { } }
  public async Task<string> Stop() { var s = now; now = null; if (s == null) return ""; s.End(); await s.Show; Second = s.Text; if (await Task.WhenAny(s.Work, Task.Delay(Patience)) != s.Work && s.Text != "") { s.Dead = true; return s.Text; } var t = await s.Work; if (!model.Light && Made(t, s.Text)) return Ar.Tokens(s.Text).Count > 2 ? s.Text : ""; if (t == "" && (model.Light || Ar.Tokens(s.Text).Count > 2)) return s.Text; if (Short(t, s.Text)) { Second = t; return s.Text; } return t; } // جهاز بطيء: نكتفي بالسماع السريع
  /// الأدق يسقط أحيانًا جملة كاملة. إن نقص كثيرًا عن السريع قُدّم السريع، ويبقى الآخر ليقارن كلود بينهما
  public static bool Short(string exact, string quick) { int a = Ar.Tokens(exact).Count, b = Ar.Tokens(quick).Count; return b >= 8 && a < b * .8; }
  /// الأدق يخترع كلامًا من ضجيج الغرفة. إن كتب كثيرًا والسريع لم يسمع شيئًا يُذكر فهو من عنده
  public static bool Made(string exact, string quick) { int a = Ar.Tokens(exact).Count, b = Ar.Tokens(quick).Count; return a >= 5 && a > b * 4 + 3; }
  /// يبقي العربية والأرقام والترقيم، ويحذف ما تسرب من لغات أخرى لا تُكتب بحروفنا ولا باللاتينية
  static string Ours(string t) => System.Text.RegularExpressions.Regex.Replace(t, "[\u3000-\u9fff\uac00-\ud7af\u0400-\u04ff\u0e00-\u0e7f]+", " ").Trim();
  public void Cancel() { var s = now; now = null; if (s != null) { s.Dead = true; s.End(); } }
  /// يجهّز السماع السريع قبل أول ضغطة، فيظهر الكلام من أول كلمة
  public void Warm() { if (model.LiveReady) lock (gate2) Load2(); }
  /// هل يعمل المحرك على هذا الجهاز؟ لا يحتاج إلى تنزيل السماعة
  public static bool Probe(string vadFile) { var c = new VadModelConfig(); c.SileroVad.Model = vadFile; c.SampleRate = Rate; using (var v = new VoiceActivityDetector(c, 5)) { v.AcceptWaveform(new float[Win]); return !v.IsSpeechDetected(); } }
  /// يحرر الذاكرة بعد طول السكوت
  public void Rest(bool all = true) { if (now == null && Monitor.TryEnter(gate)) try { rec?.Dispose(); rec = null; } finally { Monitor.Exit(gate); } if (all && now == null && Monitor.TryEnter(gate2)) try { fast?.Dispose(); fast = null; } finally { Monitor.Exit(gate2); } }
  static string F(string dir, string p) => Directory.GetFiles(dir, p).OrderBy(x => x.Contains("int8") ? 0 : 1).First();
  OfflineRecognizer Load() { if (rec != null) return rec; var d = model.Dir(1); var c = new OfflineRecognizerConfig(); c.ModelConfig.Whisper.Encoder = F(d, "*encoder*.onnx"); c.ModelConfig.Whisper.Decoder = F(d, "*decoder*.onnx"); c.ModelConfig.Whisper.Language = "ar"; c.ModelConfig.Whisper.Task = "transcribe"; c.ModelConfig.Tokens = F(d, "*tokens.txt"); c.ModelConfig.NumThreads = Math.Max(Math.Min(3, Environment.ProcessorCount), Math.Min(8, Environment.ProcessorCount / 2)); return rec = new OfflineRecognizer(c); }
  OnlineRecognizer Load2() { if (fast != null) return fast; var d = model.Dir(0); var c = new OnlineRecognizerConfig(); c.ModelConfig.Transducer.Encoder = F(d, "encoder*.onnx"); c.ModelConfig.Transducer.Decoder = F(d, "decoder*.onnx"); c.ModelConfig.Transducer.Joiner = F(d, "joiner*.onnx"); c.ModelConfig.Tokens = F(d, "tokens.txt"); c.ModelConfig.NumThreads = 1; c.EnableEndpoint = 1; c.Rule1MinTrailingSilence = 2.4f; c.Rule2MinTrailingSilence = 1.2f; c.Rule3MinUtteranceLength = 25; return fast = new OnlineRecognizer(c); }
  void Stream(Session s) {
    lock (gate2) { OnlineRecognizer r; try { r = Load2(); } finally { s.Up.Set(); } var done = ""; using (var st = r.CreateStream()) {
      void Step() { while (r.IsReady(st)) r.Decode(st); var t = Ours(r.GetResult(st).Text); if (Ar.Norm(t) == "") t = ""; var all = done == "" ? t : t == "" ? done : done + " " + t; if (all != s.Text && !s.Dead) { s.Text = all; (s.Peek ?? Heard)?.Invoke(all); } if (r.IsEndpoint(st)) { done = all; r.Reset(st); } }
      foreach (var x in s.Live.GetConsumingEnumerable()) { if (s.Dead) return; st.AcceptWaveform(Rate, x); Step(); } st.AcceptWaveform(Rate, new float[Rate * 3 / 4]); st.InputFinished(); if (!s.Dead) Step(); } }
  }
  string Listen(Session s) {
    s.Up.Wait(); if (model.Light || s.Peek != null) { foreach (var x in s.In.GetConsumingEnumerable()) { } return ""; } // السريع أولًا ليظهر الكلام حالًا
    lock (gate) {
      var r = Load(); var vc = new VadModelConfig(); vc.SileroVad.Model = vadFile; vc.SileroVad.Threshold = .4f; vc.SileroVad.MinSilenceDuration = .5f; vc.SileroVad.MinSpeechDuration = .2f; vc.SileroVad.MaxSpeechDuration = 11; vc.SileroVad.WindowSize = Win; vc.SampleRate = Rate;
      using (var vad = new VoiceActivityDetector(vc, 60)) {
        var text = new StringBuilder(); var buf = new List<float>();
        void Take() { while (!vad.IsEmpty()) { var g = vad.Front(); vad.Pop(); if (s.Dead) continue; var t = Decode(r, g.Samples); if (t == "") continue; if (text.Length > 0) text.Append(' '); text.Append(t); } }
        foreach (var x in s.In.GetConsumingEnumerable()) { if (s.Dead) return ""; buf.AddRange(x); int i = 0; for (; i + Win <= buf.Count; i += Win) vad.AcceptWaveform(buf.GetRange(i, Win).ToArray()); buf.RemoveRange(0, i); Take(); }
        if (buf.Count > 0) vad.AcceptWaveform(buf.Concat(new float[Win - buf.Count]).ToArray()); vad.Flush(); Take(); return s.Dead ? "" : text.ToString();
      }
    }
  }
  // ما يتوهمه المحرك عند الضجيج، لأنه تعلّم من ترجمات الأفلام
  static readonly string[] Ghost = { "اشتركوا في القناه", "ترجمه نانسي قنقر", "شكرا للمشاهده", "شكرا على المشاهده", "الترجمه من قبل", "سبتايتل" };
  static string Decode(OfflineRecognizer r, float[] x) {
    var y = new float[x.Length + 8000]; Array.Copy(x, 0, y, 3200, x.Length); using (var st = r.CreateStream()) { st.SetOption("max_tokens_per_second", "30"); st.SetOption("max_context_tokens", "440"); st.AcceptWaveform(Rate, y); r.Decode(st); var t = Ours(st.Result.Text); var n = Ar.Norm(t); return n == "" || Ghost.Any(g => n == g || n.StartsWith(g) && n.Length < g.Length + 12) ? "" : t; }
  }
}
public class Pack { public string Name, Url, Sha; public long Size; }
/// ملفا السماعة: يُنزَّلان مرة واحدة من مصدرهما الرسمي ويُتحقق منهما
public class EarModel {
  const string Base = "https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/"; readonly string dir; readonly Pack[] packs;
  static readonly Pack[] Real = { new Pack { Name = "live", Url = Base + "sherpa-onnx-streaming-zipformer-ar_en_id_ja_ru_th_vi_zh-2025-02-10.tar.bz2", Sha = "b2365f521a4e68cef277d37add05e05688e087ebfd93435d53740125a96b24b0", Size = 259067783 }, new Pack { Name = "whisper-turbo", Url = Base + "sherpa-onnx-whisper-turbo.tar.bz2", Sha = "b11acbbcd660b44a8e0df33724feb5aaa709cf65668f2823d59f656312544f22", Size = 563790207 } };
  /** جهاز ذاكرته قليلة: السماع السريع وحده */ public readonly bool Light;
  public EarModel(string dir, bool light = false, params Pack[] packs) { this.dir = dir; Light = light; this.packs = packs.Length > 0 ? packs : light ? Real.Take(1).ToArray() : Real; } public long Megabytes => packs.Sum(p => p.Size) / 1000000 / 10 * 10;
  public string Dir(int i) => Path.Combine(dir, packs[i].Name); bool Has(int i) => File.Exists(Path.Combine(Dir(i), "ok")); public bool Ready => Enumerable.Range(0, packs.Length).All(Has); /** السريع وحده: يكفي ليظهر الكلام أثناء النطق */ public bool LiveReady => Has(0);
  public volatile int Percent; public volatile bool Busy; public volatile string Error = "";
  Task job = Task.CompletedTask; readonly object one = new object();
  /// live: السريع وحده. وإن كان تنزيل يجري في الخلفية انتظرناه ثم أكملنا ما بقي، فلا ينزل الملف مرتين
  public Task Get(CancellationToken ct, bool live = false) { lock (one) { var was = job; return job = Next(was, ct, live); } }
  async Task Next(Task was, CancellationToken ct, bool live) {
    while (!was.IsCompleted) { if (ct.IsCancellationRequested) { await was; return; } await Task.WhenAny(was, Task.Delay(300)); }
    if (live ? LiveReady : Ready) return; Percent = 0; Busy = true; Error = ""; try { int n1 = live ? 1 : packs.Length; long all = packs.Take(n1).Sum(p => p.Size), before = 0; for (int i = 0; i < n1; before += packs[i++].Size) if (!Has(i)) await Fetch(packs[i], Dir(i), n => Percent = (int)((before + n) * 97 / all), ct); Percent = 100; } catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    catch (Exception e) when (e is HttpRequestException || e is IOException || e is OperationCanceledException || e is InvalidDataException || e is UnauthorizedAccessException || e is System.ComponentModel.Win32Exception) { Error = e is InvalidDataException ? e.Message : "انقطع التنزيل. تأكد من الإنترنت ثم أعد المحاولة، وسيكمل من حيث توقف."; } finally { Busy = false; }
  }
  async Task Fetch(Pack k, string to, Action<long> at, CancellationToken ct) {
    Directory.CreateDirectory(dir); var part = Path.Combine(dir, k.Name + ".part"); long size = k.Size, have = File.Exists(part) ? new FileInfo(part).Length : 0; if (have > size) { File.Delete(part); have = 0; }
    if (new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dir))).AvailableFreeSpace < size * 3 - have) throw new InvalidDataException("لا تكفي المساحة على القرص. يلزم نحو ٢ جيجابايت فارغة.");
    if (have < size) using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) }) using (var q = new HttpRequestMessage(HttpMethod.Get, k.Url)) {
      if (have > 0) q.Headers.Range = new RangeHeaderValue(have, null);
      using (var r = await http.SendAsync(q, HttpCompletionOption.ResponseHeadersRead, ct)) { r.EnsureSuccessStatusCode(); if (r.StatusCode != System.Net.HttpStatusCode.PartialContent) have = 0;
        using (var i = await r.Content.ReadAsStreamAsync()) using (var o = new FileStream(part, have > 0 ? FileMode.Append : FileMode.Create)) { var b = new byte[1 << 17]; int n; do { var read = i.ReadAsync(b, 0, b.Length, ct); if (await Task.WhenAny(read, Task.Delay(60000, ct)) != read) { ct.ThrowIfCancellationRequested(); throw new IOException("توقف"); } n = await read; if (n > 0) { o.Write(b, 0, n); have += n; at(have); } } while (n > 0); } }
      if (have < size) throw new IOException("ناقص");
    }
    bool good; using (var h = SHA256.Create()) using (var f = File.OpenRead(part)) good = BitConverter.ToString(h.ComputeHash(f)).Replace("-", "").ToLowerInvariant() == k.Sha; if (!good) { File.Delete(part); throw new InvalidDataException("وصل الملف تالفًا فحذفته. أعد المحاولة."); }
    var tmp = Path.Combine(dir, "new"); if (Directory.Exists(tmp)) Directory.Delete(tmp, true); Directory.CreateDirectory(tmp); bool win = Path.DirectorySeparatorChar == '\\';
    using (var p = Process.Start(new ProcessStartInfo(win ? Path.Combine(Environment.SystemDirectory, "tar.exe") : "tar", "-xf \"" + part + "\" -C \"" + tmp + "\"") { UseShellExecute = false, CreateNoWindow = true })) { try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } while (!p.WaitForExit(300)) if (ct.IsCancellationRequested) { p.Kill(); ct.ThrowIfCancellationRequested(); } if (p.ExitCode != 0) throw new InvalidDataException("لم يُفتح ملف السماعة. أعد المحاولة."); }
    if (Directory.Exists(to)) Directory.Delete(to, true); Directory.Move(Directory.GetDirectories(tmp).Single(), to); Directory.Delete(tmp, true); File.WriteAllText(Path.Combine(to, "ok"), k.Sha); File.Delete(part);
  }
}
}
