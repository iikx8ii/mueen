# Installs Claude Code from Anthropic if needed, then signs in with the owner's account.
$ErrorActionPreference = 'Stop'
$host.UI.RawUI.WindowTitle = 'Mueen - Claude'
try {
  $exe = Join-Path $env:USERPROFILE '.local\bin\claude.exe'
  $cmd = Get-Command claude -ErrorAction SilentlyContinue
  if (-not (Test-Path $exe) -and -not $cmd) { Write-Host '1/2  Installing Claude...' -ForegroundColor Cyan; Invoke-RestMethod https://claude.ai/install.ps1 | Invoke-Expression }
  if (-not (Test-Path $exe)) { $exe = (Get-Command claude).Source }
  Write-Host '2/2  Sign in with your Claude account in the browser window.' -ForegroundColor Cyan
  & $exe auth login
  Write-Host ''; Write-Host 'Done. You can close this window.' -ForegroundColor Green
} catch { Write-Host $_ -ForegroundColor Red; Write-Host 'Something went wrong. Check the internet connection and try again.' }
Read-Host 'Press Enter to close'
