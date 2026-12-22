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
  [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool on);
  [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
  /// يجعل نافذتنا في المقدمة حتى إن رفض ويندوز الطلب الأول
  public static void Front(IntPtr h) { if (SetForegroundWindow(h) && GetForegroundWindow() == h) return; uint me = GetCurrentThreadId(), fg = GetWindowThreadProcessId(GetForegroundWindow(), out _); if (fg == 0 || fg == me) return; AttachThreadInput(me, fg, true); try { SetForegroundWindow(h); } finally { AttachThreadInput(me, fg, false); } }
  [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(System.Drawing.Point p, uint f);
  [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr m, int type, out uint x, out uint y);
  /// تكبير الشاشة التي فيها النقطة: ١ أو ١٫٢٥ أو ١٫٥
  public static float Scale(System.Drawing.Point p) => GetDpiForMonitor(MonitorFromPoint(p, 2), 0, out uint x, out _) == 0 && x > 0 ? x / 96f : 1f;
  [StructLayout(LayoutKind.Sequential)] struct GUI { public int size, flags; public IntPtr active, focus, capture, menu, move, caret; public int l, t, r, b; }
  [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint t, ref GUI g);
  [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
  /// يحوّل لوحة المفاتيح في المكان الذي فيه المؤشر، ولو كان في عملية أخرى
  public static void Keyboard(IntPtr hkl) { var g = new GUI { size = Marshal.SizeOf(typeof(GUI)) }; if (GetGUIThreadInfo(0, ref g) && g.focus != IntPtr.Zero) PostMessage(g.focus, 0x50, IntPtr.Zero, hkl); }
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
  [StructLayout(LayoutKind.Sequential)] struct KEY { public ushort vk, scan; public uint flags, time; public IntPtr extra; }
  [StructLayout(LayoutKind.Explicit)] struct U { [FieldOffset(0)] public KEY k; [FieldOffset(0)] public MOUSE m; }
  [StructLayout(LayoutKind.Sequential)] struct MOUSE { public int dx, dy; public uint data, flags, time; public IntPtr extra; }
  [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public U u; }
  [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] i, int size);
  /// يفتح لوحة الإملاء الصوتي في ويندوز (Win+H)
  public static void WinH() { INPUT K(ushort v, uint f) => new INPUT { type = 1, u = new U { k = new KEY { vk = v, flags = f } } }; var a = new[] { K(0x5B, 0), K(0x48, 0), K(0x48, 2), K(0x5B, 2) }; SendInput(4, a, Marshal.SizeOf(typeof(INPUT))); }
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
