using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
namespace Mueen {
/// المكتبة الشاملة مباشرة، دون كلود: قراءة الصفحات والبحث وبطاقات الكتب
public class Shamela {
  readonly Settings set; static readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(40) }; int seq;
  public Shamela(Settings set) { this.set = set; try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch (NotSupportedException) { } }
  static ClaudeError Net() => new ClaudeError("net", "لم أصل إلى المكتبة الشاملة. تأكد من الإنترنت ثم أعد المحاولة.");
  public async Task<JObject> Call(string tool, JObject args, CancellationToken ct) {
    var body = new JObject { ["jsonrpc"] = "2.0", ["id"] = ++seq, ["method"] = "tools/call", ["params"] = new JObject { ["name"] = tool, ["arguments"] = args } }.ToString(Newtonsoft.Json.Formatting.None);
    for (int go = 0; ; go++) {
      string t; try {
        using (var q = new HttpRequestMessage(HttpMethod.Post, set.ShamelaUrl) { Content = new StringContent(body, Encoding.UTF8, "application/json") }) { q.Headers.TryAddWithoutValidation("Accept", "application/json, text/event-stream"); q.Headers.TryAddWithoutValidation("MCP-Protocol-Version", "2025-06-18"); q.Headers.TryAddWithoutValidation("User-Agent", "mcp-client/1.0");
          using (var r = await http.SendAsync(q, ct)) { if ((int)r.StatusCode == 429 && go < 4) { await Task.Delay(Math.Min(20000, (int)(r.Headers.RetryAfter?.Delta?.TotalMilliseconds ?? 3000)), ct); continue; } if (!r.IsSuccessStatusCode) throw Net(); t = await r.Content.ReadAsStringAsync(); } }
      } catch (HttpRequestException) { throw Net(); } catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw Net(); }
      if (!t.StartsWith("{")) t = t.Split('\n').Where(l => l.StartsWith("data:")).Select(l => l.Substring(5)).LastOrDefault() ?? "{}";
      try { return JObject.Parse(t)["result"]?["structuredContent"] as JObject ?? new JObject(); } catch (Newtonsoft.Json.JsonException) { throw Net(); }
    }
  }
  static string Clean(string s) => Regex.Replace(Regex.Replace(s ?? "", "</?mark>", ""), "\\s+", " ").Trim();
  /// الشاملة لا تعطي بطاقة الكتاب كاملة، بل مقطعًا منها عند كل بحث. نصل المقاطع المتداخلة حتى تتم
  public async Task<string> Card(int id, string name, CancellationToken ct) {
    async Task<string> Look(string q) { var r = await Call("shamela_find", new JObject { ["kind"] = "book", ["query"] = q, ["limit"] = 50, ["response_format"] = "none" }, ct); return (r["results"] as JArray ?? new JArray()).Where(x => (int?)x["book_id"] == id).Select(x => Clean((string)x["snippet"]).Trim('…')).FirstOrDefault(); }
    var full = await Look(name + " المؤلف") ?? await Look(name); if (full == null) return null;
    for (int go = 0; go < 8 && !(Regex.IsMatch(full, "عدد (الأجزاء|الصفحات)") && Regex.IsMatch(full, "(الطبعة|عام النشر): .*[هم]( |$)")); go++) { bool grew = false; var w = Regex.Matches(full, "[ء-ي\u064b-\u0652]{2,}").Cast<Match>().Select(m => m.Value).ToList(); if (w.Count > 0) w.RemoveAt(w.Count - 1);
      foreach (var (k, more) in new[] { (4, " الناشر"), (3, ""), (2, " الطبعة"), (5, "") }) { var z = await Look(string.Join(" ", w.Skip(Math.Max(0, w.Count - k))) + more); if (z == null) continue; var j = Join(full, z); if (j.Length <= full.Length) continue; full = j; grew = true; break; }
      if (!grew) break; }
    return full;
  }
  public static string Join(string a, string b) { for (int L = Math.Min(60, a.Length); L > 7; L--) { var tail = a.Substring(a.Length - L); int i = b.IndexOf(tail, StringComparison.Ordinal); if (i >= 0 && b.Length > i + L) return a + b.Substring(i + L); } return a; }
}
}
