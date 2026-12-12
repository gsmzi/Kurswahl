<#
  Versionsnummer der Updatepakete, gemeinsam für Anmeldung, Prüfungsplanung und Kurswahl (läuft auf dem Baurechner).

  version.txt im Repository nennt die Version des NÄCHSTEN Pakets, z. B. 1.0.7. Jedes gebaute Paket zählt die dritte
  Stelle um eins weiter. Haupt- und Nebenversion werden nur von Hand geändert (z. B. auf 1.1.0 oder 2.0.0).

    -Aktion Ermitteln   gibt die Nummer für das nächste Paket aus und prüft vorher, dass es sie noch nicht gibt
    -Aktion Freigeben   nach dem Bau: Markierung v<Nummer> am gebauten Commit, version.txt auf die nächste Nummer,
                        Commit und Push. Scheitert nur der Push, liegt beides lokal und wird beim nächsten Push mitgenommen.

  Hinweise gehen nach stderr, auf stdout steht nur die Nummer.
#>
param(
    [Parameter(Mandatory)][ValidateSet('Ermitteln', 'Freigeben')][string]$Aktion,
    [Parameter(Mandatory)][string]$Repo,
    # Programmname im Dateinamen der Pakete, z. B. GSM-Anmeldung
    [Parameter(Mandatory)][string]$Programm,
    # Ablage der Pakete (Ermitteln): dort darf es keine gleiche oder höhere Nummer geben.
    [string]$Ziel = '',
    # Die gebaute Nummer (Freigeben)
    [string]$Version = ''
)
$ErrorActionPreference = 'Stop'

function Write-Hinweis([string]$text) { [Console]::Error.WriteLine($text) }

function Invoke-Git {
    $ausgabe = & git -C $Repo @args
    if ($LASTEXITCODE -ne 0) { throw "git $($args -join ' ') ist fehlgeschlagen." }
    return $ausgabe
}

# Ohne Abbruch und ohne Meldungen; Windows PowerShell 5.1 machte aus umgeleiteten Fehlerausgaben sonst einen Abbruch.
function Invoke-GitStill {
    $alt = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try { & git -C $Repo @args 2>$null } finally { $ErrorActionPreference = $alt }
}

function Read-Nummer([string]$text, [string]$herkunft) {
    $text = "$text".Trim()
    if ($text -notmatch '^\d+\.\d+\.\d+$') { throw "$herkunft muss eine dreistellige Version wie 1.0.7 enthalten, nicht '$text'." }
    return [version]$text
}

if ($Aktion -eq 'Ermitteln') {
    if (Invoke-Git status --porcelain) { throw 'Es gibt nicht committete Änderungen. Erst committen, gebaut wird nur der committete Stand.' }
    $nummer = Read-Nummer ((Invoke-Git show HEAD:version.txt) -join '') 'version.txt'

    # Neuen Stand und Markierungen holen. Ohne Netz geht es weiter, die Ablage schützt dann vor doppelten Nummern.
    Invoke-GitStill fetch --quiet --tags | Out-Null
    if ($LASTEXITCODE -ne 0) {
        Write-Hinweis 'Hinweis: GitHub nicht erreichbar, weiter mit dem lokalen Stand. Im Schulnetz ggf. HTTPS_PROXY setzen.'
    }
    else {
        Invoke-GitStill rev-parse --abbrev-ref '@{u}' | Out-Null
        if ($LASTEXITCODE -eq 0 -and [int]((Invoke-Git rev-list --count 'HEAD..@{u}') -join '') -gt 0) {
            throw 'Auf GitHub liegt ein neuerer Stand. Erst git pull --ff-only, dann bauen.'
        }
    }

    $markierungen = @(Invoke-Git tag --list 'v*' | Where-Object { $_ -match '^v(\d+\.\d+\.\d+)$' } | ForEach-Object { [version]$Matches[1] })
    $pakete = @()
    if ($Ziel -and (Test-Path -LiteralPath $Ziel)) {
        $muster = '^' + [regex]::Escape($Programm) + '-(\d+\.\d+\.\d+)\.zip$'
        $pakete = @(Get-ChildItem -LiteralPath $Ziel -File | Where-Object { $_.Name -match $muster } | ForEach-Object { [version]$Matches[1] })
    }
    $hoechste = @($markierungen + $pakete | Sort-Object -Descending | Select-Object -First 1)
    if ($hoechste.Count -and $hoechste[0] -ge $nummer) {
        throw "Es gibt schon das Paket $($hoechste[0]) (Markierung oder Ablage), version.txt nennt aber $nummer. version.txt auf eine höhere Nummer setzen und committen."
    }
    Write-Output $nummer.ToString()
    return
}

$nummer = Read-Nummer $Version '-Version'
if ($nummer -ne (Read-Nummer ((Invoke-Git show HEAD:version.txt) -join '') 'version.txt')) {
    throw "HEAD hat sich seit dem Bau geändert (version.txt nennt nicht mehr $nummer)."
}
$naechste = [version]::new($nummer.Major, $nummer.Minor, $nummer.Build + 1)
Invoke-Git tag -a "v$nummer" -m "Updatepaket $Programm $nummer" | Out-Null
[IO.File]::WriteAllText((Join-Path $Repo 'version.txt'), "$naechste`n", (New-Object Text.UTF8Encoding $false))
Invoke-Git add version.txt | Out-Null
Invoke-Git commit --quiet -m "Updatepaket $nummer gebaut, nächste Version $naechste" | Out-Null
Invoke-GitStill push --quiet --follow-tags | Out-Null
if ($LASTEXITCODE -ne 0) {
    Write-Hinweis "WARNUNG: Push fehlgeschlagen. Markierung v$nummer und version.txt ($naechste) liegen nur lokal. Bald nachholen: git push --follow-tags"
}
Write-Hinweis "Paket $nummer markiert, nächstes Paket: $naechste"
Write-Output $nummer.ToString()
