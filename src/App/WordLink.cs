using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Word = Microsoft.Office.Interop.Word;
namespace Mueen {
/// القراءة من الوورد والكتابة فيه. تعمل كلها على خيط واحد عبر run
public class WordLink : IWord {
  readonly Func<Word.Application> get; readonly Func<Func<object>, object> run; public Action OnFocus;
  public WordLink(Func<Word.Application> get, Func<Func<object>, object> run) { this.get = get; this.run = run; }
  T On<T>(Func<Word.Application, T> f, T none) => (T)run(() => {
    try { var a = get(); return a == null || a.Documents.Count == 0 ? none : f(a); }
    catch (COMException) { return none; } catch (InvalidComObjectException) { return none; } catch (InvalidCastException) { return none; } });
  /// بصمة سريعة للمؤشر، لنعرف إن تغيّر شيء دون قراءة النص
  public string Pulse() => On(a => { var s = a.Selection; return s.Start + ":" + s.End + ":" + (int)s.StoryType; }, null);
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
      int extra = 0; at = stop; for (int i = pieces.Count - 1; i >= 0; at -= pieces[i--].T.Length) { // من الآخر إلى الأول حتى لا تتحرك المواضع
        var note = pieces[i].Note ?? (i == pieces.Count - 1 ? footnote : null); if (note == null) continue;
        r.SetRange(at, at); object miss = Type.Missing, ft = note; var f = doc.Footnotes.Add(r, ref miss, ref ft); f.Range.ParagraphFormat.ReadingOrder = Word.WdReadingOrder.wdReadingOrderRtl; extra++; }
      int c = caret > end ? caret + stop - end + extra : stop + extra; a.Selection.SetRange(c, c); return ok = true;
    } finally { undo.EndCustomRecord(); if (wrote && !ok) { object one = 1; doc.Undo(ref one); } if (track) doc.TrackRevisions = true; } // إما أن يكتمل الإدراج كله أو يعود النص كما كان
  }, false);
  public bool Undo(Snap after) => On(a => { var n = Read(a, false); if (n.Doc != after.Doc || n.Story != after.Story || n.Base != after.Base || n.Para != after.Para) return false; object one = 1; return a.ActiveDocument.Undo(ref one); }, false);
  public void Focus() { On(a => { a.ActiveWindow.Activate(); return true; }, false); OnFocus?.Invoke(); }
}
}
