<#
  Richtet die Kurswahl auf vrwapp01 ein oder bringt die Einrichtung auf den neuen Stand.
  Anders als Prüfungsplanung und Anmeldung ist sie kein Serverdienst: Das Lehrerprogramm startet über eine Freigabe auf
  dem Rechner der Lehrkraft. Das Bauskript legt diese Datei als Einrichten.ps1 in den Einrichtungsordner, zusammen mit
  Update-GsmProgramm.ps1, einrichtung.json und dem öffentlichen Prüfschlüssel (*.xml). Start über Einrichten.cmd.
  Darf wiederholt werden; Daten bleiben unberührt.

    1. <Basis>\GSM-Kurswahl: die Berechtigten dürfen lesen und starten, schreiben nur in "daten"
    2. Programm mit dem Update-Skript installieren oder aktualisieren
    3. Freigabe nur für diesen Ordner und nur für die Berechtigten, dazu eine fertige Verknüpfung

  Läuft mit Windows PowerShell 5.1. Beschreibung: docs/BETRIEB.md.
#>
param(
    # Windows-Konten mit Komma getrennt, z. B. SCHULE\muster,SCHULE\beispiel. Ersetzt die bisherige Liste und wird gemerkt.
    [string]$Berechtigte = '',
    [string]$Basis = 'D:\GSM-Programme',
    [string]$Paketordner = '',
    [string]$Servername = $env:COMPUTERNAME.ToLower()
)
$ErrorActionPreference = 'Stop'
$utf8 = New-Object Text.UTF8Encoding $false
$system, $admins, $dienst = 'S-1-5-18', 'S-1-5-32-544', 'S-1-5-20'

# Ersetzt alle vorhandenen Rechte eines Ordners. $regeln: SID -> Recht. Besitzer werden die Administratoren.
function Set-Ordnerrechte([string]$ordner, $regeln) {
    $rechte = New-Object Security.AccessControl.DirectorySecurity
    $rechte.SetAccessRuleProtection($true, $false)
    $rechte.SetOwner((New-Object Security.Principal.SecurityIdentifier $admins))
    foreach ($sid in $regeln.Keys) {
        $rechte.AddAccessRule((New-Object Security.AccessControl.FileSystemAccessRule (New-Object Security.Principal.SecurityIdentifier $sid), $regeln[$sid], 'ContainerInherit,ObjectInherit', 'None', 'Allow'))
    }
    Set-Acl -LiteralPath $ordner -AclObject $rechte
}

try {
    fltmc *> $null
    if ($LASTEXITCODE -ne 0) { throw 'Bitte als Administrator starten (Einrichten.cmd fragt danach).' }
    $plan = ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'einrichtung.json')))
    $name = $plan.programm
    if ($name -notmatch '^GSM-[A-Za-z0-9]+$') { throw "Ungültiger Programmname: $name" }
    $pruefschluessel = @(Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.xml' -File)
    if ($pruefschluessel.Count -eq 0) { throw 'Der öffentliche Prüfschlüssel (*.xml) fehlt neben Einrichten.ps1.' }
    if (-not $Paketordner) { $Paketordner = $plan.paketordner }
    if (-not (Test-Path -LiteralPath $Paketordner)) { throw "Paketordner nicht gefunden: $Paketordner" }
    $stamm = Join-Path $Basis $name
    $daten = Join-Path $stamm 'daten'
    $serverdatei = Join-Path $stamm '_Update\server.json'

    # Alle Angaben prüfen, bevor sich etwas ändert.
    if (-not $Berechtigte -and (Test-Path -LiteralPath $serverdatei)) { $Berechtigte = @((ConvertFrom-Json ([IO.File]::ReadAllText($serverdatei))).berechtigte) -join ',' }
    $personen = [ordered]@{}
    foreach ($konto in @($Berechtigte.Split(',') | ForEach-Object { $_.Trim() } | Where-Object { $_ })) {
        if ($konto -notmatch '^[^\\]+\\[^\\]+$') { throw "Konto bitte mit Domäne angeben, z. B. SCHULE\muster: $konto" }
        try { $sid = (New-Object Security.Principal.NTAccount $konto).Translate([Security.Principal.SecurityIdentifier]).Value } catch { throw "Dieses Konto gibt es nicht: $konto" }
        $personen[$sid] = $konto
    }
    if ($personen.Count -eq 0) { throw 'Bitte angeben, wer mit dem Programm arbeiten darf: Einrichten.cmd -Berechtigte SCHULE\muster,SCHULE\beispiel' }
    $freigabe = Get-SmbShare -Name $name -ErrorAction SilentlyContinue
    if ($freigabe -and $freigabe.Path.TrimEnd('\') -ne $stamm) { throw "Die Freigabe $name gibt es schon für einen anderen Ordner: $($freigabe.Path)" }
    $sperre = Join-Path $stamm 'TeacherApp\lehrerprogramm.sperre'
    if (Test-Path -LiteralPath $sperre) {
        try { [IO.File]::Open($sperre, 'Open', 'Read', 'None').Dispose() } catch { throw 'Das Lehrerprogramm ist noch geöffnet. Bitte an allen Rechnern schließen und erneut starten.' }
    }

    Write-Host "Einrichtung von $($plan.anzeige) in $stamm"
    # Auf D:\ darf jeder Ordner anlegen. Einen fremden Ordner mit Inhalt nicht übernehmen.
    if ((Test-Path -LiteralPath $Basis) -and @(Get-ChildItem -LiteralPath $Basis -Force).Count) {
        if ((Get-Acl -LiteralPath $Basis).GetOwner([Security.Principal.SecurityIdentifier]).Value -ne $admins) { throw "$Basis gibt es schon, aber nicht von dieser Einrichtung angelegt. Bitte prüfen und umbenennen." }
    }
    else {
        New-Item -ItemType Directory -Path $Basis -Force | Out-Null
        Set-Ordnerrechte $Basis @{ $system = 'FullControl'; $admins = 'FullControl'; $dienst = 'ReadAndExecute' }
    }
    New-Item -ItemType Directory -Path $stamm -Force | Out-Null
    # Nur dieser Unterordner, nie der übergeordnete: Dort liegt der geheime Schlüssel des Zertifikats.
    $lesen = @{ $system = 'FullControl'; $admins = 'FullControl' }; $schreiben = @{ $system = 'FullControl'; $admins = 'FullControl' }
    foreach ($sid in $personen.Keys) { $lesen[$sid] = 'ReadAndExecute'; $schreiben[$sid] = 'Modify' }
    Set-Ordnerrechte $stamm $lesen
    foreach ($o in 'daten', '_Update\Schluessel') { New-Item -ItemType Directory -Path (Join-Path $stamm $o) -Force | Out-Null }
    Set-Ordnerrechte $daten $schreiben
    Write-Host "  Ordner und Rechte gesetzt für: $($personen.Values -join ', ')"

    [IO.File]::WriteAllText($serverdatei, (ConvertTo-Json ([ordered]@{ paketordner = $Paketordner; berechtigte = @($personen.Values) })), $utf8)
    foreach ($s in $pruefschluessel) { Copy-Item -LiteralPath $s.FullName -Destination (Join-Path $stamm '_Update\Schluessel') -Force }
    # Ist schon ein Paket installiert, hat es ein eigenes, vielleicht neueres Update-Skript mitgebracht.
    if (-not (Test-Path -LiteralPath (Join-Path $stamm 'version.json'))) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Update-GsmProgramm.ps1') -Destination (Join-Path $stamm '_Update') -Force
        [IO.File]::WriteAllText((Join-Path $stamm '_Update\programm.json'), (ConvertTo-Json ([ordered]@{ programm = $name; teile = @() })), $utf8)
    }
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $stamm '_Update\Update-GsmProgramm.ps1') -Stammordner $stamm | Out-Host
    if ($LASTEXITCODE -notin 0, 2) { throw 'Das Programm wurde nicht installiert. Ursache beheben und Einrichten.cmd erneut starten.' }

    # Die Freigabe erst, wenn alles steht. Neu angelegt gilt genau die aktuelle Liste. Keine Offline-Kopien der Daten.
    if ($freigabe) { Remove-SmbShare -Name $name -Force -ErrorAction Stop }
    New-SmbShare -Name $name -Path $stamm -Description $plan.anzeige -ChangeAccess @($personen.Values) -CachingMode None -EncryptData $false -ErrorAction Stop | Out-Null
    $unc = "\\$Servername\$name"
    $verknuepfung = (New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path $stamm "$($plan.anzeige).lnk"))
    $verknuepfung.TargetPath = "$unc\$($plan.start)"
    $verknuepfung.Arguments = "--bestand `"$unc\daten`""
    $verknuepfung.Description = 'Kurswahl, Lehrerprogramm mit gemeinsamem Datenbestand'
    $verknuepfung.Save()
    Write-Host ''
    Write-Host "Fertig. Freigabe: $unc"
    Write-Host "Die Verknüpfung `"$($plan.anzeige)`" aus diesem Ordner auf den Desktop der Berechtigten kopieren."
    exit 0
}
catch {
    Write-Host ''
    Write-Host "EINRICHTUNG NICHT ABGESCHLOSSEN: $($_.Exception.Message)"
    exit 1
}
