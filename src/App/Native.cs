using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Word = Microsoft.Office.Interop.Word;
namespace Mueen {
static class Native {
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
  [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
  [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
  /// يعيد الزر إلى الوورد حين يكون له لا لنا
  public static void Tap(byte vk) { keybd_event(vk, 0, 0, UIntPtr.Zero); keybd_event(vk, 0, 2, UIntPtr.Zero); }
  /// هل الزر مضغوط الآن؟ Ctrl الأيمن (0xA3) زر الكلام في برنامج كلود، ولا يقبله إلا من يد صاحبه
  public static bool Down(int vk) => GetAsyncKeyState(vk) < 0;
  [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
  /// هل ضُغط الزر منذ آخر سؤال؟
  public static bool Pressed(int vk) => (GetAsyncKeyState(vk) & 0x8001) != 0;
  [StructLayout(LayoutKind.Sequential)] struct IDLE { public uint size, time; } [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref IDLE i);
  /// كم مضى على آخر ضغطة أو حركة، بالمللي ثانية
  public static uint Idle() { var i = new IDLE { size = 8 }; return GetLastInputInfo(ref i) ? unchecked((uint)Environment.TickCount - i.time) : 9999; }
  public delegate void Seen(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time);
  [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint a, uint b, IntPtr mod, Seen f, uint pid, uint thread, uint flags); [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr h);
  [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int t, uint flags);
  /// فوق غيرها دون أن تأخذ التركيز. خاصية TopMost في النموذج تنشّط النافذة، فتتنازع نافذتان بلا نهاية
  public static void Above(IntPtr h) => SetWindowPos(h, (IntPtr)(-1), 0, 0, 0, 0, 0x13);
  /// خلف نافذة أخرى، فلا نغطي برنامجًا انتقل إليه صاحبه
  public static void Behind(IntPtr h, IntPtr other) => SetWindowPos(h, other, 0, 0, 0, 0, 0x13);
  [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool on);
  [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
  /// يجعل نافذتنا في المقدمة حتى إن رفض ويندوز الطلب الأول
  public static void Front(IntPtr h) { if (SetForegroundWindow(h) && GetForegroundWindow() == h) return; uint me = GetCurrentThreadId(), fg = GetWindowThreadProcessId(GetForegroundWindow(), out _); if (fg == 0 || fg == me) return; AttachThreadInput(me, fg, true); try { SetForegroundWindow(h); } finally { AttachThreadInput(me, fg, false); } }
  [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(System.Drawing.Point p, uint f);
  [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr m, int type, out uint x, out uint y);
  /// تكبير الشاشة التي فيها النقطة: ١ أو ١٫٢٥ أو ١٫٥
  public static float Scale(System.Drawing.Point p) => GetDpiForMonitor(MonitorFromPoint(p, 2), 0, out uint x, out _) == 0 && x > 0 ? x / 96f : 1f;
  delegate bool Each(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h, Each f, IntPtr l);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);
  [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(IntPtr h, uint id, ref Guid iid, [MarshalAs(UnmanagedType.IDispatch)] out object o);
  public static volatile IntPtr WordWnd;
  /// الوورد من نافذته نفسها. لا يسجل الوورد نفسه في ويندوز إلا بعد أن يفقد التركيز أول مرة، فلا يكفي GetActiveObject
  public static object FromWindow(IntPtr top) {
    IntPtr doc = IntPtr.Zero; EnumChildWindows(top, (h, _) => { var s = new System.Text.StringBuilder(16); GetClassName(h, s, 16); if (s.ToString() != "_WwG") return true; doc = h; return false; }, IntPtr.Zero);
    var id = new Guid("00020400-0000-0000-C000-000000000046"); return doc != IntPtr.Zero && AccessibleObjectFromWindow(doc, 0xFFFFFFF0, ref id, out var o) == 0 ? o : null;
  }
  [StructLayout(LayoutKind.Sequential)] struct MEM { public uint size, load; public ulong total, a, b, c, d, e, f; }
  [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEM m);
  [ComImport, Guid("DCB00008-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface ICost { [PreserveSig] int GetCost(out uint cost, IntPtr dest); }
  [ComImport, Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B")] class NetworkList { }
  /// هل الإنترنت محدود أو مدفوع بالحجم، كنقطة اتصال الجوال؟ عندها لا ننزّل شيئًا من أنفسنا
  public static bool Metered() { try { return ((ICost)new NetworkList()).GetCost(out uint c, IntPtr.Zero) == 0 && (c & 0xFFFF) > 1; } catch (COMException) { return false; } catch (InvalidCastException) { return false; } }
  /// ذاكرة الجهاز بالجيجابايت
  public static double Memory() { var m = new MEM { size = (uint)Marshal.SizeOf(typeof(MEM)) }; return GlobalMemoryStatusEx(ref m) ? m.total / 1073741824.0 : 8; }
  static IntPtr last; static bool lastWord;
  public static bool IsWord(IntPtr h) { if (h == last) return lastWord; last = h; lastWord = false; if (h == IntPtr.Zero) return false; GetWindowThreadProcessId(h, out var pid); try { using (var p = Process.GetProcessById((int)pid)) lastWord = p.ProcessName.Equals("WINWORD", StringComparison.OrdinalIgnoreCase); } catch (ArgumentException) { } catch (InvalidOperationException) { } return lastWord; }
}
[ComImport, Guid("00000016-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IOleMessageFilter { [PreserveSig] int HandleInComingCall(int t, IntPtr h, int c, IntPtr i); [PreserveSig] int RetryRejectedCall(IntPtr h, int tick, int type); [PreserveSig] int MessagePending(IntPtr h, int tick, int type); }
/// خيط خاص بالحديث مع الوورد. إن كان الوورد مشغولًا نعيد المحاولة ثلاث ثوان ثم نتركه
class WordThread : IOleMessageFilter {
  [DllImport("ole32.dll")] static extern int CoRegisterMessageFilter(IOleMessageFilter n, out IOleMessageFilter o);
  Control box; Word.Application app; uint pid;
  public WordThread() { var ready = new ManualResetEvent(false); var t = new Thread(() => { box = new Control(); var h = box.Handle; try { CoRegisterMessageFilter(this, out _); } catch (TypeLoadException) { } ready.Set(); Application.Run(); }) { IsBackground = true, Name = "Word" }; t.SetApartmentState(ApartmentState.STA); t.Start(); ready.WaitOne(); }
  public object Run(Func<object> f) => box.InvokeRequired ? box.Invoke(f) : f();
  public Word.Application Get() {
    var top = Native.WordWnd; uint now = 0; if (top != IntPtr.Zero) Native.GetWindowThreadProcessId(top, out now); if (now != 0 && now != pid) app = null; // نسخة أخرى من الوورد
    if (app != null) try { var _ = app.Visible; return app; } catch (COMException) { app = null; } catch (InvalidComObjectException) { app = null; }
    try { if (now != 0 && Native.FromWindow(top) is Word.Window w) { pid = now; return app = w.Application; } } catch (COMException) { } catch (InvalidCastException) { }
    try { pid = now; return app = (Word.Application)Marshal.GetActiveObject("Word.Application"); } catch (COMException) { return null; } catch (InvalidCastException) { return null; }
  }
  public int HandleInComingCall(int t, IntPtr h, int c, IntPtr i) => 0; public int RetryRejectedCall(IntPtr h, int tick, int type) => type == 2 && tick < 3000 ? 120 : -1; public int MessagePending(IntPtr h, int tick, int type) => 2;
}
}
