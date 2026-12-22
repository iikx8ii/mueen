using System; using System.Collections.Generic; using System.Linq; using System.Reflection; using System.Runtime.InteropServices; using System.Text; using Newtonsoft.Json.Linq; using Word = Microsoft.Office.Interop.Word; using Mueen;
/// محاكاة لواجهات الوورد الرسمية نفسها، لاختبار WordLink دون وورد
class MDoc { public StringBuilder T = new(); public int S, E; public List<string> Log = new(), Notes = new(); public Dictionary<int, string> Font = new(); public string Name = "x.docx", Before, Fail = ""; public int Story = 1; public bool Track, TrackAtWrite; }
class Mock : DispatchProxy {
  public string Kind; public MDoc D; public int S, E;
  public static T Of<T>(string k, MDoc d, int s = 0, int e = 0) where T : class { var p = Create<T, Mock>(); var m = (Mock)(object)p; m.Kind = k; m.D = d; m.S = s; m.E = e; return p; }
  Word.Range R(int s, int e) => Of<Word.Range>("range", D, s, e);
  protected override object Invoke(MethodInfo mi, object[] a) {
    var n = mi.Name; if (n == "GetHashCode") return 1; if (n == "ToString") return Kind;
    if (D.Fail == Kind + "." + n) throw new COMException("عطل"); switch (Kind + "." + n) {
      case "app.get_Documents": return Of<Word.Documents>("docs", D); case "docs.get_Count": return 1; case "app.get_Selection": return Of<Word.Selection>("sel", D); case "app.get_ActiveDocument": return Of<Word.Document>("doc", D); case "doc.get_FullName": return D.Name; case "doc.get_TrackRevisions": return D.Track; case "doc.set_TrackRevisions": D.Track = (bool)a[0]; return null; case "doc.Undo": D.T = new StringBuilder(D.Before); return true;
      case "app.get_ActiveWindow": return Of<Word.Window>("win", D); case "win.Activate": return null; case "win.GetPoint": a[0] = 100; a[1] = 200; a[2] = 1; a[3] = 20; return null;
      case "app.get_UndoRecord": return Of<Word.UndoRecord>("undo", D); case "undo.StartCustomRecord": D.Log.Add("بدء " + a[0]); D.Before = D.T.ToString(); return null; case "undo.EndCustomRecord": D.Log.Add("نهاية"); return null;
      case "sel.get_Start": return D.S; case "sel.get_End": return D.E; case "sel.get_StoryType": return (Word.WdStoryType)D.Story; case "sel.get_Range": return R(D.S, D.E); case "sel.get_Text": return D.T.ToString(D.S, D.E - D.S); case "sel.RtlRun": D.Log.Add("rtl"); return null; case "sel.SetRange": D.S = (int)a[0]; D.E = (int)a[1]; return null;
      case "sel.get_Paragraphs": return Of<Word.Paragraphs>("ps", D); case "ps.get_First": return Of<Word.Paragraph>("p", D, D.S); case "ps.get_Last": return Of<Word.Paragraph>("p", D, Math.Max(D.S, D.E - 1));
      case "p.get_Range": { var t = D.T.ToString(); int s = S == 0 ? 0 : t.LastIndexOf('\r', S - 1) + 1, e = t.IndexOf('\r', S) + 1; return R(s, e); }
      case "range.get_Start": return S; case "range.get_End": return E; case "range.SetRange": S = Math.Min((int)a[0], D.T.Length); E = Math.Min((int)a[1], D.T.Length); return null; case "range.get_Text": return S == E ? null : D.T.ToString(S, E - S); case "range.Select": D.S = S; D.E = E; return null;
      case "range.set_Text": D.TrackAtWrite |= D.Track; D.T.Remove(S, E - S).Insert(S, (string)a[0]); E = S + ((string)a[0]).Length; return null; case "range.InsertAfter": D.TrackAtWrite |= D.Track; D.T.Insert(E, (string)a[0]); E += ((string)a[0]).Length; return null;
      case "range.get_Font": return Of<Word.Font>("font", D, S, E); case "font.set_Name": case "font.set_NameBi": D.Font[S] = D.T.ToString(S, E - S); return null;
      case "doc.get_Footnotes": return Of<Word.Footnotes>("fns", D); case "fns.Add": { var m = (Mock)a[0]; D.T.Insert(m.S, '\u0002'); D.Notes.Add((string)a[2]); return Of<Word.Footnote>("fn", D); } case "fn.get_Range": return R(0, 0); case "range.get_ParagraphFormat": return Of<Word.ParagraphFormat>("pf", D); case "pf.set_ReadingOrder": return null;
    }
    throw new NotImplementedException(Kind + "." + n);
  }
}
static class WordTest {
  public static int Run(Func<IWord, Assistant> mk) {
    int bad = 0; void T(string n, bool ok, string d = "") { Console.WriteLine((ok ? "  نجح  " : "**فشل** ") + n + (ok ? "" : " <<" + d + ">>")); if (!ok) bad++; }
    var d = new MDoc(); void Set(string t) { int i = t.IndexOf('|'); d.T = new StringBuilder(t.Remove(i, 1)); d.S = d.E = i; }
    var app = Mock.Of<Word.Application>("app", d); var w = new WordLink(() => app, f => f()); var s = mk(w); s.Loading.Wait();
    Set("فقرة أولى.\rقال تعالى: ان مع العسر يسرا| وبعد.\rفقرة ثالثة.\r"); var r = w.Read(false); T("قراءة الفقرة", r.Exact && r.Para.StartsWith("قال تعالى") && r.Base == 11 && r.Caret == "قال تعالى: ان مع العسر يسرا".Length && r.X == 100, r.Para + r.Base + "/" + r.Caret);
    T("اقتراح", s.Look(r) != null); s.Do("accept", new() { ["form"] = "part" }).Wait(); var t = d.T.ToString(); T("إدراج في موضعه", t.StartsWith("فقرة أولى.\rقال تعالى: ﴿", StringComparison.Ordinal) && t.EndsWith("[الشرح: ٦] وبعد.\rفقرة ثالثة.\r", StringComparison.Ordinal), t); T("المؤشر بعد الإدراج", d.S == t.IndexOf(" وبعد"), d.S + ""); T("تراجع بخطوة واحدة", string.Join(",", d.Log) == "بدء إدراج آية,rtl,نهاية", string.Join(",", d.Log)); T("خط المصحف للآية وحدها", d.Font.Values.Any(x => x.Contains("ٱلْعُسْرِ")) && !d.Font.Values.Any(x => x.Contains("الشرح"))); Console.WriteLine("     " + t.Replace("\r", " ¶ "));
    Set("أول\rقال النبي ﷺ: لا يؤمن احدكم حتى يحب لاخيه|\r"); s.Look(w.Read(false)); s.Do("accept", new() { ["form"] = "full" }).Wait(); t = d.T.ToString(); T("حديث مع حاشية", d.Notes.Count == 1 && t.EndsWith("»\u0002\r"), t); T("المؤشر بعد رقم الحاشية", d.S == t.Length - 1, d.S + "/" + t.Length);
    Set("أول\rكتب هنا |\r"); s.Do("open", new()).Wait(); s.Do("insert", new() { ["type"] = "quran", ["ws"] = 0, ["we"] = 3, ["form"] = "full" }).Wait(); T("إدراج عند المؤشر", d.T.ToString().StartsWith("أول\rكتب هنا ﴿", StringComparison.Ordinal), d.T.ToString());
    Set("نص|\r"); T("يرفض إن اختلف النص", !w.Replace(w.Read(false), 0, 2, "غي", new[] { new Piece { T = "س" } }, null, "x") && d.T.ToString() == "نص\r");
    // ما كشفته المراجعة المستقلة
    const string P1 = "مقدمة.\rرجع الى بيته ، ثم خرج ، ثم عاد|\r"; Assistant s2 = mk(w); s2.Loading.Wait(); int harmed = 0, refused = 0;
    for (int n = 1; n <= 60; n++) { Set(P1); var seen = w.Read(false); int at = seen.Base + seen.Para.IndexOf(" ،", StringComparison.Ordinal); d.T.Insert(0, new string('س', n)); var was = d.T.ToString(); if (!w.Replace(seen, at, at + 1, " ", new[] { new Piece { T = "" } }, null, "x")) refused++; if (d.T.ToString() != was) harmed++; } T("كتب فوق الفقرة أثناء التصحيح: لا يُمس شيء (٦٠ حالة)", harmed == 0 && refused == 60, harmed + "/" + refused);
    Set(P1); var sn = w.Read(false); int ps = sn.Base + sn.Para.IndexOf(" ،", StringComparison.Ordinal); d.Name = "y.docx"; T("مستند آخر: يرفض", !w.Replace(sn, ps, ps + 1, " ", new[] { new Piece { T = "" } }, null, "x")); d.Name = "x.docx"; d.Story = 2; T("انتقل إلى حاشية: يرفض", !w.Replace(sn, ps, ps + 1, " ", new[] { new Piece { T = "" } }, null, "x")); d.Story = 1;
    T("بلا تغيير: يصحح", w.Replace(sn, ps, ps + 1, " ", new[] { new Piece { T = "" } }, null, "x") && d.T.ToString().Contains("بيته،"));
    Set("قال تعالى: ان مع العسر\u0002 يسرا|\r"); T("رقم حاشية داخل الآية: لا اقتراح", s2.Look(w.Read(false)) == null);
    foreach (var f in new[] { "sel.RtlRun", "font.set_Name", "fns.Add" }) { Set(f == "fns.Add" ? "قال النبي ﷺ: لا يؤمن احدكم حتى يحب لاخيه|\r" : "قال تعالى: ان مع العسر يسرا|\r"); var was = d.T.ToString(); s2.Look(w.Read(false)); d.Fail = f; var x = s2.Do("accept", new() { ["form"] = "full" }).Result; d.Fail = ""; T("عطل في المنتصف (" + f + "): يعود النص كما كان", d.T.ToString() == was && x["error"] != null, d.T.ToString()); }
    Set("قال تعالى: ان مع العسر يسرا|\r"); d.Track = true; d.TrackAtWrite = false; s2.Look(w.Read(false)); s2.Do("accept", new() { ["form"] = "full" }).Wait(); T("تعقب التغييرات يُوقف لحظة ثم يعود", d.Track && !d.TrackAtWrite); d.Track = false;
    void Sel(string t, string pick) { Set(t + "|"); d.S = t.IndexOf(pick, StringComparison.Ordinal); d.E = d.S + pick.Length; s2.Do("open", new()).Wait(); }
    JObject V(string q) { var v = (JObject)((JArray)s2.Do("quran", new() { ["q"] = q }).Result)[0]; v["form"] = "full"; return v; }
    Sel("هذه جملة مهمة كتبتها بنفسي.\r", "جملة مهمة كتبتها"); s2.Do("insert", V("ان مع العسر يسرا")).Wait(); t = d.T.ToString(); T("بحث عن غير المحدد: لا يُمسح ما حدده", t.StartsWith("هذه جملة مهمة كتبتها﴿", StringComparison.Ordinal) && t.EndsWith(" بنفسي.\r", StringComparison.Ordinal), t);
    Sel("ثم قال تعالى ان مع العسر يسرا وبعد.\r", "قال تعالى ان مع العسر يسرا"); s2.Do("insert", V("ان مع العسر يسرا")).Wait(); t = d.T.ToString(); T("حدد التمهيد مع الآية: يبقى التمهيد", t.StartsWith("ثم قال تعالى ﴿", StringComparison.Ordinal) && !t.Contains("ان مع") && t.EndsWith(" وبعد.\r", StringComparison.Ordinal), t);
    Set("قال النبي ﷺ \"الدين النصيحة\" وقال ﷺ: \"لا يؤمن احدكم حتى يحب لاخيه|\r"); if (s2.Look(w.Read(false)) != null) { s2.Do("accept", new() { ["form"] = "full" }).Wait(); t = d.T.ToString(); T("علامة تنصيص سابقة تبقى", t.Contains("\"الدين النصيحة\"") && t.Count(c => c == '"') == 2, t); } else T("علامة تنصيص سابقة تبقى", false, "لا اقتراح");
    T("الحكم المختصر لا يُكتب في الكتاب", !d.Notes.Any(n => n.Contains("حكم") || n.Contains("ضعيف")) );
    return bad;
  }
}
