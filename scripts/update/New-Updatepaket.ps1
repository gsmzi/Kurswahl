<#
  Macht aus einem fertig gebauten Ordner ein signiertes Updatepaket GSM-<Programm>-<Version>.zip.
  Der Ordner enthält die Programmordner; programm.json nennt sie unter "teile".
  Wird von den Bauskripten der drei Programme aufgerufen. Gibt den Pfad des ZIP zurück.
#>
param(
    [Parameter(Mandatory)][string]$Inhalt,
    [Parameter(Mandatory)][string]$Programmdatei,
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [Parameter(Mandatory)][string]$Ziel,
    [string]$Kennung = '',
    [string]$Schluesselordner = (Join-Path $env:USERPROFILE '.gsm-signatur')
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$utf8 = New-Object Text.UTF8Encoding $false
$Inhalt = (Resolve-Path -LiteralPath $Inhalt).ProviderPath.TrimEnd('\')
$geheim = Join-Path $Schluesselordner 'signaturschluessel.dpapi'
if (-not (Test-Path -LiteralPath $geheim)) { throw "Kein Signaturschlüssel in $Schluesselordner. Auf dem Baurechner einmalig New-Signaturschluessel.ps1 ausführen." }

$programm = ConvertFrom-Json ([IO.File]::ReadAllText((Resolve-Path -LiteralPath $Programmdatei).ProviderPath))
New-Item -ItemType Directory -Path (Join-Path $Inhalt '_Update') -Force | Out-Null
Copy-Item -LiteralPath $Programmdatei -Destination (Join-Path $Inhalt '_Update\programm.json') -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Update-GsmProgramm.ps1') -Destination (Join-Path $Inhalt '_Update') -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Aktualisieren.cmd') -Destination $Inhalt -Force
$info = [ordered]@{ programm = $programm.programm; version = $Version; informationalVersion = $(if ($Kennung) { $Kennung } else { $Version }); builtAt = (Get-Date).ToUniversalTime().ToString('o') }
[IO.File]::WriteAllText((Join-Path $Inhalt 'version.json'), (ConvertTo-Json $info), $utf8)

foreach ($alt in 'SHA256.json', 'SHA256.json.sig') { $p = Join-Path $Inhalt $alt; if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p } }
$liste = @(Get-ChildItem -LiteralPath $Inhalt -File -Recurse -Force | Sort-Object FullName | ForEach-Object {
        [pscustomobject]@{ path = $_.FullName.Substring($Inhalt.Length + 1); sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash } })
$listeBytes = $utf8.GetBytes((ConvertTo-Json -InputObject $liste -Depth 3))
[IO.File]::WriteAllBytes((Join-Path $Inhalt 'SHA256.json'), $listeBytes)

$sicher = ConvertTo-SecureString ([IO.File]::ReadAllText($geheim).Trim())
$rsa = [Security.Cryptography.RSA]::Create()
try {
    $rsa.FromXmlString((New-Object Net.NetworkCredential('', $sicher)).Password)
    $signatur = $rsa.SignData($listeBytes, [Security.Cryptography.HashAlgorithmName]::SHA256, [Security.Cryptography.RSASignaturePadding]::Pkcs1)
}
finally { $rsa.Dispose() }
[IO.File]::WriteAllText((Join-Path $Inhalt 'SHA256.json.sig'), [Convert]::ToBase64String($signatur))

New-Item -ItemType Directory -Path $Ziel -Force | Out-Null
$zip = Join-Path (Resolve-Path -LiteralPath $Ziel).ProviderPath "$($programm.programm)-$Version.zip"
if (Test-Path -LiteralPath $zip) { throw "Paket gibt es schon: $zip" }
# Erst unter anderem Namen schreiben, damit im Tauschordner nie ein halbes Paket als fertig erscheint.
[IO.Compression.ZipFile]::CreateFromDirectory($Inhalt, "$zip.unfertig", [IO.Compression.CompressionLevel]::Optimal, $false)
# Dieselben Grenzen wie in Update-GsmProgramm.ps1, sonst fiele ein zu großes Paket erst auf dem Server auf.
$entpackt = (Get-ChildItem -LiteralPath $Inhalt -File -Recurse -Force | Measure-Object Length -Sum).Sum
if ((Get-Item -LiteralPath "$zip.unfertig").Length -gt 500MB -or $entpackt -gt 2000MB) { Remove-Item -LiteralPath "$zip.unfertig"; throw 'Das Paket ist zu groß (höchstens 500 MB gepackt, 2000 MB entpackt).' }
[IO.File]::Move("$zip.unfertig", $zip)
Write-Output $zip
