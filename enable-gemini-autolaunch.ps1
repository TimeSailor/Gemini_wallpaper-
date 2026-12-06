$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$companionExe = Join-Path $root 'dist\GeminiWallpaper.exe'
$geminiExe = Join-Path $env:LOCALAPPDATA 'Google\Gemini\Gemini.exe'
$backupDir = Join-Path $root 'backup'

if (-not (Test-Path $companionExe)) {
    Write-Error "GeminiWallpaper.exe not found at $companionExe. Please run build.ps1 first."
    exit 1
}

if (-not (Test-Path $backupDir)) {
    New-Item -ItemType Directory -Force -Path $backupDir | Out-Null
}

$ws = New-Object -ComObject WScript.Shell
$candidates = @(
    @{ Path = (Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\Gemini.lnk'); Backup = 'StartMenu_Gemini.lnk' },
    @{ Path = (Join-Path $env:USERPROFILE 'Desktop\Gemini.lnk'); Backup = 'Desktop_Gemini.lnk' }
)

$updatedCount = 0
foreach ($item in $candidates) {
    $lnkPath = $item.Path
    if (Test-Path $lnkPath) {
        $bakPath = Join-Path $backupDir $item.Backup
        if (-not (Test-Path $bakPath)) {
            Copy-Item -LiteralPath $lnkPath -Destination $bakPath -Force
            Write-Host "Backed up original shortcut: $bakPath"
        }

        $sc = $ws.CreateShortcut($lnkPath)
        $sc.TargetPath = $companionExe
        $sc.Arguments = '--launch-gemini'
        $sc.WorkingDirectory = Split-Path -Parent $companionExe
        if (Test-Path $geminiExe) {
            $sc.IconLocation = "$geminiExe,0"
        }
        $sc.Save()
        Write-Host "Updated shortcut: $lnkPath -> $companionExe --launch-gemini"
        $updatedCount++
    }
}

$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
if (Test-Path $runKey) {
    $runVal = "`"$companionExe`" --silent"
    Set-ItemProperty -Path $runKey -Name 'GeminiWallpaperCompanion' -Value $runVal
    Write-Host "Enabled silent autostart in Run registry: $runVal"
}

Write-Host "Done. Updated $updatedCount shortcut(s)."
exit 0
