using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
namespace Mueen {
/// اقتراح يظهر من تلقاء نفسه: الموضع في الفقرة وما يقابله في المصدر
public class Suggestion { public string Kind, Key, Typed; public int Start, End, Ws, We, Others; public bool Fix; }
public class Edit { public string Id, Kind, Wrong, Right, Why; public int Start, End; public int[] Bad; }
public class Detector {
  readonly Quran q; readonly Func<Hadith> h; public Detector(Quran q, Func<Hadith> h) { this.q = q; this.h = h; }
  static readonly string[] QT = { "قال تعالي", "قوله تعالي", "يقول تعالي", "قال الله", "يقول الله", "قول الله", "قال سبحانه", "قوله سبحانه", "قال عز", "قوله عز", "يقول عز", "قال جل", "قوله جل", "قال ربنا", "قال الحق", "الايه الكريمه", "كتابه الكريم", "كتابه العزيز", "التنزيل", "قوله", "الله تعالي" };
  static readonly string[] HT = { "صلي الله عليه وسلم", "عليه الصلاه والسلام", "عليه السلام", "رسول الله", "النبي", "قوله عليه", "نبينا محمد", "في الحديث", "الحديث الشريف", "حديث" };
  static int After(List<Tok> t, string[] trig, int back) { // أول كلمة بعد آخر عبارة تمهيد
    int best = -1; foreach (var s in trig) { var w = s.Split(' '); for (int i = t.Count - w.Length; i >= 0 && i >= t.Count - back; i--) { int k = 0; while (k < w.Length && (t[i + k].N == w[k] || k == 0 && Bare(t[i].N) == w[0])) k++; if (k == w.Length) { best = Math.Max(best, i + k); break; } } }
    return best;
  }
  static string Bare(string w) => w.Length > 3 && (w[0] == 'و' || w[0] == 'ف') ? w.Substring(1) : w; // وقال، فقال
  /// كلمات النص، مع عدّ ﷺ وﷻ كلماتٍ لأنهما حرف واحد في الوورد
  static List<Tok> Toks(string b) {
    var t = Ar.Tokens(b); for (int i = b.Length - 1; i >= 0; i--) if (b[i] == 'ﷺ' || b[i] == 'ﷻ') { int k = t.FindIndex(x => x.S > i); t.InsertRange(k < 0 ? t.Count : k, (b[i] == 'ﷺ' ? "صلي الله عليه وسلم" : "جل جلاله").Split(' ').Select(n => new Tok { N = n, S = i, E = i + 1 })); }
    return t;
  }
  /// before: نص الفقرة من أولها إلى المؤشر
  public Suggestion Analyze(string before) {
    var t = Toks(before); if (t.Count < 2) return null;
    int cut = Math.Max(0, t.Count - 60); t = t.Skip(cut).ToList();
    int br = before.LastIndexOf('﴿'), cl = before.LastIndexOf('﴾'), qa = After(t, QT, 45), ha = After(t, HT, 45); bool open = br >= 0 && (cl < br || !t.Any(x => x.S > cl)); if (br >= 0 && !open) qa = -1; var hd = h(); if (open) { int k = t.FindIndex(x => x.S > br); if (k >= 0) qa = Math.Max(qa, k); }
    if (hd != null && ha > qa) { var x = Said(hd, before, t, ha, true); if (x != null) return x.Typed == null ? null : x; }
    var s = Verse(before, t, qa); if (s != null) return s.Typed == null ? null : s;
    s = hd == null ? null : Said(hd, before, t, ha, false); return s?.Typed == null ? null : s;
  }
  static readonly Suggestion None = new Suggestion(); // وُجدت الآية ولا حاجة إلى اقتراح
  Suggestion Verse(string b, List<Tok> t, int trig) {
    foreach (var from in trig >= 0 && trig < t.Count ? new[] { trig, 0 } : new[] { 0 }) {
      var w = t.Skip(from).ToList(); bool tr = from == trig && trig >= 0; if (w.Count < 2) continue; if (!tr) w = w.Skip(Math.Max(0, w.Count - 30)).ToList();
      var hs = q.M.Search(w.Select(x => x.N).ToList(), 10).Where(x => x.Qe >= w.Count - 2).ToList(); if (hs.Count == 0) continue;
      var a = hs[0]; int same = hs.Count(x => x.Score >= a.Score - .01);
      // بلا تمهيد نطلب عبارة طويلة مميزة حتى لا نزعج الكاتب بعبارات شائعة
      bool ok = tr ? a.Qs <= 3 && (a.M >= 3 || a.Exact == 2 && a.Qs == 0 && same <= 2) && a.Errs <= 1 + a.M / 4 : a.M >= 5 && a.Exact >= 4 && a.Info >= 24 && a.Errs <= a.M / 5;
      if (!ok || same > (a.M >= 5 ? 9 : 4)) continue;
      return Make("quran", b, w[a.Qs].S, w[a.Qe].E, a, same, q.Text(a.Ds, a.De, true, false), q.Text(a.Ds, a.De, false, false));
    }
    return null;
  }
  Suggestion Said(Hadith hd, string b, List<Tok> t, int trig, bool lead) {
    foreach (var from in trig >= 0 && trig < t.Count ? lead ? new[] { trig } : new[] { trig, 0 } : lead ? new int[0] : new[] { 0 }) {
      var w = t.Skip(from).ToList(); bool tr = from == trig && trig >= 0; if (w.Count < 4) continue; if (!tr) w = w.Skip(Math.Max(0, w.Count - 30)).ToList();
      var hs = hd.M.Search(w.Select(x => x.N).ToList(), 24).Where(x => x.Qe >= w.Count - 2).ToList(); if (hs.Count == 0) continue;
      double top = hs[0].Score; var eq = hs.Where(x => x.Score >= top - .9).OrderBy(hd.Rank).ToList(); var a = eq[0];
      // عبارة تتكرر في أحاديث كثيرة (كالتشهد) صيغة شائعة لا نقل
      bool ok = tr ? a.Qs <= 3 && a.M >= 4 && a.Info >= 20 && a.Errs <= a.M / 4 : eq.Count <= 5 && a.M >= 8 && a.Exact >= 6 && a.Info >= 48 && a.Errs <= a.M / 6;
      if (ok) return Make("hadith", b, w[a.Qs].S, w[a.Qe].E, a, eq.Count, hd.Slice(a.Ds, a.De));
    }
    return null;
  }
  static Suggestion Make(string kind, string b, int s, int e, Hit a, int same, params string[] exact) {
    var typed = b.Substring(s, e - s); if (exact.Any(x => Flat(x) == Flat(typed))) return None;
    return new Suggestion { Kind = kind, Typed = typed, Start = s, End = e, Ws = a.Ds, We = a.De, Others = same - 1, Fix = a.Near + a.Errs > 0, Key = kind + a.Ds };
  }
  /// الحروف بلا تشكيل، مع إبقاء الفرق بين الهاء والتاء المربوطة وبين الهمزات
  public static string Strict(string s) => Regex.Replace(s, "[^ء-غف-يٱ]", "");
  static string Flat(string s) => Regex.Replace(s.Normalize(System.Text.NormalizationForm.FormC), "[\\sۖۗۘۙۚۛۜ۝٠-٩()\"،.]", "");
  /// آيات منقولة داخل نص: مواضعها، ومع كل موضع فيه خطأ صوابه
  /// many: كتاب كامل. لا نفتش بدقة إلا حيث توجد ثلاث كلمات متتالية من القرآن، أو قوس أو تمهيد
  /// ما بين القوسين يُبحث عنه وحده، حتى لا تحجبه آية أطول منه في الفقرة نفسها
  public List<Suggestion> Verses(string text, bool many = false) {
    var t = Ar.Tokens(text); var r = new List<Suggestion>(); int at = 0;
    foreach (Match m in Regex.Matches(text, "﴿[^﴿﴾]*﴾?")) { Scan(text, t.Where(x => x.S >= at && x.E <= m.Index).ToList(), many, false, r); foreach (Match g in Regex.Matches(m.Value, "(?:(?!…|\\.\\.)[^﴿﴾])+")) { var z = g.Value.Trim(); if (z.IndexOf(' ') > 0 && q.Exact(z) is int[] x1) { int s = m.Index + g.Index + g.Value.IndexOf(z, StringComparison.Ordinal); r.Add(new Suggestion { Kind = "quran", Start = s, End = s + z.Length, Typed = z, Ws = x1[0], We = x1[1] }); } else Scan(text, t.Where(x => x.S >= m.Index + g.Index && x.E <= m.Index + g.Index + g.Length).ToList(), false, true, r); } at = m.Index + m.Length; }
    Scan(text, t.Where(x => x.S >= at).ToList(), many, false, r); return r.OrderBy(x => x.Start).ToList();
  }
  void Scan(string text, List<Tok> t, bool many, bool marked, List<Suggestion> r) {
    int i = 0, wide = marked ? 90 : 40, least = marked ? 3 : 4; while (i < t.Count) {
      var w = t.Skip(i).Take(wide).ToList(); if (w.Count < least) break;
      if (many && !q.Trace(w) && !w.Any(x => x.N == "تعالي" || x.N == "سبحانه" || x.N == "قوله")) { i += Math.Max(1, w.Count - 6); continue; }
      var best = q.M.Search(w.Select(x => x.N).ToList(), 4).Where(x => x.M >= 5 && x.Info >= 24 && x.Errs <= x.M / 4 || marked && x.M >= Math.Min(3, w.Count - 1) && x.Errs <= Math.Max(1, x.M / 3)).OrderByDescending(x => x.Score).FirstOrDefault();
      if (best == null) { i += Math.Max(1, w.Count > 20 ? 20 : w.Count); continue; }
      if (best.Qs > least) Scan(text, w.Take(best.Qs).ToList(), many, marked, r);
      int s = w[best.Qs].S, e = w[best.Qe].E; r.Add(new Suggestion { Kind = "quran", Start = s, End = e, Typed = text.Substring(s, e - s), Ws = best.Ds, We = best.De, Fix = Strict(text.Substring(s, e - s)) is string z && z != Strict(q.Text(best.Ds, best.De, false, false)) && z != Strict(q.Text(best.Ds, best.De, true, false)) }); i += best.Qe + 1;
    }
  }
}
/// أخطاء ترقيم ومسافات تُعرف بقاعدة، بلا ذكاء اصطناعي
public static class Punct {
  static readonly (string rx, Func<Match, string> to, string why)[] R = {
    ("إنشاء الله", m => "إن شاء الله", "«إن شاء» كلمتان"),
    ("(?<=[ء-ي\\u064b-\\u0652)»]) +(?=[،؛؟!:.](?![.]))", m => "", "لا مسافة قبل علامة الترقيم"),
    ("(?<=[ء-ي\\u064b-\\u0652)»]) *,(?![0-9٠-٩])", m => "،", "الفاصلة العربية"), ("(?<=[ء-ي\\u064b-\\u0652)»]) *;", m => "؛", "الفاصلة المنقوطة العربية"), ("(?<=[ء-ي\\u064b-\\u0652)»]) *\\?", m => "؟", "علامة الاستفهام العربية"),
    ("(?<=[ء-ي\\u064b-\\u0652][،؛؟:!])(?=[ء-ي])", m => " ", "مسافة بعد علامة الترقيم"), ("(?<=[ء-ي\\u064b-\\u0652]{3}\\.)(?=[ء-ي]{2})", m => " ", "مسافة بعد النقطة"),
    ("(?<=[ء-ي،؛؟:.!)»\\u064b-\\u0652]) {2,}(?=[ء-ي(«﴿])", m => " ", "مسافة واحدة تكفي"), ("(?<= )و (?=[ء-ي]{2})", m => "و", "الواو تتصل بما بعدها") };
  public static List<Edit> Check(string t, List<int[]> keep) {
    var r = new List<Edit>();
    foreach (var x in R) foreach (Match m in Regex.Matches(t, x.rx)) { if (keep.Any(k => m.Index < k[1] && m.Index + m.Length > k[0])) continue; if (r.Any(o => o.Start < m.Index + m.Length && m.Index < o.End)) continue;
      r.Add(new Edit { Kind = "punct", Start = m.Index, End = m.Index + m.Length, Wrong = m.Value, Right = x.to(m) + (m.Value != "" && ",;?".IndexOf(m.Value[m.Value.Length - 1]) >= 0 && m.Index + m.Length < t.Length && char.IsLetter(t[m.Index + m.Length]) ? " " : ""), Why = x.why }); }
    return r;
  }
}
}
