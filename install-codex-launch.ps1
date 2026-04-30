$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$exe = Join-Path $root "bin\TokenWatch.exe"
if (!(Test-Path $exe)) {
  throw "TokenWatch.exe was not found at $exe. Re-download the full package and try again."
}

$startup = [Environment]::GetFolderPath("Startup")
$shortcutPath = Join-Path $startup "Token Watch.lnk"
$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut($shortcutPath)
$shortcut.TargetPath = $exe
$shortcut.WorkingDirectory = $root
$shortcut.WindowStyle = 1
$shortcut.Description = "Token Watch for Codex"
$shortcut.Save()

Get-Process TokenWatch -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Process -FilePath $exe -WorkingDirectory $root
Write-Host "Installed startup shortcut: $shortcutPath"
Write-Host "Token Watch is running now and will open when Windows signs in. If Codex is opened from that session, it will follow the current Codex logs."
