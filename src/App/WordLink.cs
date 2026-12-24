using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Word = Microsoft.Office.Interop.Word;
namespace Mueen {
/// القراءة من الوورد والكتابة فيه. تعمل كلها على خيط واحد عبر run
public class WordLink : IWord, IBook, ISheet, IContext {
  readonly Func<Word.Application> get; readonly Func<Func<object>, object> run; public Action OnFocus;
  public WordLink(Func<Word.Application> get, Func<Func<object>, object> run) { this.get = get; this.run = run; }
  T On<T>(Func<Word.Application, T> f, T none) => (T)run(() => {
    try { var a = get(); return a == null || a.Documents.Count == 0 ? none : f(a); }
    catch (COMException) { return none; } catch (InvalidComObjectException) { return none; } catch (InvalidCastException) { return none; } });
  /// بصمة سريعة للمؤشر، لنعرف إن تغيّر شيء دون قراءة النص
  public string Pulse() => On(a => { var s = a.Selection; return s.Start + ":" + s.End + ":" + (int)s.StoryType; }, null);
  /// موضع سطر المؤشر على الشاشة الآن، أو null إن خرج منها بالتمرير
  public int[] Spot() => On(a => { try { a.ActiveWindow.GetPoint(out int x, out int y, out int w, out int h, a.Selection.Range); return new[] { x, y, h }; } catch (COMException) { return null; } }, null);
  public Snap Read(bool wide) => On(a => Read(a, wide), null);
  static Snap Read(Word.Application a, bool wide) {
    var sel = a.Selection; int ss = sel.Start, se = sel.End; var r = sel.Range;
    if (!(wide && se > ss)) r.SetRange(sel.Paragraphs.First.Range.Start, sel.Paragraphs.Last.Range.End);
    int b = r.Start; var t = r.Text ?? ""; bool ex = Same(ref t, r.End - b);
    var s = new Snap { Para = t, Base = b, Exact = ex, Caret = (se > ss ? ss : se) - b, SelStart = ss - b, Story = (int)sel.StoryType, Note = sel.StoryType != Word.WdStoryType.wdMainTextStory, Doc = a.ActiveDocument.FullName };
    if (se > ss) s.Sel = sel.Text ?? "";
    try { a.ActiveWindow.GetPoint(out int x, out int y, out int w, out int h, sel.Range); s.X = x; s.Y = y; s.H = h; } catch (COMException) { }
    return s;
  }
  public string Before(Snap s, int max, out string title) {
    string head = ""; var text = On(a => { var d = Open(a, s.Doc); if (d == null) return null; int at = s.Base + s.Caret; var r = d.Range(Math.Max(0, at - max), at); var t = r.Text ?? ""; if (r.Start > 0) { int cut = t.IndexOfAny(new[] { ' ', '\r' }); if (cut >= 0) t = t.Substring(cut + 1); }
      try { object what = Word.WdGoToItem.wdGoToHeading, which = Word.WdGoToDirection.wdGoToPrevious, one = 1, no = Type.Missing; var h = d.Range(at, at).GoTo(ref what, ref which, ref one, ref no); var p = h.Paragraphs[1]; if (h.Start < at && (int)p.OutlineLevel != 10) head = p.Range.Text ?? ""; } catch (COMException) { }
      return new string(t.Where(c => c >= ' ' || c == '\r').ToArray()).Replace('\r', '\n'); }, null); title = head.Trim(); return text;
  }
  static bool Same(ref string t, int len) { if (t.EndsWith("\r\a", StringComparison.Ordinal)) t = t.Substring(0, t.Length - 1); return t.Length == len; }
  public bool Replace(Snap seen, int start, int end, string expect, IList<Piece> pieces, string footnote, string label) => On(a => {
    var sel = a.Selection; var doc = a.ActiveDocument; if (doc.FullName != seen.Doc || (int)sel.StoryType != seen.Story) return false;
    int caret = sel.End; var r = sel.Range; r.SetRange(seen.Base, seen.Base + seen.Para.Length); var para = r.Text ?? ""; Same(ref para, seen.Para.Length); if (para != seen.Para) return false; // تغيّرت الفقرة: المواضع لم تعد صحيحة
    r.SetRange(start, end); var now = start == end ? "" : r.Text ?? "";
    if (r.Start != start || r.End != end || now != expect) return false; // تغيّر النص: لا نلمس شيئًا
    var undo = a.UndoRecord; bool track = doc.TrackRevisions, wrote = false, ok = false; if (track) doc.TrackRevisions = false; // مع تعقب التغييرات يبقى المحذوف في النص فتختل المواضع
    undo.StartCustomRecord(label);
    try {
      var text = string.Concat(pieces.Select(p => p.T)); if (start == end) r.InsertAfter(text); else r.Text = text; wrote = true; int stop = start + text.Length, at = start;
      if (text.Length > 0) { r.SetRange(start, stop); r.Select(); a.Selection.RtlRun(); }
      foreach (var p in pieces) { if (p.Aya) { r.SetRange(at, at + p.T.Length); r.Font.Name = "Amiri Quran"; r.Font.NameBi = "Amiri Quran"; } at += p.T.Length; }
      if (start == end && start > 0 && !pieces.Any(p => p.Aya)) Plain(doc, r, start, stop);
      int extra = 0; at = stop; for (int i = pieces.Count - 1; i >= 0; at -= pieces[i--].T.Length) { // من الآخر إلى الأول حتى لا تتحرك المواضع
        var note = pieces[i].Note ?? (i == pieces.Count - 1 ? footnote : null); if (note != null) { r.SetRange(at, at); Foot(doc, r, note); extra++; }
        if (pieces[i].Cite != null) { if (note != null) r.SetRange(at, at + 1); else r.SetRange(at - pieces[i].T.Length, at); Tag(doc, r, pieces[i].Cite); } }
      int c = caret > end ? caret + stop - end + extra : stop + extra; a.Selection.SetRange(c, c); return ok = true;
    } finally { undo.EndCustomRecord(); if (wrote && !ok) { object one = 1; doc.Undo(ref one); } if (track) doc.TrackRevisions = true; } // إما أن يكتمل الإدراج كله أو يعود النص كما كان
  }, false);
  public bool Undo(Snap after) => On(a => { var n = Read(a, false); if (n.Doc != after.Doc || n.Story != after.Story || n.Base != after.Base || n.Para != after.Para) return false; object one = 1; return a.ActiveDocument.Undo(ref one); }, false);
  /// ما يُكتب بعد آية مباشرة يرث خط المصحف: نعيده إلى خط الفقرة
  static void Plain(Word.Document doc, Word.Range r, int a, int b) { const string M = "Amiri Quran"; r.SetRange(a, b); if (r.Font.NameBi != M) return; var p = r.Paragraphs.First.Range; var f = doc.Range(p.Start, p.Start + 1).Font; if (f.NameBi == M) { object st = r.ParagraphFormat.get_Style(); if (!(st is Word.Style y)) return; f = y.Font; } string bi = f.NameBi, la = f.Name; r.Font.NameBi = bi; r.Font.Name = la; }
  static void Foot(Word.Document doc, Word.Range r, string text) { object miss = Type.Missing, ft = text; var f = doc.Footnotes.Add(r, ref miss, ref ft); f.Range.ParagraphFormat.ReadingOrder = Word.WdReadingOrder.wdReadingOrderRtl; }
  // ---------- الكتاب كله
  const string Pre = "_mueen_", Blk = "_mueenList"; // علامة تبدأ بشرطة لا تظهر للكاتب
  static void Tag(Word.Document doc, Word.Range r, string id) { object o = r; doc.Bookmarks.Add(Pre + id, ref o); }
  static Word.Document Open(Word.Application a, string doc) { var d = a.ActiveDocument; return d.FullName == doc ? d : null; }
  static List<Tuple<string, Word.Range>> Tags(Word.Document d, string pre) { var b = d.Bookmarks; bool was = b.ShowHidden; b.ShowHidden = true; try { return b.Cast<Word.Bookmark>().Where(x => x.Name.StartsWith(pre, StringComparison.Ordinal)).Select(x => Tuple.Create(x.Name.Substring(pre.Length), x.Range)).ToList(); } finally { b.ShowHidden = was; } }
  /// كل تعديل واسع خطوة واحدة: يكتمل أو يعود الكتاب كما كان
  static bool Step(Word.Application a, Word.Document d, string label, Action f) {
    var undo = a.UndoRecord; bool track = d.TrackRevisions, ok = false; if (track) d.TrackRevisions = false; a.ScreenUpdating = false; undo.StartCustomRecord(label);
    try { f(); return ok = true; } finally { undo.EndCustomRecord(); if (!ok) { object one = 1; d.Undo(ref one); } if (track) d.TrackRevisions = true; a.ScreenUpdating = true; }
  }
  public List<Para> Whole(out string doc) {
    string name = null; var r = On(a => { var d = a.ActiveDocument; name = d.FullName; var skip = Tags(d, Blk).Select(x => new[] { x.Item2.Start, x.Item2.End }).ToList(); var l = new List<Para>(); var c = d.Content; Scan(c, c.Start, c.End, l); return l.Where(p => !skip.Any(s => p.Base >= s[0] && p.Base < s[1])).ToList(); }, null); doc = name; return r;
  }
  /// الحقول تُخل بتطابق المواضع. نقسم الكتاب حتى نعزل الفقرات التي فيها حقول وحدها
  static void Scan(Word.Range r, int a, int b, List<Para> l) {
    r.SetRange(a, b); var t = r.Text ?? ""; if (t.Length == b - a) { int s = 0; while (s < t.Length) { int e = t.IndexOf('\r', s); e = e < 0 ? t.Length : e + 1; var last = l.Count > 0 ? l[l.Count - 1] : null; if (last != null && last.Exact && last.Base + last.Text.Length == a + s && !last.Text.EndsWith("\r", StringComparison.Ordinal)) last.Text += t.Substring(s, e - s); else l.Add(new Para { Base = a + s, Text = t.Substring(s, e - s) }); s = e; } return; }
    if (b - a > 1500) { r.SetRange((a + b) / 2, (a + b) / 2); int m = r.Paragraphs.First.Range.Start; if (m > a && m < b) { Scan(r, a, m, l); Scan(r, m, b, l); return; } }
    r.SetRange(a, b); foreach (Word.Paragraph p in r.Paragraphs) { var q = p.Range; var x = q.Text ?? ""; bool ex = Same(ref x, q.End - q.Start); l.Add(new Para { Base = q.Start, Text = x, Exact = ex }); }
  }
  public List<Mark> Marks(string doc) => On(a => { var d = Open(a, doc); if (d == null) return new List<Mark>(); return Tags(d, Pre).Select(x => { bool n = x.Item2.Footnotes.Count == 1; return new Mark { Id = x.Item1, At = x.Item2.Start, Note = n, Text = n ? x.Item2.Footnotes[1].Range.Text : x.Item2.Text }; }).OrderBy(x => x.At).ToList(); }, new List<Mark>());
  public int Notes(string doc) => On(a => Open(a, doc)?.Footnotes.Count ?? 0, 0);
  public string NoteText(string doc) => On(a => { var d = Open(a, doc); return d == null || d.Footnotes.Count == 0 ? "" : d.StoryRanges[Word.WdStoryType.wdFootnotesStory].Text ?? ""; }, "");
  /// نص الذاكرة قد يطول، والوورد يحد طول المتغير، فنقسمه
  public string Var(string doc, string set) => On(a => {
    var d = Open(a, doc); if (d == null) return null; var all = d.Variables.Cast<Word.Variable>().Where(v => v.Name.StartsWith("mueen", StringComparison.Ordinal)).ToDictionary(v => v.Name, v => v); if (set == null) { var s = ""; for (int i = 0; all.TryGetValue("mueen" + i, out var v); i++) s += v.Value; return s.TrimEnd('\u200b'); }
    int n = 0; for (int i = 0; i < set.Length; i += 30000, n++) { object part = set.Substring(i, Math.Min(30000, set.Length - i)); if (all.TryGetValue("mueen" + n, out var v)) v.Value = (string)part; else d.Variables.Add("mueen" + n, ref part); }
    for (; all.TryGetValue("mueen" + n, out var v); n++) v.Delete(); return set; }, null);
  public int Rewrite(string doc, IList<Swap> swaps, string label) => On(a => {
    var d = Open(a, doc); if (d == null) return -1; int done = 0; var at = Tags(d, Pre).ToDictionary(x => x.Item1, x => x.Item2); bool ok = Step(a, d, label, () => {
      foreach (var s in swaps.Where(s => at.ContainsKey(s.Id)).OrderByDescending(s => at[s.Id].Start)) { var r = at[s.Id]; bool was = r.Footnotes.Count == 1; var now = was ? r.Footnotes[1].Range.Text : r.Text; if ((now ?? "").Trim() != (s.Old ?? "").Trim()) continue; int p = r.Start;
        if (was && s.Note) r.Footnotes[1].Range.Text = s.New;
        else if (was) { r.Footnotes[1].Delete(); r.SetRange(p, p); r.InsertAfter(" " + s.New); r.SetRange(p + 1, p + 1 + s.New.Length); Tag(d, r, s.Id); }
        else if (!s.Note) { r.Text = s.New; r.SetRange(p, p + s.New.Length); Tag(d, r, s.Id); }
        else { var b = r.Duplicate; b.SetRange(Math.Max(0, p - 1), p); if (p > 0 && b.Text == " ") p--; r.SetRange(p, r.End); r.Text = ""; r.SetRange(p, p); Foot(d, r, s.New); r.SetRange(p, p + 1); Tag(d, r, s.Id); }
        done++; } }); return ok ? done : -1; }, -1);
  public bool Block(string doc, string key, string title, IList<string[]> rows, bool table, string label) => On(a => {
    var d = Open(a, doc); return d != null && Step(a, d, label, () => {
      var old = Tags(d, Blk).FirstOrDefault(x => x.Item1 == key)?.Item2; int p; var r = d.Content;
      if (old != null) { p = old.Start; while (old.Tables.Count > 0) old.Tables[1].Delete(); old.SetRange(p, old.End); if (old.End > old.Start) old.Delete(); r.SetRange(p, p + 1); if (r.Text != "\r") { r.SetRange(p, p); r.InsertBefore("\r"); } r.SetRange(p, p); } // يُعاد بناؤه في مكانه
      else { r.InsertParagraphAfter(); r.SetRange(d.Content.End - 1, d.Content.End - 1); object br = Word.WdBreakType.wdPageBreak; r.InsertBreak(ref br); p = d.Content.End - 1; r.SetRange(p, p); r.InsertParagraphAfter(); r.SetRange(p, p); }
      var body = string.Join("\r", rows.Select(x => string.Join("\t", x.Select(c => c.Replace('\t', ' ').Replace('\r', ' '))))); r.InsertAfter(title + "\r" + body); int e = p + title.Length + 1 + body.Length; r.SetRange(p, e); object normal = Word.WdBuiltinStyle.wdStyleNormal, head = Word.WdBuiltinStyle.wdStyleHeading1; r.set_Style(ref normal); r.ParagraphFormat.ReadingOrder = Word.WdReadingOrder.wdReadingOrderRtl; r.ParagraphFormat.Alignment = Word.WdParagraphAlignment.wdAlignParagraphRight;
      var h = d.Range(p, p + title.Length); h.set_Style(ref head); h.ParagraphFormat.ReadingOrder = Word.WdReadingOrder.wdReadingOrderRtl; h.ParagraphFormat.Alignment = Word.WdParagraphAlignment.wdAlignParagraphCenter; int end = e;
      if (table) { r.SetRange(p + title.Length + 1, e); object tab = "\t"; var t = r.ConvertToTable(ref tab); t.TableDirection = Word.WdTableDirection.wdTableDirectionRtl; t.Borders.Enable = 1; t.Rows[1].HeadingFormat = -1; t.Rows[1].Range.Font.BoldBi = 1; t.Rows.AllowBreakAcrossPages = 0; end = t.Range.End; }
      object all = d.Range(p, end); d.Bookmarks.Add(Blk + key, ref all); }); }, false);
  public int[] Pages(string doc, int[] at) => On(a => { var d = Open(a, doc); if (d == null) return null; var r = d.Content; return at.Select(p => { r.SetRange(p, p); object n = r.get_Information(Word.WdInformation.wdActiveEndAdjustedPageNumber); return Convert.ToInt32(n); }).ToArray(); }, null);
  public bool Go(string doc, int s, int e) => On(a => { var d = Open(a, doc); if (d == null) return false; var r = d.Content; r.SetRange(s, e); r.Select(); object o = r, top = true; a.ActiveWindow.ScrollIntoView(o, ref top); return true; }, false);
  /// F9 في الوورد يحدّث الفهارس والحقول. إن كان المؤشر فيها فالزر للوورد لا لنا
  public bool OwnsF9() => On(a => { var s = a.Selection; if (s.Fields.Count > 0) return true; int p = s.Start; bool In(Word.Range r) => p >= r.Start && p <= r.End; return a.ActiveDocument.TablesOfContents.Cast<Word.TableOfContents>().Any(x => In(x.Range)) || a.ActiveDocument.Indexes.Cast<Word.Index>().Any(x => In(x.Range)); }, false);
  // ---------- ورقة الجولة
  /// مستند جديد للتجربة. الكتب المفتوحة لا تُمس
  public string NewDoc(string text) => (string)run(() => {
    try { var a = get() ?? new Word.Application(); a.Visible = true; object no = Type.Missing; var d = a.Documents.Add(ref no, ref no, ref no, ref no); d.Content.Text = text; var r = d.Content; r.ParagraphFormat.ReadingOrder = Word.WdReadingOrder.wdReadingOrderRtl; r.ParagraphFormat.Alignment = Word.WdParagraphAlignment.wdAlignParagraphRight; r.Font.SizeBi = 18; r.ParagraphFormat.SpaceAfter = 10; d.Activate(); a.Activate(); return d.FullName; } catch (COMException) { return null; } catch (InvalidCastException) { return null; } });
  /// فقرة جديدة في آخر ورقة الجولة، والمؤشر فيها
  public bool Tail(string doc, bool fresh) => On(a => { var d = Open(a, doc); if (d == null) return false; if (fresh) d.Content.InsertParagraphAfter(); a.Selection.SetRange(d.Content.End - 1, d.Content.End - 1); return true; }, false);
  public bool Type1(string doc, string t) => On(a => { if (Open(a, doc) == null) return false; a.Selection.TypeText(t); return true; }, false);
  /// يغلق ورقة الجولة وحدها، وفقط إن لم يحفظها صاحبها
  public bool Drop(string doc) => On(a => { foreach (Word.Document d in a.Documents) if (d.FullName == doc && d.Path == "") { object no = Word.WdSaveOptions.wdDoNotSaveChanges, m = Type.Missing; d.Close(ref no, ref m, ref m); return true; } return false; }, false);
  public void Focus() { On(a => { a.ActiveWindow.Activate(); return true; }, false); OnFocus?.Invoke(); }
}
}
