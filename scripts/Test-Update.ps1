# Prüft Paket, Einrichtung und Update mit kleinen nachgemachten Programmen (kein echter Programmbau nötig).
# Echt sind Signatur, Paket und beide Skripte unter Windows PowerShell 5.1. Nachgeahmt sind Rechte und Freigabe, der Rechner
# bleibt unverändert; das zeigt erst der Lauf auf dem Server. Manipulierte Pakete, Stromausfall und Rückkehr prüft
# tests/update.test.ps1 im Repo Anmeldung-Klasse5, dort wird das gemeinsame Skript gepflegt.
$ErrorActionPreference = 'Stop'
$skripte = Join-Path $PSScriptRoot 'update'
$work = Join-Path ([IO.Path]::GetTempPath()) ('gsm-update-test-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
$basis = "$work\basis"; $stamm = "$basis\GSM-Kurswahl"; $tausch = "$work\tausch"; $ein = "$work\einrichtung"; $lauf = "$work\lauf.txt"
$bom = New-Object Text.UTF8Encoding $true
$ich = [Security.Principal.WindowsIdentity]::GetCurrent()
function Assert-True([bool]$ok, [string]$text) { if (-not $ok) { throw "Update-Test fehlgeschlagen: $text" }; Write-Output "OK: $text" }
function Starten([string]$skript, [string[]]$mehr) {
    # Wie Aktualisieren.cmd: kein geerbter Modulpfad von PowerShell 7. Erwartete Fehlermeldungen sind kein Abbruch.
    $savedModulePath = $env:PSModulePath
    $savedExitCode = $global:LASTEXITCODE
    $env:PSModulePath = $null
    $ErrorActionPreference = 'Continue'
    try {
        & powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$work\nach.ps1" $skript @mehr *> $lauf
        return $LASTEXITCODE
    }
    finally {
        $env:PSModulePath = $savedModulePath
        # Der erwartete Fehlercode des Kindes darf den Workflow nicht als fehlgeschlagen markieren.
        $global:LASTEXITCODE = $savedExitCode
    }
}
function Einrichten([string]$wer = '') { $a = @('-Basis', $basis, '-Paketordner', $tausch, '-Servername', 'testserver'); if ($wer) { $a += '-Berechtigte', $wer }; return Starten "$ein\Einrichten.ps1" $a }
function Lies([string]$pfad) { if (Test-Path $pfad) { [IO.File]::ReadAllText($pfad) } else { '' } }
function New-Package([string]$version) {
    $inhalt = "$work\bau-$version"
    foreach ($o in 'TeacherApp', 'StudentApp', 'docs') { New-Item -ItemType Directory -Path "$inhalt\$o" -Force | Out-Null }
    [IO.File]::WriteAllText("$inhalt\TeacherApp\GsmKurswahl.TeacherApp.exe", "lehrer $version")
    [IO.File]::WriteAllText("$inhalt\TeacherApp\schulvorgaben.json", '{"distributionRoot":"M:\\Allgemein"}')
    [IO.File]::WriteAllText("$inhalt\TeacherApp\lehrerprogramm.sperre", '')
    [IO.File]::WriteAllText("$inhalt\StudentApp\GsmKurswahl.StudentApp.exe", "schueler $version")
    [IO.File]::WriteAllText("$inhalt\docs\BETRIEB.md", "doku $version")
    foreach ($d in 'README.md', 'LIESMICH.txt') { [IO.File]::WriteAllText("$inhalt\$d", $version) }
    & "$skripte\New-Updatepaket.ps1" -Inhalt $inhalt -Programmdatei "$skripte\programm.json" -Version $version -Ziel $tausch -Schluesselordner "$work\key" | Out-Null
}
$nachahmung = @'
param([string]$Skript)
function Merke($d, $t) { [IO.File]::AppendAllText("$PSScriptRoot\$d.txt", "$t`r`n") }
function fltmc { $global:LASTEXITCODE = 0 }
function Set-Acl($LiteralPath, $AclObject) {
    $binaer = [Convert]::ToBase64String($AclObject.GetSecurityDescriptorBinaryForm())
    Merke rechte "$(Split-Path $LiteralPath -Leaf) $binaer"
}
function Get-Acl($LiteralPath) { [pscustomobject]@{} | Add-Member ScriptMethod GetOwner { [pscustomobject]@{ Value = 'S-1-5-32-544' } } -PassThru }
function Get-SmbShare($Name) { if ($Name -eq 'GSM-Start') { if (Test-Path "$PSScriptRoot\start.txt") { [pscustomobject]@{ Path = [IO.File]::ReadAllText("$PSScriptRoot\start.txt") } } } elseif (Test-Path "$PSScriptRoot\freigabe.txt") { [pscustomobject]@{ Path = ([IO.File]::ReadAllLines("$PSScriptRoot\freigabe.txt"))[0] } } }
function Remove-SmbShare($Name, [switch]$Force) { Remove-Item "$PSScriptRoot\freigabe.txt" }
function New-SmbShare($Name, $Path, $Description, $ChangeAccess, $CachingMode, $EncryptData, $ReadAccess) {
    if ($Name -eq 'GSM-Start') { [IO.File]::WriteAllText("$PSScriptRoot\start.txt", $Path); return }
    [IO.File]::WriteAllText("$PSScriptRoot\freigabe.txt", "$Path`r`n$Name|$($ChangeAccess -join ',')|$CachingMode|$EncryptData") }
# Einrichten.ps1 ruft das Update-Skript in einer eigenen PowerShell auf, auch dort gelten die Nachahmungen.
function powershell.exe { $rest = @($args | Select-Object -Skip 4); & "$PSHOME\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File "$PSScriptRoot\nach.ps1" @rest }
& $Skript @args
exit $LASTEXITCODE
'@

try {
    New-Item -ItemType Directory -Path $work, $ein, $tausch | Out-Null
    [IO.File]::WriteAllText("$work\nach.ps1", $nachahmung, $bom)
    & "$skripte\New-Signaturschluessel.ps1" -Ordner "$work\key" | Out-Null
    Copy-Item "$skripte\Update-GsmProgramm.ps1", "$skripte\einrichtung.json" $ein
    Copy-Item "$work\key\*.xml" $ein
    Copy-Item "$skripte\Einrichten-Freigabe.ps1" "$ein\Einrichten.ps1"
    New-Package '1.0.0'

    Assert-True ((Einrichten) -eq 1 -and -not (Test-Path $basis)) 'Ohne Berechtigte ändert sich nichts'
    Assert-True ((Einrichten 'GIBTESNICHT\niemand') -eq 1 -and -not (Test-Path $basis)) 'Unbekanntes Konto wird vor allen Änderungen abgewiesen'
    Assert-True ((Einrichten $ich.Name) -eq 0) 'Einrichtung installiert das Programm'
    Assert-True ((Lies "$stamm\TeacherApp\GsmKurswahl.TeacherApp.exe") -eq 'lehrer 1.0.0' -and (Test-Path "$stamm\daten")) 'Programm und Datenordner sind da'
    # SDDL kann bekannte Konten und Rechte abkürzen. Die binären Einträge unabhängig davon prüfen.
    $rechte = @{}
    foreach ($zeile in Get-Content "$work\rechte.txt") {
        $ordner, $binaer = $zeile -split ' ', 2
        $deskriptor = [Security.AccessControl.RawSecurityDescriptor]::new([Convert]::FromBase64String($binaer), 0)
        $rechte[$ordner] = @($deskriptor.DiscretionaryAcl)
    }
    $sid = $ich.User.Value
    $basisrecht = @($rechte['basis'] | Where-Object { $_.SecurityIdentifier.Value -eq $sid })
    Assert-True ($rechte.ContainsKey('basis') -and $basisrecht.Count -eq 0) 'Der übergeordnete Ordner bleibt für Lehrkräfte gesperrt'
    $programmrecht = @($rechte['GSM-Kurswahl'] | Where-Object { $_.SecurityIdentifier.Value -eq $sid })
    $datenrecht = @($rechte['daten'] | Where-Object { $_.SecurityIdentifier.Value -eq $sid })
    Assert-True ($programmrecht.Count -eq 1 -and $programmrecht[0].AceType -eq 'AccessAllowed' -and $programmrecht[0].AccessMask -eq 0x1200a9 -and
        $datenrecht.Count -eq 1 -and $datenrecht[0].AceType -eq 'AccessAllowed' -and $datenrecht[0].AccessMask -eq 0x1301bf) 'Programm nur lesbar, Datenordner beschreibbar'
    $allgemeineRechte = foreach ($acl in $rechte.Values) {
        $acl | Where-Object { $_.SecurityIdentifier.Value -notin @('S-1-5-18', 'S-1-5-32-544', 'S-1-5-20', $sid) }
    }
    Assert-True (-not $allgemeineRechte) 'Keine Rechte für alle'
    Assert-True ((Lies "$work\freigabe.txt") -eq "$stamm`r`nGSM-Kurswahl|$($ich.Name)|None|False") 'Freigabe nur für die Berechtigten'
    $lnk = (New-Object -ComObject WScript.Shell).CreateShortcut("$stamm\Kurswahl.lnk")
    Assert-True ($lnk.TargetPath -eq '\\testserver\GSM-Kurswahl\TeacherApp\GsmKurswahl.TeacherApp.exe' -and $lnk.Arguments -eq '--bestand "\\testserver\GSM-Kurswahl\daten"') 'Verknüpfung öffnet den gemeinsamen Bestand'

    [IO.File]::WriteAllText("$stamm\TeacherApp\schulvorgaben.json", '{"distributionRoot":"X:\\Eigen"}')
    [IO.File]::WriteAllText("$stamm\daten\workspace.json", 'Bestand')
    New-Package '1.0.1'
    $offen = [IO.File]::Open("$stamm\TeacherApp\lehrerprogramm.sperre", 'Open', 'Read', 'None')
    try {
        Assert-True ((Starten "$stamm\_Update\Update-GsmProgramm.ps1" @('-Stammordner', $stamm)) -eq 1 -and (Lies "$stamm\TeacherApp\GsmKurswahl.TeacherApp.exe") -eq 'lehrer 1.0.0') 'Kein Update bei geöffnetem Lehrerprogramm'
        Assert-True ((Einrichten) -eq 1 -and (Lies $lauf) -match 'noch ge') 'Keine Einrichtung bei geöffnetem Lehrerprogramm'
    }
    finally { $offen.Dispose() }
    Assert-True ((Starten "$stamm\_Update\Update-GsmProgramm.ps1" @('-Stammordner', $stamm)) -eq 0 -and (Lies "$stamm\StudentApp\GsmKurswahl.StudentApp.exe") -eq 'schueler 1.0.1') 'Update ersetzt beide Programme'
    Assert-True ((Lies "$stamm\TeacherApp\schulvorgaben.json") -match 'Eigen' -and (Lies "$stamm\daten\workspace.json") -eq 'Bestand' -and (Test-Path "$stamm\Kurswahl.lnk")) 'Schulvorgaben, Daten und Verknüpfung bleiben'
    # Ohne Domäne (GitHub) gibt es die Freigabe nicht, das Update läuft trotzdem.
    if ((Get-CimInstance Win32_ComputerSystem).PartOfDomain) { Assert-True (Test-Path "$basis\GSM-Start\Kurswahl.lnk") 'Verknüpfung liegt auch in GSM-Start' }
    Assert-True ((Einrichten) -eq 0 -and (Lies "$work\freigabe.txt") -match [regex]::Escape($ich.Name)) 'Einrichtung wiederholbar, Berechtigte sind gemerkt'

    [IO.File]::WriteAllText("$work\freigabe.txt", "C:\Anderswo`r`nx")
    Assert-True ((Einrichten) -eq 1 -and (Lies "$work\freigabe.txt") -match 'Anderswo') 'Eine fremde Freigabe gleichen Namens bleibt unangetastet'
    Write-Output 'Alle Update-Tests bestanden.'
}
catch { if (Test-Path $lauf) { Get-Content $lauf }; throw }
finally { if (Test-Path $work) { Remove-Item -LiteralPath $work -Recurse -Force } }
