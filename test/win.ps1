# تثبيت صامت على ويندوز، ثم: هل يبدأ ساكنًا؟ وهل تفتح النافذة عند الطلب؟ لا يحتاج إلى وورد
param([switch]$Here) # Here: النسخة موضوعة من قبل، فلا نثبّت
$ErrorActionPreference = 'Stop'; New-Item -ItemType Directory -Force shots | Out-Null; $bad = 0
function T($n, $ok, $d = '') { if ($ok) { "  نجح  $n" } else { "**فشل** $n  <<$d>>"; $script:bad++ } }
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type @'
using System; using System.Collections.Generic; using System.Text; using System.Runtime.InteropServices;
public static class W { delegate bool F(IntPtr h, IntPtr l); [DllImport("user32.dll")] static extern bool EnumWindows(F f, IntPtr l); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h); [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint p); [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, int[] r); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n); [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h); [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l); [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
  public static IntPtr Bar(uint pid) { IntPtr o = IntPtr.Zero; EnumWindows((h, _) => { uint p; GetWindowThreadProcessId(h, out p); if (p == pid && IsWindowVisible(h) && (GetWindowLong(h, -20) & 0x40000) != 0) o = h; return true; }, IntPtr.Zero); return o; }
  public static string[] Seen(uint pid) { var l = new List<string>(); EnumWindows((h, _) => { uint p; GetWindowThreadProcessId(h, out p); var r = new int[4]; if ((pid == 0 || p == pid) && IsWindowVisible(h) && GetWindowRect(h, r) && r[0] > -30000 && r[2] - r[0] > 60 && r[3] - r[1] > 40) { var s = new StringBuilder(99); GetClassName(h, s, 99); if (pid != 0 || s.ToString().Contains("Console")) l.Add(s + " " + string.Join(",", r)); } return true; }, IntPtr.Zero); return l.ToArray(); } }
'@
# -Wait ينتظر ما شغّله البرنامج أيضًا، فننتظر البرنامج وحده
function Run1($f, $a) { $x = if ($a) { Start-Process $f -ArgumentList $a -PassThru } else { Start-Process $f -PassThru }; if (!$x.WaitForExit(90000)) { T "$f انتهى" $false } }
function Shot($n) { $b = [Windows.Forms.SystemInformation]::VirtualScreen; $i = New-Object Drawing.Bitmap $b.Width, $b.Height; $g = [Drawing.Graphics]::FromImage($i); try { $g.CopyFromScreen($b.Location, [Drawing.Point]::Empty, $b.Size); $i.Save("$PWD/shots/$n.png") } catch { "لا صورة: $_" } finally { $g.Dispose(); $i.Dispose() } }
$log = "$env:LOCALAPPDATA\Mueen\log.txt"; $black = [W]::Seen(0).Count
if ($Here) { Start-Process "$env:LOCALAPPDATA\Programs\Mueen\Mueen.exe" '--quiet' } else { Run1 (Resolve-Path dist/Mueen-Setup.exe).Path '/S' }; Start-Sleep 6
$p = @(Get-Process Mueen -ErrorAction SilentlyContinue); T 'التثبيت الصامت يشغّل مُعين نسخة واحدة' ($p.Count -eq 1) "$($p.Count)"; if (!$p) { if (Test-Path $log) { Get-Content $log -Encoding utf8 }; exit 1 }
$q = $p[0]; T 'يبدأ ساكنًا: لا نافذة' ([W]::Seen($q.Id).Count -eq 0) ([W]::Seen($q.Id) -join '; '); T 'ولا نافذة سوداء' ([W]::Seen(0).Count -le $black) ([W]::Seen(0) -join '; ')
$bar = [W]::Bar($q.Id); T 'وأيقونته في شريط المهام مصغّرة' ($bar -ne [IntPtr]::Zero -and [W]::IsIconic($bar))
$q.Refresh(); $mb = [int]($q.WorkingSet64 / 1MB); $web = @(Get-CimInstance Win32_Process -Filter "Name='msedgewebview2.exe' AND ParentProcessId=$($q.Id)").Count; T "خفيف وهو ساكن: $mb ميجابايت، ومكوّنات العرض $web" ($mb -lt 120 -and $web -eq 0)
$c0 = $q.TotalProcessorTime.TotalMilliseconds; Start-Sleep 10; $q.Refresh(); $c = $q.TotalProcessorTime.TotalMilliseconds - $c0; T "المعالج في عشر ثوان: $([int]$c) جزءًا من الألف من الثانية" ($c -lt 400)
$run = (Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run').Mueen; T 'يعمل مع بدء الجهاز بهدوء' ($run -like '*--quiet*') "$run"
$exe = "$env:LOCALAPPDATA\Programs\Mueen\Mueen.exe"; Run1 $exe '--quiet'; Start-Sleep 2; T 'بدء هادئ ثانٍ لا يفتح شيئًا' ([W]::Seen($q.Id).Count -eq 0)
Run1 $exe; $s = [Diagnostics.Stopwatch]::StartNew(); while ([W]::Seen($q.Id).Count -eq 0 -and $s.Elapsed.TotalSeconds -lt 40) { Start-Sleep -Milliseconds 50 }; T "كلمة «لحظة» تظهر بعد $([Math]::Round($s.Elapsed.TotalSeconds, 1)) ثانية" ($s.Elapsed.TotalSeconds -lt 2); Start-Sleep -Milliseconds 300; Shot 'moment'; while (![W]::Seen($q.Id).Where({ $r = $_.Split(' ')[1].Split(','); [int]$r[3] - [int]$r[1] -gt 110 }) -and $s.Elapsed.TotalSeconds -lt 40) { Start-Sleep -Milliseconds 200 }; T "الأيقونة تفتح النافذة ($([Math]::Round($s.Elapsed.TotalSeconds, 1)) ثانية أول مرة)" ([W]::Seen($q.Id).Count -ge 1); Start-Sleep 3; Shot 'panel'
$r = @([W]::Seen($q.Id))[0].Split(' ')[1].Split(','); T "تظهر في أعلى الشاشة ($($r -join ','))" ([int]$r[1] -lt 60)
[void][W]::PostMessage($bar, 0x112, [IntPtr]0xF020, [IntPtr]::Zero); Start-Sleep 1; T 'التصغير يعيدها إلى الشريط' ([W]::IsIconic($bar) -and [W]::Seen($q.Id).Count -eq 0)
$s.Restart(); [void][W]::PostMessage($bar, 0x112, [IntPtr]0xF120, [IntPtr]::Zero); while ([W]::Seen($q.Id).Count -eq 0 -and $s.Elapsed.TotalSeconds -lt 10) { Start-Sleep -Milliseconds 10 }; T "والنقر على أيقونتها يفتحها ($($s.ElapsedMilliseconds)ms)" ($s.ElapsedMilliseconds -lt 700)
$s.Restart(); [void][W]::PostMessage($bar, 0x112, [IntPtr]0xF020, [IntPtr]::Zero); Start-Sleep 1; Run1 $exe; while ([W]::Seen($q.Id).Count -eq 0 -and $s.Elapsed.TotalSeconds -lt 10) { Start-Sleep -Milliseconds 10 }; T 'وأيقونة سطح المكتب كذلك' ([W]::Seen($q.Id).Count -eq 1)
$q.Refresh(); "     الذاكرة والنافذة مفتوحة: $([int]($q.WorkingSet64 / 1MB)) ميجابايت"; T 'ما زال يعمل' (!$q.HasExited)
if (Test-Path $log) { 'السجل:'; Get-Content $log -Encoding utf8 | Select-Object -First 40 }
Stop-Process $q -Force; exit $bad
