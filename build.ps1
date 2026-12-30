# Baut AkkuSaver.exe mit dem in Windows enthaltenen C#-Compiler (.NET Framework 4.x).
# Aufruf:  powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$src = Join-Path $root 'src'
$out = Join-Path $root 'AkkuSaver.exe'

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path $csc)) {
    throw 'csc.exe (.NET Framework 4.x) wurde nicht gefunden.'
}

$icon = Join-Path $src 'AkkuSaver.ico'
if (-not (Test-Path $icon)) {
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'tools\make-icon.ps1')
    if ($LASTEXITCODE -ne 0) { throw 'Icon konnte nicht erzeugt werden.' }
}

$cscArgs = @(
    '/nologo',
    '/target:winexe',
    '/platform:x64',
    '/optimize+',
    '/codepage:65001',
    "/out:$out",
    "/win32icon:$icon",
    "/win32manifest:$(Join-Path $src 'app.manifest')",
    '/r:System.dll',
    '/r:System.Core.dll',
    '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll',
    '/r:System.Management.dll',
    (Join-Path $src 'ChargeContracts.cs'),
    (Join-Path $src 'DellChargeController.cs'),
    (Join-Path $src 'UniversalChargeControllers.cs'),
    (Join-Path $src 'ClevoDchuChargeController.cs'),
    (Join-Path $src 'UniversalMainForm.cs'),
    (Join-Path $src 'AkkuSaver.cs')
)

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) {
    throw "Kompilierung fehlgeschlagen (Exitcode $LASTEXITCODE)."
}
Write-Output ("Erstellt: " + $out)
