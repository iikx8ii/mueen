using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Newtonsoft.Json.Linq;
using Word = Microsoft.Office.Interop.Word;
namespace Mueen {
/// تجربة مُعين مع الوورد الحقيقي: كتاب طويل ومستند ثان، ينشئهما الاختبار بنفسه ولا يلمس غيرهما
/// MueenTest.exe [مجلد مُعين] [--pages 52] [--claude] [--ui] [--out مجلد]
static class Real {
  static readonly StringBuilder log = new StringBuilder(); static int good, bad; static string outDir; static Word.Application app; static Word.Document A, B; static Assistant asst; static WordLink link; static object no = Type.Missing;
  static void Say(string s) { Console.WriteLine(s); log.AppendLine(s); File.WriteAllText(Path.Combine(outDir, "النتيجة.txt"), log.ToString(), Encoding.UTF8); }
  static void T(string n, bool ok, string d = "") { if (ok) good++; else bad++; Say((ok ? "  نجح  " : "**فشل** ") + n + (ok ? "" : "  <<" + d.Replace("\r", "¶") + ">>")); }
  /// كل خطوة وحدها: عطل في واحدة لا يوقف الباقي
  static string only; static void Step(string n, Action f) { if (only != null && n != "الحفظ" && !only.Split(',').Contains(n)) return; try { f(); } catch (Exception e) { T(n, false, (e is AggregateException g ? g.InnerException : e).ToString()); } }
  static string Opt(string[] a, string k, string d) { int i = Array.IndexOf(a, k); return i >= 0 && i + 1 < a.Length ? a[i + 1] : d; }
  static JToken Do(string op, JObject a = null) => Task.Run(() => asst.Do(op, a ?? new JObject())).Result;
  [STAThread] static int Main(string[] a) {
    Console.OutputEncoding = Encoding.UTF8; outDir = Path.GetFullPath(Opt(a, "--out", Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "نتيجة-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")))); Directory.CreateDirectory(outDir);
    only = Opt(a, "--only", null); var root = a.Length > 0 && !a[0].StartsWith("--") ? a[0] : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Mueen"); int pages = int.Parse(Opt(a, "--pages", "52"));
    if (!File.Exists(Path.Combine(root, "data", "quran.json.gz"))) { Say("لم أجد بيانات مُعين في " + root); return 2; }
    if (a.Contains("--hear")) return Hear.Run(root, int.Parse(Opt(a, "--hear", "30")), Opt(a, "--ref", null), a.Contains("--loop"));
    if (Process.GetProcessesByName("WINWORD").Length > 0) { Say("الوورد مفتوح. احفظ عملك وأغلقه بنفسك ثم أعد التجربة. لم أفتح شيئًا ولم أغير شيئًا."); return 2; }
    try {
      app = new Word.Application { Visible = true }; Say("الوورد " + app.Version + " بناء " + app.Build + "، ويندوز " + Environment.OSVersion.Version + "، الذاكرة " + Native.Memory().ToString("0.0") + " جيجابايت");
      Write(pages); var th = new WordThread(); link = new WordLink(th.Get, th.Run); Native.WordWnd = (IntPtr)A.ActiveWindow.Hwnd;
      asst = new Assistant(Path.Combine(root, "data"), Path.Combine(root, "prompts"), Path.Combine(outDir, "claude"), new Settings(), link); asst.Loading.Wait();
      foreach (var x in new[] { Tuple.Create("أول الكتاب", .02), Tuple.Create("وسطه", .5), Tuple.Create("آخره", .97) }) Step(x.Item1, () => Place(x.Item1, x.Item2));
      Step("مستندان", Two); Step("حالات خاصة", Special); Step("الكلام", Voice); Step("كتابي", MyBook); Step("بحث", Paper); Step("اقتباس", Cited); Step("الجولة", Guide); if (a.Contains("--claude")) Step("كلود", Mind); if (a.Contains("--ui")) Step("الواجهة", () => Ui(root));
    } catch (Exception e) { T("التجربة كلها", false, e.ToString()); } finally { Step("الحفظ", Close); }
    Say("\nنجح " + good + "، وفشل " + bad + "\nالملفات في " + outDir); return bad == 0 ? 0 : 1;
  }
  // ---------- الكتاب
  static int Pages(Word.Document d) { d.Repaginate(); return d.ComputeStatistics(Word.WdStatistic.wdStatisticPages, ref no); }
  static void Style(Word.Range r) { r.ParagraphFormat.ReadingOrder = Word.WdReadingOrder.wdReadingOrderRtl; r.ParagraphFormat.Alignment = Word.WdParagraphAlignment.wdAlignParagraphJustify; r.Font.NameBi = "Traditional Arabic"; r.Font.SizeBi = 16; r.ParagraphFormat.SpaceAfter = 8; }
  static void Write(int pages) {
    var sw = Stopwatch.StartNew(); B = app.Documents.Add(ref no, ref no, ref no, ref no); B.Content.Text = "ملاحظات جانبية للمؤلف.\rفقرة ثانية في مستند آخر."; Style(B.Content);
    A = app.Documents.Add(ref no, ref no, ref no, ref no); int ch = 0; A.Content.Text = "كتاب التجربة\r"; Style(A.Content);
    while (Pages(A) < pages && ch < 200) { // فصل بعد فصل حتى يبلغ العدد
      int from = A.Content.End - 1; var t = "الفصل " + (ch + 1) + ": " + Book.Titles[ch % Book.Titles.Length] + "\r"; for (int i = 0; i < 12; i++) t += Book.Paras[(i + ch) % Book.Paras.Length] + "\r"; A.Content.InsertAfter(t);
      Style(A.Range(from, A.Content.End - 1)); object h1 = Word.WdBuiltinStyle.wdStyleHeading1; var h = A.Range(from, from + 1).Paragraphs[1]; h.set_Style(ref h1); h.ReadingOrder = Word.WdReadingOrder.wdReadingOrderRtl; h.Alignment = Word.WdParagraphAlignment.wdAlignParagraphRight;
      object note = "حاشية تجريبية للفصل " + (ch + 1) + "."; A.Footnotes.Add(A.Range(A.Content.End - 2, A.Content.End - 2), ref no, ref note); ch++;
    }
    A.Activate(); T("كتابة كتاب من " + Pages(A) + " صفحة و" + ch + " فصلًا و" + A.Footnotes.Count + " حاشية في " + sw.ElapsedMilliseconds / 1000 + " ثانية", Pages(A) >= pages);
  }
  /// فقرة جديدة فارغة عند نسبة من طول المستند، والمؤشر فيها
  static void New(Word.Document d, double part) { d.Activate(); Native.WordWnd = (IntPtr)d.ActiveWindow.Hwnd; var p = d.Range((int)((d.Content.End - 2) * part), (int)((d.Content.End - 2) * part)).Paragraphs[1]; if ((int)p.OutlineLevel != 10 && p.Next(ref no) != null) p = p.Next(ref no); int e = p.Range.End - 1; d.Range(e, e).Select(); app.Selection.TypeParagraph(); Style(app.Selection.Paragraphs[1].Range); }
  static string Para() => app.Selection.Paragraphs[1].Range.Text; static long Ms(Action f) { var s = Stopwatch.StartNew(); f(); return s.ElapsedMilliseconds; }
  static void Place(string n, double part) {
    Say("\n" + n); New(A, part); app.Selection.TypeText("وقال تعالى: ان مع العسر يسرا"); Snap s = null; long pulse = Ms(() => link.Pulse()), read = Ms(() => s = link.Read(false));
    T(n + ": قراءة الفقرة", s != null && s.Exact && s.Para.StartsWith("وقال تعالى") && s.Caret == s.Para.Length - 1, s == null ? "null" : s.Para + " " + s.Caret + " " + s.Exact); T(n + ": موضع المؤشر على الشاشة", s != null && (s.X != 0 || s.Y != 0)); T(n + ": سرعة المتابعة " + pulse + "ms والقراءة " + read + "ms", pulse < 150 && read < 400);
    var c = asst.Look(s); T(n + ": تظهر بطاقة الآية", c != null && ((string)c["ref"]).Contains("الشرح"), c + ""); var before = A.Content.Text; JToken r = null; long put = Ms(() => r = Do("accept", new JObject { ["form"] = "part" })); var p = Para();
    T(n + ": تدخل الآية في موضعها (" + put + "ms)", r["error"] == null && p.Contains("﴿") && p.Contains("﴾ [الشرح") && !p.Contains("ان مع العسر"), r + p); T(n + ": خط المصحف على الآية", Font("﴿", 3) == "Amiri Quran", Font("﴿", 3)); T(n + ": الخط بعدها خط الفقرة", Font("[الشرح", 3) == "Traditional Arabic", Font("[الشرح", 3));
    object one = 1; A.Undo(ref one); T(n + ": Ctrl+Z واحدة تعيد الكتاب كله كما كان", A.Content.Text == before, Para());
    s = link.Read(false); asst.Look(s); Do("accept", new JObject { ["form"] = "part" }); app.Selection.TypeText(" وهذا كلام المؤلف"); p = Para(); T(n + ": الكتابة تتصل بعد الآية", p.TrimEnd('\r').EndsWith("] وهذا كلام المؤلف"), p); T(n + ": وخطها خط الفقرة", Font("وهذا كلام", 4) == "Traditional Arabic", Font("وهذا كلام", 4));
    New(A, part); app.Selection.TypeText("قال النبي ﷺ: لا يؤمن احدكم حتى يحب لاخيه"); int notes = A.Footnotes.Count; before = A.Content.Text; c = asst.Look(link.Read(false)); r = Do("accept", new JObject { ["form"] = "full" }); p = Para(); var mine = app.Selection.Paragraphs[1].Range.Footnotes;
    T(n + ": الحديث مع حاشيته", c != null && r["error"] == null && A.Footnotes.Count == notes + 1 && mine.Count == 1 && mine[1].Range.Text.Contains("البخاري"), r + p); T(n + ": الحاشية من اليمين", mine.Count == 1 && mine[1].Range.ParagraphFormat.ReadingOrder == Word.WdReadingOrder.wdReadingOrderRtl);
    A.Undo(ref one); T(n + ": التراجع يزيل الحديث وحاشيته", A.Footnotes.Count == notes && A.Content.Text == before, Para()); asst.Look(link.Read(false)); Do("accept", new JObject { ["form"] = "full" });
  }
  static string Font(string mark, int plus) { var r = app.Selection.Paragraphs[1].Range; int i = r.Text.IndexOf(mark, StringComparison.Ordinal); if (i < 0) return "لا يوجد"; var x = app.ActiveDocument.Range(r.Start + i + plus, r.Start + i + plus + 1); return x.Font.NameBi; }
  // ---------- مستندان
  static void Two() {
    Say("\nمستندان مفتوحان"); New(A, .3); app.Selection.TypeText("قال تعالى: ان مع العسر يسرا"); var s = link.Read(false); asst.Look(s); var ta = A.Content.Text; B.Activate(); Native.WordWnd = (IntPtr)B.ActiveWindow.Hwnd; var tb = B.Content.Text;
    var r = Do("accept", new JObject { ["form"] = "part" }); T("انتقل إلى مستند آخر قبل القبول: لا يُكتب شيء في أي منهما", r["error"] != null && A.Content.Text == ta && B.Content.Text == tb, r + "");
    New(B, .5); app.Selection.TypeText("قال تعالى: يا ايها الذين امنوا استعينوا بالصبر"); T("البطاقة تعمل في المستند الثاني", asst.Look(link.Read(false)) != null); r = Do("accept", new JObject { ["form"] = "full" }); T("الآية في الثاني وحده", r["error"] == null && B.Content.Text.Contains("[البقرة: ١٥٣]") && A.Content.Text == ta, B.Content.Text);
    A.Activate(); Native.WordWnd = (IntPtr)A.ActiveWindow.Hwnd; T("العودة إلى الكتاب: يقرأ موضعه", link.Read(false).Doc == A.FullName);
  }
  static void Special() {
    Say("\nحالات خاصة"); var v = (JObject)((JArray)Do("quran", new JObject { ["q"] = "ان مع العسر يسرا" }))[0]; v["form"] = "full";
    New(A, .6); app.Selection.TypeText("هذه جملة مهمة كتبتها بنفسي."); var q = app.Selection.Paragraphs[1].Range; app.Selection.SetRange(q.Start + 4, q.Start + 12); Do("open"); Do("insert", v); T("بحث عن آية ونصف كلمة محدد: لا تُمسح الجملة ولا تنقسم الكلمة", Para().StartsWith("هذه جملة مهمة") && Para().Contains("كتبتها بنفسي.") && Para().Contains("﴿"), Para());
    New(A, .62); var tb = A.Tables.Add(app.Selection.Range, 2, 2, ref no, ref no); app.Selection.SetRange(tb.Cell(1, 1).Range.Start, tb.Cell(1, 1).Range.Start); app.Selection.TypeText("قال تعالى: ان مع العسر يسرا"); var c = asst.Look(link.Read(false)); var r = Do("accept", new JObject { ["form"] = "part" }); T("داخل جدول", c != null && r["error"] == null && tb.Cell(1, 1).Range.Text.Contains("[الشرح") && tb.Rows.Count == 2, r + tb.Cell(1, 1).Range.Text);
    New(A, .64); app.Selection.TypeText("التاريخ: "); app.Selection.Fields.Add(app.Selection.Range, ref no, ref no, ref no); var was = A.Content.Text; r = Do("insert", v); T("فقرة فيها حقل: يعتذر ولا يغير شيئًا", (string)r["error"] == "field" && A.Content.Text == was, r + "");
    New(A, .66); A.TrackRevisions = true; app.Selection.TypeText("قال تعالى: ان مع العسر يسرا"); asst.Look(link.Read(false)); r = Do("accept", new JObject { ["form"] = "part" }); bool on = A.TrackRevisions; A.TrackRevisions = false; T("مع تعقب التغييرات", r["error"] == null && on && Para().Contains("[الشرح"), r + Para());
    var f = A.Footnotes[1].Range; int len = f.Text.Length; f.Select(); app.Selection.Collapse(Word.WdCollapseDirection.wdCollapseEnd); r = Do("insert", v); T("داخل حاشية", r["error"] == null && A.Footnotes[1].Range.Text.Contains("﴿") && A.Footnotes[1].Range.Text.Length > len, r + A.Footnotes[1].Range.Text);
  }
  // ---------- الكلام: ما بعد السماع، بصياغة ثابتة دون كلود
  static void Voice() {
    Say("\nالكتابة بالكلام"); asst.Mind = (x, y, z, ct) => Task.FromResult(JObject.Parse("{'do':'write','parts':[{'t':'text','s':'خرج رسول الله ﷺ إلى مكة في السنة العاشرة، قال الله تعالى:'},{'t':'quran','sura':94,'from':6,'to':6,'words':''},{'t':'text','s':'، وقال ﷺ:'},{'t':'hadith','words':'لا يؤمن أحدكم حتى يحب لأخيه','end':''},{'t':'text','s':'.\\nوهذه فقرة ثانية.'}],'check':[]}"));
    { New(A, .7); app.Selection.TypeText("تولى معاوية الخلافة."); app.Selection.TypeParagraph(); var z = link.Read(false); string h = null, b = null; long ms = Ms(() => b = link.Before(z, 3000, out h)); T("سياق ما قبل المؤشر وعنوان الفصل (" + ms + "ms): " + h, b != null && b.Contains("تولى معاوية") && b.Length > 1500 && h.StartsWith("الفصل"), h + "/" + b?.Length); }
    New(A, .7); int n = A.Footnotes.Count; var before = A.Content.Text; var r = Do("say", new JObject { ["q"] = "كلام للتجربة" }); T("نص وآية وحديث وحاشية وفقرتان", r["error"] == null && A.Footnotes.Count == n + 1 && A.Content.Text.Contains("﴾ [الشرح: ٦]، وقال ﷺ: «") && A.Content.Text.Contains("\rوهذه فقرة ثانية.\r"), r + Para());
    r = Do("sayundo"); T("«تراجع» يعيد الكتاب كما كان", (string)r["do"] == "undo" && A.Content.Text == before, r + Para()); asst.Mind = null;
  }
  // ---------- الكتاب كله: فحص وحواشٍ وقائمة وفهارس
  static void MyBook() {
    Say("\nكتابي"); A.Activate(); Native.WordWnd = (IntPtr)A.ActiveWindow.Hwnd; New(A, .75); app.Selection.TypeText("قال تعالى: ﴿إن مع العصر يسرا﴾ [الشرح: ٦]."); JToken r = null; long ms = Ms(() => r = Do("bookcheck")); var l = r["issues"] as JArray ?? new JArray(); Say("     آيات " + r["ayat"] + "، أحاديث " + r["ahadith"] + "، فقرات فيها حقول " + r["skip"]); foreach (var x in l.Take(12)) Say("     ص" + x["page"] + " " + x["kind"] + ": " + x["wrong"] + " ← " + x["right"]);
    var e = l.FirstOrDefault(x => ((string)x["wrong"]).Contains("العصر")); T("فحص الكتاب كله في " + ms / 1000.0 + " ثانية يجد الآية الخطأ", e != null && ms < 90000, r["message"] + ""); if (e != null) { int page = A.Range(app.Selection.Start, app.Selection.Start).get_Information(Word.WdInformation.wdActiveEndAdjustedPageNumber) is int g ? g : -1; T("رقم صفحتها صحيح", page == (int)e["page"], page + "/" + e["page"]); var before = A.Content.Text; r = Do("bookfix", new JObject { ["id"] = e["id"] }); T("تصحيحها في مكانها", r["error"] == null && !A.Content.Text.Contains("العصر يسرا"), r + ""); object one = 1; A.Undo(ref one); T("والتراجع يعيدها", A.Content.Text == before); }
    foreach (var s in new[] { "sharia", "apa", "ieee", "short" }) { Do("set", new JObject { ["Style"] = s }); var was = A.Content.Text; int hand = A.Footnotes.Count; ms = Ms(() => r = Do("bookrefs", new JObject { ["list"] = true })); T("المراجع بأسلوب " + s + ": " + r["done"] + " إحالة و" + r["rows"] + " في القائمة، " + ms + "ms", r["error"] == null && (int)r["rows"] > 0, r + ""); Say("     " + string.Join(" | ", ((JArray)Do("book")["refs"]).Take(3).Select(x => x["line"]))); }
    T("حواشي المؤلف كما هي", A.Footnotes.Cast<Word.Footnote>().Count(f => (f.Range.Text ?? "").StartsWith("حاشية تجريبية للفصل")) >= 1); ms = Ms(() => r = Do("bookindex")); T("الفهارس: " + r["ayat"] + " آية و" + r["ahadith"] + " حديثًا، " + ms + "ms", r["error"] == null && A.Content.Text.Contains("فهرس الآيات"), r + ""); int len = A.Content.End; Do("bookindex"); T("إعادة الفهرس لا تكرره", Math.Abs(A.Content.End - len) < 40, len + "/" + A.Content.End);
  }
  /// بحث جامعي قصير بإحالات وقائمة مراجع، وحاشية تذكر مرجعًا
  static void Paper() {
    Say("\nفحص البحث قبل إرساله"); var d = app.Documents.Add(ref no, ref no, ref no, ref no); try { d.Activate(); Native.WordWnd = (IntPtr)d.ActiveWindow.Hwnd; d.Content.Text = "الخلافة الأموية\rتصالح الحسن مع معاوية سنة إحدى وأربعين (البرزنجي، د.ت.، ج. 4، ص. 9؛ الزحيلي، ص. 10).\rوكان واليًا على الشام (الزركلي، 2002، ص 261)، وتوفي (ت 60هـ)، وذكره (ابن الأثير، 1997، ج 3، ص 5).\rقال تعالى: ﴿وأمرهم شورى بينهم﴾ وهذا أصل. وقال تعالى: ﴿إن مع العسر يسرا﴾ [الشرح: 6].\rقال رسول الله ﷺ: «لا يؤمن أحدكم حتى يحب لأخيه ما يحب لنفسه» وهذا في الأخوة. وقال النبي ﷺ: «الدين النصيحة قلنا لمن» رواه مسلم.\rالمراجع\rالبرزنجي، محمد بن طاهر. صحيح وضعيف تاريخ الطبري. دار ابن كثير، بيروت.\rالزحيلي، وهبة. الفقه الإسلامي وأدلته. دار الفكر، دمشق.\rالزركلي، خير الدين. (2002). الأعلام. دار العلم للملايين.\rالصلابي، علي محمد. الدولة الأموية. دار المعرفة، بيروت."; Style(d.Content); object note = "الصلابي، الدولة الأموية، ص 12."; d.Footnotes.Add(d.Paragraphs[2].Range.Characters[5], ref no, ref note);
      foreach (Word.Paragraph x in d.Paragraphs) if (x.Range.Text.Contains("شورى")) { int i = x.Range.Text.IndexOf('﴿'), k = x.Range.Text.IndexOf('﴾'); d.Range(x.Range.Start + i, x.Range.Start + k + 1).Font.NameBi = "Amiri Quran"; }
      JToken r = null; long ms = Ms(() => r = Do("bookcheck", new JObject { ["paper"] = true })); var l = (JArray)r["issues"]; foreach (var x in l) Say("     " + x["kind"] + ": " + x["wrong"]); T("يجد الإحالة والآية والحديث، والمذكور في الحاشية لا يُتهم (" + ms + "ms)", string.Join(",", l.Select(x => (string)x["kind"]).OrderBy(x => x)) == "nocite,noref,nosrc" && (int)r["cites"] == 4 && (int)r["refs"] == 4, r + "");
      var was = d.Content.Text; r = Do("bookfix", new JObject { ["id"] = l.First(x => (string)x["kind"] == "noref")["id"] }); var t = d.Content.Text; int at = t.IndexOf("[الشورى: ٣٨]", StringComparison.Ordinal); T("يضيف التخريج بعد الآية", r["error"] == null && t.Contains("﴿وأمرهم شورى بينهم﴾ [الشورى: ٣٨] وهذا"), r + t); foreach (Word.Paragraph x in d.Paragraphs) if (x.Range.Text.Contains("[الشورى")) { int i = x.Range.Text.IndexOf("[الشورى", StringComparison.Ordinal); var f = d.Range(x.Range.Start + i + 2, x.Range.Start + i + 3).Font.NameBi; T("بخط الفقرة لا خط المصحف", f == "Traditional Arabic", f); } object one = 1; d.Undo(ref one); T("والتراجع بخطوة", d.Content.Text == was);
    } finally { object n = false; d.Close(ref n, ref no, ref no); A.Activate(); Native.WordWnd = (IntPtr)A.ActiveWindow.Hwnd; }
  }
  /// الشاملة الحقيقية، فتحتاج هذه إلى الإنترنت
  static void Cited() {
    Say("\nتحقق من اقتباسي في الشاملة"); New(A, .72); app.Selection.TypeText("قال العلماء في تعريف العبادة: «اسم جامع لكل ما يحبه الله ويرضاه من الأقوال والأفعال الصالحة والباطنة» وهذا جامع."); var p = app.Selection.Paragraphs[1].Range; int i = p.Text.IndexOf('«'); A.Range(p.Start + i + 1, p.Start + p.Text.IndexOf('»')).Select(); JToken r = null; long ms = Ms(() => r = Do("quotecheck")); if ((string)r["error"] == "net") { Say("     الشاملة لا ترد الآن، فلم تُجرَّب"); return; }
    var l = r["items"] as JArray ?? new JArray(); T("يجد نص الكتاب ويحدد الكلمة الخطأ (" + ms + "ms)", l.Count > 0 && l[0]["bad"].Count() == 1, r + ""); if (l.Count == 0) return; var was = A.Content.Text; int n = A.Footnotes.Count; var f = Do("quoteput", new JObject { ["i"] = l[0]["i"], ["fix"] = true }); T("يجعله كما في الكتاب وحده", f["error"] == null && Para().Contains("«اسم جامع لكل ما يحبه الله ويرضاه من الأقوال والأفعال الظاهرة والباطنة» وهذا جامع"), f + Para()); T("بخط الفقرة", Font("الظاهرة", 2) == "Traditional Arabic", Font("الظاهرة", 2)); object one = 1; A.Undo(ref one); T("والتراجع بخطوة", A.Content.Text == was);
    var q = app.Selection.Paragraphs[1].Range; q = A.Range(q.Start, q.End); foreach (Word.Paragraph x in A.Paragraphs) if (x.Range.Text.Contains("الصالحة والباطنة»")) { q = x.Range; break; } A.Range(q.Start + q.Text.IndexOf('«') + 5, q.Start + q.Text.IndexOf('«') + 5).Select(); r = Do("quotecheck"); l = r["items"] as JArray ?? new JArray(); if (l.Count == 0) { Say("     الشاملة لا ترد الآن: " + r["message"]); return; } f = Do("quoteput", new JObject { ["i"] = l[0]["i"], ["fix"] = false }); T("يضع المصدر في الحاشية بعد القوس", f["error"] == null && A.Footnotes.Count == n + 1 && q.Paragraphs[1].Range.Text.Contains("والباطنة»\u0002"), f + q.Paragraphs[1].Range.Text);
  }
  /// الجولة كما يراها صاحبها، في ورقة تفتحها وتغلقها هي
  static void Guide() {
    Say("\nالجولة"); A.Activate(); Front(); var was = A.Content.Text; int docs = app.Documents.Count; var said = new List<JObject>(); int cards = 0; asst.Login = () => Task.FromResult("login"); var t = new Tour(asst, link, link, said.Add, (d, s) => { cards++; Shot("جولة-" + cards); }, () => { }) { Pace = .4 };
    Task.Run(() => t.Begin()).Wait(); T("تفتح ورقة جديدة", app.Documents.Count == docs + 1, said.LastOrDefault() + ""); for (int i = 0; i < 7; i++) { Task.Run(() => t.Next()).Wait(); Say("     " + said.Last()["title"] + ": " + said.Last()["text"]); } Shot("جولة-النهاية"); var x = app.ActiveDocument.Content.Text; T("كتبت الأمثلة كلها", cards == 2 && x.Contains("[طه: ١١٤]") && x.Contains("فهرس الآيات"), x);
    Task.Run(() => t.Next()).Wait(); T("أغلقت ورقتها وحدها، والكتاب كما كان", app.Documents.Count == docs && A.Content.Text == was, app.Documents.Count + "/" + docs); asst.Login = null; A.Activate();
  }
  // ---------- كلود الحقيقي بحساب صاحب الجهاز: تصحيح وإملاء وسؤال، مرة واحدة لكل منها
  static void Mind() {
    Say("\nمع كلود"); New(A, .8); app.Selection.TypeText("ذهب الطالب الى المكتبه ليقرا الكتاب ، ثم عاد الي بيته مسرعا"); JToken r = null; long ms = Ms(() => r = Do("proof")); var e = r["edits"] as JArray ?? new JArray(); T("تصحيح فقرة: وجد " + e.Count + " أخطاء في " + ms + "ms", r["error"] == null && r["warn"]?.HasValues != true && e.Count >= 4, r + "");
    foreach (var x in e.ToList()) Do("fix", new JObject { ["id"] = x["id"] }); T("بعد قبولها: " + Para().Trim(), Para().Contains("إلى المكتبة") && Para().Contains("الكتاب، ثم") && Para().Contains("إلى بيته"), Para());
    New(A, .82); ms = Ms(() => r = Do("say", new JObject { ["q"] = "في السنة العاشق من الهجرة خرج رسول الله الى مكة وحط آية ان مع العسر يسرا" })); T("إملاء فيه خطأ سمع (" + ms + "ms): " + Para().Trim(), (string)r["do"] == "write" && Para().Contains("العاشرة") && Para().Contains("﴿"), r + "");
    ms = Ms(() => r = Do("ask", new JObject { ["q"] = "من قال: العلم يؤتى ولا يأتي؟" })); T("سؤال من الشاملة (" + ms + "ms)", r["error"] == null, r + ""); Say("     " + r["items"]?.ToString(Newtonsoft.Json.Formatting.None));
  }
  // ---------- الواجهة نفسها: هل تظهر فوق الوورد دون أن تأخذ التركيز
  delegate bool Each(IntPtr h, IntPtr l); [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
  [DllImport("user32.dll")] static extern bool EnumWindows(Each f, IntPtr l); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h); [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r); [DllImport("user32.dll")] static extern void keybd_event(byte k, byte s, uint f, UIntPtr x);
  [DllImport("user32.dll")] static extern uint MapVirtualKey(uint k, uint t); static void Press(byte k) { byte sc = (byte)MapVirtualKey(k, 0); keybd_event(k, sc, 0, UIntPtr.Zero); Thread.Sleep(40); keybd_event(k, sc, 2, UIntPtr.Zero); }
  static Rectangle Card(uint pid) { var o = Rectangle.Empty; EnumWindows((h, _) => { Native.GetWindowThreadProcessId(h, out var p); if (p == pid && IsWindowVisible(h) && GetWindowRect(h, out var r) && r.L > -30000 && r.R - r.L > 200 && r.B - r.T > 60) o = Rectangle.FromLTRB(r.L, r.T, r.R, r.B); return true; }, IntPtr.Zero); return o; }
  static Rectangle Wait(uint pid, bool shown, int sec) { var s = Stopwatch.StartNew(); Rectangle r; do { r = Card(pid); if (r.IsEmpty != shown) break; Thread.Sleep(100); } while (s.Elapsed.TotalSeconds < sec); return r; }
  static void Shot(string n) { Thread.Sleep(500); var b = Screen.FromHandle((IntPtr)A.ActiveWindow.Hwnd).Bounds; using (var i = new Bitmap(b.Width, b.Height)) { using (var g = Graphics.FromImage(i)) g.CopyFromScreen(b.Location, Point.Empty, b.Size); i.Save(Path.Combine(outDir, n + ".png")); } }
  static bool Front() { var h = (IntPtr)A.ActiveWindow.Hwnd; for (int i = 0; i < 20 && Native.GetForegroundWindow() != h; i++) { keybd_event(0xE8, 0, 0, UIntPtr.Zero); keybd_event(0xE8, 0, 2, UIntPtr.Zero); if (i == 5) { A.ActiveWindow.WindowState = Word.WdWindowState.wdWindowStateMinimize; A.ActiveWindow.WindowState = Word.WdWindowState.wdWindowStateMaximize; } app.Activate(); A.ActiveWindow.Activate(); Native.Front(h); Thread.Sleep(150); } return Native.GetForegroundWindow() == h; }
  static void Ui(string root) {
    Say("\nالواجهة فوق الوورد"); var exe = Path.Combine(root, "Mueen.exe"); var was = Process.GetProcessesByName("Mueen").FirstOrDefault(); var p = was ?? Process.Start(new ProcessStartInfo(exe, "--quiet") { UseShellExecute = false }); uint id = (uint)p.Id; Thread.Sleep(was == null ? 9000 : 500); if (p.HasExited) { T("البرنامج يبقى يعمل", false, "خرج برمز " + p.ExitCode); return; }
    if (was == null) { var c0 = Card(id); if (!c0.IsEmpty) Shot("0-بدء-هادئ"); p.Refresh(); T("يبدأ ساكنًا بلا نافذة، وذاكرته " + p.WorkingSet64 / 1048576 + " ميجابايت", c0.IsEmpty); } else if (!Card(id).IsEmpty) { Press(0x1B); Wait(id, false, 3); } New(A, .9); bool front = Front(); Thread.Sleep(was == null ? 9000 : 0); T("الوورد في المقدمة", front); if (!front) return;
    foreach (var w in "وقال تعالى: ان مع العسر يسرا".Split(' ')) { app.Selection.TypeText(w + " "); Thread.Sleep(350); } var sw = Stopwatch.StartNew(); var c = Wait(id, true, 8); Shot("1-بطاقة-الآية"); T("بطاقة الآية تظهر بعد التوقف عن الكتابة (" + sw.ElapsedMilliseconds + "ms) " + c, !c.IsEmpty); T("التركيز يبقى في الوورد", Native.IsWord(Native.GetForegroundWindow()));
    { var win = A.ActiveWindow; object two = 4, none = 0; win.SmallScroll(ref two, ref none, ref none, ref none); Thread.Sleep(1300); var c2 = Card(id); T("التمرير: البطاقة تتبع سطرها " + c + " ← " + c2, !c2.IsEmpty && c2.Y != c.Y); Shot("1ب-بعد-التمرير"); object far = 60; win.SmallScroll(ref none, ref far, ref none, ref none); T("وتغيب إن غاب السطر", Wait(id, false, 4).IsEmpty); win.SmallScroll(ref far, ref none, ref none, ref none); T("وتعود حين يعود", !Wait(id, true, 4).IsEmpty); }
    foreach (var w in "ثم يقول المؤلف بعد ذلك".Split(' ')) { app.Selection.TypeText(w + " "); Thread.Sleep(200); } T("البطاقة تختفي حين يكمل الكتابة", Wait(id, false, 4).IsEmpty);
    { var g = Stopwatch.StartNew(); for (int i = 0; i < 40; i++) app.Selection.TypeText("كلمة "); long ms = g.ElapsedMilliseconds; T("الكتابة لا تثقل ومُعين يعمل: ٤٠ كلمة في " + ms + "ms", ms < 4000); }
    for (int i = 1; i <= 3; i++) { Front(); Thread.Sleep(60); var o = Stopwatch.StartNew(); Press(0x78); c = Wait(id, true, 5); long ms = o.ElapsedMilliseconds; Thread.Sleep(700); if (i == 1) Shot("2-نافذة-F9"); T("F9 بعد العودة إلى الوورد فورًا (" + i + "): " + ms + "ms " + c, !c.IsEmpty && ms < 1200 && !Native.IsWord(Native.GetForegroundWindow())); Press(0x78); T("وF9 ثانية يعيدها إلى الشريط ويعود التركيز إلى الوورد", Wait(id, false, 4).IsEmpty && Back()); }
    var text = A.Content.Text; Front(); Press(0x78); Wait(id, true, 5); Thread.Sleep(600); SendKeys.SendWait("255"); Thread.Sleep(300); T("ما يُكتب في مُعين لا يقع في الكتاب", A.Content.Text == text); Press(0x1B); T("وEsc يصغّرها", Wait(id, false, 4).IsEmpty);
  }
  static bool Back() { for (int i = 0; i < 20; i++) { if (Native.IsWord(Native.GetForegroundWindow())) return true; Thread.Sleep(50); } return false; }
  // ---------- نحفظ المستندين في مجلد النتيجة، ونغلق ما فتحناه نحن وحده
  static void Close() {
    if (app == null) return; object f = Path.Combine(outDir, "كتاب التجربة.docx"), no1 = false; if (A != null) { A.SaveAs2(ref f); A.ExportAsFixedFormat(Path.Combine(outDir, "كتاب التجربة.pdf"), Word.WdExportFormat.wdExportFormatPDF); T("حُفظ الكتاب: " + Pages(A) + " صفحة", true); A.Close(ref no1, ref no, ref no); }
    if (B != null) B.Close(ref no1, ref no, ref no); if (app.Documents.Count == 0) ((Word._Application)app).Quit(ref no1, ref no, ref no);
  }
}
}
