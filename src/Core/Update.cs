using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
namespace Mueen {
/// نسخة أحدث في GitHub؟ يسأل مرة في اليوم، ولا ينزّل شيئًا قبل أن يوافق صاحبه
public static class Updater {
  public const string Repo = "iikx8ii/mueen", File1 = "Mueen-Setup.exe";
  static readonly HttpClient web = Make(); static HttpClient Make() { var h = new HttpClient { Timeout = TimeSpan.FromMinutes(10) }; h.DefaultRequestHeaders.UserAgent.ParseAdd("Mueen"); return h; }
  /// {version, url, sha} أو null. لا نقبل ملفًا من غير مستودعنا، ولا ملفًا بلا بصمة
  public static JObject Read(JObject r, Version now) {
    if ((bool?)r["prerelease"] == true || (bool?)r["draft"] == true) return null; if (!Version.TryParse(((string)r["tag_name"] ?? "").TrimStart('v', 'V'), out var v) || Pad(v) <= Pad(now)) return null;
    var a = (r["assets"] as JArray)?.OfType<JObject>().FirstOrDefault(x => (string)x["name"] == File1); var url = (string)a?["browser_download_url"] ?? ""; var d = Regex.Match((string)a?["digest"] ?? "", "^sha256:([0-9a-f]{64})$"); if (!url.StartsWith("https://github.com/" + Repo + "/", StringComparison.Ordinal) || !d.Success) return null;
    return new JObject { ["version"] = v.ToString(), ["url"] = url, ["sha"] = d.Groups[1].Value };
  }
  static Version Pad(Version v) => new Version(v.Major, v.Minor, Math.Max(0, v.Build));
  public static async Task<JObject> Check(Version now) { try { using (var r = await web.GetAsync("https://api.github.com/repos/" + Repo + "/releases/latest")) return r.IsSuccessStatusCode ? Read(JObject.Parse(await r.Content.ReadAsStringAsync()), now) : null; } catch (Exception e) when (e is HttpRequestException || e is TaskCanceledException || e is Newtonsoft.Json.JsonException) { return null; } }
  /// يعيد مسار الملف بعد أن تطابق بصمته، أو null
  public static async Task<string> Fetch(JObject u, string dir) {
    Directory.CreateDirectory(dir); var f = Path.Combine(dir, File1); try { var b = await web.GetByteArrayAsync((string)u["url"]); if (!Same(b, (string)u["sha"])) return null; File.WriteAllBytes(f, b); return f; } catch (Exception e) when (e is HttpRequestException || e is TaskCanceledException || e is IOException) { return null; }
  }
  public static bool Same(byte[] b, string sha) { using (var h = SHA256.Create()) return string.Concat(h.ComputeHash(b).Select(x => x.ToString("x2"))) == sha; }
}
}
