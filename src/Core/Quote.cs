using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
namespace Mueen {
/// «تحقق من اقتباسي في الشاملة»: يقابل النص المنقول بكتب المكتبة الشاملة وحدها، كلمة كلمة
public partial class Assistant {
  Snap quoteSnap; int quoteAt, quoteEnd;
  /// الاقتباس الذي حدده في الوورد، أو ما بين القوسين حول المؤشر. ولا يدخل فيه القوسان ولا رقم الحاشية
  string Picked() {
    quoteSnap = null; var s = word.Read(false); if (s == null) return ""; string p = s.Para; int a, b;
    if (s.Sel != "" && s.Sel.IndexOf('\r') < 0) { a = s.SelStart; b = a + s.Sel.Length; } else { int c = Math.Min(s.Caret, p.Length); var m = Regex.Matches(p, "«[^»]*»|\"[^\"]*\"|“[^”]*”").Cast<Match>().FirstOrDefault(x => c >= x.Index && c <= x.Index + x.Length + 2); if (m == null) return ""; a = m.Index; b = a + m.Length; }
    var q = Regex.Match(p.Substring(a, b - a), "«([^»]{6,})»|\"([^\"]{6,})\"|“([^”]{6,})”"); if (q.Success) { var g = q.Groups[1].Success ? q.Groups[1] : q.Groups[2].Success ? q.Groups[2] : q.Groups[3]; b = a + g.Index + g.Length; a += g.Index; }
    while (a < b && (p[a] <= ' ' || "«»\"“”".IndexOf(p[a]) >= 0)) a++; while (b > a && (p[b - 1] <= ' ' || "«»\"“”.،".IndexOf(p[b - 1]) >= 0)) b--; if (s.Exact) { quoteSnap = s; quoteAt = a; quoteEnd = b; } return p.Substring(a, b - a);
  }
  /// كلمات كل نص، ومع كل كلمة هل لها مقابل في الآخر بترتيبه
  public static bool[][] Compare(IList<string> a, IList<string> b) {
    var L = new int[a.Count + 1, b.Count + 1]; for (int i = a.Count - 1; i >= 0; i--) for (int j = b.Count - 1; j >= 0; j--) L[i, j] = a[i] == b[j] ? L[i + 1, j + 1] + 1 : Math.Max(L[i + 1, j], L[i, j + 1]);
    var x = new bool[a.Count]; var y = new bool[b.Count]; for (int i = 0, j = 0; i < a.Count && j < b.Count;) if (a[i] == b[j]) { x[i++] = y[j++] = true; } else if (L[i + 1, j] >= L[i, j + 1]) i++; else j++; return new[] { x, y };
  }
  /// أقرب جزء من نص الكتاب إلى الاقتباس، كما هو في الكتاب. null إن لم يكن فيه أكثره
  public static Tuple<string, bool[], bool[]> Match1(string quote, string page) {
    page = Regex.Replace(Regex.Replace(page, "</?[a-z][^>]*>", ""), "\\s*\\(¬?[٠-٩]{1,2}\\)", ""); var q = Ar.Tokens(quote).Select(x => x.N).ToList(); var t = Ar.Tokens(page); if (t.Count == 0) return null; var m = new Matcher(); m.AddDoc(t.Select(x => x.N)); m.Build(); var h = m.Search(q, 1).FirstOrDefault(); if (h == null) return null;
    int a = Math.Max(0, h.Ds - h.Qs), b = Math.Min(t.Count - 1, h.De + (q.Count - 1 - h.Qe)); var c = Compare(q, t.Skip(a).Take(b - a + 1).Select(x => x.N).ToList()); while (a < b && !c[1][0] && !c[0][0] && h.Qs == 0) { a++; c = Compare(q, t.Skip(a).Take(b - a + 1).Select(x => x.N).ToList()); }
    if (c[0].Count(x => x) < Math.Ceiling(q.Count * .6)) return null; return Tuple.Create(Regex.Replace(page.Substring(t[a].S, t[b].E - t[a].S), "\\s+", " "), c[0], c[1]);
  }
  static JArray Words(string s, bool[] ok) { var r = new JArray(); int i = 0; foreach (var k in Ar.Tokens(s)) { if (!ok[i++]) r.Add(new JArray(k.S, k.E)); } return r; }
  async Task<JToken> QuoteCheck(string typed, string where) {
    var q = Regex.Replace(typed ?? "", "\\s+", " ").Trim(); bool mine = q == ""; if (mine) q = Picked().Replace("\u0002", ""); else quoteSnap = null; int n = Ar.Tokens(q).Count; if (n < 3) return Err("empty", mine ? "حدّد الاقتباس في الوورد، أو ضع المؤشر داخل القوسين، ثم أعد المحاولة. أو اكتبه هنا." : "اكتب ثلاث كلمات أو أكثر من الاقتباس."); if (n > 80) return Err("long", "الاقتباس طويل. حدّد منه جملة أو جملتين.");
    cts?.Cancel(); var my = cts = new CancellationTokenSource(); status = "أبحث عنه في كتب الشاملة"; using (var lim = CancellationTokenSource.CreateLinkedTokenSource(my.Token)) try { lim.CancelAfter(40000);
      var books = new List<int?> { null }; where = (where ?? "").Trim(); string named = null; if (where != "") { var f = await net.Call("shamela_find", new JObject { ["kind"] = "name", ["query"] = where, ["limit"] = 6, ["response_format"] = "none" }, lim.Token); var l = (f["books"] as JArray ?? new JArray()).Where(x => (double?)x["score"] >= 500).Take(2).ToList(); if (l.Count > 1 && (double)l[0]["score"] >= 1000) l.RemoveAt(1); if (l.Count == 0) return Err("book", "لم أجد في الشاملة كتابًا بهذا الاسم. اكتبه كما هو على الغلاف، أو اترك الخانة فارغة لأبحث في كل كتبها."); books = l.Select(x => (int?)x["book_id"]).ToList(); named = string.Join("، ", l.Select(x => "«" + x["book_name"] + "»")); }
      var found = new List<JObject>(); var near = new List<JObject>(); foreach (var b in books) { var a = new JObject { ["quote"] = q, ["limit"] = b == null ? 10 : 4 }; if (b != null) a["bookId"] = b; var r = await net.Call("shamela_verify_quote", a, lim.Token); found.AddRange((r["matches"] as JArray ?? new JArray()).OfType<JObject>()); if (r["closest"] is JObject c) near.Add(c); }
      var para = quoteSnap == null ? new List<string>() : Names(quoteSnap.Para); bool Told1(JObject x) => Said(para, Family((string)x["author"] ?? "")) ; var outp = new JArray(); status = "أقابل النص كلمة كلمة";
      foreach (var x in (found.Count > 0 ? found : near).OrderByDescending(Told1).ThenByDescending(x => (string)x["matchedIn"] != "foot").Take(found.Count > 0 ? 5 : 3)) {
        var m = Match1(q, (string)x["snippet"] ?? ""); if (m == null || found.Count == 0 && ((string)x["snippet"] ?? "").EndsWith("…") && !m.Item2[n - 1]) { var pg = await net.Call("shamela_read", new JObject { ["book_id"] = x["bookId"], ["page_id"] = x["pageId"], ["response_format"] = "none" }, lim.Token); m = Match1(q, (string)pg["body"] ?? "") ?? Match1(q, (string)pg["foot"] ?? "") ?? m; } if (m == null) continue;
        string vol = (string)x["volume"], page = (string)x["printedPage"]; var src = Known((string)x["book"], (string)x["author"], null, (int)x["bookId"]); var j = Quoted(m.Item1, null, src, Refs.Page((string.IsNullOrEmpty(vol) ? "" : vol + "/") + page), (string)x["sourceUrl"]);
        j["type"] = "check"; j["same"] = m.Item2.All(k => k) && m.Item3.All(k => k); j["bad"] = Words(q, m.Item2); j["new"] = Words(m.Item1, m.Item3); j["book"] = x["book"]; j["author"] = x["author"]; j["vol"] = vol; j["page"] = page; j["foot"] = (string)x["matchedIn"] == "foot"; j["told"] = Told1(x); outp.Add(j); }
      return new JObject { ["q"] = q, ["items"] = outp, ["where"] = named, ["inword"] = quoteSnap != null };
    } catch (OperationCanceledException) when (!my.IsCancellationRequested) { return Err("net", "المكتبة الشاملة مزدحمة الآن. أعد المحاولة بعد دقيقة."); } finally { if (cts == my) status = ""; }
  }
  /// يضع نص الكتاب مكان الاقتباس (fix)، أو يضع المصدر بعده. لا يلمس شيئًا إن تغيّرت الفقرة
  JToken QuotePut(int i, bool fix) {
    if (i < 0 || i >= verified.Count || (string)verified[i]["type"] != "check" || quoteSnap == null) return Moved; var v = verified[i]; var s = quoteSnap; var t = s.Para; var old = t.Substring(quoteAt, quoteEnd - quoteAt); if (Marked(old) && fix) return Mark; bool ok;
    if (fix) { var x = (string)v["text"]; ok = Place(s, s.Base + quoteAt, s.Base + quoteEnd, old, new[] { new Piece { T = x } }, "تصحيح اقتباس"); }
    else { int at = quoteEnd; while (at < t.Length && "»\"”".IndexOf(t[at]) >= 0) at++; ok = Place(s, s.Base + at, s.Base + at, "", new[] { new Piece { T = "", Ref = Cited(v) } }, "إدراج مصدر"); }
    quoteSnap = null; word.Focus(); return ok ? Ok : Moved;
  }
}
}
