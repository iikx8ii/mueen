using System;
using System.Collections.Generic;
using System.Linq;
namespace Mueen {
/// موضع تطابق: من كلمة Qs إلى Qe في المكتوب، ومن Ds إلى De في المصدر (شاملة الطرفين)
public class Hit { public int Qs, Qe, Ds, De, Exact, Near, Errs, Doc; public double Score, Info; public int M => Exact + Near; }
/// فهرس كلمات يجد أقرب موضع لعبارة ولو كان فيها خطأ أو نقص
public class Matcher {
  readonly Dictionary<string, int> vocab = new Dictionary<string, int>(); readonly List<string> names = new List<string>();
  readonly List<int> words = new List<int>(), docStart = new List<int>();
  int[] post, off; Dictionary<int, List<int>> byLen;
  public int Count => words.Count;
  public void AddDoc(IEnumerable<string> toks) { docStart.Add(words.Count); foreach (var t in toks) { if (!vocab.TryGetValue(t, out var id)) { vocab[t] = id = names.Count; names.Add(t); } words.Add(id); } }
  public void Build() {
    off = new int[names.Count + 1]; foreach (var w in words) off[w + 1]++; for (int i = 0; i < names.Count; i++) off[i + 1] += off[i];
    var at = (int[])off.Clone(); post = new int[words.Count]; for (int i = 0; i < words.Count; i++) post[at[words[i]]++] = i;
    byLen = new Dictionary<int, List<int>>(); for (int i = 0; i < names.Count; i++) { if (!byLen.TryGetValue(names[i].Length, out var l)) byLen[names[i].Length] = l = new List<int>(); l.Add(i); }
  }
  public int DocOf(int pos) { int i = docStart.BinarySearch(pos); return i >= 0 ? i : ~i - 1; }
  public int DocStart(int d) => docStart[d];
  public int DocEnd(int d) => d + 1 < docStart.Count ? docStart[d + 1] : words.Count;
  int Freq(int id) => off[id + 1] - off[id];
  double Idf(int id) => Math.Log((words.Count + 1.0) / (Freq(id) + 1));
  List<int> Ids(string t) {
    var r = new List<int>(); if (vocab.TryGetValue(t, out var id)) { r.Add(id); return r; }
    if (t.Length < 4) return r; int k = t.Length >= 7 ? 2 : 1;
    for (int L = t.Length - k; L <= t.Length + k; L++) if (byLen.TryGetValue(L, out var l)) foreach (var i in l) if (Ar.Near(t, names[i])) r.Add(i);
    return r;
  }
  public List<Hit> Search(IList<string> q, int max = 12) {
    var res = new List<Hit>(); int n = q.Count; if (n == 0) return res;
    var ids = q.Select(Ids).ToArray();
    var order = Enumerable.Range(0, n).Where(i => ids[i].Count > 0).OrderBy(i => ids[i].Sum(Freq)).ToList();
    var votes = new Dictionary<int, double>(); int used = 0; long cost = 0;
    foreach (var i in order) {
      int f = ids[i].Sum(Freq); if (used >= 3 && cost + f > 60000) break; used++; cost += f;
      foreach (var id in ids[i]) { double w = Idf(id); for (int p = off[id]; p < off[id + 1]; p++) { int d = post[p] - i; votes.TryGetValue(d, out var v); votes[d] = v + w; } }
    }
    double Around(int d) { double s = 0; for (int k = -2; k <= 2; k++) if (votes.TryGetValue(d + k, out var v)) s += k == 0 ? v : v * .8; return s; }
    var tops = votes.Where(v => v.Value > 0).Select(v => new { v.Key, S = Around(v.Key) }).OrderByDescending(x => x.S).Take(max * 8).ToList();
    var seen = new HashSet<long>();
    foreach (var t in tops) {
      var h = Align(q, t.Key); if (h == null || !seen.Add(((long)h.Ds << 24) ^ h.De)) continue;
      if (res.Any(r => r.Ds <= h.De && h.Ds <= r.De && r.Score >= h.Score)) continue;
      res.RemoveAll(r => r.Ds <= h.De && h.Ds <= r.De); res.Add(h);
    }
    return res.OrderByDescending(h => h.Score).ThenBy(h => h.Ds).Take(max).ToList();
  }
  // محاذاة موضعية حول القطر d
  Hit Align(IList<string> q, int diag) {
    int n = q.Count, mid = Math.Max(0, Math.Min(words.Count - 1, diag + n / 2));
    int best0 = -1; for (int i = 0; i < n && best0 < 0; i++) { int p = diag + i; if (p >= 0 && p < words.Count && names[words[p]] == q[i]) best0 = p; }
    int doc = DocOf(best0 >= 0 ? best0 : mid), a = Math.Max(DocStart(doc), diag - 4), b = Math.Min(DocEnd(doc), diag + n + 4), m = b - a; if (m <= 0) return null;
    var S = new double[n + 1, m + 1]; var T = new byte[n + 1, m + 1]; double bs = 0; int bi = 0, bj = 0;
    for (int i = 1; i <= n; i++) for (int j = 1; j <= m; j++) {
      var w = names[words[a + j - 1]]; bool ex = w == q[i - 1], nr = !ex && Ar.Near(w, q[i - 1]);
      double dg = S[i - 1, j - 1] + (ex ? 2 : nr ? 1.2 : -1.5), up = S[i - 1, j] - 1.2, lf = S[i, j - 1] - 1.2, v = 0; byte t = 0;
      if (dg > v) { v = dg; t = (byte)(ex ? 1 : nr ? 2 : 3); } if (up > v) { v = up; t = 4; } if (lf > v) { v = lf; t = 5; }
      S[i, j] = v; T[i, j] = t; if (v > bs) { bs = v; bi = i; bj = j; }
    }
    if (bs <= 0) return null; var h = new Hit { Score = bs, Qe = bi - 1, De = a + bj - 1, Doc = doc }; int x = bi, y = bj;
    while (x > 0 && y > 0 && T[x, y] != 0) switch (T[x, y]) {
      case 1: h.Exact++; h.Info += Idf(words[a + y - 1]); x--; y--; break; case 2: h.Near++; h.Info += Idf(words[a + y - 1]) * .7; x--; y--; break;
      case 3: h.Errs++; x--; y--; break; case 4: h.Errs++; x--; break; default: h.Errs++; y--; break; }
    h.Qs = x; h.Ds = a + y; return h;
  }
  /// مواضع (نوافذ) فيها أكثر كلمات البحث ولو متفرقة. seg يعيد رقم المقطع لكل موضع
  public List<KeyValuePair<int, double>> Bag(IList<string> q, Func<int, int> seg, int max) {
    var sc = new Dictionary<int, double>(); var cnt = new Dictionary<int, int>(); int nq = 0;
    foreach (var t in q.Distinct()) { var set = new HashSet<int>(); double w = 0;
      foreach (var v in Ids(t).Concat(vocab.TryGetValue("ال" + t, out var al) ? new[] { al } : new int[0]).Distinct()) { w = Math.Max(w, Idf(v)); for (int p = off[v]; p < off[v + 1]; p++) set.Add(seg(post[p])); }
      nq++; foreach (var s in set) { sc.TryGetValue(s, out var o); sc[s] = o + w; cnt.TryGetValue(s, out var c); cnt[s] = c + 1; } }
    int need = nq <= 2 ? nq : (int)Math.Ceiling(nq * .7);
    return sc.Where(k => cnt[k.Key] >= need).OrderByDescending(k => k.Value).ThenBy(k => k.Key).Take(max).ToList();
  }
  /// كلمات المصدر التي تبدأ بما كُتب، لأن الكاتب قد لا يكون أكمل الكلمة الأخيرة. إن عُرفت الكلمة التي قبلها قُدّم ما جاء بعدها
  public List<string> Complete(string prev, string part, int max = 6, bool next = false) {
    var n = new Dictionary<int, int>(); if (prev != null && vocab.TryGetValue(prev, out var pv)) for (int p = off[pv]; p < off[pv + 1]; p++) { int i = post[p] + 1; if (i < words.Count && names[words[i]].Length > part.Length && names[words[i]].StartsWith(part, StringComparison.Ordinal)) { n.TryGetValue(words[i], out var c); n[words[i]] = c + 1; } }
    if (n.Count == 0 && !next) for (int i = 0; i < names.Count; i++) if (names[i].Length > part.Length && names[i].StartsWith(part, StringComparison.Ordinal)) n[i] = Freq(i);
    return n.OrderByDescending(x => x.Value).Take(max).Select(x => names[x.Key]).ToList();
  }
  public bool Has(string t) => vocab.ContainsKey(t);
  static readonly HashSet<string> Common = new HashSet<string>("من في علي الي عن ان انه انها ما لا لم لن هو هي هم ثم او اذا اذ قد كان كانت الذي التي الذين هذا هذه ذلك تلك كل بين مع حتي قال قالت يا فيه فيها به بها له لها عنه عند بعد قبل".Split(' '));
  Dictionary<string, List<int>> stems; readonly object gate = new object();
  /// مواضع فيها أصول كلمات البحث ولو اختلف تصريفها: الصابرين والصبر، وبالوالدين والوالدان
  public List<KeyValuePair<int, double>> Loose(IList<string> q, Func<int, int> seg, int max) {
    lock (gate) if (stems == null) { var d = new Dictionary<string, List<int>>(); for (int i = 0; i < names.Count; i++) { var k = Ar.Stem(names[i]); if (!d.TryGetValue(k, out var l)) d[k] = l = new List<int>(); l.Add(i); } stems = d; }
    var key = q.Where(t => !Common.Contains(t)).Select(Ar.Stem).Where(t => t.Length > 1).Distinct().ToList(); if (key.Count == 0) return new List<KeyValuePair<int, double>>();
    var sc = new Dictionary<int, double>(); var cnt = new Dictionary<int, int>(); foreach (var k in key) { if (!stems.TryGetValue(k, out var ids)) continue; var at = new HashSet<int>(); foreach (var id in ids) for (int p = off[id]; p < off[id + 1]; p++) at.Add(seg(post[p])); double w = Math.Log((words.Count + 1.0) / (ids.Sum(Freq) + 1)); foreach (var x in at) { sc.TryGetValue(x, out var o); sc[x] = o + w; cnt.TryGetValue(x, out var c); cnt[x] = c + 1; } }
    int need = key.Count <= 2 ? key.Count : Math.Max(2, (int)Math.Ceiling(key.Count * .5)); if (!cnt.Values.Any(c => c >= need)) need = 1; return sc.Where(k => cnt[k.Key] >= need).OrderByDescending(k => cnt[k.Key]).ThenByDescending(k => k.Value).ThenBy(k => k.Key).Take(max).ToList();
  }
  /// هل الموضع فيه أصل من أصول كلمات البحث؟
  public static bool Akin(string w, HashSet<string> stems) => !Common.Contains(w) && stems.Contains(Ar.Stem(w));
}
}
