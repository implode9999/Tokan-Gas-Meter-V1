$ErrorActionPreference = "Stop"

Get-Process TokenWatch -ErrorAction SilentlyContinue | Stop-Process -Force

$startup = [Environment]::GetFolderPath("Startup")
$shortcutPath = Join-Path $startup "Token Watch.lnk"
if (Test-Path $shortcutPath) {
  Remove-Item -LiteralPath $shortcutPath -Force
  Write-Host "Removed startup shortcut: $shortcutPath"
}
else {
  Write-Host "Startup shortcut was not present."
}

Write-Host "Token Watch has been stopped and removed from Windows Startup."
