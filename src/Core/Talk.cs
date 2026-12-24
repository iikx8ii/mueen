using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
namespace Mueen {
public class MicError : Exception { public MicError(string m) : base(m) { } }
public interface IMic { /** يبدأ التسجيل ١٦ كيلوهرتز. يرمي MicError */ void Start(Action<float[]> feed); void Stop(); }
/// زر الكلام: ضغطة تبدأ وضغطة تنهي، ثم يُكتب ما قيل. كل ما تراه بطاقة الكلام يخرج من هنا
public class Talker {
  enum St { Off, Listen, Think } volatile St st; readonly Ear ear; readonly EarModel model; readonly IMic mic; readonly Func<string, JObject, Task<JToken>> brain; bool panel, heardAny, sound; string said = "", last = ""; int turn; Timer limit; CancellationTokenSource down;
  public Action<bool, string, JToken> Send; /** (إلى نافذة السؤال؟، الحدث، البيانات) */ public Action<JObject> Open; /** يفتح نافذة مُعين */ public Action Idle;
  public Talker(Ear ear, EarModel model, IMic mic, Func<string, JObject, Task<JToken>> brain) { this.ear = ear; this.model = model; this.mic = mic; this.brain = brain; ear.Heard = t => { heardAny = true; if (st == St.Listen) Send(panel, "heard", t); }; }
  public bool Active => st != St.Off || model.Busy;
  void Show(string state, JObject d = null) { d = d ?? new JObject(); d["state"] = state; Send(false, "voice", d); }
  public Task Key() => st == St.Listen ? (panel ? Task.CompletedTask : Finish()) : st == St.Think ? Task.CompletedTask : Begin(false);
  JObject Need() => new JObject { ["busy"] = model.Busy, ["p"] = model.Percent, ["message"] = model.Error, ["mb"] = model.Megabytes };
  Task Begin(bool toPanel) {
    panel = toPanel; if (!model.Ready) { Show("need", Need()); return Task.CompletedTask; }
    int my = ++turn; heardAny = sound = false; DateTime last = DateTime.MinValue; float peak = 0; ear.Start(); st = St.Listen; if (!toPanel) Show("listen");
    try { mic.Start(x => { if (my != turn) return; ear.Feed(x); foreach (var v in x) peak = Math.Max(peak, Math.Abs(v)); if (peak > .0005f) sound = true; if ((DateTime.UtcNow - last).TotalMilliseconds > 80) { last = DateTime.UtcNow; Send(panel, "level", Math.Round(Math.Min(1, Math.Sqrt(peak) * 1.3), 2)); peak = 0; } }); }
    catch (MicError e) { ear.Cancel(); st = St.Off; if (toPanel) throw; Show("error", new JObject { ["message"] = e.Message }); return Task.CompletedTask; }
    int sec = 0; limit?.Dispose(); limit = new Timer(_ => { if (my != turn || st != St.Listen) return; sec += 5; if (sec >= 600 || sec == 60 && !heardAny) { if (panel) Send(true, "micend", null); else Finish().ContinueWith(t => { }); } }, null, 5000, 5000); return Task.CompletedTask;
  }
  async Task<string> Hush() { limit?.Dispose(); mic.Stop(); return await ear.Stop(); }
  static string Deaf(bool sound) => sound ? "لم أسمع كلامًا. قرّب المايك وأعد المحاولة." : "المايك لا يرسل صوتًا. تأكد أنه غير مكتوم، وأن ويندوز يسمح للبرامج باستعماله.";
  async Task Finish() {
    if (st != St.Listen) return; int my = turn; st = St.Think; Show("think"); string t; try { t = await Hush(); } catch (Exception e) when (!(e is OutOfMemoryException)) { st = St.Off; Show("error", new JObject { ["message"] = "تعطلت السماعة. أعد المحاولة." }); return; }
    if (my != turn) return; if (t == "") { st = St.Off; Show("error", new JObject { ["message"] = Deaf(sound) }); return; } said = t; Send(false, "heard", t); await Think(my);
  }
  async Task Think(int my) { st = St.Think; var r = await brain("say", new JObject { ["q"] = said, ["q2"] = ear.Second }); if (my != turn) return; st = St.Off; Result(r); }
  void Result(JToken r) {
    Idle?.Invoke(); var j = (JObject)r; if (j["error"] != null) { if ((string)j["error"] == "cancel") { Show("off"); return; } Show("error", new JObject { ["code"] = j["error"], ["message"] = j["message"], ["keep"] = j["keep"], ["said"] = said }); return; }
    switch ((string)j["do"]) { case "ask": Show("off"); Open(new JObject { ["tab"] = "ask", ["q"] = j["q"], ["go"] = true }); break; case "proof": Show("off"); Open(new JObject { ["tab"] = "proof" }); break; case "undo": Show("undone"); break; default: Show("done", j); break; }
  }
  /// أزرار البطاقة ونافذة السؤال. null: ليس أمرًا للكلام
  public async Task<JToken> Do(string op, JObject a) {
    var ok = new JObject { ["ok"] = true }; switch (op) {
      case "talk": await Key(); return ok;
      case "talkoff": { turn++; bool was = st == St.Think; st = St.Off; limit?.Dispose(); mic.Stop(); ear.Cancel(); down?.Cancel(); if (was) await brain("cancel", new JObject()); Show("off"); return ok; }
      case "talkget": { down = new CancellationTokenSource(); var g = model.Get(down.Token); while (!g.IsCompleted) { Show("need", Need()); await Task.WhenAny(g, Task.Delay(500)); } if (!down.IsCancellationRequested) if (model.Ready) Show("ready"); else Show("need", Need()); return ok; }
      // نص جاهز، كتبه بيده أو كتبه كلود من كلامه: يُصاغ ويوضع في الوورد
      case "talksay": { var q = ((string)a["q"] ?? "").Trim(); if (q == "") return new JObject { ["error"] = "empty", ["message"] = "اكتب أو تكلّم أولًا." }; if (st != St.Off) return new JObject { ["error"] = "busy", ["message"] = "ما زلت أكتب ما قبله. انتظر لحظة." }; int my = ++turn; panel = false; if (q != last) ear.Second = ""; said = q; Show("think"); Send(false, "heard", said); await Think(my); return ok; }
      case "compose": return await brain(op, new JObject { ["q"] = a["q"], ["q2"] = (string)a["q"] == last ? ear.Second : "" });
      case "voicestate": { var w = Need(); w["ready"] = model.Ready; return w; }
      case "voiceget": { var _ = model.Get(CancellationToken.None); return ok; } // في الخلفية: يكمل ولو أُغلقت النافذة
      case "talkagain": { int my = ++turn; Show("think"); Send(false, "heard", said); await Think(my); return ok; }
      case "talkhere": case "talkraw": case "talkundo": Result(await brain(op == "talkhere" ? "sayagain" : op == "talkraw" ? "sayraw" : "sayundo", a)); return ok;
      case "talkfind": Show("off"); Open(new JObject { ["tab"] = "ask", ["q"] = a["q"], ["go"] = true }); return ok;
      case "mic": if (st != St.Off) return new JObject { ["error"] = "mic", ["message"] = "المايك مشغول الآن." }; if (!model.Ready) { var w = Need(); w["error"] = "need"; return w; } try { await Begin(true); return ok; } catch (MicError e) { return new JObject { ["error"] = "mic", ["message"] = e.Message }; }
      case "micstop": { if (st != St.Listen || !panel) return new JObject { ["text"] = "" }; st = St.Think; try { var t = last = await Hush(); return t == "" && !(bool)(a["quiet"] ?? false) ? new JObject { ["error"] = "mic", ["message"] = Deaf(sound) } : new JObject { ["text"] = t }; } finally { st = St.Off; Idle?.Invoke(); } }
      default: return null;
    }
  }
}
}
