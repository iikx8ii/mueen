using System;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
namespace Mueen {
/// ورقة التجربة: مستند جديد يفتحه مُعين ويغلقه، ولا يلمس غيره
public interface ISheet { string NewDoc(string text); bool Tail(string doc, bool fresh); bool Type1(string doc, string t); bool Drop(string doc); }
/// الجولة: مُعين يكتب بنفسه في ورقة تجربة ويري صاحبه كل ميزة، خطوة بعد خطوة
public class Tour {
  const string Page = "فضل العلم والرفق\rالعلم أشرف ما يُطلب، والرفق زينة صاحبه. وفي هذه الورقة أمثلة قصيرة على ذلك.";
  readonly Assistant a; readonly IWord w; readonly ISheet sheet; readonly Action<JObject> show; readonly Action<JObject, Snap> card; readonly Action hide; public double Pace = 1; string doc; int step = -1, turn; bool busy;
  public bool On => doc != null; public static readonly string[] Names = { "", "الآية", "الحديث", "التصحيح", "السؤال", "الكتابة بالكلام", "الحواشي والفهارس", "" };
  /// show: بطاقة الشرح. card وhide: بطاقة الاقتراح نفسها التي تظهر عند الكتابة
  public Tour(Assistant a, IWord w, ISheet sheet, Action<JObject> show, Action<JObject, Snap> card, Action hide) { this.a = a; this.w = w; this.sheet = sheet; this.show = show; this.card = card; this.hide = hide; }
  void Say(string title, string text, string state = "go", string go = "التالي", string alt = null) => show(new JObject { ["step"] = step, ["of"] = 6, ["title"] = title, ["text"] = text, ["state"] = state, ["go"] = go, ["alt"] = alt });
  Task Wait(double sec) => Task.Delay((int)(sec * 1000 * Pace));
  bool Mine => w.Read(false)?.Doc == doc;
  class Away : Exception { }
  void Here() { if (doc == null) throw new OperationCanceledException(); if (!Mine) throw new Away(); }
  async Task Write(string t, bool fresh = true) { Here(); if (!sheet.Tail(doc, fresh)) throw new Away(); foreach (var k in t.Split(' ').Select((x, i) => i == 0 ? x : " " + x)) { Here(); if (!sheet.Type1(doc, k)) throw new Away(); await Wait(.13); } }
  public Task Begin() {
    if (busy) return Task.CompletedTask; step = 0; if (doc != null && Mine) { Hello(); return Task.CompletedTask; } doc = sheet.NewDoc(Page); if (doc == null) { step = -1; show(new JObject { ["state"] = "error", ["title"] = "لم أفتح ورقة التجربة", ["text"] = "افتح الوورد، ثم ابدأ الجولة من جديد.", ["go"] = "إغلاق" }); return Task.CompletedTask; } turn++; Hello(); return Task.CompletedTask;
  }
  void Hello() => Say("جولة في مُعين", "فتحت ورقة تجربة جديدة، وكتبك لا يلمسها أحد. سأكتب أمامك وأريك ما يفعله مُعين، وأنت تضغط «التالي» فقط.", "go", "ابدأ");
  public async Task Next() {
    if (busy || doc == null) return; if (step >= 7) { End(true); return; } busy = true; int my = turn; step++;
    try { await Play(my); } catch (Away) { step--; if (my == turn) Say("ارجع إلى ورقة التجربة", "الجولة تكتب في ورقة التجربة وحدها. افتحها من شريط المهام، ثم أكمل.", "go", "أكمل"); } catch (OperationCanceledException) { } finally { busy = false; hide(); }
  }
  /// الأمر يفشل بصمت؟ لا: نقول ما حدث ونكمل
  async Task<JObject> Do(string op, JObject x = null) { Here(); var r = await a.Do(op, x ?? new JObject()); if (doc == null) throw new OperationCanceledException(); return r as JObject; }
  async Task Accept(string form) {
    var s = w.Read(false); var d = s == null ? null : a.Look(s); if (d == null) { Say(Names[step], "لم تظهر البطاقة هذه المرة. ستظهر لك حين تكتب بنفسك."); return; } card(d, s); await Wait(2.6); hide(); await Do("accept", new JObject { ["form"] = form });
  }
  async Task<bool> Linked() { var r = await Do("claude"); return (string)r?["state"] == "ok"; }
  async Task Play(int my) {
    switch (step) {
      case 1: Say(Names[1], "أكتب الآية من الذاكرة، بلا تشكيل…", "wait"); await Write("وقد أمر الله نبيه بطلب الزيادة من العلم، فقال تعالى: وقل رب زدني علما"); await Wait(.6); Say(Names[1], "ظهرت بطاقة تحت السطر فيها الآية كما في المصحف. تضغط «أدخل الآية» إن أردتها، وإن لم تردها فأكمل الكتابة وتختفي.", "wait"); await Accept("part"); Say(Names[1], "دخلت الآية بنصها ورسمها، ومعها السورة والرقم."); break;
      case 2: Say(Names[2], "والآن حديث…", "wait"); await Write("وقال رسول الله ﷺ: ان الرفق لا يكون في شيء الا زانه"); await Wait(.6); Say(Names[2], "عرفه، وعرف كتابه ورقمه.", "wait"); await Accept("full"); Say(Names[2], "دخل الحديث كما في كتابه، والمصدر في الحاشية أسفل الصفحة."); break;
      case 3: {
        Say(Names[3], "أكتب جملة فيها أخطاء…", "wait"); await Write("ان طلب العلم من افضل الاعمال ,وهو طريق الى الجنه ."); Say(Names[3], "أراجع الجملة…", "wait"); var r = await Do("proof"); var e = (r?["edits"] as Newtonsoft.Json.Linq.JArray)?.Where(x => (string)x["kind"] != "aya").Select(x => (string)x["id"]).ToList(); int n = 0; if (e != null) foreach (var id in e) { if ((await Do("fix", new JObject { ["id"] = id }))["error"] == null) n++; await Wait(.35); }
        bool off = r?["error"] != null || r?["warn"] is JObject; Say(Names[3], n == 0 ? "لم أستطع المراجعة الآن. تجدها في «المزيد»، ثم «راجع»." : "صححت " + Ar.Num(n) + (off ? " من أخطاء الترقيم. تصحيح الإملاء يحتاج إلى ربط كلود من الإعدادات." : " من الأخطاء. وفي كتابك يعرض عليك كل خطأ وحده، ولا يغير شيئًا إلا بإذنك.")); break; }
      case 4: {
        if (!await Linked()) { Say(Names[4], "حين تربط كلود من الإعدادات، تكتب مثلًا: «العلم يؤتى ولا يأتي، من قالها؟» فيبحث لك في المكتبة الشاملة ويأتيك بالقول من كتابه."); break; }
        Say(Names[4], "أسأل: «العلم يؤتى ولا يأتي، من قالها؟» وأبحث في المكتبة الشاملة. يأخذ هذا نحو نصف دقيقة…", "wait"); var r = await Do("ask", new JObject { ["q"] = "سمعت مقولة: العلم يؤتى ولا يأتي، من قالها؟" }); var q = (r?["items"] as JArray)?.OfType<JObject>().FirstOrDefault(x => (string)x["type"] == "quote");
        if (q == null) { Say(Names[4], r?["error"] != null ? "لم يكتمل البحث الآن: " + (string)r["message"] : "لم أجد لها موضعًا هذه المرة، فلم أكتب شيئًا. ما لا أجده في كتاب أقول لك إني لم أجده."); break; }
        await Write("ومما جاء في توقير العلم: "); if ((await Do("insert", q))["error"] != null) throw new Away(); Say(Names[4], "وجدت القول في كتابه، فكتبته بلفظه، ومصدره في الحاشية."); break; }
      case 5: {
        if (!await Linked()) { Say(Names[5], "تفتح مُعين، وتضغط Ctrl الأيمن وتتكلم ثم ترفعه، ثم تضغط «اكتبه في الوورد»، فيُكتب كلامك بأسلوب علمي ومعه الآيات والأحاديث. هذه الميزة تحتاج إلى ربط كلود من الإعدادات."); break; }
        const string said = "اكتب لي ان طالب العلم يحتاج الى الصبر لان الله تعالى قال ان الله مع الصابرين"; Say(Names[5], "تخيّل أنك ضغطت زر الكلام وقلت: «" + said + "»…", "wait"); if (!sheet.Tail(doc, true)) throw new Away(); var r = await Do("say", new JObject { ["q"] = said }); Say(Names[5], r?["error"] != null ? "لم يكتمل هذا المثال الآن: " + (string)r["message"] : "صار كلامك جملة مكتوبة، والآية فيها بنصها. جرّبها بصوتك بعد الجولة."); break; }
      case 6: { Say(Names[6], "أكتب قائمة المراجع والفهارس…", "wait"); var r = await Do("bookrefs", new JObject { ["list"] = true }); var i = await Do("bookindex"); sheet.Tail(doc, false); Say(Names[6], r?["error"] == null && i?["error"] == null ? "في آخر الورقة الآن قائمة المصادر من حواشيك، وفهرس للآيات والأحاديث بأرقام الصفحات. تجد هذا كله في «المزيد»، ثم «وثّق»." : "تجد قائمة المصادر والفهارس في «المزيد»، ثم «وثّق»."); break; }
      case 7: Say("انتهت الجولة", "الورقة كلها للتجربة، وأغلقها لك دون حفظ. ويمكنك إعادة الجولة متى شئت من الإعدادات.", "go", "أغلق الورقة", "أبقها مفتوحة"); break;
    }
    if (my != turn) hide();
  }
  /// يوقف الجولة في أي لحظة. close: يغلق ورقة التجربة دون حفظ
  public void End(bool close) { var d = doc; doc = null; turn++; step = -1; hide(); a.Do("cancel", new JObject()); if (close && d != null) sheet.Drop(d); show(new JObject { ["state"] = "off" }); }
}
}
