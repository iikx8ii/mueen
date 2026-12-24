using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
namespace Mueen {
/// ما يرده المحكّم: إحالة بلا مرجع، ومرجع لم يُذكر، وآية أو حديث بلا تخريج
public partial class Assistant {
  static readonly Regex Paren = new Regex("\\(([^()\\r]{4,220})\\)"), Where = new Regex("(^|[\\s،,.])(ص|ج|مج|د)\\s*\\.?\\s*(ت\\b|[٠-٩0-9])|[٠-٩0-9]{3,4}"), Told = new Regex("رواه|أخرجه|خرجه|متفق عليه|البخاري|مسلم|الترمذي|داود|النسائي|ماجه|أحمد|الموطأ|مالك|[\\[(][^\\])]*[٠-٩0-9]");
  static readonly HashSet<string> ListName = new HashSet<string> { "المراجع", "المصادر", "المصادر والمراجع", "المراجع والمصادر", "قايمه المراجع", "قايمه المصادر", "قايمه المصادر والمراجع", "قايمه المراجع والمصادر", "ثبت المصادر والمراجع", "ثبت المراجع", "فهرس المصادر والمراجع", "فهرس المراجع" };
  static readonly HashSet<string> NotName = new HashSet<string>("ت توفي سنه عام ص ج مج ط رقم رواه اخرجه الايه ايه سوره حديث شكل جدول صفحه القرن هـ ه م مثل نحو اي من في".Split(' '));
  static string Root(string w) { if (w.Length > 4 && (w[0] == 'و' || w[0] == 'ل') && w.Substring(1).StartsWith("ال", StringComparison.Ordinal)) w = w.Substring(1); if (w.StartsWith("لل", StringComparison.Ordinal) && w.Length > 4) w = w.Substring(2); return w.Length > 4 && w.StartsWith("ال", StringComparison.Ordinal) ? w.Substring(2) : w == "ابي" || w == "ابا" ? "ابو" : w; }
  static List<string> Names(string s) => Ar.Tokens(s).Select(x => Root(x.N)).Where(x => x != "واخرون" && x != "اخرون" && x != "انظر" && x != "ينظر").ToList();
  /// هل الاسم مذكور متصلًا في هذه الكلمات؟
  static bool Said(IList<string> words, IList<string> name) { if (name.Count == 0) return false; for (int i = 0; i + name.Count <= words.Count; i++) { int k = 0; while (k < name.Count && words[i + k] == name[k]) k++; if (k == name.Count) return true; } return false; }
  /// شهرة صاحب المرجع من أول سطره: «الزحيلي، وهبة» أو «محمد بن إسماعيل البخاري. صحيح…»
  static List<string> Family(string entry) { var first = Regex.Split(Regex.Replace(entry, "^[\\s٠-٩0-9\\[\\].\\-–•*)(]+", ""), "[،,.:(]")[0]; var n = Names(first); return n.Count <= 2 ? n : n[n.Count - 2] == "ابن" ? n.Skip(n.Count - 2).ToList() : n.Skip(n.Count - 1).ToList(); }
  class Tally { public int Cites, Refs; public bool List; }
  Tally Submit(List<Para> ps, List<Issue> to, string notes) {
    var sum = new Tally(); int at = ps.FindLastIndex(p => p.Text.Length < 60 && ListName.Contains(string.Join(" ", Ar.Tokens(p.Text).Select(x => x.N)))); sum.List = at >= 0; var entries = new List<Tuple<Para, List<string>, List<string>>>(); int stop = ps.Count;
    if (at >= 0) for (int i = at + 1; i < ps.Count; i++) { var w = Ar.Tokens(ps[i].Text); if (w.Count > 0 && w.Count < 6 && Regex.IsMatch(ps[i].Text, "^\\s*(فهرس|الملاحق|ملحق|الفهارس)")) { stop = i; break; } if (w.Count < 4 || w.Count < 6 && (w[0].N == "المراجع" || w[0].N == "المصادر" || w[0].N == "اولا" || w[0].N == "ثانيا" || w[0].N == "ثالثا")) continue; var f = Family(ps[i].Text); if (f.Count > 0) entries.Add(Tuple.Create(ps[i], f, Names(ps[i].Text).Take(9).ToList())); }
    var body = at >= 0 ? ps.Take(at).Concat(ps.Skip(stop)).ToList() : ps; sum.Refs = entries.Count; void Add(string kind, Para p, int s, int e, string why, string right = null, string q = null) => to.Add(new Issue { Kind = kind, P = p, Start = s, End = e, Wrong = p.Text.Substring(s, e - s), Right = right, Why = why, Q = q });
    var missed = new HashSet<string>(); foreach (var p in body.Where(p => p.Exact)) foreach (Match m in Paren.Matches(p.Text)) { int off = m.Groups[1].Index; foreach (var part in Regex.Split(m.Groups[1].Value, "(?<=[؛;])")) { int s = off; off += part.Length; var t = part.TrimEnd('؛', ';', ' '); int c = t.IndexOfAny(new[] { '،', ',' }); if (c < 2 || !Where.IsMatch(t.Substring(c))) continue; var n = Names(t.Substring(0, c)); if (n.Count == 0 || n.Count > 5 || NotName.Contains(n[0]) || quran.Sura(t.Substring(0, c)) > 0) continue; sum.Cites++;
        if (!sum.List || entries.Any(x => Said(x.Item3, n) || Said(x.Item3, n.Skip(n.Count - 1).ToList()))) continue; if (!missed.Add(string.Join(" ", n))) continue; int lead = t.Length - t.TrimStart().Length; Add("nocite", p, s + lead, s + t.Length, "ليس في قائمة المراجع مرجع بهذا الاسم. أضفه إليها، أو صحح الاسم"); } }
    if (sum.List) { var said = body.SelectMany(p => Names(p.Text)).ToList(); said.Add("|"); said.AddRange(Names(notes ?? "")); foreach (var x in entries.Where(x => x.Item1.Exact)) if (!Said(said, x.Item2)) Add("unused", x.Item1, 0, x.Item1.Text.TrimEnd('\r').Length, "في قائمة المراجع، ولم أجد اسم صاحبه في البحث ولا في حواشيه"); }
    bool habit = sum.List || sum.Cites > 0 || body.Any(p => RefRx.IsMatch(p.Text));
    if (habit) foreach (var p in body.Where(p => p.Exact)) {
      foreach (Match m in Regex.Matches(p.Text, "﴿([^﴿﴾]*)﴾")) { int e = m.Index + m.Length; var next = p.Text.Substring(e, Math.Min(60, p.Text.Length - e)); if (Regex.IsMatch(next, "^[\\s.،]*(\u0002|[\\[(][^\\])]*[٠-٩0-9])")) continue; var before = p.Text.Substring(Math.Max(0, m.Index - 70), Math.Min(70, m.Index)); if (Regex.IsMatch(before, "سورة|الآية\\s*[٠-٩0-9]|[\\[(][^\\])]*:\\s*[٠-٩0-9]+")) continue; var w = Ar.Tokens(m.Value).Select(x => x.N).ToList(); if (w.Count < 3) continue; var h = quran.M.Search(w, 3).FirstOrDefault(x => x.M >= Math.Ceiling(w.Count * .8)); if (h != null) Add("noref", p, m.Index, e, "آية بلا سورة ولا رقم. هي في " + quran.Ref(h.Ds, h.De), " [" + quran.Ref(h.Ds, h.De) + "]"); }
      foreach (Match m in HadRx.Matches(p.Text)) { if (Ar.Tokens(m.Value).Count < 4 || !Lead.IsMatch(p.Text.Substring(Math.Max(0, m.Index - 90), m.Index - Math.Max(0, m.Index - 90)))) continue; int e = m.Index + m.Length; string pre = p.Text.Substring(Math.Max(0, m.Index - 120), m.Index - Math.Max(0, m.Index - 120)), post = p.Text.Substring(e, Math.Min(120, p.Text.Length - e)); pre = pre.Substring(pre.LastIndexOfAny(new[] { '.', '»' }) + 1); int cut = Regex.Match(post, "«|وقال|وقوله").Index; if (cut > 0) post = post.Substring(0, cut); var near = pre + " | " + post; /* تخريج الحديث الذي بعده ليس له */ if (Told.IsMatch(near) || p.Text.IndexOf('\u0002', e) is int n && n >= 0 && n < e + 4) continue; var h = Known(m.Groups[1].Value, .75); if (h != null) Add("nosrc", p, m.Index, e, "حديث بلا تخريج. هو في " + hadith.Source(h.Ds), null, m.Groups[1].Value); } }
    return sum;
  }
}
}
