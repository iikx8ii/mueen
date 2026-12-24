using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
namespace Mueen {
/// MueenTest.exe --hear 40 [--ref ملف.txt]: يسمع المايك كذا ثانية، ثم يقيس السماع على التسجيل نفسه. الصوت في الذاكرة وحدها ولا يُحفظ
static class Hear {
  /// نسبة الكلمات الخطأ مقارنة بالنص المعروف، بلا تشكيل. النص أطول من المقطع، فنأخذ أقرب جزء منه
  public static double Wer(string said, string truth) {
    var a = Ar.Tokens(said).Select(x => x.N).ToArray(); var b = Ar.Tokens(truth).Select(x => x.N).ToArray(); if (a.Length == 0) return 1; var d = new int[b.Length + 1]; // بداية حرة في النص
    for (int i = 1; i <= a.Length; i++) { int prev = d[0]; d[0] = i; for (int j = 1; j <= b.Length; j++) { int c = Math.Min(Math.Min(d[j], d[j - 1]) + 1, prev + (a[i - 1] == b[j - 1] ? 0 : 1)); prev = d[j]; d[j] = c; } } return d.Min() / (double)a.Length;
  }
  static bool Loud(List<float> l) { try { return l.ToArray().Any(x => Math.Abs(x) > .01f); } catch (ArgumentException) { return false; } catch (IndexOutOfRangeException) { return false; } }
  /// ما تشغّله سماعات الجهاز، دون المرور بالمايك: كثير من المايكات تمسح صوت السماعات
  static float[] Loop(int sec) {
    var all = new List<float>(); using (var c = new NAudio.Wave.WasapiLoopbackCapture()) { int ch = c.WaveFormat.Channels, k = c.WaveFormat.SampleRate / 16000; var acc = 0f; int n = 0; if (k * 16000 != c.WaveFormat.SampleRate) throw new InvalidOperationException("معدل غير مدعوم " + c.WaveFormat); c.DataAvailable += (o, e) => { for (int i = 0; i + 4 * ch <= e.BytesRecorded; i += 4 * ch) { for (int j = 0; j < ch; j++) acc += BitConverter.ToSingle(e.Buffer, i + 4 * j); if (++n == k) { all.Add(acc / (k * ch)); acc = 0; n = 0; } } }; c.StartRecording(); for (int i = 0; i < 400 && !Loud(all); i++) Thread.Sleep(100); if (!Loud(all)) { c.StopRecording(); return new float[0]; } Console.WriteLine("بدأ الصوت"); Thread.Sleep(sec * 1000); c.StopRecording(); Thread.Sleep(300); }
    var s = all.ToArray(); int at = Array.FindIndex(s, x => Math.Abs(x) > .01f); return s.Skip(Math.Max(0, at - 3200)).ToArray();
  }
  public static int Run(string root, int sec, string refFile, bool loop) {
    var truth = refFile == null ? null : File.ReadAllText(refFile); float[] s; if (loop) { Console.WriteLine("أسمع السماعات " + sec + " ثانية"); s = Loop(sec); } else { var all = new List<float>(); var mic = new Mic(); mic.Start(x => { lock (all) all.AddRange(x); }); Console.WriteLine("أسمع " + sec + " ثانية"); Thread.Sleep(sec * 1000); mic.Stop(); lock (all) s = all.ToArray(); }
    Console.WriteLine("وصل " + s.Length / 16000.0 + " ثانية، أعلى صوت " + s.Select(Math.Abs).DefaultIfEmpty(0).Max().ToString("0.000") + "، ومتوسطه " + Math.Sqrt(s.Select(v => (double)v * v).DefaultIfEmpty(0).Average()).ToString("0.0000"));
    var user = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Mueen", "voice"); var vad = Path.Combine(root, "data", "silero_vad.onnx");
    void Go(string n, bool live, int patience) {
      var e = new Ear(new EarModel(user), vad) { Patience = patience }; e.Warm(); int k = 0; e.Heard = _ => k++; e.Start(); var w = Stopwatch.StartNew(); for (int i = 0; i < s.Length; i += 1280) { e.Feed(s.Skip(i).Take(1280).ToArray()); if (live) while (w.ElapsedMilliseconds < i / 16) Thread.Sleep(5); }
      w.Restart(); var t = e.Stop().Result; Console.WriteLine("\n" + n + ": كلمات " + Ar.Tokens(t).Count + "، انتهى بعد التوقف بـ" + w.ElapsedMilliseconds + "ms" + (truth == null ? "" : "، خطأ " + (Wer(t, truth) * 100).ToString("0") + "٪") + "\n   " + t); if (e.Second != t) Console.WriteLine("   السريع" + (truth == null ? "" : "، خطأ " + (Wer(e.Second, truth) * 100).ToString("0") + "٪") + ": " + e.Second); e.Rest();
    }
    Go("بسرعة الكلام، والأدق حتى ينتهي", true, 90000); return 0;
  }
}
}
