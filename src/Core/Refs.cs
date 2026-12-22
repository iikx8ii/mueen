using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
namespace Mueen {
/// كتاب يُحال إليه. ما لم تُعرف قيمته يبقى فارغًا ويُحذف من التوثيق، ولا يُخترع
public class Source {
  public string Id = "", Short = "", Author = "", Title = "", Raw = "", Editor = "", Pub = "", City = "", Ed = "", Year = ""; /** Short: اسم الشهرة، Author: بقية الاسم، Raw: الاسم كما في الشاملة وفيه الطبعة */ public bool Mine, Asked;
  public bool Thin => Pub == "" || Year == "" || Author == "";
  public Source Clone() => (Source)MemberwiseClone();
  static readonly string[] Nth = { "", "الأولى", "الثانية", "الثالثة", "الرابعة", "الخامسة", "السادسة", "السابعة", "الثامنة", "التاسعة", "العاشرة", "الحادية عشرة", "الثانية عشرة", "الثالثة عشرة", "الرابعة عشرة", "الخامسة عشرة" };
  static readonly string[] Cities = { "بيروت", "القاهرة", "الرياض", "دمشق", "مكة", "مكة المكرمة", "المدينة", "المدينة المنورة", "جدة", "الدمام", "الكويت", "عمان", "عمّان", "بغداد", "حلب", "الدوحة", "دبي", "الشارقة", "أبو ظبي", "المنامة", "تونس", "الرباط", "الدار البيضاء", "فاس", "الجزائر", "طرابلس", "الإسكندرية", "المنصورة", "صيدا", "إسطنبول", "استانبول", "حيدر آباد", "حيدر آباد الدكن", "كراتشي", "لاهور", "دلهي", "نيودلهي", "ديوبند", "الموصل", "النجف", "صنعاء", "الخبر", "بريدة", "عنيزة", "الطائف", "مصر", "لبنان", "السعودية", "المملكة العربية السعودية", "سوريا", "سورية", "الأردن", "الهند", "العراق", "المغرب", "ليبيا", "باكستان", "اليمن", "قطر", "الإمارات" };
  /// يقرأ بطاقة الكتاب كما كتبتها الشاملة
  public void Read(string card) {
    if (string.IsNullOrWhiteSpace(card)) return; var f = new Dictionary<string, string>(); var keys = Regex.Matches(card, "(?:^|(?<= ))(الكتاب|المؤلف|مؤلف الأصل|الشارح|المحقق|المحققون|تحقيق|تحقيق وتعليق|حققه وخرج أحاديثه وعلق عليه|حققه|صححه ورقمه وخرج أحاديثه وعلق عليه|الناشر|الطبعة|عام النشر|سنة النشر|إشراف|راجعه|عدد الأجزاء|عدد الصفحات|حواشي النسخة الإلكترونية|تنبيه|أهداه للشاملة|قدم له|تقديم|أعده للشاملة|صححها|ثم صَوّرها بعنايته): ?").Cast<Match>().ToList();
    for (int i = 0; i < keys.Count; i++) { var k = keys[i]; int a = k.Index + k.Length, b = i + 1 < keys.Count ? keys[i + 1].Index : card.Length; int shut = card.IndexOf(" [ترقيم", a, StringComparison.Ordinal); if (shut < 0) shut = card.IndexOf(" [ت", Math.Max(a, card.Length - 6), StringComparison.Ordinal); bool cut = i + 1 == keys.Count && shut < 0; if (shut >= 0 && shut < b) b = shut; if (!cut && !f.ContainsKey(k.Groups[1].Value)) f[k.Groups[1].Value] = card.Substring(a, b - a).Trim(' ', '،', '.', '-'); } // آخر حقل قد يكون مبتورًا فلا نأخذه
    string G(params string[] n) => n.Select(x => f.TryGetValue(x, out var v) ? v : null).FirstOrDefault(v => !string.IsNullOrEmpty(v)) ?? "";
    string Bare(string s) => Regex.Replace(Regex.Replace(Regex.Replace(s, "\\s*\\([^)]*\\)", ""), "\\s*\\[[^\\]]*\\]", ""), "\\s+", " ").Trim(' ', '،', '.', '-', '[', ']');
    if (Title == "" || !Mine) { var t = Bare(G("الكتاب")); if (t != "") Title = t; }
    var au = Bare(G("المؤلف", "مؤلف الأصل")); if (Author == "" && au != "") { au = Regex.Replace(au, "^(الإمام|الشيخ|العلامة|الدكتور|د\\.?) ", ""); if (Short != "" && au.EndsWith(" " + Short)) au = au.Substring(0, au.Length - Short.Length - 1); Author = au == Short ? "" : au; }
    if (Editor == "") { var e = Bare(G("المحقق", "المحققون", "تحقيق", "تحقيق وتعليق", "حققه وخرج أحاديثه وعلق عليه", "صححه ورقمه وخرج أحاديثه وعلق عليه", "حققه")); e = Regex.Replace(e, "(^|[،-] ?)(الدكتور|الشيخ|د\\.?) ", "$1"); Editor = Regex.Replace(e.Replace("عبد اللَّه", "عبد الله"), "\\s*-\\s*", "، ").Replace("، وآخرون", " وآخرون"); }
    if (Pub == "") { var p = G("الناشر"); var c = City; p = Regex.Replace(p, "^\\(([^)]*)\\)", "$1"); // البلد يُفصل إن عُرف يقينًا، وإلا بقي مع الناشر كما كُتب
      for (; ; ) { var m = Regex.Match(p, "^(.*\\S)\\s*(?:،|-|\\()\\s*([^،()-]+?)\\)?\\s*$"); if (!m.Success || !Cities.Contains(m.Groups[2].Value.Trim())) break; if (Regex.IsMatch(p, "\\([^)]*\\)\\s*-\\s*.*\\(")) break; c = m.Groups[2].Value.Trim(); p = m.Groups[1].Value.Trim(' ', '،', '-'); } Pub = p; City = c; }
    var ed = G("الطبعة"); var y = Regex.Match(ed, "([٠-٩]{3,4}) ?(هـ|م)"); if (!y.Success) y = Regex.Match(G("عام النشر", "سنة النشر"), "([٠-٩]{3,4}) ?(هـ|م)"); if (Year == "" && y.Success) Year = y.Groups[1].Value + y.Groups[2].Value;
    if (Ed == "") { int n = Array.FindLastIndex(Nth, x => x != "" && Regex.IsMatch(ed, "^" + x + "(?![ء-ي ]*عشرة)|^" + x + "(?=[،. ]|$)")); if (n > 0) Ed = Ar.Num(n); else { var m = Regex.Match(ed, "^[٠-٩]{1,2}(?=[،. ]|$)"); if (m.Success) Ed = m.Value; } }
  }
}
/// موضع الإحالة: رقم حديث أو صفحة
public static class Refs {
  public static readonly string[] Styles = { "short", "sharia", "apa", "chicago", "mla", "ieee" };
  public static bool Notes(string style) => style == "short" || style == "sharia" || style == "chicago";
  /// رقم الحديث «n12»، والصفحة «p٢/١٥٣»
  public static string Page(string p) { p = Regex.Replace(p ?? "", "\\s", ""); p = Regex.Replace(p, "[0-9]", m => Ar.Num(m.Value[0] - '0')); return p == "" ? "" : "p" + p; }
  static string Loc(string l, bool round) => string.IsNullOrEmpty(l) ? "" : l[0] == 'n' ? round ? "رقم (" + l.Substring(1) + ")" : "رقم " + l.Substring(1) : l.Contains("/") ? l.Substring(1) : "ص " + l.Substring(1);
  static string J(string sep, params string[] x) => string.Join(sep, x.Where(v => !string.IsNullOrEmpty(v)));
  static string End(string s) => s.TrimEnd(' ', '،', '.') + ".";
  static string Who(Source s) => s.Short != "" ? s.Short : s.Author != "" ? s.Author : s.Title;
  static string Turn(Source s) => s.Short == "" ? s.Author : s.Author == "" || s.Author == s.Short ? s.Short : s.Short + "، " + s.Author; // البخاري، محمد بن إسماعيل
  static string Flat(Source s) => s.Author == "" ? s.Short : s.Short == "" || s.Author.Contains(s.Short) ? s.Author : s.Author + " " + s.Short; // محمد بن إسماعيل البخاري
  static string Ed(Source s) => s.Ed == "" ? "" : "ط" + s.Ed;
  static string By(Source s) => s.Editor == "" ? "" : "تحقيق: " + s.Editor;
  static string Yr(Source s, string tag) => (s.Year == "" ? "د.ت" : s.Year) + tag;
  /// first: أول ذكر للمصدر في الكتاب. n: رقمه في IEEE. tag: حرف يفرّق كتابين لمؤلف واحد في سنة واحدة. twin: للمؤلف أكثر من كتاب
  public static string Cite(string style, Source s, string loc, bool first, int n, string tag = "", bool twin = false) {
    switch (style) {
      case "sharia": return End(first ? J("، ", Turn(s), s.Title, By(s), s.Pub, s.City, Ed(s), s.Year, Loc(loc, true)) : J("، ", Who(s), Who(s) == s.Title ? "" : s.Title, Loc(loc, true)));
      case "chicago": { var pub = J("، ", J(": ", s.City, s.Pub), s.Year); return End(first ? J("، ", Flat(s), s.Title, By(s), Ed(s)) + (pub == "" ? "" : " (" + pub + ")") + (loc == "" ? "" : "، " + Loc(loc, false)) : J("، ", Who(s), Who(s) == s.Title ? "" : s.Title, Loc(loc, false))); }
      case "apa": return "(" + J("، ", Who(s), Yr(s, tag), Loc(loc, false)) + ")";
      case "mla": return "(" + J("، ", Who(s), twin && Who(s) != s.Title ? s.Title : "", Loc(loc, false)) + ")";
      case "ieee": return "[" + J("، ", Ar.Num(n), Loc(loc, false)) + "]";
      default: return s.Id.StartsWith("h") ? J("، ", s.Raw, Loc(loc, true)) : J("، ", s.Raw != "" ? s.Raw : s.Title, s.Raw.Contains(Who(s)) ? "" : Who(s) == s.Title ? "" : Who(s), Loc(loc, true));
    }
  }
  public static string Entry(string style, Source s, int n = 0, string tag = "") {
    switch (style) {
      case "apa": { var extra = J("؛ ", s.Editor == "" ? "" : s.Editor + "، محقق", s.Ed == "" ? "" : "ط. " + s.Ed); return Turn(s) == "" ? s.Title + (extra == "" ? "" : " (" + extra + ")") + ". (" + Yr(s, tag) + ")." + (s.Pub == "" ? "" : " " + End(s.Pub)) : Turn(s) + ". (" + Yr(s, tag) + "). " + s.Title + (extra == "" ? "" : " (" + extra + ")") + "." + (s.Pub == "" ? "" : " " + End(s.Pub)); }
      case "chicago": return J(" ", Dot(Turn(s)), Dot(s.Title), Dot(By(s)), Dot(Ed(s)), Dot(J("، ", J(": ", s.City, s.Pub), s.Year)));
      case "mla": return J(" ", Dot(Turn(s)), Dot(s.Title), Dot(J("، ", By(s), Ed(s), s.Pub, s.Year)));
      case "ieee": return "[" + Ar.Num(n) + "] " + J(" ", End(J("، ", Flat(s), s.Title, By(s), Ed(s))), Dot(J("، ", J(": ", s.City, s.Pub), s.Year)));
      default: return End(J("، ", Turn(s), s.Title, By(s), s.Pub, s.City, Ed(s), s.Year));
    }
  }
  static string Dot(string s) => s == "" ? "" : End(s);
  /// ترتيب هجائي باسم الشهرة دون «ال» و«ابن» تُحسب
  public static string Key(Source s) => Regex.Replace(Ar.Norm(Turn(s) == "" ? s.Title : Turn(s) + " " + s.Title), "(^| )ال(?=[ء-ي]{2})", "$1");
}
}
