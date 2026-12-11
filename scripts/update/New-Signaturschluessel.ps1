<#
  Erzeugt einmalig den Signaturschlüssel für Updatepakete auf dem Baurechner.
  Der geheime Teil wird mit dem Windows-Konto verschlüsselt (DPAPI) und ist nur dort verwendbar.
  Geht er verloren, einfach neu erzeugen und den neuen öffentlichen Teil auf den Server legen.
#>
param([string]$Ordner = (Join-Path $env:USERPROFILE '.gsm-signatur'))
$ErrorActionPreference = 'Stop'
$geheim = Join-Path $Ordner 'signaturschluessel.dpapi'
$oeffentlich = Join-Path $Ordner "$($env:COMPUTERNAME).xml"
if (Test-Path -LiteralPath $geheim) { throw "Es gibt schon einen Schlüssel: $geheim" }
New-Item -ItemType Directory -Path $Ordner -Force | Out-Null
$rsa = New-Object Security.Cryptography.RSACryptoServiceProvider 3072
try {
    $rsa.PersistKeyInCsp = $false
    $text = ConvertTo-SecureString $rsa.ToXmlString($true) -AsPlainText -Force | ConvertFrom-SecureString
    [IO.File]::WriteAllText($geheim, $text)
    [IO.File]::WriteAllText($oeffentlich, $rsa.ToXmlString($false))
}
finally { $rsa.Dispose() }
Write-Output "Geheimer Schlüssel:     $geheim  (nicht weitergeben)"
Write-Output "Öffentlicher Schlüssel: $oeffentlich  (auf dem Server nach _Update\Schluessel)"
