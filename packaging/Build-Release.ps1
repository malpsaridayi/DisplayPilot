param(
    [Parameter(Mandatory = $true)] [string] $DotnetPath,
    [string] $OutputRoot
)

$ErrorActionPreference = 'Stop'
$projectRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (-not $OutputRoot) { $OutputRoot = Join-Path $projectRoot 'release' }
$OutputRoot = [System.IO.Path]::GetFullPath($OutputRoot)
if (-not (Test-Path -LiteralPath $DotnetPath -PathType Leaf)) { throw 'dotnet.exe bulunamadı.' }
$sdkList = & $DotnetPath --list-sdks
if ($LASTEXITCODE -ne 0 -or -not $sdkList) { throw '.NET 10 SDK gerekli.' }

[xml] $appProject = Get-Content -LiteralPath (Join-Path $projectRoot 'src\DisplayPilot.App\DisplayPilot.App.csproj')
$version = [string] $appProject.Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Uygulama sürümü geçersiz.' }

& $DotnetPath test (Join-Path $projectRoot 'DisplayPilot.sln') -c Release
if ($LASTEXITCODE -ne 0) { throw 'Testler başarısız.' }

New-Item -ItemType Directory -Path $OutputRoot -Force | Out-Null
$appPath = Join-Path $projectRoot 'src\DisplayPilot.App\DisplayPilot.App.csproj'
$recoveryPath = Join-Path $projectRoot 'src\DisplayPilot.Recovery\DisplayPilot.Recovery.csproj'
$portable = Join-Path $OutputRoot "DisplayPilot-$version-portable"
$framework = Join-Path $OutputRoot "DisplayPilot-$version-framework-dependent"

foreach ($entry in @(
    @{ Directory = $portable; SelfContained = 'true'; SingleFile = 'true' },
    @{ Directory = $framework; SelfContained = 'false'; SingleFile = 'false' }
)) {
    New-Item -ItemType Directory -Path $entry.Directory -Force | Out-Null
    foreach ($project in @($appPath, $recoveryPath)) {
        & $DotnetPath publish $project -c Release -r win-x64 `
            --self-contained $entry.SelfContained `
            "-p:PublishSingleFile=$($entry.SingleFile)" `
            -p:DebugType=none -p:DebugSymbols=false "-p:PathMap=$projectRoot=C:\src\DisplayPilot" `
            -o $entry.Directory
        if ($LASTEXITCODE -ne 0) { throw "Paketleme başarısız: $project" }
    }
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Install-DisplayPilot.ps1') -Destination $entry.Directory
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'KULLANIM.md') -Destination $entry.Directory
    Copy-Item -LiteralPath (Join-Path $projectRoot 'LICENSE') -Destination $entry.Directory
    foreach ($name in @('DisplayPilot.App.exe', 'DisplayPilot.Recovery.exe')) {
        if (-not (Test-Path -LiteralPath (Join-Path $entry.Directory $name) -PathType Leaf))
        { throw "Paket eksik: $name" }
    }
    $archive = $entry.Directory + '.zip'
    Compress-Archive -Path (Join-Path $entry.Directory '*') -DestinationPath $archive -Force
    Write-Host "Hazır: $archive"
}

# İsteğe bağlı: Inno Setup 6 kuruluysa kurulum sihirbazını da üretir.
$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if ($iscc) {
    & $iscc "/DSourceDir=$portable" "/DAppVersion=$version" "/O$OutputRoot" (Join-Path $PSScriptRoot 'DisplayPilot.iss')
    if ($LASTEXITCODE -ne 0) { throw 'Kurulum sihirbazı derlenemedi.' }
    Write-Host "Hazır: $OutputRoot\DisplayPilot-$version-setup.exe"
} else { Write-Host 'Inno Setup 6 bulunamadı; kurulum sihirbazı atlandı.' }
