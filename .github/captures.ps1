# Captures d'écran de l'app installée sur le serveur Windows de GitHub : l'app est lancée en mode
# « essai » (démonstration, rien n'est enregistré) sur chaque écran, puis l'écran est photographié.
# Résultat : build\captures\*.jpg et captures.log.
$ErrorActionPreference = 'Continue'
Set-Location (Split-Path $PSScriptRoot -Parent)
$dossier = 'build\captures'
New-Item -ItemType Directory -Force $dossier | Out-Null
$journal = Join-Path $dossier 'captures.log'
. (Join-Path $PSScriptRoot 'outils.ps1')

$uac = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' -ErrorAction SilentlyContinue).EnableLUA
Note "UAC (EnableLUA) : $uac"
try {
    Set-DisplayResolution -Width 1920 -Height 1080 -Force -ErrorAction Stop
    Note 'Écran passé en 1920 × 1080'
} catch {
    Note "Résolution inchangée : $($_.Exception.Message)"
}
$ecran = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
Note "Écran : $($ecran.Width) × $($ecran.Height)"

$paquet = Get-AppxPackage -Name Kevin22.FluxTVPlayer
if (-not $paquet) { Note 'App non installée : pas de captures'; exit 0 }
$aumid = "$($paquet.PackageFamilyName)!App"
Note "App : $aumid"
$etatApp = Join-Path $env:LOCALAPPDATA "Packages\$($paquet.PackageFamilyName)\LocalState"

# Historique, reprises et favoris de l'app oubliés (library.json et ses copies) : la série française et la série
# anglaise partent du même état (sinon la seconde montre les chaînes et films lancés par la première)
function Oublier {
    Get-Process -Name FluxTV -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Seconds 1
    $effaces = 0
    foreach ($f in 'library.json', 'library.json.tmp', 'library.json.bak') {
        $chemin = Join-Path $etatApp $f
        if (Test-Path $chemin) {
            Remove-Item $chemin -Force -ErrorAction SilentlyContinue
            if (-not (Test-Path $chemin)) { $effaces++ } else { Note "Impossible d'effacer $f" }
        }
    }
    Note "Historique remis à zéro ($effaces fichier(s) effacé(s))"
}

# Écran, attente (secondes). « @en » : le même écran en anglais (fichier « -en »), « @pt » en portugais du Brésil (fichier
# « -pt »). « oubli » : historique remis à zéro.
# « guide », « programme » et « pin » (lot 4) : tant qu'un écran n'existe pas dans ShellPage.StartTest, sa capture montre l'accueil,
# sans erreur ni effet sur les autres
$ecrans = @(
    @('oubli', 0),
    @('intro', 4), @('intro-sortie', 0), @('demarrage', 11), @('setup', 6), @('telephone', 6), @('telephone-aide', 6), @('home', 7), @('rail', 7), @('row', 7), @('live', 8), @('guide', 9), @('guide-categories', 10), @('programme', 9), @('movies', 8), @('series', 8),
    # « movie-more » : résumé trop long, « Lire la suite » ; « movie-text » : ce résumé en entier
    @('movie', 8), @('movie-more', 9), @('movie-text', 9), @('seriesdetail', 8), @('search', 9), @('settings', 7), @('credits', 8), @('pin', 8), @('play-live', 13), @('play-channels', 13),
    @('play-movie', 13), @('play-options', 13),
    # Film en fichier MP4 (pas en HLS) : lu par FFmpeg, comme les films et épisodes des fournisseurs (journal-app.txt :
    # « Lecture par FFmpeg : … »)
    @('play-file', 15),
    # Pack Soutien : proposé, puis acheté (thème Or, badge au coin du logo)
    @('soutien', 8), @('soutien-or', 8), @('home-or', 7),
    # Invitation à noter l'app (une seule fois, après un vrai usage), forcée ici par-dessus l'accueil
    @('noter', 8),
    # Écrans de la 1.7, après les autres pour ne rien changer à leurs captures : programme d'une chaîne jour par jour, fiche et
    # rappel d'un programme, pays et catégories, sauvegarde, assistance, écran d'ambiance ; lecteur : catégories dans la liste
    # des chaînes, vitesse, radio, chaîne refusée par le lecteur de Windows puis lue par FFmpeg (avec les infos techniques ;
    # le film de cette chaîne commence par 9 s de noir)
    @('programme-demain', 10), @('programme-fiche', 10), @('programme-rappel', 11), @('rappel', 8), @('pays', 9), @('pays-ordre', 9),
    @('sauvegarde', 8), @('sauvegarde-telephone', 9), @('reglages-lecture', 8), @('reglages-accueil', 8), @('assistance', 9), @('ambiance', 10),
    @('play-categories', 13), @('play-vitesse', 13), @('play-radio', 13), @('rappel-lecture', 13), @('play-direct-ffmpeg', 30),
    # Film en MKV avec son Dolby Digital 5.1 et sous-titres (Sintel), image décodée par le système comme sur la Xbox, son par
    # FFmpeg ; juste avant la remise à zéro : ce film hors démo n'apparaît dans aucune autre capture
    @('play-mkv', 16), @('play-mkv-options', 16),
    # Le même film avec de grands sous-titres sur fond sombre
    @('play-mkv-sous-titres', 18),
    # Manette pendant ce film, simulée au clavier : Entrée (Ⓐ : pause et commandes), puis M (☰ : options de lecture) ;
    # « focus » : le focus est sans cesse repris hors du lecteur, les touches doivent quand même arriver (3 images chacun)
    @('play-mkv-touches', 16), @('play-mkv-focus', 16),
    # Série anglaise : même état de départ et mêmes écrans, dans le même ordre, que la française
    @('oubli', 0),
    @('language', 5), @('intro@en', 4), @('setup@en', 6), @('telephone@en', 6), @('home@en', 7), @('rail@en', 7), @('live@en', 8), @('guide@en', 9), @('programme@en', 9), @('movies@en', 8), @('series@en', 8),
    @('movie@en', 8), @('seriesdetail@en', 8), @('search@en', 9), @('settings@en', 7), @('pin@en', 8), @('play-live@en', 13), @('play-channels@en', 13),
    @('play-movie@en', 13), @('play-options@en', 13), @('soutien@en', 8), @('soutien-or@en', 8), @('noter@en', 8),
    # Série portugaise (Brésil) : mêmes écrans, dans le même ordre, que l'anglaise, puis ceux de la 1.7
    @('oubli', 0),
    @('intro@pt', 4), @('setup@pt', 6), @('telephone@pt', 6), @('home@pt', 7), @('rail@pt', 7), @('live@pt', 8), @('guide@pt', 9), @('programme@pt', 9), @('movies@pt', 8), @('series@pt', 8),
    @('movie@pt', 8), @('seriesdetail@pt', 8), @('search@pt', 9), @('settings@pt', 7), @('pin@pt', 8), @('play-live@pt', 13), @('play-channels@pt', 13),
    @('play-movie@pt', 13), @('play-options@pt', 13), @('soutien@pt', 8), @('soutien-or@pt', 8), @('noter@pt', 8),
    @('programme-demain@pt', 10), @('programme-rappel@pt', 11), @('rappel@pt', 8), @('pays@pt', 9), @('pays-ordre@pt', 9),
    @('sauvegarde@pt', 8), @('sauvegarde-telephone@pt', 9), @('reglages-lecture@pt', 8), @('reglages-accueil@pt', 8), @('assistance@pt', 9), @('ambiance@pt', 10),
    @('play-categories@pt', 13), @('play-vitesse@pt', 13), @('play-radio@pt', 13), @('play-direct-ffmpeg@pt', 30),
    # En dernier : le changement de langue dans les réglages, vers l'anglais puis vers le portugais (enregistré)
    @('switch', 9), @('switch-pt', 9)
)
# Écrans repris sur la fiche du Store, dans l'ordre de la fiche (Store/Guide-Soumission.md), en français, en anglais et
# en portugais (démonstration uniquement : contenus libres de droits). Pas l'intro : la fiche montre l'app.
$pourLeStore = @('home', 'play-movie', 'live', 'guide', 'movies', 'seriesdetail', 'search', 'telephone', 'movie', 'play-channels')
$pourLeStore += $pourLeStore | ForEach-Object { "$_@en"; "$_@pt" }
foreach ($e in $ecrans) {
    $nom = $e[0]
    if ($nom -eq 'oubli') { Oublier; continue }
    $fichier = $nom -replace '@', '-'
    Get-Process -Name FluxTV -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Seconds 1
    try {
        # « demarrage » : lancement normal (intro, puis choix de la source)
        $arguments = if ($nom -eq 'demarrage') { '' } else { "test:$nom" }
        $pid2 = [Lanceur]::Lancer($aumid, $arguments)
        Note "$nom : lancée (processus $pid2)"
    } catch {
        Note "$nom : lancement impossible : $($_.Exception.Message)"
        continue
    }
    # Une capture qui échoue n'arrête pas les suivantes
    try {
        if ($nom -eq 'demarrage') {
            # Premier lancement : choix de la langue (celle du serveur proposée), validé avec Entrée comme avec Ⓐ
            Start-Sleep -Seconds 5
            Capturer 'premier-lancement'
            [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
            Note 'demarrage : langue validée (Entrée)'
        }
        if ($nom -eq 'intro-sortie') {
            # Fin de l'animation en rafale : de 2,6 s à environ 6 s après le lancement
            Start-Sleep -Milliseconds 2600
            for ($i = 1; $i -le 40; $i++) {
                Capturer ('intro-sortie-{0:D2}' -f $i)
                Start-Sleep -Milliseconds 30
            }
            continue
        }
        Start-Sleep -Seconds $e[1]
        if (-not (Get-Process -Id $pid2 -ErrorAction SilentlyContinue)) { Note "$nom : l'app s'est fermée (plantage ?)" }
        if ($nom -eq 'play-mkv-touches' -or $nom -eq 'play-mkv-focus') {
            # 1 : lecture ; 2 : après Entrée (attendu : pause, commandes affichées) ; 3 : après M (attendu : options)
            Capturer "$fichier-1"
            [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
            Start-Sleep -Seconds 2
            Capturer "$fichier-2"
            [System.Windows.Forms.SendKeys]::SendWait('m')
            Start-Sleep -Seconds 2
            Capturer "$fichier-3"
            Note "$nom : Entrée puis M envoyées"
            continue
        }
        Capturer $fichier -Png:($pourLeStore -contains $nom)
    } catch {
        Note "$nom : capture impossible : $($_.Exception.Message)"
    }
}
Get-Process -Name FluxTV -ErrorAction SilentlyContinue | Stop-Process -Force

# Journal d'erreurs de l'app (mode essai : démonstration, aucun identifiant)
$etat = Join-Path $etatApp 'journal.txt'
if (Test-Path $etat) { Copy-Item $etat (Join-Path $dossier 'journal-app.txt') }

# Adresses de lecture de la démonstration (Core/Demo.cs) : chacune doit encore répondre (code 200 ou 206, vidéo ou
# liste HLS) ; à revoir avant chaque soumission au Store si l'une échoue
try {
    $source = Get-Content (Join-Path (Get-Location) 'Core\Demo.cs') -Raw -Encoding UTF8
    $debuts = @{}
    foreach ($m in [regex]::Matches($source, 'const string (\w+) = "(https://[^"]+)";')) { $debuts[$m.Groups[1].Value] = $m.Groups[2].Value }
    $adresses = @(foreach ($m in [regex]::Matches($source, '(?:(\w+) \+ )?"([^"\s]+\.(?:mp4|mov|m3u8))"')) {
        $debut = $m.Groups[1].Value
        $suite = $m.Groups[2].Value
        if ($debut -and $debuts.ContainsKey($debut)) { $debuts[$debut] + $suite } elseif ($suite -like 'https://*') { $suite }
    }) | Sort-Object -Unique
    $echecs = 0
    foreach ($a in $adresses) {
        try {
            $requete = [System.Net.HttpWebRequest]::Create($a)
            $requete.AddRange(0, 2000)
            $requete.Timeout = 8000
            $requete.ReadWriteTimeout = 8000
            $requete.UserAgent = 'FluxTV-CI'
            $reponse = $requete.GetResponse()
            $code = [int]$reponse.StatusCode
            $type = $reponse.ContentType
            $reponse.Close()
            $bon = ($code -eq 200 -or $code -eq 206) -and ($type -match 'video|mpegurl|octet-stream')
        } catch {
            $code = $_.Exception.Message
            $type = ''
            $bon = $false
        }
        if (-not $bon) { $echecs++ }
        Note "Démo : $(if ($bon) { 'OK' } else { 'ÉCHEC' }) $code $type $a"
    }
    Note "Démo : $($adresses.Count) adresses vérifiées, $echecs en échec"
} catch {
    Note "Démo : vérification des adresses impossible : $($_.Exception.Message)"
}
Get-WinEvent -FilterHashtable @{ LogName = 'Application'; StartTime = (Get-Date).AddMinutes(-15) } -ErrorAction SilentlyContinue |
    Where-Object { $_.Message -match 'FluxTV' -and $_.LevelDisplayName -match 'Erreur|Error' } | Select-Object -First 10 |
    ForEach-Object { Note "Événement Windows : $($_.Message)" }
exit 0
