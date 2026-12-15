<#
  Gemeinsames Update-Skript für Anmeldung Klasse 5, Prüfungsplanung und Kurswahl.
  Beschreibung und Entscheidungen: docs/aktualisierung.md im Repo Anmeldung-Klasse5.

  Liegt auf dem Server in <Stammordner>\_Update und wird über <Stammordner>\Aktualisieren.cmd gestartet.
    _Update\programm.json   gehört zum Programm, kommt mit jedem Paket
    _Update\server.json     gehört zum Server (Paketordner, Prüfadresse, Umgebung), wird nie ersetzt
    _Update\Schluessel\     öffentliche Prüfschlüssel (*.xml), werden nie ersetzt

  Läuft mit Windows PowerShell 5.1. Rückgabe: 0 = aktualisiert (mit -NurStarten: läuft), 1 = Fehler, 2 = nichts zu tun.
#>
param(
    [string]$Stammordner = (Split-Path $PSScriptRoot -Parent),
    # Bestimmte Version statt der höchsten, z. B. für die Rückkehr zu einem älteren Stand.
    [string]$Version = '',
    [switch]$ErlaubeAeltereVersion,
    # Kein Update: nur das installierte Programm starten und prüfen, ob es richtig antwortet (für Einrichten.ps1).
    [switch]$NurStarten,
    [int]$SicherungenBehalten = 3,
    [int]$StartWartezeit = 60,
    # Obergrenzen für Pakete. Im Tauschordner können viele schreiben, und vor der Signaturprüfung ist nichts davon vertrauenswürdig.
    [int]$MaxPaketMB = 500,
    [int]$MaxInhaltMB = 2000
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
# Windows PowerShell 5.1 bietet von sich aus nur veraltetes TLS an, die Programme verlangen mindestens 1.2.
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$Stammordner = [IO.Path]::GetFullPath($Stammordner).TrimEnd('\')
$updates = Join-Path $Stammordner 'Updates'
$sicherungen = Join-Path $Stammordner 'Sicherung'
$protokoll = Join-Path $updates 'update-protokoll.txt'
$merker = Join-Path $updates 'laufendes-update.json'
$utf8 = New-Object Text.UTF8Encoding $false
$paketdateien = @('Aktualisieren.cmd', 'LIESMICH.txt', 'README.md', 'version.json', 'SHA256.json', 'SHA256.json.sig',
    '_Update\Update-GsmProgramm.ps1', '_Update\programm.json')

# Ohne diese beiden lässt sich ein abgebrochenes Update nicht zurücknehmen. Sie sind deshalb nie weg, auch nicht für einen
# Moment: Sie werden kopiert statt verschoben und erst ganz am Ende in einem Schritt ersetzt.
$starter = @('Aktualisieren.cmd', '_Update\Update-GsmProgramm.ps1')

# --- Hilfen ---------------------------------------------------------------

function Write-Log([string]$text) {
    Write-Host $text
    [IO.File]::AppendAllText($protokoll, (Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + '  ' + $text + "`r`n", $utf8)
}

function Read-Json([string]$pfad) {
    if (-not (Test-Path -LiteralPath $pfad)) { throw "Datei fehlt: $pfad" }
    return ConvertFrom-Json ([IO.File]::ReadAllText($pfad))
}

function Get-Wert($objekt, [string]$name, $ersatz = $null) {
    if ($null -ne $objekt -and $objekt.PSObject.Properties[$name] -and $null -ne $objekt.$name) { return $objekt.$name }
    return $ersatz
}

# Nur Pfade unterhalb des Stammordners: kein Laufwerk, kein "..", kein alternativer Datenstrom.
function Test-RelativerPfad([string]$pfad) {
    if (-not $pfad -or $pfad -match '[:*?"<>|/]' -or $pfad.StartsWith('\')) { return $false }
    foreach ($teil in $pfad.Split('\')) { if (-not $teil -or $teil.Trim('. ') -eq '' -or $teil -match '[. ]$') { return $false } }
    return $true
}

# Liest programm.json. Pfade gelten mit "/" und "\" und müssen im Stammordner bleiben.
function Read-Programm([string]$pfad) {
    $p = Read-Json $pfad
    foreach ($feld in 'datenbank', 'sperrdatei', 'symbol', 'beibehalten', 'sicherungsbefehl', 'umstellungsbefehl') {
        $werte = @(Get-Wert $p $feld @())
        if ($werte.Count -eq 0) { continue }
        # Bei den Befehlen ist nur der erste Teil ein Pfad, der Rest sind Argumente.
        $anzahl = if ($feld -like '*befehl') { 1 } else { $werte.Count }
        for ($i = 0; $i -lt $anzahl; $i++) {
            $werte[$i] = ([string]$werte[$i]).Replace('/', '\')
            if (-not (Test-RelativerPfad $werte[$i])) { throw "Unzulässiger Pfad in programm.json ($feld): $($werte[$i])" }
        }
        $p.$feld = if ($feld -in 'datenbank', 'sperrdatei', 'symbol') { $werte[0] } else { $werte }
    }
    return $p
}

function Get-Sha256([string]$pfad) {
    $sha = [Security.Cryptography.SHA256]::Create()
    $strom = [IO.File]::OpenRead($pfad)
    try { return [BitConverter]::ToString($sha.ComputeHash($strom)).Replace('-', '') }
    finally { $strom.Dispose(); $sha.Dispose() }
}

# Virenscanner und gerade beendete Programme halten Dateien manchmal noch kurz offen.
function Move-Sicher([string]$von, [string]$nach) {
    New-Item -ItemType Directory -Path (Split-Path $nach -Parent) -Force | Out-Null
    for ($versuch = 1; ; $versuch++) {
        try {
            if ([IO.Directory]::Exists($von)) { [IO.Directory]::Move($von, $nach) } else { [IO.File]::Move($von, $nach) }
            return
        }
        catch { if ($versuch -ge 10) { throw "Verschieben nicht möglich (Datei noch geöffnet?): $von. $($_.Exception.Message)" }; Start-Sleep -Milliseconds 500 }
    }
}

# Kopiert höchstens $hoechstens Byte. -Dauerhaft wartet, bis sie wirklich auf der Platte sind und nicht nur im Zwischenspeicher
# von Windows. Das kostet je Datei spürbar Zeit, also nur dort, wo die Datei einen Stromausfall überstehen muss.
function Copy-Strom($quelle, [string]$ziel, [long]$hoechstens, [string]$bezeichnung, [switch]$Dauerhaft) {
    $puffer = New-Object byte[] 1MB
    $summe = [long]0
    $datei = New-Object IO.FileStream $ziel, ([IO.FileMode]::Create), ([IO.FileAccess]::Write), ([IO.FileShare]::None)
    try {
        while (($n = $quelle.Read($puffer, 0, $puffer.Length)) -gt 0) {
            $summe += $n
            if ($summe -gt $hoechstens) { throw "$bezeichnung ist zu groß." }
            $datei.Write($puffer, 0, $n)
        }
        if ($Dauerhaft) { $datei.Flush($true) }
    }
    finally { $datei.Dispose() }
    return $summe
}

function Copy-Dauerhaft([string]$von, [string]$nach, [long]$hoechstens = [long]::MaxValue) {
    $strom = [IO.File]::Open($von, 'Open', 'Read', 'ReadWrite')
    try { [void](Copy-Strom $strom $nach $hoechstens $von -Dauerhaft) } finally { $strom.Dispose() }
}

# Ersetzt eine Datei in einem Schritt: Auch bei Stromausfall liegt dort entweder die alte oder die neue, beide vollständig.
function Set-DateiInEinemSchritt([string]$von, [string]$nach) {
    New-Item -ItemType Directory -Path (Split-Path $nach -Parent) -Force | Out-Null
    Copy-Dauerhaft $von "$nach.neu"
    for ($versuch = 1; ; $versuch++) {
        try {
            if ([IO.File]::Exists($nach)) { [IO.File]::Replace("$nach.neu", $nach, [NullString]::Value) } else { [IO.File]::Move("$nach.neu", $nach) }
            return
        }
        catch { if ($versuch -ge 10) { throw "Ersetzen nicht möglich (Datei noch geöffnet?): $nach. $($_.Exception.Message)" }; Start-Sleep -Milliseconds 500 }
    }
}

function Remove-Sicher([string]$pfad) {
    if (-not [IO.Path]::GetFullPath($pfad).StartsWith($Stammordner + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "Löschen außerhalb des Stammordners verweigert: $pfad" }
    if (Test-Path -LiteralPath $pfad) { Remove-Item -LiteralPath $pfad -Recurse -Force }
}

# --- Paket prüfen ---------------------------------------------------------

# Die Größenangaben im ZIP kann jeder fälschen. Es zählt, was beim Lesen wirklich herauskommt.
function Read-Eintrag($eintrag, [int]$hoechstens) {
    $strom = $eintrag.Open(); $speicher = New-Object IO.MemoryStream; $puffer = New-Object byte[] 64KB
    try {
        while (($n = $strom.Read($puffer, 0, $puffer.Length)) -gt 0) {
            if ($speicher.Length + $n -gt $hoechstens) { throw "Paket ungültig: $($eintrag.FullName) ist zu groß." }
            $speicher.Write($puffer, 0, $n)
        }
        return , $speicher.ToArray()
    }
    finally { $strom.Dispose(); $speicher.Dispose() }
}

# .NET liest das Inhaltsverzeichnis des ZIP vollständig in den Speicher. Deshalb vorher nachsehen, wie groß es ist.
function Test-Verzeichnisgroesse([string]$pfad) {
    $datei = [IO.File]::OpenRead($pfad)
    try {
        $ende = New-Object byte[] ([Math]::Min($datei.Length, 65557))
        [void]$datei.Seek(-$ende.Length, 'End')
        $gelesen = 0
        while ($gelesen -lt $ende.Length -and ($n = $datei.Read($ende, $gelesen, $ende.Length - $gelesen)) -gt 0) { $gelesen += $n }
        for ($i = $ende.Length - 22; $i -ge 0; $i--) {
            if ($ende[$i] -eq 0x50 -and $ende[$i + 1] -eq 0x4B -and $ende[$i + 2] -eq 5 -and $ende[$i + 3] -eq 6) {
                $beginn = [BitConverter]::ToUInt32($ende, $i + 16)
                if ($beginn -gt $datei.Length) { break }        # auch ZIP64, so große Pakete gibt es nicht
                if ($datei.Length - $beginn -gt 20MB) { throw 'Paket ungültig: Das Inhaltsverzeichnis ist zu groß.' }
                return
            }
        }
        throw 'Paket ungültig: kein lesbares ZIP.'
    }
    finally { $datei.Dispose() }
}

function ConvertFrom-JsonBytes([byte[]]$bytes) { return ConvertFrom-Json ($utf8.GetString($bytes).TrimStart([char]0xFEFF)) }

# Dateieinträge des ZIP, Pfade mit "\" und ohne einen gemeinsamen Paketordner an der Spitze.
function Get-Eintraege($zip) {
    $dateien = @($zip.Entries | Where-Object { $_.FullName -notmatch '[/\\]$' })
    $spitze = @($dateien | ForEach-Object { $_.FullName.Replace('/', '\').Split('\')[0] } | Select-Object -Unique)
    $mitOrdner = $spitze.Count -eq 1 -and @($dateien | Where-Object { $_.FullName -notmatch '[/\\]' }).Count -eq 0
    $ergebnis = New-Object 'Collections.Generic.Dictionary[string,object]' ([StringComparer]::OrdinalIgnoreCase)
    foreach ($d in $dateien) {
        $pfad = $d.FullName.Replace('/', '\')
        if ($mitOrdner) { $pfad = $pfad.Substring($spitze[0].Length + 1) }
        if (-not (Test-RelativerPfad $pfad)) { throw "Unzulässiger Pfad im Paket: $($d.FullName)" }
        if ($ergebnis.ContainsKey($pfad)) { throw "Doppelte Datei im Paket: $pfad" }
        $ergebnis.Add($pfad, $d)
    }
    return , $ergebnis
}

function Test-Signatur([byte[]]$daten, [byte[]]$signatur) {
    $ordner = Join-Path $Stammordner '_Update\Schluessel'
    $schluessel = @(Get-ChildItem -LiteralPath $ordner -Filter '*.xml' -File -ErrorAction SilentlyContinue)
    if ($schluessel.Count -eq 0) { throw "Kein Prüfschlüssel in $ordner." }
    foreach ($datei in $schluessel) {
        $rsa = [Security.Cryptography.RSA]::Create()
        try {
            $rsa.FromXmlString([IO.File]::ReadAllText($datei.FullName))
            if ($rsa.VerifyData($daten, $signatur, [Security.Cryptography.HashAlgorithmName]::SHA256, [Security.Cryptography.RSASignaturePadding]::Pkcs1)) { return $datei.BaseName }
        }
        finally { $rsa.Dispose() }
    }
    return $null
}

# Prüft Signatur und Dateibestand, bevor etwas entpackt wird, und danach jede entpackte Datei.
function Expand-GeprueftesPaket([string]$zipPfad, [string]$ziel) {
    Test-Verzeichnisgroesse $zipPfad
    $zip = [IO.Compression.ZipFile]::OpenRead($zipPfad)
    try {
        $eintraege = Get-Eintraege $zip
        foreach ($name in 'SHA256.json', 'SHA256.json.sig') { if (-not $eintraege.ContainsKey($name)) { throw "Paket ungültig: $name fehlt." } }
        $listeBytes = Read-Eintrag $eintraege['SHA256.json'] 20MB
        $signaturBytes = Read-Eintrag $eintraege['SHA256.json.sig'] 10KB
        try { $signatur = [Convert]::FromBase64String([Text.Encoding]::ASCII.GetString($signaturBytes).Trim()) }
        catch { throw 'Signatur ungültig: SHA256.json.sig ist nicht lesbar.' }
        $signiertMit = Test-Signatur $listeBytes $signatur
        if (-not $signiertMit) { throw 'Signatur ungültig: Das Paket stammt nicht vom freigegebenen Baurechner oder wurde verändert.' }

        $summen = New-Object 'Collections.Generic.Dictionary[string,string]' ([StringComparer]::OrdinalIgnoreCase)
        foreach ($zeile in (ConvertFrom-JsonBytes $listeBytes)) { $summen.Add($zeile.path.Replace('/', '\'), $zeile.sha256) }
        $zuviel = @($eintraege.Keys | Where-Object { -not $summen.ContainsKey($_) -and $_ -ne 'SHA256.json' -and $_ -ne 'SHA256.json.sig' })
        $fehlt = @($summen.Keys | Where-Object { -not $eintraege.ContainsKey($_) })
        if ($zuviel.Count) { throw "Paket enthält nicht aufgeführte Dateien: $(($zuviel | Select-Object -First 5) -join '; ')" }
        if ($fehlt.Count) { throw "Im Paket fehlen Dateien: $(($fehlt | Select-Object -First 5) -join '; ')" }

        $frei = [long]$MaxInhaltMB * 1MB
        foreach ($pfad in $eintraege.Keys) {
            $datei = Join-Path $ziel $pfad
            New-Item -ItemType Directory -Path (Split-Path $datei -Parent) -Force | Out-Null
            $strom = $eintraege[$pfad].Open()
            try { $frei -= Copy-Strom $strom $datei $frei 'Der entpackte Inhalt des Pakets' } finally { $strom.Dispose() }
        }
    }
    finally { $zip.Dispose() }
    Test-Summen $ziel $summen @()
    Write-Log "Paket geprüft: $($summen.Count) Dateien, Signatur von '$signiertMit' gültig."
    return , $summen
}

function Test-Summen([string]$ordner, $summen, [string[]]$ausnahmen) {
    $fehler = @()
    foreach ($pfad in $summen.Keys) {
        if ($ausnahmen -contains $pfad) { continue }
        $datei = Join-Path $ordner $pfad
        if (-not (Test-Path -LiteralPath $datei)) { $fehler += "fehlt: $pfad" }
        elseif ((Get-Sha256 $datei) -ne $summen[$pfad]) { $fehler += "abweichend: $pfad" }
    }
    if ($fehler.Count) { throw "Prüfsummenfehler ($($fehler.Count)): $(($fehler | Select-Object -First 5) -join '; ')" }
}

function Select-Paket([string]$ordner, [string]$programm) {
    if (-not (Test-Path -LiteralPath $ordner)) { throw "Paketordner nicht erreichbar: $ordner" }
    $gefunden = @()
    foreach ($datei in Get-ChildItem -LiteralPath $ordner -Filter "$programm-*.zip" -File) {
        # Der Dateiname dient nur der Auswahl. Maßgeblich ist später die signierte version.json.
        if ($datei.Name -match ('^' + [regex]::Escape($programm) + '-(\d+\.\d+\.\d+)\.zip$')) {
            $gefunden += [pscustomobject]@{ Datei = $datei; Version = [version]$Matches[1] }
        }
    }
    if ($Version) { $gefunden = @($gefunden | Where-Object { $_.Version -eq [version]$Version }) }
    if ($gefunden.Count -eq 0) { throw "Kein passendes Paket $programm-<Version>.zip in $ordner." }
    return $gefunden | Sort-Object Version -Descending | Select-Object -First 1
}

# --- Programm anhalten, starten, Befehle ----------------------------------
# Die Befehle für geplante Aufgaben übernehmen $ErrorActionPreference nicht, sie brauchen -ErrorAction Stop.

function Stop-Aufgabe([string]$name) {
    Stop-ScheduledTask -TaskName $name -ErrorAction Stop
    $ende = (Get-Date).AddSeconds(30)
    while ("$((Get-ScheduledTask -TaskName $name).State)" -eq 'Running') {
        if ((Get-Date) -gt $ende) { throw "Aufgabe '$name' lässt sich nicht anhalten." }
        Start-Sleep -Milliseconds 500
    }
}

# Erst sperren, dann anhalten: Sonst könnte der Aufgabenplaner mitten im Update neu starten.
function Stop-Programm([string[]]$aufgaben) {
    foreach ($name in $aufgaben) { Disable-ScheduledTask -TaskName $name -ErrorAction Stop | Out-Null; Stop-Aufgabe $name; Write-Log "Angehalten: $name" }
}

function Enable-Aufgaben([string[]]$aufgaben) { foreach ($name in $aufgaben) { Enable-ScheduledTask -TaskName $name -ErrorAction Stop | Out-Null } }

function Invoke-Programmbefehl([string]$zweck, $befehl) {
    if (-not $befehl) { return }
    $teile = @($befehl)
    $exe = Join-Path $Stammordner $teile[0]
    if (-not (Test-Path -LiteralPath $exe)) { throw "$zweck nicht möglich, Datei fehlt: $exe" }
    $argumente = @($teile | Select-Object -Skip 1)
    Write-Log "$zweck ..."
    $vorher = $ErrorActionPreference
    Push-Location $Stammordner
    try {
        $ErrorActionPreference = 'Continue'     # Meldungen auf stderr sind noch kein Fehler
        $global:LASTEXITCODE = 0
        $ausgabe = @(& $exe @argumente 2>&1 | ForEach-Object { "$_" })
        $code = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $vorher; Pop-Location }
    foreach ($zeile in $ausgabe) { Write-Log "    $zeile" }
    if ($code -ne 0) { throw "$zweck fehlgeschlagen (Code $code)." }
}

function Wait-Antwort([string]$adresse, [string]$erwartet) {
    $ende = (Get-Date).AddSeconds($StartWartezeit); $letzte = 'keine Antwort'
    do {
        try {
            $anfrage = [Net.HttpWebRequest]::Create($adresse)
            $anfrage.Proxy = $null; $anfrage.Timeout = 5000; $anfrage.AllowAutoRedirect = $false
            $antwort = $anfrage.GetResponse()
            try { $leser = New-Object IO.StreamReader($antwort.GetResponseStream()); $info = ConvertFrom-Json $leser.ReadToEnd() } finally { $antwort.Dispose() }
            if ((Get-Wert $info 'version') -eq $erwartet) { return }
            $letzte = "gemeldete Version '$(Get-Wert $info 'version')' statt '$erwartet'"
        }
        catch { $letzte = $_.Exception.Message }
        Start-Sleep -Milliseconds 500
    } while ((Get-Date) -lt $ende)
    throw "Programm antwortet nach dem Start nicht richtig: $letzte"
}

function Start-Programm($programm, $server, [string[]]$aufgaben, [string]$erwartet) {
    $haupt = Get-Wert $programm 'startaufgabe'
    if (-not $haupt) { return }
    Enable-Aufgaben @($haupt)
    Start-ScheduledTask -TaskName $haupt -ErrorAction Stop
    $adresse = Get-Wert $server 'pruefadresse'
    if ($adresse -and $erwartet) { Wait-Antwort $adresse $erwartet; Write-Log "Programm läuft und meldet Version $erwartet." }
}

# Läuft am Arbeitsplatz ohne Administratorrechte: kopiert das Symbol ins Benutzerprofil und legt die Verknüpfung damit auf
# den Desktop. Nur ASCII, der Anzeigename kommt aus dem Dateinamen. Anderer Zielordner als Argument (für Tests).
$desktopstarter = @'
@echo off
cls
set "GSM_DATEI=%~f0"
set "GSM_ZIEL=%~1"
powershell.exe -NoProfile -Command "$ErrorActionPreference='Stop'; try { $q=Split-Path -LiteralPath $env:GSM_DATEI; $n=[IO.Path]::GetFileNameWithoutExtension($env:GSM_DATEI) -replace ' auf den Desktop legen$',''; $z=$env:GSM_ZIEL; if (-not $z) { $z=[Environment]::GetFolderPath('Desktop') }; $o=Join-Path $env:LOCALAPPDATA 'GSM-Symbole'; [void][IO.Directory]::CreateDirectory($o); $i=Join-Path $o 'PROGRAMM.ico'; [IO.File]::Copy((Join-Path $q 'Symbole\PROGRAMM.ico'),$i,$true); $t=@([IO.File]::ReadAllLines((Join-Path $q ($n+'.url'))))+('IconFile='+$i)+'IconIndex=0'; [IO.File]::WriteAllLines((Join-Path $z ($n+'.url')),[string[]]$t,[Text.Encoding]::Default); Write-Host ('Fertig: '+$n+' liegt auf dem Desktop.') } catch { Write-Host ('Nicht angelegt: '+$_.Exception.Message); exit 1 }"
set "GSM_CODE=%errorlevel%"
if "%GSM_ZIEL%"=="" pause
exit /b %GSM_CODE%
'@

# Verknüpfung zum Kopieren auf die Arbeitsplätze, im Stammordner und in der Lesefreigabe GSM-Start (nur Verknüpfungen
# und Symbole, kein Programm, keine Daten). Windows zeigt bei Verknüpfungen nur Symbole von der eigenen Festplatte, weder
# über HTTPS noch aus einer Freigabe. Deshalb gibt es dort je Serverprogramm eine Datei „… auf den Desktop legen.cmd“.
# Serverprogramme bekommen eine .url. Die .lnk der Kurswahl legt Einrichten-Freigabe.ps1 an, hier wird sie nur kopiert.
function Write-Verknuepfung($programm, $server) {
    $anzeige = Get-Wert $programm 'verknuepfung'
    if (-not $anzeige) { return }
    try {
        if ($anzeige -notmatch '^[\p{L}\p{N}][\p{L}\p{N} -]*$') { throw "Unzulässiger Name: $anzeige" }
        $pruefadresse = [string](Get-Wert $server 'pruefadresse')
        $symbol = Get-Wert $programm 'symbol'
        $datei = Join-Path $Stammordner "$anzeige.lnk"
        if ($pruefadresse) {
            $datei = Join-Path $Stammordner "$anzeige.url"
            $inhalt = "[InternetShortcut]`r`nURL=$($pruefadresse -replace '/version$', '/')`r`n"
            if (-not (Test-Path -LiteralPath $datei) -or [IO.File]::ReadAllText($datei) -ne $inhalt) {
                [IO.File]::WriteAllText($datei, $inhalt, [Text.Encoding]::ASCII)
                Write-Log "Verknüpfung für die Arbeitsplätze: $datei"
            }
        }
        if (-not (Test-Path -LiteralPath $datei)) { return }

        $start = Join-Path (Split-Path $Stammordner -Parent) 'GSM-Start'
        Enable-Startfreigabe $start
        $kopien = @(, @($datei, (Join-Path $start (Split-Path $datei -Leaf))))
        if ($symbol) { $kopien += , @((Join-Path $Stammordner $symbol), (Join-Path $start "Symbole\$($programm.programm).ico")) }
        foreach ($k in $kopien) {
            if (-not (Test-Path -LiteralPath $k[1]) -or (Get-Sha256 $k[0]) -ne (Get-Sha256 $k[1])) { [IO.File]::Copy($k[0], $k[1], $true) }
        }
        if ($pruefadresse -and $symbol) {
            $cmd = Join-Path $start "$anzeige auf den Desktop legen.cmd"
            $text = ($desktopstarter -replace "`r?`n", "`r`n").Replace('PROGRAMM', $programm.programm) + "`r`n"
            if (-not (Test-Path -LiteralPath $cmd) -or [IO.File]::ReadAllText($cmd) -ne $text) { [IO.File]::WriteAllText($cmd, $text, [Text.Encoding]::ASCII) }
        }
    }
    catch { Write-Log "Hinweis: Verknüpfung nicht vollständig angelegt. $($_.Exception.Message)" }     # stört das Update nicht
}

# Legt die Freigabe beim ersten Mal an: Domänenbenutzer dürfen nur lesen. Eine vorhandene bleibt, wie sie ist.
function Enable-Startfreigabe([string]$ordner) {
    $freigabe = Get-SmbShare -Name 'GSM-Start' -ErrorAction SilentlyContinue
    if ($freigabe) {
        if ($freigabe.Path.TrimEnd('\') -ne $ordner) { throw "Die Freigabe GSM-Start zeigt auf einen anderen Ordner: $($freigabe.Path)" }
        New-Item -ItemType Directory -Path (Join-Path $ordner 'Symbole') -Force | Out-Null
        return
    }
    $rechner = Get-CimInstance Win32_ComputerSystem
    if (-not $rechner.PartOfDomain) { throw 'Der Rechner gehört zu keiner Domäne, deshalb keine Freigabe GSM-Start.' }
    # Die Gruppe heißt je nach Sprache anders, ihre Kennung ist immer gleich gebaut. krbtgt gibt es in jeder Domäne.
    $sidTyp = [Security.Principal.SecurityIdentifier]
    $domaene = (New-Object Security.Principal.NTAccount $rechner.Domain, 'krbtgt').Translate($sidTyp).AccountDomainSid
    $benutzer = New-Object Security.Principal.SecurityIdentifier ([Security.Principal.WellKnownSidType]::AccountDomainUsersSid), $domaene
    New-Item -ItemType Directory -Path (Join-Path $ordner 'Symbole') -Force | Out-Null
    $rechte = New-Object Security.AccessControl.DirectorySecurity
    $rechte.SetAccessRuleProtection($true, $false)
    foreach ($r in @(@('S-1-5-18', 'FullControl'), @('S-1-5-32-544', 'FullControl'), @($benutzer.Value, 'ReadAndExecute'))) {
        $rechte.AddAccessRule((New-Object Security.AccessControl.FileSystemAccessRule((New-Object Security.Principal.SecurityIdentifier $r[0]), $r[1], 'ContainerInherit,ObjectInherit', 'None', 'Allow')))
    }
    Set-Acl -LiteralPath $ordner -AclObject $rechte -ErrorAction Stop
    $gruppe = $benutzer.Translate([Security.Principal.NTAccount]).Value
    New-SmbShare -Name 'GSM-Start' -Path $ordner -Description 'Verknüpfungen zu den GSM-Programmen' -ReadAccess $gruppe -CachingMode None -ErrorAction Stop | Out-Null
    Write-Log "Lesefreigabe GSM-Start angelegt für $gruppe."
}

# --- Sicherung und Wiederherstellung --------------------------------------

function Get-Datenbankdateien($programm) {
    $db = Get-Wert $programm 'datenbank'
    if (-not $db) { return @() }
    return @($db, "$db-wal", "$db-shm")
}

function Write-Merker($stand) {
    # Über eine zweite Datei, damit nach einem Absturz nie ein halber Merker übrig bleibt.
    $inhalt = New-Object IO.MemoryStream (, $utf8.GetBytes((ConvertTo-Json $stand -Depth 4)))
    [void](Copy-Strom $inhalt "$merker.neu" ([long]::MaxValue) 'Merker' -Dauerhaft)
    if (Test-Path -LiteralPath $merker) { [IO.File]::Replace("$merker.neu", $merker, [NullString]::Value) } else { [IO.File]::Move("$merker.neu", $merker) }
}

# Arbeitet nur nach dem Merker und darf wiederholt werden, auch nach einem Stromausfall mitten im Update.
function Restore-Stand($stand, $server) {
    $ordner = Join-Path $sicherungen $stand.sicherung
    $aufgaben = @($stand.aufgaben)
    Stop-Programm $aufgaben
    foreach ($posten in $stand.posten) {
        $jetzt = Join-Path $Stammordner $posten.pfad
        $alt = Join-Path $ordner $posten.pfad
        if ($starter -contains $posten.pfad) {
            if (Test-Path -LiteralPath $alt) { Set-DateiInEinemSchritt $alt $jetzt }
            elseif (-not $posten.vorhanden) { Remove-Sicher $jetzt; Remove-Sicher "$jetzt.neu" }
        }
        elseif (Test-Path -LiteralPath $alt) { Remove-Sicher $jetzt; Move-Sicher $alt $jetzt }
        elseif (-not $posten.vorhanden) { Remove-Sicher $jetzt }
    }
    if ($stand.datenbankGesichert) {
        foreach ($posten in $stand.datenbank) {
            $jetzt = Join-Path $Stammordner $posten.pfad
            if ($posten.vorhanden) { Copy-Dauerhaft (Join-Path $ordner "_Datenbank\$(Split-Path $posten.pfad -Leaf)") $jetzt }
            else { Remove-Sicher $jetzt }
        }
    }
    # Dateien und Datenbank stimmen wieder. Der Merker muss vor dem Start weg: Startet der alte Stand nicht,
    # hinge sonst jeder weitere Lauf hier fest, auch einer mit einem korrigierten Paket.
    Enable-Aufgaben $aufgaben
    Remove-Item -LiteralPath $merker -Force
    if (-not $stand.alteVersion) { Write-Log 'Erstinstallation zurückgenommen, es ist noch kein Programm installiert.'; return }
    Write-Log "Vorheriger Stand ($($stand.alteVersion)) wiederhergestellt."
    Start-Programm (Read-Programm (Join-Path $Stammordner '_Update\programm.json')) $server $aufgaben $stand.alteVersion
}

# --- Ablauf ---------------------------------------------------------------

function Invoke-Update {
    $server = Read-Json (Join-Path $Stammordner '_Update\server.json')
    $umgebung = Get-Wert $server 'umgebung'
    if ($umgebung) { foreach ($p in $umgebung.PSObject.Properties) { [Environment]::SetEnvironmentVariable($p.Name, [string]$p.Value, 'Process') } }

    if (Test-Path -LiteralPath $merker) {
        Write-Log 'Das letzte Update wurde unterbrochen. Der vorherige Stand wird zuerst wiederhergestellt.'
        Restore-Stand (Read-Json $merker) $server
    }

    foreach ($rest in Get-ChildItem -LiteralPath $updates -Directory -Filter '_pruefung-*') { Remove-Sicher $rest.FullName }

    $alt = Read-Programm (Join-Path $Stammordner '_Update\programm.json')
    $name = $alt.programm
    if ($name -notmatch '^GSM-[A-Za-z0-9]+$') { throw "Ungültiger Programmname in programm.json: $name" }
    $versionsdatei = Join-Path $Stammordner 'version.json'
    $installiert = $null
    if (Test-Path -LiteralPath $versionsdatei) { $installiert = (Read-Json $versionsdatei).version }
    Write-Log "$name, installiert: $(if ($installiert) { $installiert } else { '(noch keine Version)' })"

    if ($NurStarten) {
        if (-not $installiert) { throw 'Es ist noch kein Programm installiert.' }
        Start-Programm $alt $server @() $installiert
        Write-Verknuepfung $alt $server
        return 0
    }

    $auswahl = Select-Paket $server.paketordner $name
    Write-Log "Paket: $($auswahl.Datei.FullName)"
    if ($installiert) {
        if ($auswahl.Version -eq [version]$installiert) { Write-Verknuepfung $alt $server; Write-Log "Version $installiert ist bereits installiert. Nichts zu tun."; return 2 }
        if ($auswahl.Version -lt [version]$installiert -and -not $ErlaubeAeltereVersion) { throw "Das Paket ($($auswahl.Version)) ist älter als die installierte Version ($installiert). Für eine bewusste Rückkehr: Aktualisieren.cmd -Version $($auswahl.Version) -ErlaubeAeltereVersion" }
    }

    # Ab hier nur noch mit der lokalen Kopie arbeiten: Im Tauschordner könnte sie jemand austauschen.
    $arbeit = Join-Path $updates ('_pruefung-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
    $inhalt = Join-Path $arbeit 'inhalt'
    New-Item -ItemType Directory -Path $inhalt -Force | Out-Null
    $kopie = Join-Path $arbeit $auswahl.Datei.Name
    try {
        $grenze = [long]$MaxPaketMB * 1MB
        if ($auswahl.Datei.Length -gt $grenze) { throw "Das Paket ist größer als $MaxPaketMB MB: $($auswahl.Datei.Name)" }
        Copy-Dauerhaft $auswahl.Datei.FullName $kopie $grenze      # auch falls die Datei gerade noch wächst
        $summen = Expand-GeprueftesPaket $kopie $inhalt

        $neu = Read-Programm (Join-Path $inhalt '_Update\programm.json')
        $neueInfo = Read-Json (Join-Path $inhalt 'version.json')
        $neueVersion = $neueInfo.version
        if ($neu.programm -ne $name -or $neueInfo.programm -ne $name) { throw "Das Paket gehört zu '$($neu.programm)', nicht zu '$name'." }
        if ([version]$neueVersion -ne $auswahl.Version) { throw "Dateiname und Version im Paket passen nicht zusammen ($($auswahl.Version) / $neueVersion)." }
        $teile = @($neu.teile)
        foreach ($teil in $teile) {
            if ($teil -notmatch '^[A-Za-z0-9-]+$' -or @('daten', 'einstellungen', 'Updates', 'Sicherung', '_Update') -contains $teil) { throw "Unzulässiger Programmordner in programm.json: $teil" }
            if (-not (Test-Path -LiteralPath (Join-Path $inhalt $teil) -PathType Container)) { throw "Paket unvollständig: $teil fehlt." }
        }
        foreach ($pfad in $summen.Keys) {
            if ($teile -notcontains $pfad.Split('\')[0] -and $paketdateien -notcontains $pfad) { throw "Datei an unzulässiger Stelle im Paket: $pfad" }
        }
        foreach ($pflicht in 'Aktualisieren.cmd', '_Update\Update-GsmProgramm.ps1') { if (-not $summen.ContainsKey($pflicht)) { throw "Paket unvollständig: $pflicht fehlt." } }
        $behalten = @(Get-Wert $neu 'beibehalten' @())

        # Die Kurswahl ist kein Serverprogramm: Ihr Lehrerprogramm hält diese Datei offen, solange es läuft.
        $sperrdatei = Get-Wert $alt 'sperrdatei'
        if ($sperrdatei -and (Test-Path -LiteralPath (Join-Path $Stammordner $sperrdatei))) {
            try { [IO.File]::Open((Join-Path $Stammordner $sperrdatei), 'Open', 'Read', 'None').Dispose() }
            catch { throw 'Das Programm ist noch geöffnet (auch an einem anderen Rechner möglich). Bitte schließen und erneut starten.' }
        }

        $alleAufgaben = @(@(Get-Wert $alt 'startaufgabe') + @(Get-Wert $alt 'nebenaufgaben' @()) | Where-Object { $_ })
        # Von Hand abgeschaltete Aufgaben bleiben abgeschaltet.
        $aufgaben = @()
        foreach ($aufgabe in $alleAufgaben) {
            $gefunden = Get-ScheduledTask -TaskName $aufgabe -ErrorAction SilentlyContinue
            if (-not $gefunden) {
                if ($aufgabe -eq (Get-Wert $alt 'startaufgabe')) { throw "Die geplante Aufgabe '$aufgabe' fehlt. Bitte Einrichten.cmd erneut ausführen." }
                Write-Log "Hinweis: Die geplante Aufgabe '$aufgabe' gibt es nicht. Einrichten.cmd legt sie an."
            }
            elseif ("$($gefunden.State)" -ne 'Disabled') { $aufgaben += $aufgabe }
        }

        $posten = @()
        foreach ($pfad in @(@(Get-Wert $alt 'teile' @()) + $teile + $paketdateien | Select-Object -Unique)) {
            $posten += [pscustomobject]@{ pfad = $pfad; vorhanden = (Test-Path -LiteralPath (Join-Path $Stammordner $pfad)) }
        }
        $sicherungsname = "$(if ($installiert) { $installiert } else { 'ohne-version' })_$(Get-Date -Format 'yyyy-MM-dd_HH-mm-ss')"
        $sicherung = Join-Path $sicherungen $sicherungsname
        if (Test-Path -LiteralPath $sicherung) { throw "Sicherungsordner gibt es schon: $sicherung" }
        $stand = [pscustomobject]@{
            sicherung = $sicherungsname; alteVersion = $installiert; neueVersion = $neueVersion
            aufgaben = $aufgaben; posten = $posten; datenbank = @(); datenbankGesichert = $false
        }
        Write-Merker $stand
        try {
            Stop-Programm $aufgaben
            New-Item -ItemType Directory -Path $sicherung -Force | Out-Null
            Invoke-Programmbefehl 'Datensicherung' (Get-Wert $alt 'sicherungsbefehl')
            # Beim ersten Paket kennt nur das neue Programm seine Datenbank; im Ordner daten kann schon eine liegen.
            $dbDateien = @(Get-Datenbankdateien $(if (Get-Wert $alt 'datenbank') { $alt } else { $neu }))
            if ($dbDateien.Count) {
                # Zusätzlich eine direkte Kopie für die automatische Rückkehr; das Programm ist angehalten.
                New-Item -ItemType Directory -Path (Join-Path $sicherung '_Datenbank') | Out-Null
                foreach ($pfad in $dbDateien) {
                    $quelle = Join-Path $Stammordner $pfad; $da = Test-Path -LiteralPath $quelle
                    if ($da) {
                        $zielDb = Join-Path $sicherung "_Datenbank\$(Split-Path $pfad -Leaf)"
                        Copy-Dauerhaft $quelle $zielDb
                        if ((Get-Sha256 $quelle) -ne (Get-Sha256 $zielDb)) { throw 'Datenbank hat sich während der Sicherung geändert. Läuft das Programm noch?' }
                    }
                    $stand.datenbank += [pscustomobject]@{ pfad = $pfad; vorhanden = $da }
                }
                $stand.datenbankGesichert = $true
                Write-Merker $stand
            }

            # Die Starter bleiben liegen, gesichert wird eine Kopie.
            foreach ($p in $posten) { if ($p.vorhanden -and $starter -contains $p.pfad) { Set-DateiInEinemSchritt (Join-Path $Stammordner $p.pfad) (Join-Path $sicherung $p.pfad) } }
            foreach ($p in $posten) { if ($p.vorhanden -and $starter -notcontains $p.pfad) { Move-Sicher (Join-Path $Stammordner $p.pfad) (Join-Path $sicherung $p.pfad) } }
            foreach ($pfad in @($teile + $paketdateien | Where-Object { $starter -notcontains $_ })) {
                $quelle = Join-Path $inhalt $pfad
                if (Test-Path -LiteralPath $quelle) { Move-Sicher $quelle (Join-Path $Stammordner $pfad) }
            }
            $uebernommen = @()
            foreach ($pfad in $behalten) {
                $quelle = Join-Path $sicherung $pfad
                if (Test-Path -LiteralPath $quelle) { Copy-Item -LiteralPath $quelle -Destination (Join-Path $Stammordner $pfad) -Force; $uebernommen += $pfad; Write-Log "Übernommen: $pfad" }
            }
            Test-Summen $Stammordner $summen ($uebernommen + $starter)
            Write-Log 'Programm ausgetauscht und erneut geprüft.'
            Invoke-Programmbefehl 'Datenbankumstellung' (Get-Wert $neu 'umstellungsbefehl')
            Start-Programm $neu $server $aufgaben $neueVersion
            # Erst jetzt: Bis hierher nimmt genau das Skript ein abgebrochenes Update zurück, das es begonnen hat.
            foreach ($pfad in $starter) { Set-DateiInEinemSchritt (Join-Path $inhalt $pfad) (Join-Path $Stammordner $pfad) }
            Test-Summen $Stammordner $summen $uebernommen
            Enable-Aufgaben $aufgaben
            # Ab hier gilt das Update. Spätere Fehler beim Aufräumen dürfen nichts mehr zurückdrehen.
            Remove-Item -LiteralPath $merker -Force
        }
        catch {
            $ursache = $_
            Write-Log "FEHLER: $($ursache.Exception.Message)"
            try { Restore-Stand $stand $server }
            catch {
                if (Test-Path -LiteralPath $merker) {
                    Write-Log "WIEDERHERSTELLUNG FEHLGESCHLAGEN: $($_.Exception.Message)"
                    Write-Log "Der alte Stand liegt in $sicherung. Ursache beheben und Aktualisieren.cmd erneut starten."
                }
                else { Write-Log "Der alte Stand ist wieder eingesetzt, läuft aber nicht: $($_.Exception.Message)" }
            }
            throw $ursache
        }
    }
    finally { try { Remove-Sicher $arbeit } catch { Write-Log "Hinweis: $arbeit konnte nicht entfernt werden." } }

    try {
        $alle = @(Get-ChildItem -LiteralPath $sicherungen -Directory | Where-Object { $_.Name -match '^(\d+\.\d+\.\d+|ohne-version)_(\d{4}-\d\d-\d\d_\d\d-\d\d-\d\d)$' } | Sort-Object { $_.Name.Substring($_.Name.IndexOf('_')) } -Descending)
        foreach ($o in $alle | Select-Object -Skip $SicherungenBehalten) { Remove-Sicher $o.FullName; Write-Log "Alte Sicherung entfernt: $($o.Name)" }
    }
    catch { Write-Log "Hinweis: Alte Sicherungen nicht aufgeräumt. $($_.Exception.Message)" }
    Write-Verknuepfung $neu $server
    Write-Log "Fertig: $name $neueVersion ist installiert. Vorheriger Stand: $sicherung"
    return 0
}

New-Item -ItemType Directory -Path $updates -Force | Out-Null
$sperre = $null
try {
    try { $sperre = [IO.File]::Open((Join-Path $updates 'update.sperre'), 'OpenOrCreate', 'ReadWrite', 'None') }
    catch { throw 'Es läuft bereits ein Update für dieses Programm.' }
    Write-Log "=== Aktualisierung in $Stammordner ==="
    $code = Invoke-Update | Select-Object -Last 1
}
catch {
    try { Write-Log "ABGEBROCHEN: $($_.Exception.Message)" } catch { Write-Host $_ }
    $code = 1
}
finally { if ($sperre) { $sperre.Dispose() } }
exit $code
