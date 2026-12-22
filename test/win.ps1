# تثبيت صامت على ويندوز، ثم: هل يبدأ ساكنًا؟ وهل تفتح النافذة عند الطلب؟ لا يحتاج إلى وورد
$ErrorActionPreference = 'Stop'; New-Item -ItemType Directory -Force shots | Out-Null; $bad = 0
function T($n, $ok, $d = '') { if ($ok) { "  نجح  $n" } else { "**فشل** $n  <<$d>>"; $script:bad++ } }
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type @'
using System; using System.Collections.Generic; using System.Text; using System.Runtime.InteropServices;
public static class W { delegate bool F(IntPtr h, IntPtr l); [DllImport("user32.dll")] static extern bool EnumWindows(F f, IntPtr l); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h); [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint p); [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, int[] r); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  public static string[] Seen(uint pid) { var l = new List<string>(); EnumWindows((h, _) => { uint p; GetWindowThreadProcessId(h, out p); var r = new int[4]; if ((pid == 0 || p == pid) && IsWindowVisible(h) && GetWindowRect(h, r) && r[0] > -30000 && r[2] - r[0] > 60 && r[3] - r[1] > 40) { var s = new StringBuilder(99); GetClassName(h, s, 99); if (pid != 0 || s.ToString().Contains("Console")) l.Add(s + " " + string.Join(",", r)); } return true; }, IntPtr.Zero); return l.ToArray(); } }
'@
# -Wait ينتظر ما شغّله البرنامج أيضًا، فننتظر البرنامج وحده
function Run1($f, $a) { $x = if ($a) { Start-Process $f -ArgumentList $a -PassThru } else { Start-Process $f -PassThru }; if (!$x.WaitForExit(90000)) { T "$f انتهى" $false } }
function Shot($n) { $b = [Windows.Forms.SystemInformation]::VirtualScreen; $i = New-Object Drawing.Bitmap $b.Width, $b.Height; $g = [Drawing.Graphics]::FromImage($i); try { $g.CopyFromScreen($b.Location, [Drawing.Point]::Empty, $b.Size); $i.Save("$PWD/shots/$n.png") } catch { "لا صورة: $_" } finally { $g.Dispose(); $i.Dispose() } }
$log = "$env:LOCALAPPDATA\Mueen\log.txt"; $black = [W]::Seen(0).Count
Run1 (Resolve-Path dist/Mueen-Setup.exe).Path '/S'; Start-Sleep 6
$p = @(Get-Process Mueen -ErrorAction SilentlyContinue); T 'التثبيت الصامت يشغّل مُعين نسخة واحدة' ($p.Count -eq 1) "$($p.Count)"; if (!$p) { if (Test-Path $log) { Get-Content $log -Encoding utf8 }; exit 1 }
$q = $p[0]; T 'يبدأ ساكنًا: لا نافذة' ([W]::Seen($q.Id).Count -eq 0) ([W]::Seen($q.Id) -join '; '); T 'ولا نافذة سوداء' ([W]::Seen(0).Count -le $black) ([W]::Seen(0) -join '; ')
$q.Refresh(); $mb = [int]($q.WorkingSet64 / 1MB); $web = @(Get-Process msedgewebview2 -ErrorAction SilentlyContinue).Count; T "خفيف وهو ساكن: $mb ميجابايت، ومكوّنات العرض $web" ($mb -lt 120 -and $web -eq 0)
$c0 = $q.TotalProcessorTime.TotalMilliseconds; Start-Sleep 10; $q.Refresh(); $c = $q.TotalProcessorTime.TotalMilliseconds - $c0; T "المعالج في عشر ثوان: $([int]$c) جزءًا من الألف من الثانية" ($c -lt 400)
$run = (Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run').Mueen; T 'يعمل مع بدء الجهاز بهدوء' ($run -like '*--quiet*') "$run"
$exe = "$env:LOCALAPPDATA\Programs\Mueen\Mueen.exe"; Run1 $exe '--quiet'; Start-Sleep 2; T 'بدء هادئ ثانٍ لا يفتح شيئًا' ([W]::Seen($q.Id).Count -eq 0)
Run1 $exe; $s = [Diagnostics.Stopwatch]::StartNew(); while ([W]::Seen($q.Id).Count -eq 0 -and $s.Elapsed.TotalSeconds -lt 40) { Start-Sleep -Milliseconds 50 }; T "كلمة «لحظة» تظهر بعد $([Math]::Round($s.Elapsed.TotalSeconds, 1)) ثانية" ($s.Elapsed.TotalSeconds -lt 2); Start-Sleep -Milliseconds 300; Shot 'moment'; while (![W]::Seen($q.Id).Where({ $r = $_.Split(' ')[1].Split(','); [int]$r[3] - [int]$r[1] -gt 200 }) -and $s.Elapsed.TotalSeconds -lt 40) { Start-Sleep -Milliseconds 200 }; T "الأيقونة تفتح النافذة ($([Math]::Round($s.Elapsed.TotalSeconds, 1)) ثانية أول مرة)" ([W]::Seen($q.Id).Count -ge 1); Start-Sleep 3; Shot 'panel'
$q.Refresh(); "     الذاكرة والنافذة مفتوحة: $([int]($q.WorkingSet64 / 1MB)) ميجابايت"; T 'ما زال يعمل' (!$q.HasExited)
foreach ($n in 'moment', 'panel') { if (Test-Path "shots/$n.png") { $i = [Drawing.Image]::FromFile("$PWD/shots/$n.png"); $j = New-Object Drawing.Bitmap $i, ([int]($i.Width * .8)), ([int]($i.Height * .8)); $m = New-Object IO.MemoryStream; $j.Save($m, [Drawing.Imaging.ImageFormat]::Jpeg); $b = [Convert]::ToBase64String($m.ToArray()); for ($k = 0; $k -lt $b.Length; $k += 3000) { "SHOT $n " + $b.Substring($k, [Math]::Min(3000, $b.Length - $k)) } } }
if (Test-Path $log) { 'السجل:'; Get-Content $log -Encoding utf8 | Select-Object -First 40 }
Stop-Process $q -Force; exit $bad
