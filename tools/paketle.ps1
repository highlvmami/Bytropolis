<#
Kurulum paketini üretir: uygulama + başlatıcı -> Velopack paketi -> sihirbaz.
Yayın iş akışı da bunu çalıştırır. Sürüm Directory.Build.props dosyasından gelir.
-Trial: yerel klasörden güncelleme deneyebilen, yayımlanmayan paket.
#>
param([string]$Out = "artifacts/paket", [string]$Version, [switch]$Trial, [string]$AppDir, [switch]$NoSetup)
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)
if (-not $Version) { $Version = ([xml](Get-Content Directory.Build.props -Raw)).SelectSingleNode('//Version').InnerText }
if ($Version -notmatch '^\d+\.\d+\.\d+') { throw 'Sürüm numarası okunamadı' }
function Invoke-Step { param([string]$Name, [scriptblock]$Do) Write-Host "== $Name"; & $Do; if ($LASTEXITCODE) { throw "$Name tamamlanamadı ($LASTEXITCODE)" } }

if (-not $AppDir) {
    $AppDir = "artifacts/uygulama-$Version"
    if (Test-Path $AppDir) { Remove-Item $AppDir -Recurse -Force }
    Invoke-Step 'Uygulama' { dotnet publish src/Bytropolis.App -c Release -r win-x64 --self-contained -p:PublishReadyToRun=true -p:DebugType=none -p:Version=$Version -p:TrialFeed=$($Trial.IsPresent) -o $AppDir -v q --nologo }
    Invoke-Step 'Başlatıcı' { dotnet build src/Bytropolis.Launcher -c Release -p:Version=$Version -v q --nologo }
    Copy-Item src/Bytropolis.Launcher/bin/Release/net48/Bytropolis.exe $AppDir
}
New-Item -ItemType Directory -Force $Out | Out-Null
$notes = Join-Path $Out 'notlar.md'
$log = (Get-Content CHANGELOG.md -Raw -Encoding UTF8) -replace "`r", ''
$found = [regex]::Match($log, "(?ms)^## \[$([regex]::Escape($Version))\][^\n]*\n(.*?)(?=^## \[|\z)")
if (-not $found.Success) { $found = [regex]::Match($log, "(?ms)^## \[[^\d][^\n]*\n(.*?)(?=^## \[|\z)") }
[IO.File]::WriteAllText((Join-Path (Get-Location) $notes), $found.Groups[1].Value.Trim() + "`n")

Invoke-Step 'Araç' { dotnet tool restore }
# Ana program başlatıcıdır, Velopack çağrılarını o yanıtlar; bu yüzden .NET denetimi atlanır. Kısayolları sihirbaz kurar.
Invoke-Step 'Paket' { dotnet vpk pack --packId Bytropolis --packVersion $Version --packDir $AppDir --mainExe Bytropolis.exe --packTitle Bytropolis --packAuthors 'Muhammet Oruçoğlu' --icon src/Bytropolis.App/Assets/bytropolis.ico --releaseNotes $notes --shortcuts None --noPortable --skipVeloAppCheck --outputDir $Out }
if ($NoSetup) { return }
$payload = (Resolve-Path (Join-Path $Out 'Bytropolis-win-Setup.exe')).Path
$size = (Get-ChildItem $AppDir -Recurse -File | Measure-Object Length -Sum).Sum
Invoke-Step 'Sihirbaz' { dotnet build src/Bytropolis.Setup -c Release -p:Version=$Version "-p:Payload=$payload" -p:InstalledBytes=$size -v q --nologo }
Copy-Item src/Bytropolis.Setup/bin/Release/net48/Bytropolis-Setup.exe $Out
Remove-Item $payload
Get-ChildItem $Out -File | Select-Object Name, Length
