using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
namespace Mueen {
/// إحالة إلى مصدر تلي قطعة من النص
public class Ref { public Source S; public string Loc = ""; }
/// فقرة من الكتاب وموضعها. Exact: مواضعها مطابقة لمواضع الوورد
public class Para { public int Base; public string Text; public bool Exact = true; }
/// إحالة وضعها مُعين في الكتاب، يعرفها بعلامة مخفية
public class Mark { public string Id, Text; public int At; public bool Note; }
public class Swap { public string Id, Old, New; public bool Note; }
/// العمل على الكتاب كله
public interface IBook {
  List<Para> Whole(out string doc); // دون ما بناه مُعين من فهارس وقوائم
  List<Mark> Marks(string doc);
  string Var(string doc, string set); // ذاكرة مُعين داخل ملف الكتاب. set: null للقراءة
  int Rewrite(string doc, IList<Swap> swaps, string label);
  bool Block(string doc, string key, string title, IList<string[]> rows, bool table, string label);
  int[] Pages(string doc, int[] at);
  bool Go(string doc, int a, int b);
  int Notes(string doc); string NoteText(string doc); // نص الحواشي كلها
}
/// «كتابي»: الفحص، والمراجع والحواشي، والفهارس، والمحفوظات
public partial class Assistant {
  class Rec { public string S, L; public List<string> T = new List<string>(); }
  class Memo { public Dictionary<string, Source> Src = new Dictionary<string, Source>(); public Dictionary<string, Rec> Cite = new Dictionary<string, Rec>(); }
  class Issue { public string Id, Kind, Wrong, Right, Why, Q; public Para P; public int Start, End, Page; public bool Aya; public int[] Bad; }
  readonly Dictionary<string, Source> lib = new Dictionary<string, Source>(); JArray saved = new JArray(); string store; Shamela net; List<Issue> issues = new List<Issue>(); List<Para> paras; string bookDoc; readonly HashSet<string> leave = new HashSet<string>();
  IBook book => word as IBook;
  void Shelf(string data, string dir) {
    store = dir; net = new Shamela(Set); void Take(string f) { try { if (File.Exists(f)) foreach (var s in JsonConvert.DeserializeObject<List<Source>>(File.ReadAllText(f)) ?? new List<Source>()) if (!string.IsNullOrEmpty(s?.Id)) lib[s.Id] = s; } catch (JsonException) { } }
    Take(Path.Combine(data, "books.json")); Take(Path.Combine(dir, "sources.json")); try { var f = Path.Combine(dir, "saved.json"); if (File.Exists(f)) saved = JArray.Parse(File.ReadAllText(f)); } catch (JsonException) { }
  }
  /// نكتب ملفًا جديدًا ثم نبدّله، فلا يضيع القديم إن انقطعت الكهرباء
  void Keep(string name, object o) { Directory.CreateDirectory(store); var f = Path.Combine(store, name); File.WriteAllText(f + ".new", JsonConvert.SerializeObject(o)); if (File.Exists(f)) File.Replace(f + ".new", f, null); else File.Move(f + ".new", f); }
  void KeepLib() { lock (lib) Keep("sources.json", lib.Values.Where(s => s.Mine || !s.Id.StartsWith("h")).ToList()); }
  // ---------- ذاكرة الكتاب
  Memo Recall(string doc) { var v = book?.Var(doc, null); Memo m = null; if (!string.IsNullOrEmpty(v)) try { m = JsonConvert.DeserializeObject<Memo>(v); } catch (JsonException) { } m = m ?? new Memo(); m.Src = m.Src ?? new Dictionary<string, Source>(); m.Cite = m.Cite ?? new Dictionary<string, Rec>(); lock (lib) foreach (var s in m.Src.Values.ToList()) if (lib.TryGetValue(s.Id, out var x) && (x.Mine || !x.Thin || s.Thin)) m.Src[s.Id] = x; else lib[s.Id] = s; return m; }
  void Remember(string doc, Memo m) => book?.Var(doc, JsonConvert.SerializeObject(m));
  bool Noted(bool inNote) => Refs.Notes(Set.Style) && Set.Footnote && !inNote;
  /// نص الإحالة كما يُكتب، بحسب الأسلوب المختار
  string Say1(Source s, string loc, bool first, int n, string tag, bool twin, bool note) {
    var style = Set.Style; if (!Refs.Notes(style)) return Refs.Cite(style, s, loc, first, n, tag, twin); if (note) return Refs.Cite(style, s, loc, first, n).TrimEnd('.') + "."; return "(" + Refs.Cite(style, s, loc, false, n).TrimEnd('.') + ")";
  }
  /// حرف يفرّق بين كتابين لمؤلف واحد في سنة واحدة (APA)، وهل له أكثر من كتاب (MLA)
  static (string, bool) Twins(IEnumerable<Source> all, Source s) { var same = all.Where(x => x.Short != "" && x.Short == s.Short).OrderBy(Refs.Key).ToList(); var y = same.Where(x => x.Year == s.Year).ToList(); int i = y.FindIndex(x => x.Id == s.Id); return (y.Count > 1 && i >= 0 && i < 28 ? "أبتثجحخدذرزسشصضطظعغفقكلمنهوي"[i].ToString() : "", same.Count > 1); }
  /// يضع نصوص الإحالات في القطع قبل كتابتها، ويحفظها في ذاكرة الكتاب إن كُتبت
  bool Place(Snap s, int a, int b, string expect, IList<Piece> raw, string label) {
    var p = new List<Piece>(); Memo m = null; List<Mark> marks = null; bool ctx = Set.Style != "short"; var rec = new Dictionary<string, Rec>();
    foreach (var x in raw) { var q = new Piece { T = x.T, Aya = x.Aya, Note = x.Note }; p.Add(q); if (x.Ref == null) continue;
      bool note = Noted(s.Note); var r = x.Ref; if (m == null && !s.Note) { m = Recall(s.Doc); if (ctx) marks = book?.Marks(s.Doc).Where(k => m.Cite.ContainsKey(k.Id)).ToList(); } var src = Lib(r.S); if (m != null) m.Src[src.Id] = src;
      int n = 1; bool first = true; string tag = ""; bool twin = false; if (ctx && m != null) { var before = (marks ?? new List<Mark>()).Where(k => k.At < a).Select(k => m.Cite[k.Id].S).Concat(rec.Values.Select(v => v.S)).ToList(); first = !before.Contains(src.Id); var order = (marks ?? new List<Mark>()).Select(k => m.Cite[k.Id].S).Concat(rec.Values.Select(v => v.S)).Distinct().ToList(); n = order.IndexOf(src.Id) + 1; if (n == 0) n = order.Count + 1; (tag, twin) = Twins(order.Concat(new[] { src.Id }).Distinct().Where(m.Src.ContainsKey).Select(i => m.Src[i]), src); }
      var t = Say1(src, r.Loc, first, n, tag, twin, note); string id = s.Note ? null : Guid.NewGuid().ToString("N").Substring(0, 10); if (id != null) rec[id] = new Rec { S = src.Id, L = r.Loc, T = { t } };
      if (note) { q.Note = t; q.Cite = id; } else { p.Add(new Piece { T = " " }); p.Add(new Piece { T = t, Cite = id }); } }
    if (!word.Replace(s, a, b, expect, p, null, label)) return false; if (m != null && rec.Count > 0) { foreach (var k in rec) m.Cite[k.Key] = k.Value; Remember(s.Doc, m); } return true;
  }
  Source Lib(Source s) { lock (lib) { if (lib.TryGetValue(s.Id, out var x)) return x; lib[s.Id] = s; } return s; }
  /// كتاب من الشاملة: نعرّفه برقمه فيها، وتُجلب بطاقته في الخلفية
  Source Known(string raw, string author, string url, int id = 0) {
    if (id == 0) { var m = Regex.Match(url ?? "", "/book/(\\d+)"); if (m.Success) id = int.Parse(m.Groups[1].Value); } var key = id > 0 ? "s" + id : "b" + Ar.Norm(raw).Replace(" ", "_"); lock (lib) if (lib.TryGetValue(key, out var x)) return x;
    var s = new Source { Id = key, Raw = raw, Title = Regex.Replace(raw, "\\s+-\\s+(ط|ت|ن|رواية)\\s.*$", "").Trim(), Short = Regex.Replace(author ?? "", "\\s*\\(ت .*$", "").Trim() }; if (id > 0) Fill(s); return Lib(s);
  }
  readonly Dictionary<string, Task> filling = new Dictionary<string, Task>(); public bool Offline; // للاختبار
  Task Fill(Source s) {
    if (Offline || s.Mine || !s.Thin || !Regex.IsMatch(s.Id, "^s\\d+$")) return Task.CompletedTask; lock (filling) { if (filling.TryGetValue(s.Id, out var t) && !(t.IsCompleted && !s.Asked)) return t;
      return filling[s.Id] = Task.Run(async () => { try { var c = await net.Card(int.Parse(s.Id.Substring(1)), s.Raw, CancellationToken.None); s.Asked = true; if (c != null) lock (lib) s.Read(c); Lib(s); KeepLib(); } catch (ClaudeError) { } catch (IOException) { } }); }
  }
  // ---------- الأوامر
  async Task<JToken> Desk(string op, JObject a) {
    switch (op) {
      case "book": return Overview();
      case "bookcheck": return await Task.Run(() => Examine((bool?)a["paper"] == true));
      case "bookgo": { var i = issues.FirstOrDefault(x => x.Id == (string)a["id"]); return i != null && book.Go(bookDoc, i.P.Base + i.Start, i.P.Base + i.End) ? Ok : Moved; }
      case "bookfix": return Mend((string)a["id"]);
      case "bookleave": { var i = issues.FirstOrDefault(x => x.Id == (string)a["id"]); if (i != null) { leave.Add(i.Kind + i.Wrong + i.Right); issues.Remove(i); } return Ok; }
      case "bookrefs": return await Restyle((bool?)a["list"] == true);
      case "bookindex": return await Index();
      case "srcs": lock (lib) return new JArray(lib.Values.Where(s => s.Title != "").OrderBy(Refs.Key).Select(Card));
      case "srcset": return SetSource(a);
      case "srcput": return PutSource((string)a["id"], (string)a["page"]);
      case "styles": return new JArray(Refs.Styles.Select(x => Sample(x)));
      case "saved": return new JArray(saved.OfType<JObject>().Select((x, i) => Revive(x, i)).Where(x => x != null));
      case "save": return Save1(a);
      case "unsave": { int i = (int)a["k"]; if (i >= 0 && i < saved.Count) { saved.RemoveAt(i); Keep("saved.json", saved); } return Ok; }
      case "tafsir": return await Tafsir((int)a["s"], (int)a["a"]);
      case "quotecheck": return await QuoteCheck((string)a["q"], (string)a["book"]);
      case "quoteput": return QuotePut((int?)a["i"] ?? -1, (bool?)a["fix"] == true);
      case "hadithmore": return await More((string)a["q"] ?? "");
      default: return null;
    }
  }
  static JObject Card(Source s) => new JObject { ["id"] = s.Id, ["short"] = s.Short, ["author"] = s.Author, ["title"] = s.Title, ["editor"] = s.Editor, ["pub"] = s.Pub, ["city"] = s.City, ["ed"] = s.Ed, ["year"] = s.Year, ["thin"] = s.Thin, ["mine"] = s.Mine };
  static JObject NoDoc => Err("word", "افتح كتابك في الوورد أولًا.");
  JObject Sample(string style) { Source s; lock (lib) s = lib["h0"]; return new JObject { ["id"] = style, ["note"] = Refs.Notes(style) ? Refs.Cite(style, s, "n١", true, 1).TrimEnd('.') + "." : Refs.Cite(style, s, "n١", true, 1), ["entry"] = Refs.Entry(style, s, 1), ["foot"] = Refs.Notes(style) }; }
  JToken Overview() {
    var s = word.Read(false); if (s == null || book == null) return NoDoc; var m = Recall(s.Doc); var k = book.Marks(s.Doc).Where(x => m.Cite.ContainsKey(x.Id)).ToList(); var ids = Order(k, m);
    return new JObject { ["style"] = Set.Style, ["cites"] = k.Count, ["hand"] = Math.Max(0, book.Notes(s.Doc) - k.Count(x => x.Note)), ["saved"] = saved.Count, ["refs"] = new JArray(Sorted(ids, m).Select((x, i) => { var c = Card(x); c["line"] = Refs.Entry(Set.Style, x, ids.IndexOf(x.Id) + 1); return c; })) };
  }
  static List<string> Order(List<Mark> k, Memo m) => k.OrderBy(x => x.At).Select(x => m.Cite[x.Id].S).Where(m.Src.ContainsKey).Distinct().ToList();
  List<Source> Sorted(List<string> ids, Memo m) { var l = ids.Select(i => m.Src[i]).ToList(); return Set.Style == "ieee" ? l : l.OrderBy(Refs.Key).ToList(); }
  /// يوحّد كل إحالة وضعها مُعين على الأسلوب المختار، ثم يبني القائمة. ما كتبه المؤلف بيده أو عدّله لا يُمس
  async Task<JToken> Restyle(bool list) {
    var s = word.Read(false); if (s == null || book == null) return NoDoc; var doc = s.Doc; var m = Recall(doc); status = "أجمع بيانات الكتب"; try {
      var used = m.Cite.Values.Select(c => c.S).Distinct().Where(m.Src.ContainsKey).Select(i => m.Src[i]).ToList(); var fills = Task.WhenAll(used.Select(Fill)); await Task.WhenAny(fills, Task.Delay(60000));
      status = "أوحّد الحواشي"; m = Recall(doc); var k = book.Marks(doc).Where(x => m.Cite.ContainsKey(x.Id) && m.Src.ContainsKey(m.Cite[x.Id].S)).OrderBy(x => x.At).ToList(); var ids = Order(k, m); var all = ids.Select(i => m.Src[i]).ToList(); bool note = Noted(false); var seen = new HashSet<string>(); var sw = new List<Swap>(); int mine = 0;
      foreach (var x in k) { var c = m.Cite[x.Id]; var src = m.Src[c.S]; var (tag, twin) = Twins(all, src); var t = Say1(src, c.L, seen.Add(src.Id), ids.IndexOf(src.Id) + 1, tag, twin, note); if (!c.T.Contains((x.Text ?? "").Trim())) { mine++; continue; } if (x.Text.Trim() == t && x.Note == note) continue; if (!c.T.Contains(t)) c.T.Add(t); sw.Add(new Swap { Id = x.Id, Old = x.Text, New = t, Note = note }); }
      Remember(doc, m); int done = sw.Count == 0 ? 0 : book.Rewrite(doc, sw, "توحيد الحواشي"); if (done < 0) return Moved; int rows = 0;
      if (list) { status = "أكتب القائمة"; var tags = all.ToDictionary(x => x.Id, x => Twins(all, x).Item1); var r = Sorted(ids, m).Select(x => new[] { Refs.Entry(Set.Style, x, ids.IndexOf(x.Id) + 1, tags[x.Id]) }).ToList(); if (Refs.Notes(Set.Style) && book.Whole(out _).Any(p => p.Text.Contains("﴿"))) r.Insert(0, new[] { "القرآن الكريم." }); if (r.Count == 0) return Err("empty", "لم يضع مُعين مصدرًا في هذا الكتاب بعد. أدخل حديثًا أو قولًا بمصدره، أو أضف حاشية من كتاب عندك."); rows = r.Count; if (!book.Block(doc, "L", Refs.Notes(Set.Style) ? "المصادر والمراجع" : "المراجع", r, false, "قائمة المراجع")) return Moved; }
      return new JObject { ["ok"] = true, ["done"] = done, ["same"] = k.Count - done - mine, ["mine"] = mine, ["rows"] = rows };
    } finally { status = ""; }
  }
  JToken SetSource(JObject a) {
    string V(string k) => Regex.Replace(Regex.Replace(((string)a[k] ?? "").Trim(), "\\s+", " "), "[0-9]", m => Ar.Num(m.Value[0] - '0')); if (V("title") == "") return Err("empty", "اكتب اسم الكتاب."); Source s; lock (lib) { var id = (string)a["id"]; s = !string.IsNullOrEmpty(id) && lib.TryGetValue(id, out var x) ? x.Clone() : new Source { Id = "m" + Guid.NewGuid().ToString("N").Substring(0, 8) };
      if (s.Raw == "" || s.Title != V("title")) s.Raw = V("title"); s.Title = V("title"); s.Short = V("short"); s.Author = V("author"); s.Editor = V("editor"); s.Pub = V("pub"); s.City = V("city"); s.Ed = V("ed").Trim('ط', ' '); s.Year = V("year"); if (Regex.IsMatch(s.Year, "^[٠-٩]{3,4}$")) s.Year += string.CompareOrdinal(s.Year.PadLeft(4, '٠'), "١٦٠٠") < 0 ? "هـ" : "م"; s.Mine = true; lib[s.Id] = s; }
    KeepLib(); return Card(s);
  }
  JToken PutSource(string id, string page) {
    Source src; lock (lib) if (id == null || !lib.TryGetValue(id, out src)) return Moved; var s = word.Read(false); if (s == null) return NoDoc; if (!s.Exact) return Err("field", "هذه الفقرة فيها حقول تمنع الإدراج الآمن. ضع المؤشر في فقرة أخرى."); int at = s.Sel != "" && s.Sel.IndexOf('\r') < 0 ? s.SelStart + s.Sel.TrimEnd().Length : s.Caret;
    var loc = Regex.IsMatch(page ?? "", "\\d|[٠-٩]") ? Refs.Page(page) : ""; var ok = Place(s, s.Base + at, s.Base + at, "", new[] { new Piece { T = "", Ref = new Ref { S = src, Loc = loc } } }, "إدراج مصدر"); word.Focus(); return ok ? Ok : Moved;
  }
  // ---------- فحص الكتاب
  static readonly Regex Lead = new Regex("(النبي|رسول الله|ﷺ|في الحديث|حديث|عليه الصلاة والسلام)[^«]{0,60}$"), RefRx = new Regex("﴿([^﴾]*)﴾\\s*[\\[(]([^\\])]{3,40})[\\])]"), AtRx = new Regex("^(?:سورة\\s+)?(.+?)\\s*[:،]\\s*(?:الآية\\s*:?\\s*)?([٠-٩0-9]+)(?:\\s*[-–]\\s*([٠-٩0-9]+))?$"), HadRx = new Regex("«([^»]{8,1500})»"), LeftRx = new Regex("\\[يُراجع: [^\\]]*\\]");
  static int Int(string s) => int.Parse(string.Concat(s.Select(c => c >= '٠' && c <= '٩' ? (char)('0' + c - '٠') : c)));
  JToken Examine(bool paper = false) {
    if (book == null) return NoDoc; status = "أقرأ الكتاب"; try {
      paras = book.Whole(out bookDoc); if (paras == null) return NoDoc; Loading.Wait(); issues = new List<Issue>(); int aya = 0, had = 0, skip = 0, i = 0;
      var found = new List<Issue>[paras.Count]; Parallel.For(0, paras.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) }, z => { var p = paras[z]; var issues = found[z] = new List<Issue>(); int c0 = Interlocked.Increment(ref i); if (c0 % 40 == 0) status = "أفحص الكتاب، " + Ar.Num(c0 * 100 / paras.Count) + "٪"; if (!p.Exact) { Interlocked.Increment(ref skip); return; } var t = p.Text; if (t.Length < 12) return; void Add(string kind, int s, int e, string right, string why, string q = null, bool ay = false, int[] bad = null) => issues.Add(new Issue { Kind = kind, P = p, Start = s, End = e, Wrong = t.Substring(s, e - s), Right = right, Why = why, Q = q, Aya = ay, Bad = bad });
        var vs = det.Verses(t, true); Interlocked.Add(ref aya, vs.Count); foreach (var v in vs.Where(v => v.Fix && !Marked(v.Typed))) Add("aya", v.Start, v.End, quran.Text(v.Ws, v.We, Set.Uthmani, false), "الآية كما في المصحف، " + quran.Ref(v.Ws, v.We), null, true, Differ(v.Typed, quran.Text(v.Ws, v.We, false, false)));
        foreach (Match m in Regex.Matches(t, "﴿([^﴿﴾]*)﴾")) { var k = Ar.Tokens(m.Value); if (k.Count < 3 || k.Count > 90) continue; int s0 = m.Index + 1, e0 = s0 + m.Groups[1].Length; var v = vs.FirstOrDefault(x => x.Start < e0 && s0 < x.End); if (v == null) Add("noaya", s0, e0, null, "لم أجد هذا النص في المصحف", string.Join(" ", k.Take(9).Select(x => m.Value.Substring(x.S, x.E - x.S)))); else if (k.Any(x => !vs.Any(y => m.Index + x.S >= y.Start && m.Index + x.E <= y.End))) Add("noaya", s0, e0, null, "بعض ما بين القوسين ليس في الآية بهذا اللفظ، قارنه بـ" + quran.Ref(v.Ws, v.We), string.Join(" ", quran.Text(v.Ws, v.We, false, false).Split(' ').Take(9))); }
        foreach (Match m in RefRx.Matches(t)) { var g = AtRx.Match(m.Groups[2].Value.Trim()); if (!g.Success) continue; int su = quran.Sura(g.Groups[1].Value); if (su == 0) continue; int f = Int(g.Groups[2].Value), to = g.Groups[3].Success ? Int(g.Groups[3].Value) : f; var w = Ar.Tokens(m.Groups[1].Value).Select(x => x.N).Take(40).ToList(); if (w.Count < 2) continue; var hs = quran.M.Search(w, 40).Where(x => x.M >= Math.Ceiling(w.Count * .7)).ToList(); if (hs.Count == 0) continue;
          if (quran.Range(su, f, to, out var ws, out var we) && hs.Any(x => x.Ds <= we && x.De >= ws)) continue; Add("place", m.Groups[2].Index, m.Groups[2].Index + m.Groups[2].Length, quran.Ref(hs[0].Ds, hs[0].De), "رقم الآية أو سورتها غير صحيح"); }
        foreach (Match m in HadRx.Matches(t)) foreach (Match g in Regex.Matches(m.Groups[1].Value, "(?:(?!…|\\.\\.\\.)[^\u0002])+")) { var k = Ar.Tokens(g.Value); if (k.Count < 4 || vs.Any(v => v.Start < m.Index + m.Length && m.Index < v.End)) continue; if (k.Count > 60) k = k.Take(60).ToList(); int b0 = m.Groups[1].Index + g.Index; bool lead = Lead.IsMatch(t.Substring(Math.Max(0, m.Index - 90), m.Index - Math.Max(0, m.Index - 90))); var hs = hadith.M.Search(k.Select(x => x.N).ToList(), 24).Where(x => x.M >= Math.Ceiling(k.Count * .75)).ToList();
            if (hs.Count == 0) { if (lead) Add("unknown", b0, b0 + g.Length, null, "لم أجده بهذا اللفظ في الكتب الستة والموطأ", string.Join(" ", k.Take(9).Select(x => g.Value.Substring(x.S, x.E - x.S)))); continue; } Interlocked.Increment(ref had);
            if (hs.Any(x => x.Exact == k.Count && x.Errs == 0) || !lead && k.Count < 6) continue; var h = hs.OrderByDescending(x => Math.Round(x.Score)).ThenBy(hadith.Rank).First(); int s0 = b0 + k[h.Qs].S, e0 = b0 + k[h.Qe].E; if (Marked(t.Substring(s0, e0 - s0))) continue; Add("hadith", s0, e0, hadith.Slice(h.Ds, h.De), "اللفظ في " + hadith.Source(h.Ds) + ". قد يكون ما كتبته رواية أخرى"); }
        foreach (Match m in LeftRx.Matches(t)) Add("left", m.Index, m.Index + m.Length, null, "نص لم يُعثر عليه عند الكتابة بالكلام، وما زال ينتظرك"); }); foreach (var x in found) if (x != null) issues.AddRange(x);
      Tally sum = null; if (paper) { status = "أقابل الإحالات بالمراجع"; sum = Submit(paras, issues, book.NoteText(bookDoc)); }
      issues.RemoveAll(x => leave.Contains(x.Kind + x.Wrong + x.Right)); status = "أحدد الصفحات"; var pg = book.Pages(bookDoc, issues.Select(x => x.P.Base + x.Start).ToArray()); for (int n = 0; n < issues.Count; n++) { issues[n].Id = n.ToString(); if (pg != null) issues[n].Page = pg[n]; }
      return new JObject { ["ayat"] = aya, ["ahadith"] = had, ["skip"] = skip, ["cites"] = sum?.Cites, ["refs"] = sum?.Refs, ["list"] = sum?.List, ["issues"] = new JArray(issues.Select(Show)) };
    } finally { status = ""; }
  }
  static JObject Show(Issue x) { var t = x.P.Text; int a = Math.Max(0, x.Start - 50), b = Math.Min(t.Length, x.End + 40); if (a > 0) { int sp = t.IndexOf(' ', a); if (sp >= 0 && sp < x.Start) a = sp + 1; } return new JObject { ["id"] = x.Id, ["kind"] = x.Kind, ["page"] = x.Page, ["pre"] = t.Substring(a, x.Start - a), ["wrong"] = x.Wrong, ["post"] = t.Substring(x.End, b - x.End).TrimEnd('\r'), ["right"] = x.Right, ["why"] = x.Why, ["q"] = x.Q, ["aya"] = x.Aya, ["bad"] = x.Bad == null ? null : new JArray(x.Bad) }; }
  JToken Mend(string id) {
    var e = issues.FirstOrDefault(x => x.Id == id); if (e?.Right == null) return Moved; if (e.Kind == "noref") { e.Start = e.End; e.Wrong = ""; } /* نضيف بعد الآية ولا نلمسها */ if (!book.Go(bookDoc, e.P.Base + e.Start, e.P.Base + e.End)) return Again; var s = new Snap { Para = e.P.Text, Base = e.P.Base, Exact = true, Doc = bookDoc, Story = 1 };
    if (!word.Replace(s, s.Base + e.Start, s.Base + e.End, e.Wrong, new[] { new Piece { T = e.Right, Aya = e.Aya && Set.Uthmani } }, null, "تصحيح")) return Again; e.P.Text = e.P.Text.Substring(0, e.Start) + e.Right + e.P.Text.Substring(e.End); int d = e.Right.Length - (e.End - e.Start);
    foreach (var o in issues) if (o != e && o.P == e.P && o.Start >= e.End) { o.Start += d; o.End += d; } foreach (var p in paras) if (p.Base > e.P.Base) p.Base += d; issues.Remove(e); return Ok;
  }
  static JObject Again => Err("moved", "تغيّر الكتاب بعد الفحص، فلم ألمس شيئًا. أعد الفحص.");
  // ---------- الفهارس
  async Task<JToken> Index() {
    if (book == null) return NoDoc; await Loading; status = "أجمع الآيات والأحاديث"; try { return await Task.Run<JToken>(() => {
      var ps = book.Whole(out var doc); if (ps == null) return NoDoc; var ay = new List<(int ws, int we, int at)>(); var hd = new List<(string t, string src, int at)>();
      foreach (var p in ps) { foreach (var v in det.Verses(p.Text, true)) ay.Add((v.Ws, v.We, p.Base + v.Start)); foreach (Match m in HadRx.Matches(p.Text)) { var h = Known(m.Groups[1].Value, .75); if (h != null) hd.Add((string.Join(" ", hadith.Slice(h.Ds, h.De).Split(' ').Take(9)), hadith.Source(h.Ds), p.Base + m.Index)); } }
      if (ay.Count + hd.Count == 0) return Err("empty", "لم أجد في الكتاب آيات ولا أحاديث."); status = "أحدد الصفحات"; var pg = book.Pages(doc, ay.Select(x => x.at).Concat(hd.Select(x => x.at)).ToArray()); if (pg == null) return Moved;
      string P(IEnumerable<int> n) => string.Join("، ", n.Distinct().OrderBy(x => x).Select(Ar.Num)); string Cut(string t) { var w = t.Split(' '); return w.Length > 12 ? string.Join(" ", w.Take(12)) + " …" : t; }
      var q = ay.Select((x, i) => (x, p: pg[i])).GroupBy(x => quran.Ref(x.x.ws, x.x.ws)).OrderBy(g => g.Min(x => x.x.ws)).Select(g => new[] { "﴿" + Cut(quran.Text(g.First().x.ws, g.First().x.we, false, false)) + "﴾", g.Key, P(g.Select(x => x.p)) }).ToList();
      var r = hd.Select((x, i) => (x, p: pg[ay.Count + i])).GroupBy(x => x.x.src + Ar.Norm(x.x.t)).OrderBy(g => Regex.Replace(Ar.Norm(g.First().x.t), "(^| )ال(?=[ء-ي]{2})", "$1"), StringComparer.Ordinal).Select(g => new[] { g.First().x.t, g.First().x.src, P(g.Select(x => x.p)) }).ToList(); status = "أكتب الفهرس";
      if (q.Count > 0 && !book.Block(doc, "Q", "فهرس الآيات", new[] { new[] { "الآية", "السورة ورقمها", "الصفحة" } }.Concat(q).ToList(), true, "فهرس الآيات")) return Moved; if (r.Count > 0 && !book.Block(doc, "H", "فهرس الأحاديث", new[] { new[] { "طرف الحديث", "المصدر", "الصفحة" } }.Concat(r).ToList(), true, "فهرس الأحاديث")) return Moved;
      return new JObject { ["ok"] = true, ["ayat"] = q.Count, ["ahadith"] = r.Count }; }); } finally { status = ""; }
  }
  // ---------- المحفوظات
  JToken Save1(JObject a) {
    JObject x; var kind = (string)a["type"]; if (kind == "sel") { var s = word.Read(false); var t = (s?.Sel ?? "").Replace("\u0002", "").Trim(); if (t == "") return Err("empty", "حدّد في الوورد النص الذي تريد حفظه، ثم اضغط الزر."); x = new JObject { ["type"] = "mine", ["text"] = t }; }
    else if (kind == "quote") { int i = (int)a["i"]; if (i < 0 || i >= verified.Count) return Moved; x = (JObject)verified[i].DeepClone(); x["type"] = "quote"; } else x = new JObject { ["type"] = kind, ["q"] = (string)a["part"] ?? (string)a["text"], ["text"] = a["text"] };
    if (!saved.Any(y => (string)y["text"] == (string)x["text"] && (string)y["src"] == (string)x["src"])) { saved.Insert(0, x); Keep("saved.json", saved); } return Ok;
  }
  JObject Revive(JObject x, int k) {
    JObject j; switch ((string)x["type"]) {
      case "quran": { var f = quran.Find((string)x["q"] ?? "", 1); if (f.Count == 0) return null; j = quran.Json(f[0][0], f[0][1], Set.Uthmani); break; }
      case "hadith": { if (hadith == null) return null; var h = Known((string)x["q"] ?? "", .75); if (h == null) return null; j = hadith.Json(h.Ds, h.De); break; }
      case "quote": j = Verified((JObject)x.DeepClone()); break;
      default: j = (JObject)x.DeepClone(); break; }
    j["k"] = k; return j;
  }
  JObject Verified(JObject v) { v["i"] = verified.Count; verified.Add(v); return v; }
  JToken InsertMine(int k) { if (k < 0 || k >= saved.Count) return Moved; var s = word.Read(false); if (s == null) return NoDoc; if (!s.Exact) return Moved; int at = s.Sel != "" && s.Sel.IndexOf('\r') < 0 ? s.SelStart + s.Sel.TrimEnd().Length : s.Caret; var ok = word.Replace(s, s.Base + at, s.Base + at, "", new[] { new Piece { T = (string)saved[k]["text"] } }, null, "إدراج محفوظ"); word.Focus(); return ok ? Ok : Moved; }
  // ---------- الشاملة مباشرة
  JObject Quoted(string text, string who, Source s, string loc, string url) => Verified(new JObject { ["type"] = "quote", ["text"] = text, ["who"] = who, ["src"] = Refs.Cite("short", s, loc, true, 1), ["url"] = url, ["sid"] = s.Id, ["loc"] = loc });
  static readonly Regex Turned = new Regex("\\s*\\[—[^\\]]*?ص ([٠-٩/ ]+)،[^\\]]*—\\]\\s*");
  async Task<JToken> Tafsir(int s, int a) {
    status = "أفتح تفسير ابن كثير"; try { var r = await net.Call("shamela_lookup_tafsir", new JObject { ["mode"] = "texts", ["surah"] = s, ["aya"] = a, ["book_ids"] = new JArray(1503), ["max_sources"] = 1, ["response_format"] = "none" }, CancellationToken.None); var x = (r["sources"] as JArray)?.FirstOrDefault(y => (string)y["status"] == "ok"); if (x == null) return new JObject { ["items"] = new JArray() };
      var src = Known((string)x["book_name"], (string)x["author_name"], null, 1503); return new JObject { ["items"] = new JArray(Paragraphs((string)x["text"], (string)x["printed_page"]).Take(8).Select(p => Quoted(p.text, null, src, Refs.Page(p.page), "https://shamela.ws/book/1503/" + x["page_id"]))) }; } finally { status = ""; }
  }
  /// فقرات الصفحة، ولكل فقرة صفحتها المطبوعة. الفقرة التي تعبر إلى صفحة ثانية تحمل الصفحتين
  public static List<(string text, string page)> Paragraphs(string t, string page) {
    var r = new List<(string, string)>(); int open = t.IndexOf('﴾'); if (open >= 0 && open < 900 && t.IndexOf('﴿') is int o && (o < 0 || o > open)) t = t.Substring(open + 1); t = Regex.Replace(t, "\\s*\\(¬[٠-٩]+\\)", ""); string first = page, cur = page; bool cut = false; t = Regex.Replace(t, "(?<=[ء-ي\u064b-\u0652]):[ ]*\n(?=[^\\n\\[])", ": "); // «قال:» لا تنفصل عن القول
    foreach (var line in t.Split('\n')) { var m = Turned.Match(line); if (m.Success && m.Length == line.Length) { cur = first = m.Groups[1].Value.Trim(); if (r.Count > 0 && !Regex.IsMatch(r[r.Count - 1].Item1, "[.؟!:»\"\\])﴾]$")) { r.RemoveAt(r.Count - 1); cut = true; } continue; } // فقرة تنقطع عند آخر الصفحة لا يُنقل نصفاها
      if (cut) { cut = false; continue; } var s = line; first = cur; while ((m = Turned.Match(s)).Success) { cur = m.Groups[1].Value.Trim(); s = s.Substring(0, m.Index) + " " + s.Substring(m.Index + m.Length); } s = Regex.Replace(s, "\\s+", " ").Trim(' ', '.', '،') + (Regex.IsMatch(s.TrimEnd(), "\\.$") ? "." : ""); if (Ar.Tokens(s).Count < 5) continue; string a = first.Replace(" ", ""), b = cur.Replace(" ", ""); r.Add((s, a == b ? a : a + "-" + b.Substring(b.IndexOf('/') + 1))); }
    if (r.Count > 0 && !Regex.IsMatch(r[r.Count - 1].Item1, "[.؟!:»\"\\])﴾]$") && r.Count > 1) r.RemoveAt(r.Count - 1); return r;
  }
  /// الحديث في المسند وغيره مع حكم المحقق كاملًا كما كتبه، من الشاملة مباشرة
  async Task<JToken> More(string q) {
    var w = Ar.Tokens(q); if (w.Count < 2) return Err("empty", "اكتب ثلاث كلمات أو أكثر من الحديث."); status = "أبحث في كتب السنة في الشاملة"; try {
      var r = await net.Call("shamela_search_library", new JObject { ["query"] = string.Join(" ", w.Take(8).Select(x => x.N)), ["scope"] = "hadith-primary", ["limit"] = 12 }, CancellationToken.None); var hits = (r["passages"] as JArray ?? new JArray()).OfType<JObject>().Where(x => (string)x["matchedIn"] == "body").GroupBy(x => (int)x["bookId"]).Select(g => g.First()).Take(5).ToList(); var outp = new JArray();
      foreach (var x in hits) { var pg = await net.Call("shamela_read", new JObject { ["book_id"] = x["bookId"], ["page_id"] = x["pageId"], ["response_format"] = "none" }, CancellationToken.None); var f = Extract((string)pg["body"] ?? "", (string)pg["foot"] ?? "", w.Take(8).Select(k => k.N).ToList()); if (f == null) continue; var src = Known((string)x["book"], (string)x["author"], null, (int)x["bookId"]); var j = Quoted(f.Item1, null, src, f.Item2 != "" ? "n" + f.Item2 : Refs.Page((string)x["printedPage"]), (string)x["sourceUrl"]); if (f.Item3 != "") j["rule"] = f.Item3; outp.Add(j); }
      return new JObject { ["items"] = outp }; } finally { status = ""; }
  }
  /// (المتن، رقم الحديث، كلام المحقق) من صفحة كتاب. المتن ما بين علامتي التنصيص وفيه الكلمات المطلوبة
  public static Tuple<string, string, string> Extract(string body, string foot, List<string> want) {
    body = Regex.Replace(body, "</?[a-z][^>]*>", ""); foreach (Match m in Regex.Matches(body, "«([^»]+)»|\"([^\"]+)\"")) { var t = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value; var k = Ar.Tokens(t).Select(x => x.N).ToList(); int hit = 0; for (int i = 0; i + want.Count <= k.Count; i++) { int c = Enumerable.Range(0, want.Count).Count(z => Ar.Near(k[i + z], want[z])); hit = Math.Max(hit, c); } if (hit < Math.Ceiling(want.Count * .8)) continue;
      var no = Regex.Matches(body.Substring(0, m.Index), "(?:^|\\n)\\s*\\[?([٠-٩]{1,5})\\]?\\s*(?:/ ?[٠-٩]+ ?)?(?:\\(م\\) ?)?-\\s").Cast<Match>().LastOrDefault()?.Groups[1].Value ?? ""; var mk = Regex.Match(body.Substring(m.Index + m.Length), "^[^«\"\\n]{0,40}?\\(¬?([٠-٩]{1,2})\\)"); var rule = "";
      if (mk.Success) { var f = Regex.Match(foot, "(?:^|\\n)\\s*\\(¬?" + mk.Groups[1].Value + "\\)\\s*(.*?)(?=\\n\\s*\\(¬?[٠-٩]{1,2}\\)|$)", RegexOptions.Singleline); if (f.Success) rule = Regex.Replace(f.Groups[1].Value, "\\s+", " ").Trim(); if (rule.Length > 600) { int c = rule.LastIndexOf('.', 600); rule = rule.Substring(0, c > 200 ? c + 1 : 600) + " …"; } }
      t = Regex.Replace(Regex.Replace(t, "\\s*\\(¬?[٠-٩]{1,2}\\)", ""), "\\s+", " ").Trim(' ', '.', '،'); return Tuple.Create(t, no, rule); }
    return null;
  }
}
}
