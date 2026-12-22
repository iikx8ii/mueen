using System; using System.Collections.Generic; using System.Diagnostics; using System.IO; using System.Linq; using System.Net; using System.Text; using System.Threading.Tasks; using Newtonsoft.Json.Linq; using Mueen;
/// وورد وهمي للاختبار: مستند من فقرة واحدة أو أكثر
class FakeWord : IWord {
  public string Doc = ""; public int Caret, SelLen; public List<string> Notes = new(); 
  public void Set(string t) { int i = t.IndexOf('|'); Doc = i < 0 ? t : t.Remove(i, 1); Caret = i < 0 ? t.Length : i; SelLen = 0; }
  public Snap Read(bool wide) { int s = Caret == 0 ? 0 : Doc.LastIndexOf('\r', Caret - 1) + 1, e = Doc.IndexOf('\r', Caret); if (e < 0) e = Doc.Length; if (wide && SelLen > 0) { s = Caret; e = Caret + SelLen; } return new Snap { Para = Doc[s..e], Base = s, Caret = Caret - s, SelStart = Caret - s, Sel = Doc.Substring(Caret, SelLen), Exact = true }; }
  public bool Replace(Snap seen, int a, int b, string ex, IList<Piece> p, string note, string label) { if (seen.Base + seen.Para.Length > Doc.Length || Doc.Substring(seen.Base, seen.Para.Length) != seen.Para || Doc[a..b] != ex) return false; var t = string.Concat(p.Select(x => x.T)); Doc = Doc[..a] + t + (note == null ? "" : "¹") + Doc[b..]; if (note != null) Notes.Add(note); Caret = a + t.Length; SelLen = 0; return true; }
  public void Focus() { }
}
static class P {
  static int bad; static string Data; static void T(string n, bool ok, string d = "") { Console.WriteLine((ok ? "  نجح  " : "**فشل** ") + n + (ok ? "" : "  <<" + d + ">>")); if (!ok) bad++; }
  static async Task<int> Main(string[] a) {
    Console.OutputEncoding = Encoding.UTF8; var root = Path.GetFullPath(a[1]); Data = root + "/data/quran.json.gz"; var w = new FakeWord(); var sw = Stopwatch.StartNew(); var set = new Settings(); if (a[0] == "serve") set = Settings.Load(Path.Combine(Path.GetTempPath(), "mueen-set.json"));
    var s = new Assistant(root + "/data", root + "/prompts", Path.Combine(Path.GetTempPath(), "mueen-work"), set, w); Console.WriteLine($"القرآن {sw.ElapsedMilliseconds}ms"); await s.Loading; Console.WriteLine($"الحديث {sw.ElapsedMilliseconds}ms، الذاكرة {GC.GetTotalMemory(true) >> 20}MB");
    if (a[0] == "serve") { await Serve(root + "/ui", s, w); return 0; }
    if (a[0] == "auto") Auto(s, w); if (a[0] == "word") return WordTest.Run(x => new Assistant(root + "/data", root + "/prompts", Path.Combine(Path.GetTempPath(), "mueen-work"), new Settings(), x)); if (a[0] == "ask") foreach (var q in a.Skip(2)) { sw.Restart(); Console.WriteLine("؟ " + q + "\n" + await s.Do("ask", new JObject { ["q"] = q }) + $"\n{sw.ElapsedMilliseconds}ms"); }
    if (a[0] == "proof") { w.Set(File.ReadAllText(a[2])); var r = await s.Do("proof", new JObject()); Console.WriteLine(r); foreach (var e in r["edits"]) Console.WriteLine((string)e["id"] + " " + await s.Do("fix", new JObject { ["id"] = e["id"] })); Console.WriteLine(w.Doc); }
    return bad;
  }
  static void Auto(Assistant s, FakeWord w) {
    JObject L(string t) { w.Set(t); return s.Look(w.Read(false)); }
    void Q(string t, string refr) { var sw = Stopwatch.StartNew(); var j = L(t); T($"{t} → {refr} ({sw.ElapsedMilliseconds}ms)", refr == null ? j == null : j != null && ((string)j["ref"]).Contains(refr), j?.ToString()); }
    Q("قال تعالى: يا أيها الذين آمنوا استعينوا بالصبر", "البقرة: ١٥٣"); Q("قال تعالى إن مع العسر", "الشرح: "); Q("وقال الله تعالى: ومن يتق الله يجعل له مخرجا", "الطلاق: ٢");
    Q("كما في قوله تعالى: وما خلقت الجن والأنس الا ليعبدون", "الذاريات: ٥٦"); Q("قال تعالى: قل هو الله احد الله الصمد", "الإخلاص: ١"); Q("إن الله لا يغير ما بقوم حتى يغيروا ما بأنفسهم", "الرعد: ١١");
    Q("وفي هذا الباب مسائل كثيرة ذكرها أهل العلم في كتبهم", null); Q("ونسأل الله أن يتقبل منا إن شاء الله", null); Q("والحمد لله رب العالمين والصلاة والسلام على رسول الله", null); Q("قال تعالى في كتابه وهذا بيان", null); Q("قال رسول الله صلى الله عليه وسلم", null);
    Q("بسم الله الرحمن الرحيم الحمد لله وحده والصلاة والسلام على من لا نبي بعده", null); Q("وقد ذهب جمهور العلماء إلى أن هذا الأمر للوجوب لا للاستحباب", null); Q("أشهد أن لا إله إلا الله وحده لا شريك له وأشهد أن محمدا عبده ورسوله", null);
    Q("قال رسول الله صلى الله عليه وسلم: إنما الأعمال بالنيات وإنما لكل", "صحيح البخاري، رقم (١)"); Q("قال النبي ﷺ: لا يؤمن أحدكم حتى يحب لأخيه", "صحيح البخاري، رقم (١٣)"); Q("وفي الحديث: من حسن إسلام المرء تركه ما لا يعنيه", "الترمذي"); Q("قال عليه الصلاة والسلام: الدين النصيحة قلنا لمن", "مسلم");
    foreach (var p in new[] { "وقال تعالى", "وقوله تعالى", "فقال تعالى", "وقال سبحانه", "وقال عز وجل", "قال جل وعلا", "وقال ربنا" }) Q(p + ": ان مع العسر يسرا", "الشرح: ");
    foreach (var p in new[] { "قال ﷺ", "وقال النبي ﷺ", "عن النبي ﷺ", "عن رسول الله ﷺ أنه قال", "وعن أبي هريرة أن النبي ﷺ قال", "قال تعالى: ﴿إِنَّ مَعَ ٱلْعُسْرِ يُسْرًا﴾ [الشرح: ٦]، وقال ﷺ" }) Q(p + ": لا يؤمن أحدكم حتى يحب لأخيه", "صحيح البخاري، رقم (١٣)");
    foreach (var p in new[] { "والصلاة والسلام على رسول الله وعلى آله وصحبه أجمعين", "وهذا من هدي النبي صلى الله عليه وسلم في بيته", "سافر رسول الله ﷺ إلى المدينة مع صاحبه أبي بكر", "وقوله هذا فيه نظر عند أهل العلم", "صلى الله عليه وسلم وعلى آله وصحبه", "قال النووي رحمه الله في شرح هذا الحديث" }) Q(p, null);
    Q("كان النبي ﷺ أحسن الناس خلقا", "صحيح");
    L("قال تعالى: يا أيها الذين آمنوا استعينو بالصبر| ثم قال"); s.Do("accept", new JObject { ["form"] = "part" }).Wait(); T("إدراج الجزء مكان المكتوب", w.Doc.Normalize().StartsWith("قال تعالى: ﴿يَـٰٓأَيُّهَا".Normalize(), StringComparison.Ordinal) && w.Doc.EndsWith("[البقرة: ١٥٣] ثم قال") && !w.Doc.Contains("استعينو "), w.Doc); Console.WriteLine("     " + w.Doc);
    T("لا يقترح بعد الإدراج", L(w.Doc.Replace(" ثم قال", "|")) == null); { var z = L("قال تعالى: ﴿يَـٰٓأَيُّهَا ٱلَّذِينَ ءَامَنُوا۟ ٱسْتَعِينُوا۟ بِٱلصَّبْرِ"); T("لا يقترح نصًا صحيحًا", z == null, z?.ToString()); }
    L("قال تعالى: ﴿ ان مع العسر يسرا ﴾|"); s.Do("accept", new JObject { ["form"] = "full" }).Wait(); T("لا يتكرر القوس", w.Doc.Count(c => c == '﴿') == 1 && w.Doc.Count(c => c == '﴾') == 1, w.Doc); Console.WriteLine("     " + w.Doc);
    L("قال النبي ﷺ: لا يؤمن احدكم حتى يحب لاخيه"); s.Do("accept", new JObject { ["form"] = "full" }).Wait(); T("الحديث مع حاشية", w.Notes.Count == 1 && w.Notes[0].Contains("البخاري"), w.Doc); Console.WriteLine("     " + w.Doc + "\n     " + w.Notes.LastOrDefault());
    var j = L("قال تعالى: إن الله مع الصابرين"); if (j != null) { w.Doc = "تغير النص هنا تمامًا وصار غيره"; var r = s.Do("accept", new JObject { ["form"] = "part" }).Result; T("لا يلمس نصًا تغيّر", (string)r["error"] == "moved" && w.Doc.StartsWith("تغير")); }
    j = L("قال تعالى: ومن يتوكل على الله فهو حسبه"); s.Do("dismiss", new JObject()).Wait(); T("لا يعود بعد «لا أريد»", L("قال تعالى: ومن يتوكل على الله فهو حسبه") == null);
    { var q = "قال تعالى: ﴿إنما يخشى الله من عبادة العلماء﴾ فهذا فضل"; w.Set(q); var v = new Detector(new Quran(Data), () => null).Verses(q); T("كشف آية فيها خطأ حرف", v.Count == 1 && v[0].Fix); v = new Detector(new Quran(Data), () => null).Verses("قال تعالى: ﴿إنما يخشى الله من عباده العلماء﴾"); T("لا يتهم آية صحيحة", v.Count == 1 && !v[0].Fix); }
    foreach (var q in new[] { "الصبر الصلاة", "كتب عليكم الصيام", "نور السموات", "ايه الكرسي الله لا اله الا هو الحي", "الرحمن" }) Console.WriteLine("  بحث " + q + ": " + string.Join(" | ", s.Do("quran", new JObject { ["q"] = q }).Result.Select(x => (string)x["ref"])));
    foreach (var q in new[] { "الدنيا سجن المؤمن", "اطلبوا العلم ولو في الصين", "طلب العلم فريضة", "تبسمك في وجه اخيك" }) Console.WriteLine("  حديث " + q + ": " + string.Join(" | ", s.Do("hadith", new JObject { ["q"] = q }).Result.Take(4).Select(x => x["ref"] + " " + x["grade"] + " «" + ((string)x["text"]).Substring(0, Math.Min(60, ((string)x["text"]).Length)) + "»")));
  }
  static async Task Serve(string ui, Assistant s, FakeWord w) {
    var l = new HttpListener(); l.Prefixes.Add("http://localhost:8123/"); l.Start(); Console.WriteLine("جاهز");
    while (true) { var c = await l.GetContextAsync(); _ = Task.Run(async () => { try {
      if (c.Request.HttpMethod == "POST") { var j = JObject.Parse(await new StreamReader(c.Request.InputStream, Encoding.UTF8).ReadToEndAsync()); var op = (string)j["op"]; var a = (JObject)j["args"]; JToken r;
        if (op == "_doc") { w.Set((string)a["t"]); if (a["sel"] != null) w.SelLen = (int)a["sel"]; r = new JObject(); } else if (op == "_look") r = s.Look(w.Read(false)); else if (op == "_get") r = new JObject { ["doc"] = w.Doc, ["notes"] = new JArray(w.Notes) }; else if (op is "mic" or "resize" or "close" or "link" or "url" or "more") r = new JObject { ["ok"] = true }; else r = await s.Do(op, a);
        var b = Encoding.UTF8.GetBytes((r ?? JValue.CreateNull()).ToString(Newtonsoft.Json.Formatting.None)); c.Response.ContentType = "application/json"; c.Response.OutputStream.Write(b); }
      else { var f = ui + c.Request.Url.AbsolutePath; if (File.Exists(f)) { c.Response.ContentType = f.EndsWith("html") ? "text/html; charset=utf-8" : f.EndsWith("css") ? "text/css" : f.EndsWith("js") ? "text/javascript" : "font/woff2"; c.Response.OutputStream.Write(File.ReadAllBytes(f)); } else c.Response.StatusCode = 404; }
      } catch (Exception e) { Console.WriteLine(e); } c.Response.Close(); }); }
  }
}
