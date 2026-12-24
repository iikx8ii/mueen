using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
namespace Mueen {
static class Gz { public static JObject Load(string f) { using (var s = new GZipStream(File.OpenRead(f), CompressionMode.Decompress)) using (var r = new JsonTextReader(new StreamReader(s, Encoding.UTF8))) return JObject.Load(r); } }
/// المصحف: كل نص يخرج من هنا منسوخ من الملف المدقق كما هو
public class Quran {
  class Aya { public int S, A, W0; public string[] U, P; public int[] Pi, Uf, Ut; }
  readonly List<Aya> ayat = new List<Aya>(); readonly List<int> w0 = new List<int>(); public readonly string[] Names; public readonly Matcher M = new Matcher();
  public Quran(string file) {
    var j = Gz.Load(file); Names = j["names"].ToObject<string[]>(); int w = 0, sura = 0; List<string> doc = null;
    foreach (JArray r in (JArray)j["rows"]) {
      var a = new Aya { S = (int)r[0], A = (int)r[1], W0 = w, U = ((string)r[2]).Split(' '), P = ((string)r[3]).Split(' '), Pi = r[4].ToObject<int[]>(), Uf = r[5].ToObject<int[]>(), Ut = r[6].ToObject<int[]>() };
      if (a.S != sura) { if (doc != null) M.AddDoc(doc); doc = new List<string>(); sura = a.S; }
      foreach (var i in a.Pi) doc.Add(Ar.Norm(a.P[i])); w += a.Pi.Length; ayat.Add(a); w0.Add(a.W0);
    }
    M.AddDoc(doc); M.Build();
  }
  int At(int pos) { int i = w0.BinarySearch(pos); return i >= 0 ? i : ~i - 1; }
  /// نص المدى من كلمة إلى كلمة. full: يكمل الآيات من أولها إلى آخرها
  public string Text(int ws, int we, bool uthmani, bool full) {
    int a = At(ws), b = At(we); var sb = new StringBuilder();
    for (int i = a; i <= b; i++) {
      var y = ayat[i]; int f = i == a && !full ? ws - y.W0 : 0, t = i == b && !full ? we - y.W0 : y.Pi.Length - 1;
      if (i > a) sb.Append(uthmani ? " ۝" + Ar.Num(ayat[i - 1].A) + " " : " (" + Ar.Num(ayat[i - 1].A) + ") ");
      sb.Append(uthmani ? string.Join(" ", y.U.Skip(y.Uf[f]).Take(y.Ut[t] - y.Uf[f] + 1)) : string.Join(" ", y.P.Skip(y.Pi[f]).Take(y.Pi[t] - y.Pi[f] + 1)));
    }
    return Regex.Replace(sb.ToString(), " (?=[ۖۗۘۙۚۛۜ])", ""); // علامة الوقف تلتصق بكلمتها كما في طبعة المجمع
  }
  public string Ref(int ws, int we) { var a = ayat[At(ws)]; var b = ayat[At(we)]; return Names[a.S - 1] + ": " + Ar.Num(a.A) + (b.A != a.A ? "-" + Ar.Num(b.A) : ""); }
  HashSet<string> trio; readonly object gate = new object();
  /// هل في الكلمات ثلاث متتالية وردت في القرآن؟ فحص سريع قبل البحث الدقيق
  public bool Trace(List<Tok> w) {
    lock (gate) if (trio == null) { var s = new HashSet<string>(); foreach (var a in ayat) { var k = a.Pi.Select(i => Ar.Norm(a.P[i])).ToList(); for (int i = 0; i + 2 < k.Count; i++) s.Add(k[i] + " " + k[i + 1] + " " + k[i + 2]); } trio = s; }
    for (int i = 0; i + 2 < w.Count; i++) if (trio.Contains(w[i].N + " " + w[i + 1].N + " " + w[i + 2].N)) return true; return false;
  }
  string uth; List<int> uAt, uWs, uWe;
  /// موضع نص مكتوب بالرسم العثماني كما هو، أو null
  public int[] Exact(string s) {
    lock (gate) if (uth == null) { var b = new StringBuilder(" "); uAt = new List<int>(); uWs = new List<int>(); uWe = new List<int>(); foreach (var a in ayat) for (int u = 0; u < a.U.Length; u++) { var x = Detector.Strict(a.U[u]); if (x == "") continue; int i = Array.FindIndex(a.Ut, t => t >= u); if (i < 0) i = a.Pi.Length - 1; int k = Array.FindLastIndex(a.Uf, f => f <= u); uAt.Add(b.Length); uWs.Add(a.W0 + i); uWe.Add(a.W0 + Math.Max(i, k)); b.Append(x).Append(' '); } uth = b.ToString(); }
    var q = string.Join(" ", s.Split(new[] { ' ', '\u00a0', '\u200f' }, StringSplitOptions.RemoveEmptyEntries).Select(Detector.Strict).Where(x => x != "")); if (q == "") return null; int p = uth.IndexOf(" " + q + " ", StringComparison.Ordinal); if (p < 0) return null; int f0 = uAt.BinarySearch(p + 1), l = uAt.BinarySearch(p + 1 + q.LastIndexOf(' ') + 1); return new[] { uWs[f0], uWe[l] };
  }
  /// رقم السورة من اسمها، أو ٠
  public int Sura(string name) { var n = Ar.Norm(name); int i = Array.FindIndex(Names, x => { var m = Ar.Norm(x); return m == n || m == "ال" + n; }); return i >= 0 ? i + 1 : n == "براءه" ? 9 : n == "المومن" ? 40 : n == "الاسراء" || n == "بني اسراءيل" ? 17 : n == "الدهر" ? 76 : n == "تبت" || n == "اللهب" ? 111 : 0; }
  public bool Whole(int ws, int we) { var b = ayat[At(we)]; return ayat[At(ws)].W0 == ws && b.W0 + b.Pi.Length - 1 == we; }
  public JObject Json(int ws, int we, bool uthmani) { var a = ayat[At(ws)]; var b = ayat[At(we)]; bool whole = Whole(ws, we);
    return new JObject { ["type"] = "quran", ["ws"] = ws, ["we"] = we, ["sura"] = Names[a.S - 1], ["s"] = a.S, ["from"] = a.A, ["to"] = b.A, ["ref"] = Ref(ws, we), ["text"] = Text(ws, we, uthmani, true), ["part"] = whole ? null : Text(ws, we, uthmani, false) }; }
  public bool Range(int s, int from, int to, out int ws, out int we) { ws = we = 0; int i = ayat.FindIndex(x => x.S == s && x.A == from), k = ayat.FindIndex(x => x.S == s && x.A == to); if (i < 0) return false; if (k < i || k - i > 19) k = i; ws = ayat[i].W0; we = ayat[k].W0 + ayat[k].Pi.Length - 1; return true; }
  // ما يُكتب قبل الآية عند السؤال عنها وليس منها
  static readonly string[] Lead = { "ما هي", "ما", "اريد", "ابحث عن", "الايه التي فيها", "الايه التي تقول", "الايه التي", "ايه فيها", "ايه عن", "ايات عن", "ايه", "الايه", "قال الله تعالي", "قال الله عز وجل", "قال الله", "يقول الله تعالي", "يقول الله", "قوله تعالي", "قال تعالي", "يقول تعالي", "تعالي" };
  internal static List<string> Strip(List<string> t, string[] lead) { bool more = true; while (more) { more = false; foreach (var l in lead) { var w = l.Split(' '); if (t.Count > w.Length && t.Take(w.Length).SequenceEqual(w)) { t = t.Skip(w.Length).ToList(); more = true; break; } } } return t; }
  static readonly Dictionary<string, int[]> Known = new Dictionary<string, int[]> { ["الكرسي"] = new[] { 2, 255, 255 }, ["الدين"] = new[] { 2, 282, 282 }, ["المداينه"] = new[] { 2, 282, 282 }, ["النور"] = new[] { 24, 35, 35 }, ["التطهير"] = new[] { 33, 33, 33 }, ["المباهله"] = new[] { 3, 61, 61 } };
  /// «البقرة ٢٥٥» و«سورة الإخلاص» و«آية الكرسي»: موضع مذكور باسمه لا بلفظه
  public int[] Named(string q) {
    var t = Ar.Tokens(q).Select(x => x.N).ToList(); var n = Ar.Digits(q); bool sura = t.Contains("سوره"), aya = t.Count == 2 && (t[0] == "ايه" || t[0] == "الايه"); int ws, we;
    if (aya && n.Count == 0) return Known.TryGetValue(t[1], out var k) && Range(k[0], k[1], k[2], out ws, out we) ? new[] { ws, we } : null; if (t.Count == 2 && t[0] == "خواتيم" && t[1] == "البقره") return Range(2, 285, 286, out ws, out we) ? new[] { ws, we } : null;
    if (!sura && n.Count == 0) return null; var name = t.Where(x => x != "سوره" && x != "ايه" && x != "الايه" && x != "ايات" && x != "الايات" && x != "رقم" && x != "من" && x != "الي").ToList(); if (name.Count == 0 || name.Count > 2) return null; int s = Sura(string.Join(" ", name)); if (s == 0) return null;
    int last = ayat.Last(x => x.S == s).A, a = n.Count > 0 ? n[0] : 1, b = n.Count > 1 ? n[1] : n.Count > 0 ? a : last <= 20 ? last : 1; return Range(s, a, b, out ws, out we) ? new[] { ws, we } : null;
  }
  /// كل نتيجة: أول كلمة وآخرها، ثم ١ إن كانت قريبة لا مطابقة
  public List<int[]> Find(string q, int max = 8) {
    var r = new List<int[]>(); var t = Ar.Tokens(q).Select(x => x.N).ToList(); if (t.Count == 0) return r;
    if (Named(q) is int[] byName) return new List<int[]> { new[] { byName[0], byName[1], 0 } }; if (t.Count > 1 && q.IndexOfAny("ٱـٰۡۥۦ".ToCharArray()) >= 0 && Exact(q) is int[] same) r.Add(new[] { same[0], same[1], 0 });
    void Add(int a, int b, int near) { if (r.Count < max && !r.Any(x => At(x[0]) == At(a) || x[0] <= b && x[1] >= a)) r.Add(new[] { a, b, near }); }
    void Close(List<string> w) { foreach (var h in M.Search(w, max)) if (h.M >= Math.Max(1, (int)Math.Ceiling(w.Count * .6))) Add(h.Ds, h.De, 0); }
    void All(List<string> w) { Close(w); if (r.Count < max) foreach (var k in M.Bag(w, At, max)) { var y = ayat[k.Key]; Add(y.W0, y.W0 + y.Pi.Length - 1, 0); } }
    var bare = Strip(t, Lead); if (bare.Count > 2 && !(M.Search(bare, 1).FirstOrDefault()?.Exact == bare.Count)) foreach (var c in M.Complete(bare[bare.Count - 2], bare[bare.Count - 1], 20, true)) { var w = bare.Take(bare.Count - 1).Concat(new[] { c }).ToList(); foreach (var h in M.Search(w, 4)) if (h.Exact == w.Count && h.Errs == 0) Add(h.Ds, h.De, 0); } // «إن مع الع»: ما يكمل العبارة نفسها أولًا
    if (bare.Count < t.Count) { if (M.Search(t, 1).FirstOrDefault() is Hit h && h.M == t.Count) Close(t); All(bare); } else All(t);
    var end = bare[bare.Count - 1]; if (end.Length >= 2 && (r.Count == 0 || !M.Has(end))) { var head = bare.Take(bare.Count - 1).ToList(); foreach (var c in M.Complete(head.LastOrDefault(), end)) { if (r.Count >= max) break; All(head.Concat(new[] { c }).ToList()); } }
    if (r.Count < 3) foreach (var k in M.Loose(bare, At, max)) { var y = ayat[k.Key]; Add(y.W0, y.W0 + y.Pi.Length - 1, 1); }
    return r;
  }
}
/// كتب الحديث السبعة
public class Hadith {
  class H { public int B, N; public string T, G; public int W0; public List<Tok> K; }
  readonly List<H> all = new List<H>(); readonly string[] books; public readonly Matcher M = new Matcher();
  public Hadith(string file) {
    var j = Gz.Load(file); books = j["books"].ToObject<string[]>(); int w = 0;
    foreach (JArray r in (JArray)j["rows"]) { var h = new H { B = (int)r[0], N = (int)r[1], T = (string)r[2], G = (string)r[3], W0 = w }; var k = Ar.Tokens(h.T); w += k.Count; M.AddDoc(k.Select(x => x.N)); all.Add(h); }
    M.Build();
  }
  List<Tok> K(H h) => Ar.Tokens(h.T);
  public int Rank(Hit h) { var x = all[h.Doc]; int g = x.B < 2 ? 0 : x.G.StartsWith("صحيح") ? 1 : x.G.Contains("صحيح") ? 2 : x.G.StartsWith("حسن") ? 3 : 5; return g * 10 + x.B; }
  public string Slice(int ws, int we) { var h = all[M.DocOf(ws)]; var k = K(h); return h.T.Substring(k[ws - h.W0].S, k[we - h.W0].E - k[ws - h.W0].S); }
  /// المتن: ما بين علامتي التنصيص إن وقع التطابق داخلهما، وإلا فمن أول التطابق إلى آخر الحديث. وهو دائمًا جزء متصل من المصدر
  public string Matn(int ws, int we) {
    var h = all[M.DocOf(ws)]; var k = K(h); int s = k[ws - h.W0].S, e = k[we - h.W0].E; int o = -1, i = -1; bool open = false;
    while ((i = h.T.IndexOf('"', i + 1)) >= 0) { if (!open) { if (i >= e) break; o = i; open = true; } else { open = false; if (o < s && i >= e) return Clean(h.T.Substring(o + 1, i - o - 1)); } }
    if (open && o < s) return Clean(h.T.Substring(o + 1)); return Clean(h.T.Substring(s));
  }
  public int Last(int ws) { var h = all[M.DocOf(ws)]; return h.W0 + K(h).Count - 1; }
  static string Clean(string t) => Regex.Replace(t.Replace("\"", ""), " {2,}", " ").Trim(' ', '.', '،', ':', '-', '؛');
  public string Source(int ws) { var h = all[M.DocOf(ws)]; return books[h.B] + (h.N == 0 ? "" : "، رقم (" + Ar.Num(h.N) + ")"); } // ٠: لم يذكر المصدر رقمه
  public int Book(int ws) => all[M.DocOf(ws)].B; public string No(int ws) { var n = all[M.DocOf(ws)].N; return n == 0 ? "" : "n" + Ar.Num(n); }
  /// للعرض فقط ولا يُكتب في الكتاب: المصدر يختصر الأحكام المركبة، مثل «صحيح دون قوله كذا»، إلى كلمة واحدة
  public string Grade(int ws) { var h = all[M.DocOf(ws)]; if (h.B < 2) return ""; if (h.G == "") return ""; return (h.B == 6 ? "خلاصة حكم سليم الهلالي: " : "خلاصة حكم الألباني: ") + h.G; }
  public bool Weak(int ws) { var h = all[M.DocOf(ws)]; return new[] { "ضعيف", "موضوع", "منكر", "شاذ", "باطل" }.Any(h.G.Contains); }
  public JObject Json(int ws, int we) { var h = all[M.DocOf(ws)]; return new JObject { ["type"] = "hadith", ["ws"] = ws, ["we"] = we, ["ref"] = Source(ws), ["grade"] = Grade(ws), ["weak"] = Weak(ws), ["text"] = Matn(ws, we), ["part"] = Slice(ws, we), ["cut"] = Ar.Tokens(Matn(ws, we)).Count > we - ws + 1, ["full"] = h.T.Replace("\"", "") }; }
  static readonly string[] Lead = { "ما صحه", "ما", "اريد", "ابحث عن", "الحديث الذي فيه", "حديث فيه", "حديث عن", "احاديث عن", "حديث", "الحديث", "وعن", "عن النبي", "عن رسول الله", "قال رسول الله", "قال النبي", "قول النبي", "قوله", "انه قال", "قال", "صلي الله عليه وسلم", "عليه الصلاه والسلام" };
  /// «البخاري ١٣»: حديث مذكور برقمه في كتابه
  int Named(string q) { var n = Ar.Digits(q); if (n.Count != 1) return -1; var t = Ar.Tokens(q).Select(x => x.N).Where(x => x != "حديث" && x != "رقم" && x != "صحيح" && x != "سنن" && x != "في" && x != "رواه" && x != "الامام").ToList(); if (t.Count == 0 || t.Count > 2) return -1; int b = Array.FindIndex(books, x => { var k = Ar.Tokens(x).Select(y => y.N).ToList(); return t.All(k.Contains); }); return b < 0 ? -1 : all.FindIndex(h => h.B == b && h.N == n[0]); }
  /// كل نتيجة: أول كلمة وآخرها، ثم ١ إن كانت قريبة لا مطابقة
  public List<int[]> Find(string q, int max = 8) {
    var r = new List<int[]>(); var t = Ar.Tokens(q.Replace("ﷺ", " ")).Select(x => x.N).ToList(); if (t.Count == 0) return r; int byNo = Named(q); if (byNo >= 0) { var h = all[byNo]; return new List<int[]> { new[] { h.W0, h.W0 + K(h).Count - 1, 0 } }; }
    void Bag(IEnumerable<int> docs, Func<string, bool> hit, int near) { foreach (var d in docs) { if (r.Count >= max) return; if (r.Any(x => M.DocOf(x[0]) == d)) continue; var h = all[d]; var kk = K(h); int f = kk.FindIndex(x => hit(x.N)); if (f < 0) f = 0; int l = kk.FindLastIndex(x => hit(x.N)); if (l < f) l = f; r.Add(new[] { h.W0 + f, h.W0 + l, near }); } }
    void All(List<string> w) {
      foreach (var h in M.Search(w, max * 3).Where(h => h.M >= Math.Max(2, (int)Math.Ceiling(w.Count * .6))).OrderByDescending(h => Math.Round(h.Score / 2)).ThenBy(Rank)) { if (r.Count >= max) break; if (!r.Any(x => x[0] == h.Ds && x[1] == h.De)) r.Add(new[] { h.Ds, h.De, 0 }); }
      if (r.Count < max) Bag(M.Bag(w, M.DocOf, max * 3).OrderByDescending(k => k.Value).ThenBy(k => all[k.Key].B).Select(k => k.Key), x => w.Contains(x) || w.Any(y => "ال" + y == x), 0); }
    var bare = Quran.Strip(t, Lead); All(bare);
    var end = bare[bare.Count - 1]; if (end.Length >= 2 && (r.Count == 0 || !M.Has(end))) { var head = bare.Take(bare.Count - 1).ToList(); foreach (var c in M.Complete(head.LastOrDefault(), end, 3)) { if (r.Count >= max) break; All(head.Concat(new[] { c }).ToList()); } }
    if (r.Count < 3) { var st = new HashSet<string>(bare.Select(Ar.Stem)); Bag(M.Loose(bare, M.DocOf, max * 3).OrderByDescending(k => k.Value).ThenBy(k => all[k.Key].B).Select(k => k.Key), x => Matcher.Akin(x, st), 1); }
    return r;
  }
}
}
