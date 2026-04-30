$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$out = Join-Path $root "bin\TokenWatch.exe"
$src = @(
  (Join-Path $root "src\Program.cs"),
  (Join-Path $root "src\TokenWatchForm.cs")
)
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (!(Test-Path $csc)) {
  throw "Could not find the .NET Framework C# compiler at $csc"
}
$icon = Join-Path $root "assets\tokan-gas-meter.ico"
$iconArg = if (Test-Path $icon) { "/win32icon:$icon" } else { "" }
& $csc /nologo /target:winexe /platform:anycpu /out:$out /reference:System.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll $iconArg $src
if ($LASTEXITCODE -ne 0) {
  throw "Build failed."
}
Write-Host "Built $out"
