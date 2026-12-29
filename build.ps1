$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

$version = "1.2.0"
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$wpf = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF"
New-Item build\out, build\res_cache, dist -ItemType Directory -Force | Out-Null

function Compress-ToGz($srcPath, $gzPath) {
  $fullSrc = if ([IO.Path]::IsPathRooted($srcPath)) { $srcPath } else { Join-Path $root $srcPath }
  $fullGz = if ([IO.Path]::IsPathRooted($gzPath)) { $gzPath } else { Join-Path $root $gzPath }
  if (-not (Test-Path $fullSrc)) { throw "Missing asset: $fullSrc" }
  if (-not (Test-Path $fullGz) -or ((Get-Item $fullSrc).LastWriteTime -gt (Get-Item $fullGz).LastWriteTime)) {
    $inFs = [IO.File]::OpenRead($fullSrc)
    $outFs = [IO.File]::Create($fullGz)
    $gz = New-Object IO.Compression.GZipStream($outFs, [IO.Compression.CompressionLevel]::Optimal)
    $inFs.CopyTo($gz)
    $gz.Dispose(); $outFs.Dispose(); $inFs.Dispose()
  }
}

$resArgs = @(
  "/resource:build\icon.ico,icon.ico",
  "/resource:build\logo.png,logo.png",
  "/resource:build\icon-192.png,icon-192.png",
  "/resource:build\icon-512.png,icon-512.png",
  "/resource:build\fonts\hp-brush.woff2,hp-brush.woff2"
)

# GZip-compress embedded fonts
foreach ($fn in @("hp-en.ttf", "hp-brush.ttf", "hp-cn.ttf", "hp-xiaowei.ttf", "hp-en.woff2")) {
  $src = Join-Path "build\fonts" $fn
  $gz = Join-Path "build\res_cache" "$fn.gz"
  Compress-ToGz $src $gz
  $resArgs += "/resource:$gz,$fn.gz"
}

# GZip-compress embedded Mobile PWA shell
foreach ($pair in @(
  @("pwa\index.html", "pwa_index.html.gz"),
  @("pwa\manifest.json", "pwa_manifest.json.gz"),
  @("pwa\sw.js", "pwa_sw.js.gz")
)) {
  $src = $pair[0]
  $resName = $pair[1]
  $gz = Join-Path "build\res_cache" $resName
  Compress-ToGz $src $gz
  $resArgs += "/resource:$gz,$resName"
}

$sources = @(
  "src\AssemblyInfo.cs",
  "src\Win32.cs",
  "src\Models.cs",
  "src\GlowText.cs",
  "src\QrEncoder.cs",
  "src\TelemetryEngine.cs",
  "src\SystemButler.cs",
  "src\RemoteAndTransfer.cs",
  "src\ProtectionAndTools.cs",
  "src\LanServer.cs",
  "src\MainWindow.cs",
  "src\Program.cs"
)

& $csc /nologo /target:winexe /platform:x64 /optimize+ `
  "/win32icon:build\icon.ico" `
  "/win32manifest:src\app.manifest" `
  @resArgs `
  "/out:build\out\yxPcButler.exe" `
  "/r:$wpf\PresentationFramework.dll" `
  "/r:$wpf\PresentationCore.dll" `
  "/r:$wpf\WindowsBase.dll" `
  "/r:System.Xaml.dll" `
  "/r:System.Drawing.dll" `
  "/r:System.Windows.Forms.dll" `
  "/r:System.Web.Extensions.dll" `
  "/r:Microsoft.VisualBasic.dll" `
  @sources

if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$portablePath = "dist\yxPcButler $version.exe"
Copy-Item "build\out\yxPcButler.exe" $portablePath -Force

# Update Desktop shortcut
try {
  $desktopDir = [Environment]::GetFolderPath("Desktop")
  if ($desktopDir -and (Test-Path $desktopDir)) {
    $fullPortable = (Resolve-Path $portablePath).Path
    $lnkPath = Join-Path $desktopDir "yxPcButler.lnk"
    $ws = New-Object -ComObject WScript.Shell
    $sc = $ws.CreateShortcut($lnkPath)
    $sc.TargetPath = $fullPortable
    $sc.WorkingDirectory = Split-Path -Parent $fullPortable
    $sc.IconLocation = "$fullPortable,0"
    $sc.Description = "云霄电脑管家 v$version"
    $sc.Save()
    Write-Host "Updated Desktop shortcut -> $fullPortable"
  }
} catch {
  Write-Warning "Failed to update Desktop shortcut: $_"
}

# Build NSIS Setup Installer if available
$makensis = Get-ChildItem "$env:LOCALAPPDATA\electron-builder\Cache\nsis" -Recurse -Filter "makensis.exe" -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty FullName
if (-not $makensis) {
  $cmd = Get-Command makensis.exe -ErrorAction SilentlyContinue
  if ($cmd) { $makensis = $cmd.Source }
}
if ($makensis) {
  & $makensis /V2 build\installer.nsi
  if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
} else {
  Write-Warning "makensis.exe not found; skipped Setup installer"
}

Get-ChildItem dist | Select-Object Name, Length
