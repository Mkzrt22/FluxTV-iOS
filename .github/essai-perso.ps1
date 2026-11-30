# Essai de la copie personnelle : un compte FICTIF est ajouté au paquet tout juste compilé (même outil
# que pour la vraie copie personnelle, faite hors de GitHub), puis le paquet est installé et lancé.
# Windows refuse un paquet mal formé ou mal signé : s'il s'installe, la méthode est bonne.
$ErrorActionPreference = 'Continue'
Set-Location (Split-Path $PSScriptRoot -Parent)
$dossier = 'build\captures'
New-Item -ItemType Directory -Force $dossier | Out-Null
$journal = Join-Path $dossier 'perso.log'
. (Join-Path $PSScriptRoot 'outils.ps1')

# osslsigncode (signature des paquets d'app) via MSYS2, présent sur les serveurs Windows de GitHub.
# MSYS2 ne le publie plus que pour « ucrt64 » (l'ancienne variante « mingw64 » a disparu en 2026).
foreach ($variante in @(@('mingw-w64-ucrt-x86_64-osslsigncode', 'C:\msys64\ucrt64\bin'), @('mingw-w64-x86_64-osslsigncode', 'C:\msys64\mingw64\bin'))) {
    if (Get-Command osslsigncode -ErrorAction SilentlyContinue) { break }
    & C:\msys64\usr\bin\bash.exe -lc "pacman -Sy --noconfirm --needed $($variante[0])" 2>&1 | Select-Object -Last 2 | ForEach-Object { Note "$_" }
    $env:PATH = "$($variante[1]);$env:PATH"
}
if (-not (Get-Command osslsigncode -ErrorAction SilentlyContinue)) { Note 'osslsigncode indisponible'; exit 1 }

$env:FLUXTV_SERVEUR = 'http://exemple.invalid:8080'
$env:FLUXTV_UTILISATEUR = 'essai'
$env:FLUXTV_MOTDEPASSE = 'essai'
# Même certificat que le paquet compilé (secrets GitHub, sinon temporaire)
. (Join-Path $PSScriptRoot 'certificat.ps1')
$sig = Get-Signature
$env:FLUXTV_PFX = $sig.Pfx
$env:FLUXTV_PFX_MOTDEPASSE = $sig.MotDePasse
python -I -B Ajouter-Compte.py build\paquet\FluxTV.msix build\FluxTV-essai-perso.msix 2>&1 | ForEach-Object { Note "$_" }
if (-not (Test-Path build\FluxTV-essai-perso.msix)) { Note 'Paquet personnel non créé'; exit 1 }

Get-Process -Name FluxTV -ErrorAction SilentlyContinue | Stop-Process -Force
Get-AppxPackage -Name Kevin22.FluxTVPlayer | Remove-AppxPackage
$deps = @(Get-ChildItem build\paquet\Dependances -File | ForEach-Object { $_.FullName })
try {
    Add-AppxPackage -Path build\FluxTV-essai-perso.msix -DependencyPath $deps -ErrorAction Stop
    Note 'Paquet personnel installé'
} catch {
    Note "Installation refusée : $($_.Exception.Message)"
    exit 1
}

# Lancement ordinaire : l'app doit s'ouvrir sur le compte intégré (serveur fictif : erreur de connexion attendue)
$paquet = Get-AppxPackage -Name Kevin22.FluxTVPlayer
$aumid = "$($paquet.PackageFamilyName)!App"
try {
    $pid2 = [Lanceur]::Lancer($aumid, '')
    Note "perso : lancée (processus $pid2)"
    # Premier lancement : choix de la langue, validé avec Entrée (comme avec Ⓐ)
    Start-Sleep -Seconds 5
    Capturer 'perso-langue'
    [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
    Start-Sleep -Seconds 10
    Capturer 'perso'
    $etat = Join-Path $env:LOCALAPPDATA "Packages\$($paquet.PackageFamilyName)\LocalState\journal.txt"
    if (Test-Path $etat) { Get-Content $etat | ForEach-Object { Note "journal de l'app : $_" } }
} catch {
    Note "perso : lancement impossible : $($_.Exception.Message)"
}
Get-Process -Name FluxTV -ErrorAction SilentlyContinue | Stop-Process -Force
exit 0
