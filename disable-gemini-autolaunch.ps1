$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$geminiExe = Join-Path $env:LOCALAPPDATA 'Google\Gemini\Gemini.exe'
$backupDir = Join-Path $root 'backup'
$ws = New-Object -ComObject WScript.Shell

$candidates = @(
    @{ Path = (Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\Gemini.lnk'); Backup = 'StartMenu_Gemini.lnk' },
    @{ Path = (Join-Path $env:USERPROFILE 'Desktop\Gemini.lnk'); Backup = 'Desktop_Gemini.lnk' }
)

foreach ($item in $candidates) {
    $lnkPath = $item.Path
    $bakPath = Join-Path $backupDir $item.Backup
    if (Test-Path $bakPath) {
        Copy-Item -LiteralPath $bakPath -Destination $lnkPath -Force
        Write-Host "Restored original shortcut from backup: $lnkPath"
    }
    elseif (Test-Path $lnkPath) {
        $sc = $ws.CreateShortcut($lnkPath)
        if (Test-Path $geminiExe) {
            $sc.TargetPath = $geminiExe
            $sc.WorkingDirectory = Split-Path -Parent $geminiExe
            $sc.IconLocation = "$geminiExe,0"
        }
        $sc.Arguments = ''
        $sc.Save()
        Write-Host "Reset shortcut to official Gemini: $lnkPath"
    }
}

$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
if (Test-Path $runKey) {
    Remove-ItemProperty -Path $runKey -Name 'GeminiWallpaperCompanion' -ErrorAction SilentlyContinue
    Write-Host "Removed GeminiWallpaperCompanion from Run registry."
}

Write-Host "Restored official Gemini launch behavior."
exit 0
