$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$fxDir = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$wpfDir = Join-Path $fxDir 'WPF'

if (-not (Test-Path $csc)) {
    Write-Error "C# compiler not found at $csc"
    exit 1
}

$distDir = Join-Path $root 'dist'
if (-not (Test-Path $distDir)) {
    New-Item -ItemType Directory -Force -Path $distDir | Out-Null
}

$outExe = Join-Path $distDir 'GeminiWallpaper.exe'
$manifest = Join-Path $root 'app.manifest'
$sources = Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' | ForEach-Object { $_.FullName }

$refs = @(
    (Join-Path $fxDir 'System.dll'),
    (Join-Path $fxDir 'System.Core.dll'),
    (Join-Path $fxDir 'System.Drawing.dll'),
    (Join-Path $fxDir 'System.Windows.Forms.dll'),
    (Join-Path $fxDir 'System.Web.Extensions.dll'),
    (Join-Path $fxDir 'System.Xaml.dll'),
    (Join-Path $wpfDir 'PresentationCore.dll'),
    (Join-Path $wpfDir 'WindowsBase.dll')
)

$argsList = @(
    '/nologo',
    '/platform:x64',
    '/target:winexe',
    '/optimize+',
    '/unsafe',
    '/codepage:65001',
    "/win32manifest:$manifest",
    "/out:$outExe"
)

foreach ($r in $refs) {
    $argsList += "/reference:$r"
}
foreach ($s in $sources) {
    $argsList += $s
}

Write-Host "Building $outExe ..."
& $csc @argsList
if ($LASTEXITCODE -ne 0) {
    Write-Error "csc.exe failed with exit code $LASTEXITCODE"
    exit $LASTEXITCODE
}

Write-Host "Build succeeded: $outExe"
exit 0
