param([string]$OutName = "MacintoshWallpaper.exe")
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$outExe = Join-Path $root $OutName
$outScr = Join-Path $root "MacintoshWallpaper.scr"
$oldExe = Join-Path $root "MacintoshWallpaper.old.exe"
$oldScr = Join-Path $root "MacintoshWallpaper.old.scr"

Remove-Item -Force (Join-Path $root "MacintoshWallpaper_v4.exe") -ErrorAction SilentlyContinue
Remove-Item -Force $oldExe -ErrorAction SilentlyContinue
Remove-Item -Force $oldScr -ErrorAction SilentlyContinue

if ((Test-Path $outExe) -and ($OutName -eq "MacintoshWallpaper.exe")) {
    try {
        Remove-Item -Force $outExe -ErrorAction Stop
    } catch {
        Move-Item -Force $outExe $oldExe
    }
}

$ico = Join-Path $root "assets\macintosh.ico"
$pak = Join-Path $root "assets\macintosh.bin"

& $csc /nologo /target:winexe /platform:x64 /optimize+ /unsafe+ `
    "/win32icon:$ico" `
    "/resource:$pak,Macintosh.Bin" `
    "/out:$outExe" `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
    (Join-Path $root "src\Assets.cs") `
    (Join-Path $root "src\ColorPalettes.cs") `
    (Join-Path $root "src\SceneDirector.cs") `
    (Join-Path $root "src\D3D11Renderer.cs") `
    (Join-Path $root "src\LockScreenBridge.cs") `
    (Join-Path $root "src\AppConfig.cs") `
    (Join-Path $root "src\DesktopHost.cs") `
    (Join-Path $root "src\SettingsForm.cs") `
    (Join-Path $root "src\Program.cs")

if ($LASTEXITCODE -ne 0) { throw "csc compilation failed with exit code $LASTEXITCODE" }
if ($OutName -eq "MacintoshWallpaper.exe") {
    try {
        Copy-Item -Force $outExe $outScr -ErrorAction Stop
    } catch {
        Move-Item -Force $outScr $oldScr -ErrorAction SilentlyContinue
        Copy-Item -Force $outExe $outScr
    }
}
Write-Host "Successfully built:"
Write-Host "  -> $outExe"
Write-Host "  -> $outScr"
