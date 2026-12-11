<#
  Baut das signierte Programmpaket GSM-Kurswahl-<Version>.zip aus dem committeten Stand, nach den Tests.
  Beide Programme sind selbstenthaltend, auf den Rechnern muss keine .NET-Laufzeit installiert sein.
  Nötig ist der Signaturschlüssel dieses Baurechners (einmalig scripts\update\New-Signaturschluessel.ps1).
  Verfahren: docs/BETRIEB.md und docs/aktualisierung.md im Repo Anmeldung-Klasse5. scripts/update enthält unveränderte
  Kopien der gemeinsamen Skripte von dort, eigen sind nur programm.json, einrichtung.json und Einrichten-Freigabe.ps1.
#>
param(
    # Ablage, auf dem Baurechner T:\Softwareupdates\GSM-Kurswahl
    [string]$Ziel = '',
    # Zusätzlich den Ordner für die Ersteinrichtung des Servers bereitlegen.
    [switch]$Einrichtung,
    [string]$Schluesselordner = (Join-Path $env:USERPROFILE '.gsm-signatur'),
    # Optional replacement for the checked-in GSM schulvorgaben.json next to the teacher program.
    [string]$Schulvorgaben = '',
    # Nur für Versuche, nicht für den Server.
    [switch]$OhneTests
)
$ErrorActionPreference = 'Stop'
$env:AVALONIA_TELEMETRY_OPTOUT = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$repo = Split-Path $PSScriptRoot -Parent
$skripte = Join-Path $PSScriptRoot 'update'
if (-not $Ziel) { $Ziel = Join-Path $repo 'artifacts/releases' }
$bau = Join-Path ([IO.Path]::GetTempPath()) ('gsm-kw-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
Push-Location $repo
try {
    # Auch neue, noch nicht aufgenommene Dateien zählen: Der Compiler nähme sie sonst unbemerkt mit ins Paket.
    if (git status --porcelain) { throw 'Nicht committete Änderungen vorhanden. Erst committen, die Versionsnummer zählt Commits.' }
    if (-not (Test-Path -LiteralPath (Join-Path $Schluesselordner 'signaturschluessel.dpapi'))) { throw "Kein Signaturschlüssel in $Schluesselordner. Einmalig scripts\update\New-Signaturschluessel.ps1 ausführen." }
    # Weicht eine Kopie vom gemeinsamen Verfahren ab, nicht bauen. Ohne das andere Repo entfällt die Prüfung.
    $vorlage = Join-Path (Split-Path $repo -Parent) 'Anmeldung-Klasse5\scripts\update'
    if (Test-Path -LiteralPath $vorlage) {
        foreach ($datei in 'Update-GsmProgramm.ps1', 'Aktualisieren.cmd', 'New-Signaturschluessel.ps1', 'New-Updatepaket.ps1', 'Einrichten.cmd') {
            $texte = @($vorlage, $skripte | ForEach-Object { [IO.File]::ReadAllText((Join-Path $_ $datei)).Replace("`r`n", "`n") })
            if ($texte[0] -cne $texte[1]) { throw "scripts/update/$datei weicht von der Vorlage in Anmeldung-Klasse5 ab. Bitte abgleichen." }
        }
    }
    if (-not $OhneTests) { & "$PSScriptRoot/Test.ps1" -LockedMode }

    New-Item -ItemType Directory -Path $bau | Out-Null
    foreach ($app in @('StudentApp', 'TeacherApp')) {
        & dotnet publish "src/GsmKurswahl.$app" -c Release --self-contained true -r win-x64 -p:PublishTrimmed=false -p:RestoreLockedMode=true -p:RestoreConfigFile=NuGet.Config -p:NuGetLockFilePath=packages.win-x64.lock.json -p:RuntimeFrameworkVersion=10.0.14 --artifacts-path (Join-Path $repo 'artifacts/m5-publish-build') -o (Join-Path $bau $app)
        if ($LASTEXITCODE -ne 0) { throw "Publish $app fehlgeschlagen, kein Paket erstellt." }
    }
    # The version is stamped by build/Version.targets; both programs must carry the same one.
    $versionen = @('TeacherApp', 'StudentApp' | ForEach-Object { (Get-Item (Join-Path $bau "$_/GsmKurswahl.$_.dll")).VersionInfo.ProductVersion })
    if ($versionen[0] -ne $versionen[1]) { throw "Versionen weichen ab: Lehrerprogramm $($versionen[0]), Schülerprogramm $($versionen[1])." }
    if ($versionen[0] -like '*.geaendert') { throw 'Das Paket enthält nicht committete Änderungen.' }

    if ($Schulvorgaben) { Copy-Item -LiteralPath $Schulvorgaben -Destination (Join-Path $bau 'TeacherApp/schulvorgaben.json') -Force }
    New-Item -ItemType Directory -Path (Join-Path $bau 'docs') | Out-Null
    Get-ChildItem -LiteralPath (Join-Path $repo 'docs') -Filter '*.md' -File | Copy-Item -Destination (Join-Path $bau 'docs')
    Copy-Item -LiteralPath (Join-Path $repo 'README.md'), (Join-Path $PSScriptRoot 'release/LIESMICH.txt') -Destination $bau
    $zip = & "$skripte/New-Updatepaket.ps1" -Inhalt $bau -Programmdatei "$skripte/programm.json" -Version $versionen[0].Split('+')[0] -Kennung $versionen[0] -Ziel $Ziel -Schluesselordner $Schluesselordner

    if ($Einrichtung) {
        $ordner = Join-Path $Ziel 'Einrichtung'
        New-Item -ItemType Directory -Path $ordner -Force | Out-Null
        Copy-Item -LiteralPath "$skripte/Einrichten.cmd", "$skripte/Update-GsmProgramm.ps1", "$skripte/einrichtung.json" -Destination $ordner -Force
        Copy-Item -LiteralPath "$skripte/Einrichten-Freigabe.ps1" -Destination (Join-Path $ordner 'Einrichten.ps1') -Force
        $oeffentlich = @(Get-ChildItem -LiteralPath $Schluesselordner -Filter '*.xml' -File)
        if (-not $oeffentlich.Count) { throw "Kein öffentlicher Prüfschlüssel (*.xml) in $Schluesselordner." }
        foreach ($datei in $oeffentlich) {
            if ([IO.File]::ReadAllText($datei.FullName).Contains('<D>')) { throw "$($datei.Name) enthält einen geheimen Schlüssel und darf nicht weitergegeben werden." }
            Copy-Item -LiteralPath $datei.FullName -Destination $ordner -Force
        }
        Write-Output "Einrichtungsordner: $ordner"
    }
    Write-Output "Programmpaket $($versionen[0]): $zip"
}
finally {
    Pop-Location
    if (Test-Path -LiteralPath $bau) { Remove-Item -LiteralPath $bau -Recurse -Force }
}
