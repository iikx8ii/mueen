using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
namespace Mueen {
/// الكتابة بالكلام: كلود يفهم ويصوغ، والبرنامج يضع كل نص منقول من مصدره
public partial class Assistant {
  string said = "", second = ""; List<Piece> pieces; JArray report = new JArray(); Snap wrote;
  /** كم حرفًا مما قبل المؤشر يُرسل مع الكلام */ const int Context = 3000;
  public Func<string, string, string, CancellationToken, Task<JObject>> Mind; // للاختبار دون كلود
  public Func<Task<string>> Login; // كذلك
  async Task<JToken> Say(string q, string q2, bool look = false) {
    pieces = null; report = new JArray(); said = q; second = q2; if (Ar.Tokens(q).Count == 0) return Err("quiet", "لم أسمع كلامًا. قرّب المايك وأعد المحاولة.");
    cts?.Cancel(); var my = cts = new CancellationTokenSource(); status = "أفهم كلامك";
    try {
      var s = word.Read(false); var b = s == null ? "" : s.Para.Substring(0, Math.Min(s.Caret, s.Para.Length)); string title = ""; if (s != null && !s.Note && word is IContext near) b = near.Before(s, Context, out title) ?? b; if (b.Length > Context) b = b.Substring(b.Length - Context);
      var r = await (Mind ?? claude.Dictate)(q, q2, string.IsNullOrWhiteSpace(title) ? b : "[عنوان الباب: " + title.Trim() + "]\n" + b, my.Token); switch ((string)r["do"]) {
        case "ask": return new JObject { ["do"] = "ask", ["q"] = (string)r["q"] ?? q };
        case "proof": return new JObject { ["do"] = "proof" };
        case "undo": return Undo();
      }
      status = "أجلب النصوص من مصادرها"; await Loading; await Compose(r["parts"] as JArray ?? new JArray(), my.Token);
      foreach (var c in (r["check"] as JArray ?? new JArray()).Take(3)) report.Add(new JObject { ["type"] = "check", ["text"] = (string)c });
      my.Token.ThrowIfCancellationRequested(); return pieces.Count == 0 ? Err("fail", "لم أفهم ما تريد كتابته. أعد المحاولة بعبارة أوضح.") : look ? Preview() : Write();
    } finally { if (cts == my) status = ""; }
  }
  static readonly char[] Tail = "،؛:.؟!»)]}\n ".ToCharArray();
  void Add(string t, bool aya = false, Ref src = null) {
    if (t == "") return; var p = pieces.LastOrDefault(); if (p != null && Array.IndexOf(Tail, t[0]) < 0 && " \n([{«﴿".IndexOf(p.T[p.T.Length - 1]) < 0) { if (p.Aya || p.Ref != null) pieces.Add(new Piece { T = " " }); else p.T += " "; }
    pieces.Add(new Piece { T = t, Aya = aya, Ref = src });
  }
  void Quote(string kind, int ws, int we, string form) { var p = Build(kind, ws, we, form); Add(p[0].T, p[0].Aya, p[0].Ref); pieces.AddRange(p.Skip(1)); }
  /// موضع الشاهد من حديث طويل: من أول ما طلبه إلى آخره في الحديث نفسه، متصلًا كما في المصدر
  int Until(Hit h, string end) { var w = Ar.Tokens(end ?? "").Select(x => x.N).ToList(); if (w.Count < 2) return -1; var all = Ar.Tokens(hadith.Slice(h.Ds, hadith.Last(h.Ds))).Select(x => x.N).ToList(); for (int i = 0; i + w.Count <= all.Count; i++) if (Enumerable.Range(0, w.Count).All(k => Ar.Near(all[i + k], w[k]))) return h.Ds + i + w.Count - 1; return -1; }
  /// ما لم نجده لا نكتبه من الذاكرة، بل نترك له علامة ظاهرة في مكانه
  void Miss(string kind, string q) { q = Regex.Replace(q ?? "", "[\\[\\]«»﴿﴾\\s]+", " ").Trim(); Add("[يُراجع: " + kind + (q == "" ? "" : "، " + q) + "]"); report.Add(new JObject { ["type"] = "missing", ["kind"] = kind, ["q"] = kind + ": " + q }); }
  async Task Compose(JArray parts, CancellationToken ct) {
    pieces = new List<Piece>(); int quotes = 0;
    foreach (var it in parts.OfType<JObject>()) switch ((string)it["t"]) {
      case "text": Prose((string)it["s"] ?? ""); break;
      case "quran": {
        var w = Ar.Tokens((string)it["words"] ?? "").Select(x => x.N).ToList(); Hit h = null;
        int ws = 0, we = 0; bool ok = int.TryParse((string)it["sura"], out var su) & int.TryParse((string)it["from"], out var f) && quran.Range(su, f, int.TryParse((string)it["to"], out var t) ? t : f, out ws, out we);
        if (w.Count > 1) h = quran.M.Search(w, 40).Where(x => x.M >= Math.Ceiling(w.Count * .7)).OrderByDescending(x => ok && x.Ds <= we && x.De >= ws).FirstOrDefault(); // الألفاظ التي نطقها أصدق من رقم الآية
        bool inside = ok && h != null && h.Ds >= ws && h.De <= we; if (!ok && h == null) { Miss("آية", (string)it["words"]); break; }
        if (h != null) { Quote("quran", h.Ds, h.De, inside || !ok ? "part" : "full"); ws = h.Ds; we = h.De; } else Quote("quran", ws, we, "full");
        report.Add(quran.Json(ws, we, Set.Uthmani)); break; }
      case "hadith": { var h = Known((string)it["words"] ?? "", .75); if (h == null) { Miss("حديث", (string)it["words"] is string x && x != "" ? x : (string)it["q"]); break; } int e = Until(h, (string)it["end"]); Quote("hadith", h.Ds, e < 0 ? h.De : e, e < 0 ? "full" : "part"); var j = hadith.Json(h.Ds, e < 0 ? h.De : e); j["cut"] = e >= 0; report.Add(j); break; }
      case "quote": {
        var q = (string)it["q"] ?? ""; JObject v = null; if (++quotes <= 2) v = (await Dig("أريد قولًا أنقله في كتابي بلفظه من مصدره: " + q, ct))["items"].OfType<JObject>().FirstOrDefault(x => (string)x["type"] == "quote"); if (v == null) { Miss("قول", q); break; }
        Add("«" + ((string)v["text"]).TrimEnd('.', '،', ' ') + "»", false, Cited(v)); report.Add(v); break; }
    }
    pieces.RemoveAll(p => p.T == "");
  }
  /// كلام المؤلف. إن تسربت إليه آية أبدلناها بنصها، وإن تسرب نص بين قوسين لم ينطق به حذفناه
  void Prose(string s) {
    s = Regex.Replace(s.Replace("\r", ""), "[ \\t]+", " "); var heard = " " + Ar.Norm(said) + " | " + Ar.Norm(second) + " ";
    int at = 0; foreach (Match m in Regex.Matches(s, "«([^»]*)»|﴿([^﴾]*)﴾")) {
      if (m.Value[0] == '﴿') { Verses(s.Substring(at, m.Index - at)); at = m.Index + m.Length; var k = Ar.Tokens(m.Value).Select(x => x.N).ToList(); var h = k.Count < 2 ? null : quran.M.Search(k, 5).FirstOrDefault(x => x.M >= Math.Ceiling(k.Count * .7)); if (h == null) Miss("آية", m.Groups[2].Value); else { Quote("quran", h.Ds, h.De, "part"); report.Add(quran.Json(h.Ds, h.De, Set.Uthmani)); } continue; }
      if (Ar.Tokens(m.Value).Count < 4 || heard.Contains(" " + Ar.Norm(m.Value) + " ")) continue; Verses(s.Substring(at, m.Index - at)); Miss("نص منقول", string.Join(" ", m.Groups[1].Value.Split(' ').Take(8))); at = m.Index + m.Length; }
    Verses(s.Substring(at));
  }
  void Verses(string s) {
    s = s.Replace("﴿", "").Replace("﴾", ""); int at = 0; foreach (var v in det.Verses(s).OrderBy(v => v.Start)) { if (v.Start < at) continue; Plain1(s.Substring(at, v.Start - at)); Quote("quran", v.Ws, v.We, "part"); report.Add(quran.Json(v.Ws, v.We, Set.Uthmani)); at = v.End; } Plain1(s.Substring(at));
  }
  void Plain1(string s) { if (s.Trim(' ') == "") return; Add(pieces.Count == 0 ? s.TrimStart(' ') : s.StartsWith(" ") ? s.TrimStart(' ') : s); }
  /// النص كما سيدخل، ليراه صاحبه قبل أن يُكتب حرف في كتابه
  JToken Preview() => new JObject { ["do"] = "preview", ["runs"] = new JArray(pieces.Select(x => new JObject { ["t"] = x.T, ["aya"] = x.Aya, ["note"] = x.Ref != null })), ["items"] = report };
  JToken Write() {
    if (pieces == null) return Moved; var s = word.Read(false); if (s == null) return Keep(Err("word", "افتح مستندًا في الوورد، ثم ضع المؤشر في مكان الكتابة.")); if (!s.Exact) return Keep(Err("field", "هذه الفقرة فيها حقول تمنع الكتابة الآمنة. ضع المؤشر في فقرة أخرى."));
    var p = pieces.Select(x => new Piece { T = x.T.Replace('\n', '\r'), Aya = x.Aya, Ref = x.Ref }).ToList(); int at = s.Caret; if (s.Sel != "") { if (s.Sel.IndexOf('\r') >= 0) return Keep(Err("sel", "حددت أكثر من فقرة. ضع المؤشر في مكان الكتابة.")); at = After(s.Para, s.SelStart + s.Sel.TrimEnd().Length); }
    if (at > 0 && " \v([{«﴿".IndexOf(s.Para[at - 1]) < 0 && Array.IndexOf(Tail, p[0].T[0]) < 0) p.Insert(0, new Piece { T = " " }); if (at < s.Para.Length && s.Para[at] > ' ' && Array.IndexOf(Tail, s.Para[at]) < 0) p.Add(new Piece { T = " " });
    if (!Place(s, s.Base + at, s.Base + at, "", p, "كتابة بالكلام")) return Keep(Moved); wrote = word.Read(false); word.Focus();
    return new JObject { ["do"] = "write", ["text"] = string.Concat(pieces.Select(x => x.T)), ["said"] = said, ["items"] = report };
  }
  /// كلامه لا يضيع: يبقى جاهزًا ليُكتب حين يضع المؤشر في مكانه
  static JObject Keep(JObject e) { e["keep"] = true; return e; }
  JToken Undo() { if (wrote == null) return Err("undo", "لا شيء أتراجع عنه."); var w = wrote; if (!word.Undo(w)) return Err("undo", "تغيّر النص بعد الكتابة. استعمل Ctrl+Z في الوورد."); wrote = null; word.Focus(); return new JObject { ["do"] = "undo" }; }
}
}
