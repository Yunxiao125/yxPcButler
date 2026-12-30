$ErrorActionPreference = "Stop"
$mobileDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$repoRoot = Split-Path -Parent $mobileDir
Set-Location $mobileDir

$version = "1.2.7"
$jdkHome = "D:\android-sdk\jdk-17\jdk-17.0.21.1+2"
$sdkHome = "D:\android-sdk"
$gradleBat = Get-ChildItem "$env:USERPROFILE\.gradle\wrapper\dists\gradle-8.2.1-all" -Recurse -Filter "gradle.bat" -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty FullName
if (-not $gradleBat) {
  $gradleBat = Get-ChildItem "$env:USERPROFILE\.gradle\wrapper\dists\gradle-8.11.1-all" -Recurse -Filter "gradle.bat" -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty FullName
}
if (-not $gradleBat) { throw "Cannot locate gradle.bat under $env:USERPROFILE\.gradle\wrapper\dists" }

$env:JAVA_HOME = $jdkHome
$env:ANDROID_HOME = $sdkHome
$env:ANDROID_SDK_ROOT = $sdkHome
$env:PATH = "$jdkHome\bin;$sdkHome\platform-tools;$env:PATH"

$lp = "sdk.dir=" + ($sdkHome -replace "\\", "\\")
[IO.File]::WriteAllText((Join-Path $mobileDir "local.properties"), $lp, [Text.Encoding]::ASCII)

$ks = Join-Path $mobileDir "yx-release.jks"
if (-not (Test-Path $ks)) {
  & "$jdkHome\bin\keytool.exe" -genkeypair -v -keystore $ks -storetype PKCS12 `
    -keyalg RSA -keysize 2048 -validity 10000 -alias yxbutler `
    -storepass yunxiao_pc_butler -keypass yunxiao_pc_butler `
    -dname "CN=Yunxiao, OU=yxPcButler, O=Yunxiao, L=Shanghai, C=CN"
  if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

& $gradleBat --no-daemon assembleRelease
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$apkSrc = Join-Path $mobileDir "app\build\outputs\apk\release\app-release.apk"
if (-not (Test-Path $apkSrc)) { throw "APK build output missing: $apkSrc" }

$distDir = Join-Path $repoRoot "dist"
New-Item $distDir -ItemType Directory -Force | Out-Null
$apkDst = Join-Path $distDir "yxPcButler Mobile $version.apk"
Copy-Item $apkSrc $apkDst -Force

$apksigner = Join-Path $sdkHome "build-tools\34.0.0\apksigner.bat"
if (Test-Path $apksigner) {
  & $apksigner verify --print-certs $apkDst
  if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
Write-Host "Built Android APK -> $apkDst ($((Get-Item $apkDst).Length) bytes)"
