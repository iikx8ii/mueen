using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
namespace Mueen {
/// كلمة من النص بعد توحيدها، مع موضعها في الأصل
public struct Tok { public string N; public int S, E; }
public static class Ar {
  static bool Mark(char c) => c == 'ـ' || (c >= '\u064b' && c <= '\u065f') || c == '\u0670' || (c >= '\u06d6' && c <= '\u06ed') || (c >= '\u08d3' && c <= '\u08ff') || (c >= '\u0610' && c <= '\u061a') || c == '\u200c' || c == '\u200d';
  static char Map(char c) {
    switch (c) { case 'أ': case 'إ': case 'آ': case 'ٱ': return 'ا'; case 'ى': case 'ئ': case 'ی': return 'ي'; case 'ؤ': return 'و'; case 'ة': return 'ه'; case 'ک': return 'ك'; }
    return c;
  }
  static bool Letter(char c) => (c >= 'ء' && c <= 'ي') || c == 'ٱ' || c == 'ی' || c == 'ک';
  public static List<Tok> Tokens(string t) {
    var r = new List<Tok>(); var sb = new StringBuilder(); int s = -1, e = 0;
    for (int i = 0; i <= t.Length; i++) {
      char c = i < t.Length ? t[i] : ' ';
      if (Letter(c)) { if (s < 0) s = i; if (c != 'ء') sb.Append(Map(c)); e = i + 1; }
      else if (Mark(c) && s >= 0) e = i + 1;
      else if (s >= 0) { if (sb.Length > 0) r.Add(new Tok { N = sb.ToString(), S = s, E = e }); sb.Clear(); s = -1; }
    }
    return r;
  }
  public static string Norm(string t) { var sb = new StringBuilder(); foreach (var k in Tokens(t)) { if (sb.Length > 0) sb.Append(' '); sb.Append(k.N); } return sb.ToString(); }
  public static bool Near(string a, string b) {
    if (a == b) return true; int m = Math.Min(a.Length, b.Length); if (m < 3) return false;
    int k = m >= 7 ? 2 : 1; if (Math.Abs(a.Length - b.Length) > k) return false; return Lev(a, b, k) <= k;
  }
  static int Lev(string a, string b, int k) {
    var p = new int[b.Length + 1]; var q = new int[b.Length + 1]; for (int j = 0; j <= b.Length; j++) p[j] = j;
    for (int i = 1; i <= a.Length; i++) { q[0] = i; int best = i;
      for (int j = 1; j <= b.Length; j++) { q[j] = Math.Min(Math.Min(p[j], q[j - 1]) + 1, p[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1)); best = Math.Min(best, q[j]); }
      if (best > k) return best; var t = p; p = q; q = t; }
    return p[b.Length];
  }
  static readonly string[] Pre = { "وبال", "فبال", "وكال", "وال", "فال", "بال", "كال", "ولل", "فلل", "لل", "ال", "و", "ف", "ب", "ل", "ك", "س" }, Suf = { "هما", "كما", "تهم", "تها", "ته", "هم", "هن", "كم", "كن", "نا", "ها", "ون", "ين", "ان", "ات", "وا", "ه", "ي", "ا", "ت", "ك" };
  /// أصل تقريبي للكلمة بعد توحيدها، للبحث الواسع وحده
  public static string Stem(string w) {
    foreach (var p in Pre) if (w.Length - p.Length >= 3 && w.StartsWith(p, StringComparison.Ordinal)) { w = w.Substring(p.Length); break; } foreach (var s in Suf) if (w.Length - s.Length >= 3 && w.EndsWith(s, StringComparison.Ordinal)) { w = w.Substring(0, w.Length - s.Length); break; }
    if (w.Length == 4 && w[1] == 'ا') w = w.Remove(1, 1); else if (w.Length == 4 && (w[2] == 'ا' || w[2] == 'و' || w[2] == 'ي')) w = w.Remove(2, 1); else if (w.Length == 4 && "يتنا".IndexOf(w[0]) >= 0) w = w.Substring(1); return w;
  }
  /// الأرقام المكتوبة في النص، عربية كانت أو هندية
  public static List<int> Digits(string t) { var r = new List<int>(); int n = -1; foreach (var c in (t ?? "") + " ") { int d = c >= '0' && c <= '9' ? c - '0' : c >= '٠' && c <= '٩' ? c - '٠' : c >= '۰' && c <= '۹' ? c - '۰' : -1; if (d >= 0) n = n > 99999 ? n : Math.Max(n, 0) * 10 + d; else if (n >= 0) { r.Add(n); n = -1; } } return r; }
  public static string Num(int n) { var sb = new StringBuilder(); foreach (var c in n.ToString(CultureInfo.InvariantCulture)) sb.Append((char)('٠' + (c - '0'))); return sb.ToString(); }
}
}
