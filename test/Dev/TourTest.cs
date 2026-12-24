using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Threading.Tasks; using Newtonsoft.Json.Linq; using Mueen;
/// الجولة على الوورد الوهمي، والربط مع كلود زائف
static class TourTest {
  static int bad; static void T(string n, bool ok, string d = "") { Console.WriteLine((ok ? "  نجح  " : "**فشل** ") + n + (ok ? "" : "  <<" + d + ">>")); if (!ok) bad++; }
  public static async Task<int> Run(Assistant s, FakeWord w, bool real) {
    var said = new List<JObject>(); int cards = 0; Tour Make() => new Tour(s, w, w, said.Add, (d, x) => cards++, () => { }) { Pace = 0 }; if (!real) s.Login = () => Task.FromResult("login");
    var t = Make(); w.Set("كتاب المؤلف|"); await t.Begin(); T("تبدأ بورقة جديدة", w.Open && w.Doc.StartsWith("فضل العلم") && (string)said.Last()["go"] == "ابدأ"); await t.Next(); T("الآية", cards == 1 && w.Doc.Contains("﴾ [طه: ١١٤]") && !w.Doc.Contains("وقل رب زدني علما"), w.Doc);
    await t.Next(); T("الحديث بحاشيته", cards == 2 && w.Notes.Count == 1 && w.Notes[0].Contains("مسلم") && !w.Doc.Contains("ان الرفق"), w.Doc + string.Join("|", w.Notes));
    for (int i = 0; i < 3; i++) { await t.Next(); Console.WriteLine("     " + said.Last()["title"] + ": " + said.Last()["text"]); } T("التصحيح", (w.Doc.Contains("الأعمال، وهو") || w.Doc.Contains("الاعمال، وهو")) && w.Doc.Contains("نه."), w.Doc); { var x = Punct.Check("نص ,ثم نص ; ثم هل ? نعم ؟ قال,ثم 3,5 و(أ) ,ب", new List<int[]>()).OrderByDescending(e => e.Start).Aggregate("نص ,ثم نص ; ثم هل ? نعم ؟ قال,ثم 3,5 و(أ) ,ب", (o, e) => o.Substring(0, e.Start) + e.Right + o.Substring(e.End)); T("ترقيم بلا كلود", x == "نص، ثم نص؛ ثم هل؟ نعم؟ قال، ثم 3,5 و(أ)، ب", x); } if (!real) T("بلا كلود: تكمل وتشرح", said.Last()["text"].ToString().Contains("ربط كلود"));
    await t.Next(); T("المراجع والفهارس", w.Blocks.Count == 3 && w.Doc.Contains("فهرس الآيات") && w.Doc.Contains("المصادر والمراجع"), w.Doc); await t.Next(); T("النهاية تعرض الإغلاق", (string)said.Last()["go"] == "أغلق الورقة"); Console.WriteLine("     " + w.Doc.Replace("\r", "\n     ")); await t.Next(); T("تغلق الورقة وحدها", !w.Open && !t.On && (string)said.Last()["state"] == "off");
    t = Make(); await t.Begin(); var g = t.Next(); t.End(false); await g; T("إيقافها في أي لحظة", !t.On && (string)said.Last()["state"] == "off", said.Last() + "");
    // انتقل إلى كتابه أثناء الجولة
    var other = new Switch { In = w }; t = new Tour(s, other, w, said.Add, (d, x) => { }, () => { }) { Pace = 0 }; await t.Begin(); other.Doc = "book.docx"; var was = w.Doc; await t.Next(); T("ذهب إلى كتابه: لا تكتب فيه حرفًا", w.Doc == was && said.Last()["title"].ToString().Contains("ارجع"), w.Doc); other.Doc = "x"; await t.Next(); T("ثم تكمل حين يعود", w.Doc.Length > was.Length); t.End(true);
    return bad;
  }
  class Switch : IWord { public IWord In; public string Doc = "x"; public Snap Read(bool x) { var s = In.Read(x); s.Doc = Doc; return s; } public bool Replace(Snap s, int a, int b, string e, IList<Piece> p, string n, string l) => In.Replace(s, a, b, e, p, n, l); public bool Undo(Snap s) => In.Undo(s); public void Focus() { } }
  public static async Task<int> Link(string exe) {
    var dir = Directory.CreateTempSubdirectory().FullName; async Task<JObject> Until(Linker l, string st) { for (int i = 0; i < 100 && (string)l.State["step"] != st; i++) await Task.Delay(100); return l.State; }
    if (exe != null) { var r = new Linker(dir) { Exe = exe }; r.Start(); for (int i = 0; i < 150 && (string)r.State["url"] == ""; i++) await Task.Delay(100); T("كلود الحقيقي: رابط الدخول", ((string)r.State["url"]).StartsWith("https://claude"), r.State + ""); r.Stop(); await Task.Delay(500); T("الإلغاء", (string)r.State["step"] == ""); return bad; }
    string Fake(string body, string win) { if (OperatingSystem.IsWindows()) { var c = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".cmd"); File.WriteAllText(c, "@echo off\r\n" + win); return c; } var f = Path.Combine(dir, Guid.NewGuid().ToString("N")); File.WriteAllText(f, "#!/bin/sh\n" + body); File.SetUnixFileMode(f, UnixFileMode.UserRead | UnixFileMode.UserExecute | UnixFileMode.UserWrite); return f; }
    var a = new Linker(dir) { Exe = Fake("echo 'Open https://claude.ai/oauth?x=1'\nread c\n[ \"$c\" = abc ] && exit 0\nexit 1", "echo Open https://claude.ai/oauth?x=1\r\nset /p c=\r\nif \"%c%\"==\"abc\" exit 0\r\nexit 1") }; a.Start(); await Until(a, "login"); await Task.Delay(400); T("الرابط يظهر", (string)a.State["url"] == "https://claude.ai/oauth?x=1", a.State + ""); a.Code(" abc\n"); T("الرمز يكمل الربط", (string)(await Until(a, "done"))["step"] == "done", a.State + "");
    a = new Linker(dir) { Exe = Fake("exit 1", "exit 1") }; a.Start(); T("فشل الدخول: رسالة", (string)(await Until(a, "error"))["message"] != ""); return bad;
  }
}
