# Certificat de signature des paquets à installer soi-même (Device Portal, copie personnelle).
# Il n'est JAMAIS dans le dépôt (public) : la clé privée vient des secrets GitHub XBOX_PFX_BASE64 et
# XBOX_PFX_PASSWORD. Sans ces secrets, un certificat temporaire est fabriqué pour cette compilation
# (même sujet que l'éditeur, donc même identité d'app ; son .cer est livré dans le .zip).
# Tout est rangé dans le dossier temporaire du serveur, hors de build\ : rien n'est publié.
# Utilisation : . .github\certificat.ps1 ; $sig = Get-Signature  →  Pfx, Cer, MotDePasse, Empreinte, Origine

function Get-Signature {
    $sujet = 'CN=05FD659D-6D1F-4B5B-ADB5-C9C3AED73597'
    $dossier = Join-Path $env:RUNNER_TEMP 'signature'
    $pfx = Join-Path $dossier 'FluxTV.pfx'
    $cer = Join-Path $dossier 'FluxTV.cer'
    $mdpFichier = Join-Path $dossier 'motdepasse.txt'
    $origine = Join-Path $dossier 'origine.txt'
    if (-not (Test-Path $pfx)) {
        New-Item -ItemType Directory -Force $dossier | Out-Null
        if ($env:XBOX_PFX_BASE64 -and $env:XBOX_PFX_PASSWORD) {
            [IO.File]::WriteAllBytes($pfx, [Convert]::FromBase64String($env:XBOX_PFX_BASE64.Trim()))
            Set-Content -Path $mdpFichier -Value $env:XBOX_PFX_PASSWORD -NoNewline -Encoding ascii
            Set-Content -Path $origine -Value 'secret GitHub' -Encoding ascii
        } else {
            $mdp = -join ((48..57) + (65..90) + (97..122) | Get-Random -Count 24 | ForEach-Object { [char]$_ })
            $cert = New-SelfSignedCertificate -Type Custom -Subject $sujet -KeyUsage DigitalSignature `
                -FriendlyName 'FluxTV (temporaire)' -CertStoreLocation Cert:\CurrentUser\My `
                -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}') `
                -KeyAlgorithm RSA -KeyLength 3072 -HashAlgorithm SHA256 -NotAfter (Get-Date).AddYears(2)
            Export-PfxCertificate -Cert $cert -FilePath $pfx -Password (ConvertTo-SecureString $mdp -AsPlainText -Force) | Out-Null
            Set-Content -Path $mdpFichier -Value $mdp -NoNewline -Encoding ascii
            Set-Content -Path $origine -Value 'temporaire (secrets XBOX_PFX_BASE64 / XBOX_PFX_PASSWORD absents)' -Encoding ascii
        }
        $motDePasse = ConvertTo-SecureString (Get-Content $mdpFichier -Raw) -AsPlainText -Force
        $importe = Import-PfxCertificate -FilePath $pfx -CertStoreLocation Cert:\CurrentUser\My -Password $motDePasse
        if ($importe.Subject -ne $sujet) { throw "Le certificat ($($importe.Subject)) n'a pas le sujet de l'éditeur ($sujet)" }
        Export-Certificate -Cert $importe -FilePath $cer -Type CERT | Out-Null
    }
    $mdp = Get-Content $mdpFichier -Raw
    $c = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2($cer)
    [pscustomobject]@{
        Pfx = $pfx; Cer = $cer; MotDePasse = $mdp; Empreinte = $c.Thumbprint
        Origine = (Get-Content $origine -Raw).Trim()
    }
}
