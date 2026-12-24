using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
namespace Mueen {
/// ما يراه البرنامج من الوورد. المواضع كلها داخل Para، و Base موضع أول الفقرة في المستند
public class Snap { public string Para = "", Sel = ""; public int Base, Caret, SelStart; public bool Exact, Note; public int Story, X, Y, H; public string Doc = ""; }
/// Note: حاشية توضع بعد هذه القطعة. Cite: علامة الإحالة المخفية، على رقم الحاشية أو على النص نفسه. Ref: مصدر يُكتب بعدها
public class Piece { public string T, Note, Cite; public bool Aya; public Ref Ref; }
public interface IWord {
  Snap Read(bool wide); // wide: إن لم يكن هناك تحديد فالفقرة كلها، وإن كان فنص التحديد كله
  /// يستبدل النص بشرط أن يكون المستند والفقرة كلها كما قرأناها في seen، وإلا لا يلمس شيئًا ويعيد false
  bool Replace(Snap seen, int start, int end, string expect, IList<Piece> pieces, string footnote, string label);
  /// يتراجع عن آخر خطوة بشرط أن الفقرة ما زالت كما تركناها
  bool Undo(Snap after);
  void Focus();
}
/// ما قبل المؤشر من الكتاب، للسياق وحده: عنوان الباب، وآخر ما كُتب ولو في فقرات سابقة
public interface IContext { string Before(Snap s, int max, out string title); }
/// كل ما تطلبه الواجهة يمر من هنا
public partial class Assistant {
  readonly Quran quran; volatile Hadith hadith; readonly Detector det; readonly Claude claude; readonly IWord word; public readonly Settings Set;
  public Suggestion Now; Snap nowSnap; readonly HashSet<string> off = new HashSet<string>(); List<Edit> edits = new List<Edit>(); Snap editSnap; CancellationTokenSource cts; volatile string status = "";
  List<JObject> verified = new List<JObject>(); Snap openSnap;
  public Assistant(string data, string prompts, string work, Settings set, IWord word) {
    Set = set; this.word = word; quran = new Quran(System.IO.Path.Combine(data, "quran.json.gz")); det = new Detector(quran, () => hadith); claude = new Claude(prompts, work, set); Shelf(data, work);
    Loading = Task.Run(() => hadith = new Hadith(System.IO.Path.Combine(data, "hadith.json.gz")));
  }
  public readonly Task Loading;
  // ---------- الاقتراح التلقائي
  /// يُستدعى عندما يتوقف الكاتب لحظة. يعيد بطاقة أو null
  public JObject Look(Snap s) {
    Now = null; if (!Set.Auto || !s.Exact || s.Sel != "") return null;
    var g = det.Analyze(s.Para.Substring(0, Math.Min(s.Caret, s.Para.Length))); if (g?.Typed == null || off.Contains(g.Key) || Marked(g.Typed)) return null;
    Now = g; nowSnap = s; var j = Card(g.Kind, g.Ws, g.We); j["typed"] = g.Typed; j["fix"] = g.Fix; j["others"] = g.Others; return j;
  }
  JObject Card(string kind, int ws, int we) => kind == "quran" ? quran.Json(ws, we, Set.Uthmani) : hadith.Json(ws, we);
  List<Piece> Build(string kind, int ws, int we, string form) {
    var p = new List<Piece>();
    if (kind == "quran") { bool full = form == "full"; p.Add(new Piece { T = "﴿", Aya = Set.Uthmani }); p.Add(new Piece { T = quran.Text(ws, we, Set.Uthmani, full), Aya = Set.Uthmani }); p.Add(new Piece { T = "﴾", Aya = Set.Uthmani }); p.Add(new Piece { T = " [" + quran.Ref(ws, we) + "]" }); }
    else { p.Add(new Piece { T = "«" + (form == "full" ? hadith.Matn(ws, we) : hadith.Slice(ws, we)) + "»" }); p[p.Count - 1].Ref = Cited(ws); }
    return p;
  }
  /// رقم حاشية أو تعليق أو كائن داخل النص: استبداله يحذفه، فلا نستبدل
  static bool Marked(string t) => t.Any(c => c < ' ');
  static JObject Mark => Err("mark", "في هذا النص رقم حاشية أو تعليق، واستبداله يحذفه. ضع المؤشر بعده ثم أعد المحاولة.");
  Ref Cited(int ws) { Source s; lock (lib) s = lib["h" + hadith.Book(ws)]; return new Ref { S = s, Loc = hadith.No(ws) }; }
  bool Put(Snap s, int a, int b, string kind, int ws, int we, string form) {
    // نبتلع القوس الذي كتبه بنفسه حتى لا يتكرر
    var t = s.Para; string o = kind == "quran" ? "﴿{" : "«\"", c = kind == "quran" ? "﴾}" : "»\""; int x = a; while (x > 0 && t[x - 1] == ' ') x--; if (x > 0 && o.IndexOf(t[x - 1]) >= 0 && (t[x - 1] != '"' || t.Take(x - 1).Count(q => q == '"') % 2 == 0)) { a = x - 1; int y = b; while (y < t.Length && t[y] == ' ') y++; if (y < t.Length && c.IndexOf(t[y]) >= 0) b = y + 1; }
    return Place(s, s.Base + a, s.Base + b, t.Substring(a, b - a), Build(kind, ws, we, form), kind == "quran" ? "إدراج آية" : "إدراج حديث");
  }
  // ---------- أوامر الواجهة
  public async Task<JToken> Do(string op, JObject a) {
    try { return await Run(op, a); }
    catch (OperationCanceledException) { return Err("cancel", ""); }
    catch (ClaudeError e) { return Err(e.Code, e.Message); }
  }
  static JObject Err(string code, string m) => new JObject { ["error"] = code, ["message"] = m };
  static readonly JObject Ok = new JObject { ["ok"] = true };
  static JObject Moved => Err("moved", "تغيّر النص في الوورد. ضع المؤشر في مكانه وأعد المحاولة.");
  async Task<JToken> Run(string op, JObject a) {
    switch (op) {
      case "status": return new JObject { ["text"] = status, ["hadith"] = hadith != null };
      case "open": { openSnap = word.Read(false); return new JObject { ["sel"] = openSnap?.Sel ?? "", ["word"] = openSnap != null, ["set"] = JObject.FromObject(Set) }; }
      case "accept": { if (Now == null) return Moved; var g = Now; Now = null; var ok = Put(nowSnap, g.Start, g.End, g.Kind, g.Ws, g.We, (string)a["form"]); word.Focus(); return ok ? Ok : Moved; }
      case "dismiss": if (Now != null) off.Add(Now.Key); Now = null; word.Focus(); return Ok;
      case "quran": return new JArray(quran.Find((string)a["q"] ?? "").Select(x => { var j = quran.Json(x[0], x[1], Set.Uthmani); j["near"] = x[2] == 1; return j; }));
      case "hadith": await Loading; { var q = " " + Ar.Norm((string)a["q"]) + " "; return new JArray(hadith.Find((string)a["q"]).Select(x => { var j = hadith.Json(x[0], x[1]); j["near"] = x[2] == 1; j["all"] = (" " + Ar.Norm((string)j["full"]) + " ").Contains(q); return j; }).OrderByDescending(j => (bool)j["all"]).ThenBy(j => (bool)j["near"])); }
      case "insert": return Insert(a);
      case "ask": return await Ask(((string)a["q"]).Trim());
      case "cancel": cts?.Cancel(); return Ok;
      case "proof": return await Proof();
      case "fix": return Fix((string)a["id"]);
      case "set": { foreach (var p in a) { var f = typeof(Settings).GetField(p.Key); if (f != null && p.Key != "ShamelaUrl" && !(p.Key == "Style" && !Refs.Styles.Contains((string)p.Value)) && !(p.Key == "Act" && (string)p.Value != "write" && (string)p.Value != "ask") && !(p.Key == "Voice" && (string)p.Value != "claude" && (string)p.Value != "device")) f.SetValue(Set, p.Value.ToObject(f.FieldType)); } Set.Save(); return JObject.FromObject(Set); }
      case "say": return await Say(((string)a["q"] ?? "").Trim(), (string)a["q2"] ?? "");
      case "compose": return await Say(((string)a["q"] ?? "").Trim(), (string)a["q2"] ?? "", true);
      case "sayagain": return Write();
      case "sayraw": pieces = new List<Piece> { new Piece { T = said } }; report = new JArray(); return Write();
      case "sayundo": return Undo();
      case "claude": return new JObject { ["state"] = await (Login ?? claude.Status)() };
      default: return await Desk(op, a) ?? Err("op", op);
    }
  }
  Ref Cited(JObject v) { Source s; lock (lib) if (!lib.TryGetValue((string)v["sid"] ?? "", out s)) s = null; return new Ref { S = s ?? Known((string)v["src"], "", ""), Loc = s == null ? "" : (string)v["loc"] ?? "" }; }
  /// آخر الكلمة التي فيها الموضع، حتى لا ندخل في وسطها. من وضع المؤشر بنفسه بلا تحديد فموضعه كما هو
  static int After(string t, int at) { bool L(int i) => i >= 0 && i < t.Length && (char.IsLetterOrDigit(t[i]) || char.GetUnicodeCategory(t[i]) == System.Globalization.UnicodeCategory.NonSpacingMark || t[i] == 'ـ'); while (L(at - 1) && L(at)) at++; return at; }
  /// مسافة قبل ما أدخلناه وبعده إن لزم
  static List<Piece> Spaced(string t, int at, IEnumerable<Piece> raw) { var p = raw.ToList(); if (at > 0 && " \v\t\u00a0([{«﴿".IndexOf(t[at - 1]) < 0) p.Insert(0, new Piece { T = " " }); if (at < t.Length && t[at] > ' ' && Array.IndexOf(Tail, t[at]) < 0) p.Add(new Piece { T = " " }); return p; }
  JToken Insert(JObject a) {
    if ((string)a["type"] == "mine") return InsertMine((int)a["k"]);
    var s = word.Read(false); if (s == null) return Err("word", "افتح مستندًا في الوورد أولًا."); if (!s.Exact) return Err("field", "هذه الفقرة فيها حقول تمنع الإدراج الآمن. ضع المؤشر في فقرة أخرى.");
    string kind = (string)a["type"]; bool ok; int from = s.Caret, to = s.Caret;
    if (s.Sel != "" && s.Sel.IndexOf('\r') < 0) { // حدّد نصًا: نستبدل منه ما يطابق اختياره وحده، وإن لم يطابقه شيء أدخلنا بعده
      from = to = After(s.Para, s.SelStart + s.Sel.TrimEnd().Length);
      if (kind != "quote" && openSnap != null && s.Sel == openSnap.Sel && s.SelStart == openSnap.SelStart) { var k = Ar.Tokens(s.Sel); int w0 = (int)a["ws"], w1 = (int)a["we"]; var h = (kind == "quran" ? quran.M : hadith.M).Search(k.Select(z => z.N).ToList(), 40).FirstOrDefault(z => z.Ds <= w1 && z.De >= w0 && z.M >= 2 && z.Errs <= z.M / 3); if (h != null) { from = s.SelStart + k[h.Qs].S; to = s.SelStart + k[h.Qe].E; if (Marked(s.Para.Substring(from, to - from))) return Mark; } }
    }
    if (kind == "quote") { int i = (int)a["i"]; if (i < 0 || i >= verified.Count) return Moved; var v = verified[i]; ok = Place(s, s.Base + from, s.Base + from, "", Spaced(s.Para, from, new[] { new Piece { T = "«" + v["text"] + "»", Ref = Cited(v) } }), "إدراج مقولة"); }
    else { int ws = (int)a["ws"], we = (int)a["we"]; if (from == to) ok = Place(s, s.Base + from, s.Base + to, "", Spaced(s.Para, from, Build(kind, ws, we, (string)a["form"])), kind == "quran" ? "إدراج آية" : "إدراج حديث"); else ok = Put(s, from, to, kind, ws, we, (string)a["form"]); }
    word.Focus(); return ok ? Ok : Moved;
  }
  // ---------- السؤال: كلود يبحث، والبرنامج يتحقق
  static string Plain(string s) => string.Concat(Ar.Tokens(Regex.Replace(s, "\\(\\s*[٠-٩0-9]+\\s*\\)", " ")).Select(t => t.N));
  static string Strings(JToken t) { if (t is JValue v) return v.Type == JTokenType.String ? (string)v + "\n" : ""; return string.Concat(t.Children().Select(Strings)); }
  async Task<JToken> Ask(string q) {
    if (q == "") return Err("empty", "اكتب سؤالك أو اضغط المايك وتكلم."); cts?.Cancel(); var my = cts = new CancellationTokenSource(); status = "أفهم السؤال";
    try { return await Dig(q, my.Token); } finally { if (cts == my) status = ""; }
  }
  Hit Known(string w, double part) { int n = Ar.Tokens(w).Count; return n < 3 ? null : hadith.M.Search(Ar.Tokens(w).Select(x => x.N).ToList(), 24).Where(h => h.M >= Math.Ceiling(n * part)).OrderByDescending(h => Math.Round(h.Score)).ThenBy(hadith.Rank).FirstOrDefault(); }
  async Task<JObject> Dig(string q, CancellationToken ct) {
      var (r, ev) = await claude.Research(q, ct, s => status = s); await Loading;
      var proof = ev.Select(e => { try { return Plain(Strings(JToken.Parse(e))); } catch (Newtonsoft.Json.JsonException) { return Plain(e); } }).ToList(); var outp = new JArray(); int dropped = 0;
      foreach (var it in (r["items"] as JArray ?? new JArray()).OfType<JObject>()) switch ((string)it["type"]) {
        case "quran": if (int.TryParse((string)it["sura"], out var su) && int.TryParse((string)it["from"], out var f) && int.TryParse((string)it["to"] ?? (string)it["from"], out var t) && quran.Range(su, f, t, out var ws, out var we)) outp.Add(quran.Json(ws, we, Set.Uthmani)); break;
        case "hadith": { var hit = Known((string)it["words"] ?? "", .75); if (hit != null) outp.Add(hadith.Json(hit.Ds, hit.De)); else dropped++; break; }
        case "quote": { var x = ((string)it["text"] ?? "").Trim(); var k = Plain(x); if (k.Length < 8 || !proof.Any(e => e.Contains(k))) { dropped++; break; } // لا يطابق ما في الكتاب حرفًا
          string bk = (string)it["book"] ?? "", au = (string)it["author"] ?? "", pg = (string)it["page"] ?? ""; if (bk == "" || !proof.Any(e => e.Contains(Plain(bk)))) { dropped++; break; }
          pg = Regex.Replace(pg, "\\s", ""); if (!ev.Any(e => Regex.Replace(e, "\\s", "").Contains(pg))) pg = ""; x = Regex.Replace(x, "\\s*\\(\\s*[٠-٩0-9]+\\s*\\)", "").Trim('«', '»', ' '); x = Regex.Replace(x, "\\s+", " "); var url = (string)it["url"] ?? ""; if (!ev.Any(e => url != "" && e.Contains(url))) url = "";
          outp.Add(Quoted(x, (string)it["who"], Known(bk, au, url), Refs.Page(pg), url)); break; }
        case "answer": if (!string.IsNullOrWhiteSpace((string)it["text"])) outp.Add(new JObject { ["type"] = "answer", ["text"] = it["text"], ["src"] = it["source"], ["url"] = Regex.IsMatch((string)it["url"] ?? "", "^https?://") ? it["url"] : "" }); break;
      }
      return new JObject { ["items"] = outp, ["note"] = outp.Count > 0 ? (string)r["note"] ?? "" : "", ["dropped"] = dropped };
  }
  // ---------- التصحيح
  async Task<JToken> Proof() {
    var s = word.Read(true); edits = new List<Edit>(); editSnap = s; if (s == null) return Err("word", "افتح مستندًا في الوورد أولًا."); if (!s.Exact) return Err("field", "هذا الجزء فيه حقول أو جدول محتويات. حدّد فقرة عادية ثم أعد المحاولة.");
    var text = s.Para; if (Ar.Tokens(text).Count < 2) return Err("empty", "ضع المؤشر داخل فقرة مكتوبة، أو حدّد النص الذي تريد تصحيحه."); if (text.Length > 7000) return Err("long", "النص طويل. حدّد صفحتين أو أقل في كل مرة.");
    var vs = det.Verses(text); var keep = vs.Select(v => new[] { v.Start, v.End }).ToList(); foreach (Match m in Regex.Matches(text, "﴿[^﴾]*﴾|«[^»]{0,1500}»")) if (m.Value[0] == '﴿' || (hadith != null && Known(m.Value))) keep.Add(new[] { m.Index, m.Index + m.Length });
    foreach (var v in vs.Where(v => v.Fix && !Marked(v.Typed))) { var right = quran.Text(v.Ws, v.We, Set.Uthmani, false); edits.Add(new Edit { Kind = "aya", Start = v.Start, End = v.End, Wrong = v.Typed, Right = right, Why = (quran.Whole(v.Ws, v.We) ? "الآية كما في المصحف، " : "جزء من الآية كما في المصحف، ") + quran.Ref(v.Ws, v.We), Bad = Differ(v.Typed, quran.Text(v.Ws, v.We, false, false)) }); }
    edits.AddRange(Punct.Check(text, keep)); JObject warn = null;
    cts?.Cancel(); var my = cts = new CancellationTokenSource(); status = "أراجع النص";
    try { if (Login != null && await Login() is string st && st != "ok") throw new ClaudeError(st, "كلود غير مربوط."); foreach (var e in Locate(text, keep, await claude.Proof(Mask(text, keep), my.Token))) if (!edits.Any(o => o.Start < e.End && e.Start < o.End || o.Start == e.Start && o.End == e.End)) edits.Add(e); }
    catch (ClaudeError e) { warn = Err(e.Code, e.Message); } finally { if (cts == my) status = ""; }
    edits = edits.OrderBy(e => e.Start).ToList(); for (int i = 0; i < edits.Count; i++) edits[i].Id = i.ToString();
    return new JObject { ["edits"] = new JArray(edits.Select(e => { int a = Math.Max(0, e.Start - 45), b = Math.Min(text.Length, e.End + 45); if (a > 0) { int sp = text.IndexOf(' ', a); if (sp >= 0 && sp < e.Start) a = sp + 1; } if (b < text.Length) { int sp = text.LastIndexOf(' ', b - 1); if (sp > e.End) b = sp; }
      return new JObject { ["id"] = e.Id, ["kind"] = e.Kind, ["pre"] = text.Substring(a, e.Start - a), ["wrong"] = e.Wrong, ["right"] = e.Right, ["post"] = text.Substring(e.End, b - e.End), ["why"] = e.Why, ["bad"] = e.Bad == null ? null : new JArray(e.Bad) }; })), ["warn"] = warn };
  }
  /// أرقام الكلمات التي فيها الخطأ، ليراها الكاتب وحدها
  static int[] Differ(string typed, string right) { var a = typed.Split(' '); var b = right.Split(' '); return a.Length != b.Length ? null : Enumerable.Range(0, a.Length).Where(i => Detector.Strict(a[i]) != Detector.Strict(b[i])).ToArray(); }
  bool Known(string t) { var k = Ar.Tokens(t).Select(x => x.N).Take(40).ToList(); return k.Count >= 4 && hadith.M.Search(k, 3).Any(h => h.M >= k.Count * .8); }
  static string Mask(string t, List<int[]> keep) { var sb = new StringBuilder(); int p = 0, n = 0; foreach (var k in keep.OrderBy(k => k[0])) { if (k[0] < p) { p = Math.Max(p, k[1]); continue; } sb.Append(t, p, k[0] - p).Append('⟦').Append(++n).Append('⟧'); p = k[1]; } return sb.Append(t, p, t.Length - p).ToString(); }
  static IEnumerable<Edit> Locate(string t, List<int[]> keep, JArray a) {
    int from = 0; foreach (var x in a.OfType<JObject>()) {
      string w = (string)x["wrong"] ?? "", r = (string)x["right"] ?? "", b = (string)x["before"] ?? ""; if (w == "" || w == r || Marked(w) || Marked(r) || w.Contains("⟦") || r.Contains("⟦") || r.Length > w.Length * 2 + 12) continue;
      int i = -1; foreach (var sep in new[] { " ", "" }) if (i < 0 && b != "") { int k = t.IndexOf(b + sep + w, Math.Max(0, from - 40), StringComparison.Ordinal); if (k >= 0) i = k + b.Length + sep.Length; }
      if (i < 0) { var all = Regex.Matches(t, "(?<![ء-ي\u064b-\u0652])" + Regex.Escape(w) + "(?![ء-ي\u064b-\u0652])"); if (all.Count == 1) i = all[0].Index; } // إن التبس الموضع تركناه
      if (i < 0) continue; int e = i + w.Length; from = i; if (keep.Any(k => i < k[1] && e > k[0])) continue; if (e < t.Length && r.Length == w.Length + 1 && r.StartsWith(w, StringComparison.Ordinal) && t[e] == r[r.Length - 1]) continue;
      yield return new Edit { Kind = "word", Start = i, End = e, Wrong = w, Right = r, Why = (string)x["why"] ?? "" };
    }
  }
  JToken Fix(string id) {
    var e = edits.FirstOrDefault(x => x.Id == id); if (e == null || editSnap == null) return Moved;
    if (!word.Replace(editSnap, editSnap.Base + e.Start, editSnap.Base + e.End, e.Wrong, new[] { new Piece { T = e.Right, Aya = e.Kind == "aya" && Set.Uthmani } }, null, "تصحيح")) return Moved; editSnap.Para = editSnap.Para.Substring(0, e.Start) + e.Right + editSnap.Para.Substring(e.End);
    int d = e.Right.Length - (e.End - e.Start); foreach (var o in edits) if (o != e && o.Start >= e.End) { o.Start += d; o.End += d; } edits.Remove(e); return Ok;
  }
}
}
