param(
    [string] $Destination = (Join-Path $env:LOCALAPPDATA 'Programs\DisplayPilot'),
    [switch] $NoShortcut
)

$ErrorActionPreference = 'Stop'
$source = [System.IO.Path]::GetFullPath($PSScriptRoot)
$Destination = [System.IO.Path]::GetFullPath($Destination)
if (-not (Test-Path -LiteralPath (Join-Path $source 'DisplayPilot.App.exe') -PathType Leaf) -or
    -not (Test-Path -LiteralPath (Join-Path $source 'DisplayPilot.Recovery.exe') -PathType Leaf))
{ throw 'Uygulama ve kurtarma EXE dosyaları aynı klasörde olmalı.' }
if (Get-Process -Name 'DisplayPilot.App' -ErrorAction SilentlyContinue)
{ throw 'Önce DisplayPilot tepsi simgesi > Çıkış yoluyla uygulamayı kapatın, sonra kurulumu tekrar çalıştırın.' }

New-Item -ItemType Directory -Path $Destination -Force | Out-Null
if ($source -ne $Destination) {
    Get-ChildItem -LiteralPath $source -File | ForEach-Object {
        if ($_.Name -ne 'Install-DisplayPilot.ps1')
        { Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $Destination $_.Name) -Force }
    }
}

$appExe = Join-Path $Destination 'DisplayPilot.App.exe'
$shell = New-Object -ComObject WScript.Shell
if (-not $NoShortcut) {
    $startMenu = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs'
    $linkPath = Join-Path $startMenu 'DisplayPilot.lnk'
    $shortcut = $shell.CreateShortcut($linkPath)
    $shortcut.TargetPath = $appExe
    $shortcut.WorkingDirectory = $Destination
    $shortcut.Description = 'DisplayPilot ekran profilleri'
    $shortcut.Save()
}

$settingsPath = Join-Path $env:LOCALAPPDATA 'DisplayPilot\ui-settings.json'
$startWithWindows = $false
if (Test-Path -LiteralPath $settingsPath) {
    try {
        $settings = Get-Content -LiteralPath $settingsPath -Raw | ConvertFrom-Json
        $startWithWindows = $settings.StartWithWindows -eq $true
    }
    catch { Write-Warning 'Başlangıç tercihi okunamadı; uygulama içinden yeniden etkinleştirebilirsiniz.' }
}
$startupLink = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\Startup\DisplayPilot Auto Start.lnk'
if ($startWithWindows) {
    $startup = $shell.CreateShortcut($startupLink)
    $startup.TargetPath = $appExe
    $startup.Arguments = '--startup'
    $startup.WorkingDirectory = $Destination
    $startup.Description = 'DisplayPilot tepside başlat'
    $startup.Save()
}
elseif (Test-Path -LiteralPath $startupLink) {
    Remove-Item -LiteralPath $startupLink
}
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
if (Get-ItemProperty -Path $runKey -Name 'DisplayPilot' -ErrorAction SilentlyContinue) {
    Remove-ItemProperty -Path $runKey -Name 'DisplayPilot'
}

Write-Host "DisplayPilot kuruldu: $appExe"
Write-Host 'Açmak için Başlat menüsünde DisplayPilot arayın.'
