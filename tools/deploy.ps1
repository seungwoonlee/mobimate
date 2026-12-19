# 웹앱 최종 빌드본을 V:\workspace\MobiMate 바로 아래에 둔다 (항상 덮어쓰기). 실행 중이면 종료하고, 배포 뒤 다시 실행한다.
#   사용: powershell -File tools\deploy.ps1 [-NoLaunch]
# 숙제 앱(hw)은 2026-12-19부터 개발·배포를 멈췄다: 웹앱이 릴리스 수준이 되면 웹앱을 따라 다시 만든다. 그때까지 빌드도 막아 둔다.
param([ValidateSet('all','web')][string]$Only = 'all', [switch]$NoLaunch)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$out  = 'V:\workspace\MobiMate'
$tmp  = Join-Path $env:TEMP ('mm-publish-' + [guid]::NewGuid().ToString('N'))

function Publish($name, $proj, $files) {
    Get-Process $name -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Milliseconds 800
    $dir = Join-Path $tmp $name
    dotnet publish (Join-Path $repo $proj) -c Release -o $dir --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "$name 게시 실패" }
    foreach ($f in $files) { Copy-Item (Join-Path $dir $f) (Join-Path $out $f) -Force }
    Write-Host "$name -> $out\$($files[0])"
}

if ($Only -in 'all','web') { Publish 'MobiMateWeb' 'web\src\MobiMate.Web' @('MobiMateWeb.exe','allow-lan-firewall.bat') }
Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue

if (-not $NoLaunch) {
    if ($Only -in 'all','web') { Start-Process (Join-Path $out 'MobiMateWeb.exe') -WorkingDirectory $out }
}
