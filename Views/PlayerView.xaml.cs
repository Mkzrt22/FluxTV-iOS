using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using FFmpegInteropX;
using FluxTV.Core;
using FluxTV.Services;
using FluxTV.UI;
using Windows.Foundation.Collections;
using Windows.Media;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Media.Streaming.Adaptive;
using Windows.Networking.Connectivity;
using Windows.Storage.Streams;
using Windows.System.Display;
using Windows.UI;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Animation;

namespace FluxTV.Views
{
    /// <summary>
    /// Lecteur plein écran (lecteur vidéo de la console : HLS, MP4, MKV, Dolby).
    /// Direct : ⬆⬇ ou LB/RB zappent, ⧉ revient à la chaîne précédente, les chiffres (télécommande, clavier) tapent un
    /// numéro de chaîne, Ⓧ ouvre la liste des chaînes (où Ⓨ met une chaîne en favori) ; « Depuis le début » rejoue le
    /// programme en cours (serveur avec replay). Films, séries et replays : ⬅➡ reculent ou avancent (un seul saut quand
    /// les appuis s'arrêtent), Ⓐ met en pause. Ⓨ : audio, sous-titres, format d'image, vitesse, minuterie de mise en veille
    /// et infos techniques (LB/RB d'une rubrique à l'autre).
    /// Ⓑ : masque, puis ferme ; pendant un replay lancé depuis le direct, revient à la chaîne.
    /// </summary>
    public sealed partial class PlayerView : UserControl
    {
        enum Overlay { Hidden, Banner, Full }

        /// <summary>
        /// Format du direct qui a marché pendant cette session (m3u8 ou ts) : retenu seulement quand l'ouverture
        /// d'une chaîne a échoué dans son format d'origine et réussi dans l'autre. Oublié si la source change.
        /// </summary>
        static string workingLiveExt;
        static Source workingLiveSource;
        static string workingLiveFormat;

        /// <summary>Chien de garde : ouverture, ou mise en mémoire tampon d'un direct, plus longue que ça = échec.</summary>
        const double WatchdogSeconds = 15;
        /// <summary>
        /// Ouverture par FFmpeg (qui analyse d'abord le fichier), ou image d'un film, d'un épisode ou d'un replay figée,
        /// plus longue que ça = échec, puis nouvel essai à la même position (plus de chargement sans fin).
        /// </summary>
        const double VodWatchdogSeconds = 30;
        /// <summary>FFmpeg absent ou inutilisable sur cet appareil (fichier manquant dans le paquet) : plus essayé de la session.</summary>
        static bool ffmpegBroken;
        /// <summary>
        /// Chaînes (et replays) refusés par le lecteur de la console et que FFmpeg a su ouvrir pendant cette session, avec
        /// l'adresse qui a marché : directement avec lui les fois suivantes. Oubliés si la source change.
        /// </summary>
        static readonly Dictionary<string, string> ffmpegChannels = new Dictionary<string, string>(StringComparer.Ordinal);
        static Source ffmpegChannelsSource;
        /// <summary>Écran de test de la CI (« play-direct-ffmpeg ») : le lecteur de la console refuse toutes les chaînes.</summary>
        internal static bool RefuseChannelsForTest;
        /// <summary>
        /// Écran de test de la CI (« play-mkv ») : image toujours confiée au décodeur du système, comme sur la Xbox (le serveur
        /// de la CI n'a pas de carte graphique : FFmpeg y décoderait l'image lui-même).
        /// </summary>
        internal static bool SystemDecoderForTest;
        /// <summary>Code d'erreur « délai dépassé » (HRESULT_FROM_WIN32(ERROR_TIMEOUT)), pour le journal.</summary>
        const int TimeoutCode = unchecked((int)0x800705B4);

        public event Action Closed;

        readonly AppState app = AppState.Current;
        readonly MediaPlayer player;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        readonly DispatcherTimer upNextTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        readonly DisplayRequest display = new DisplayRequest();
        bool displayActive;

        PlayerRequest request;
        PlayItem current;
        MediaPlaybackItem item;
        // Objets de l'élément en cours, fermés dès qu'on passe à un autre (connexion au serveur libérée)
        MediaSource mediaSource;
        AdaptiveMediaSource adaptive;
        Windows.Web.Http.HttpClient httpClient;
        /// <summary>Film ou épisode lu par FFmpeg : gardé tant que la lecture dure (sinon elle s'arrête), fermé avec l'élément.</summary>
        FFmpegMediaSource ffmpeg;
        /// <summary>L'essai d'ouverture en cours passe par FFmpeg.</summary>
        bool viaFFmpeg;
        /// <summary>FFmpeg n'a pas pu lire cet élément : le lecteur de la console prend le relais, jusqu'à l'élément suivant.</summary>
        bool nativeFallback;
        /// <summary>
        /// FFmpeg n'a pas ouvert ou pas démarré cet élément, peut-être à cause du réseau (ou d'un serveur qui refuse un
        /// instant une seconde connexion), pas forcément du format.
        /// </summary>
        bool ffmpegOpenFailed;
        /// <summary>FFmpeg déjà réessayé après un format refusé par le lecteur de la console (une seule fois par élément).</summary>
        bool ffmpegRetried;
        /// <summary>Chaîne ou replay confié à FFmpeg : le lecteur de la console en refuse l'image ou le son.</summary>
        bool channelFFmpeg;
        /// <summary>Chaîne ou replay : ce qui a été essayé, tant que le lecteur de la console en refuse le format.</summary>
        FormatFallback fallback = new FormatFallback();
        /// <summary>Le lecteur de la console a déjà lu cette chaîne une dizaine de secondes : un échec n'est plus une affaire de format.</summary>
        bool playedWell;
        /// <summary>Fermetures de sources FFmpeg en cours, hors du fil de l'interface (voir <see cref="CloseFFmpeg"/>).</summary>
        Task ffmpegClosing = Task.CompletedTask;
        string currentUrl;
        /// <summary>Adresse choisie à l'ouverture de l'élément (format d'origine du direct).</summary>
        string startUrl;
        /// <summary>Adresse de départ de la série de reconnexions en cours (le format alterne autour d'elle).</summary>
        string retryBaseUrl;
        /// <summary>Numéro de la tentative d'ouverture : une réponse d'une tentative dépassée est ignorée.</summary>
        int generation;
        Overlay overlay = Overlay.Hidden;
        DateTime lastInteraction = DateTime.UtcNow;
        DateTime lastSave = DateTime.UtcNow;
        DateTime openedAt;
        int seekRepeat;
        bool closed;
        bool opened;
        /// <summary>L'élément en cours s'est ouvert au moins une fois (sinon : échec à l'ouverture).</summary>
        bool everOpened;
        bool failedShown;
        bool endedHandled;
        bool authRetried;
        bool upNextSet;
        int failures;
        // Chien de garde
        bool attempting;
        DateTime attemptAt;
        DateTime bufferingSince;
        // Film, épisode, replay : position figée depuis ce moment (lecture ou mise en mémoire tampon), et laquelle
        DateTime stallSince;
        double stallPosition;
        /// <summary>La lecture a avancé depuis la dernière ouverture (sinon : l'image n'a jamais démarré).</summary>
        bool advanced;
        /// <summary>Dernier passage du chien de garde (un long écart = app suspendue : rien n'est compté pendant ce temps).</summary>
        DateTime watchdogTick;
        /// <summary>Film ou épisode arrivé au bout bien avant sa durée : position de cet arrêt (-1 : aucun).</summary>
        double earlyEndAt = -1;
        /// <summary>Dernière position connue (film, épisode) : reprise après un échec.</summary>
        double lastPosition;
        // Direct : l'historique n'est complété qu'après une dizaine de secondes de lecture
        double liveSeconds;
        bool historyAdded;
        Episode upNextEpisode;
        int upNextLeft;
        /// <summary>Lignes de la liste des chaînes du lecteur (vide quand elle est fermée).</summary>
        List<ChannelItem> panelChannels = new List<ChannelItem>();
        /// <summary>Catégories proposées dans la liste des chaînes, chacune avec les siennes, et celle qui est affichée.</summary>
        List<(CategoryItem Item, List<LiveChannel> Channels)> panelCategories = new List<(CategoryItem Item, List<LiveChannel> Channels)>();
        int panelCategory;
        /// <summary>Dernière remise à jour des programmes de la liste des chaînes ouverte.</summary>
        DateTime panelRefreshedAt;
        bool holdOverlay;
        DateTime lastTick;
        double unsentSeconds;
        // Direct : chaîne précédente (⧉) et numéro tapé avec les chiffres de la télécommande ou du clavier
        /// <summary>Chaîne où ramène ⧉ : la dernière quittée (pas celles juste traversées en zappant).</summary>
        string previousLiveId;
        string digits = "";
        const int MaxDigits = 5;
        readonly DispatcherTimer digitTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        /// <summary>Durée de pause du direct au-delà de laquelle la reprise revient au direct.</summary>
        const double LivePauseSeconds = 30;
        /// <summary>Direct en pause depuis ce moment (default : pas en pause).</summary>
        DateTime livePausedAt;
        // Avance et recul groupés : cible affichée sur la barre, un seul déplacement 500 ms après le dernier appui
        double? seekTarget;
        readonly DispatcherTimer seekTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        /// <summary>Reprise : position de départ demandée, vérifiée dès les premières secondes de lecture.</summary>
        double startCheck;
        /// <summary>Carte « Épisode suivant » : pendant le générique (Credits) ou à la fin de l'épisode (End).</summary>
        enum UpNextMode { None, Credits, End }
        UpNextMode upNextMode;
        /// <summary>Carte du générique déjà proposée pour cet épisode.</summary>
        bool upNextOffered;
        // Langues préférées : appliquées tant que l'utilisateur n'a pas choisi lui-même une piste de l'élément en cours
        MediaPlaybackItem audioPickedFor, subtitlePickedFor;
        // Fréquence de la télé : élément déjà traité, et pause le temps du changement de mode
        MediaPlaybackItem rateItem;
        bool pausedForRate;
        /// <summary>
        /// Pause demandée (Ⓐ, Lecture/Pause, télécommande) : rien ne relance la lecture tout seul (reconnexion après une
        /// coupure du serveur, fin du changement de fréquence de la télé) ; seul Lecture la relance.
        /// </summary>
        bool userPaused;
        /// <summary>
        /// En pause sans flux ouvert : flux qui refuse la pause, ou connexion coupée par le serveur pendant la pause.
        /// Lecture rouvre le flux à la position gardée (le direct : en temps réel).
        /// </summary>
        bool pauseReleased;
        /// <summary>Position et durée affichées au moment de la pause (secondes), gardées pour une pause sans flux.</summary>
        double heldPosition, heldDuration;
        /// <summary>Pause sans flux d'un flux où l'on pouvait se déplacer : ⬅➡ déplacent la position gardée.</summary>
        bool heldSeekable;
        /// <summary>Ⓐ vient d'afficher les commandes : le focus va sur le bouton par défaut au relâchement de la touche.</summary>
        bool focusOnAcceptUp;
        /// <summary>Dernier appui (ou répétition, touche maintenue) de Ⓐ qui a affiché les commandes.</summary>
        DateTime acceptDownAt;
        // Manette : touches reçues par le lecteur (une touche rattrapée par la fenêtre n'est jamais traitée deux fois),
        // focus trouvé hors du lecteur et changements d'activation de la fenêtre déjà notés au journal pour cet élément
        int keysSeen;
        // Ⓐ enfoncé, et dernière fois qu'il a été vu : la répétition d'une touche maintenue est reconnue ici, sans se fier à
        // l'état annoncé par la console (« déjà enfoncée » sur un nouvel appui, Ⓐ serait ignoré)
        bool acceptDown;
        DateTime acceptSeenAt;
        int acceptNotes;
        bool focusLossNoted;
        int windowNotes;
        // Minuterie de mise en veille : heure d'arrêt et choix (30, 60, 90 min, ou fin du programme)
        DateTimeOffset? sleepAt;
        int sleepChoice;
        bool sleepWarned;
        bool sleepClosed;
        // Replay lancé depuis le direct (« Depuis le début ») : la demande et la chaîne du direct quitté, pour y revenir
        // (Ⓑ, « Retour au direct ») ; null pour un replay ouvert ailleurs (guide)
        PlayerRequest liveRequest;
        PlayItem liveItem;
        /// <summary>
        /// Replay dont le flux ne permet pas de se déplacer (TS du serveur) : secondes entre le début de son adresse
        /// d'origine et celui de l'adresse en cours, rouverte à la minute visée. 0 sinon.
        /// </summary>
        double replayShift;

        /// <summary>Temps réellement regardé depuis l'ouverture du lecteur, en secondes (pauses et attentes exclues).</summary>
        public double WatchedSeconds { get; private set; }

        /// <summary>
        /// Le lecteur se ferme sur un message d'erreur, ou par la minuterie de mise en veille : pas le moment d'inviter
        /// à noter l'app.
        /// </summary>
        public bool EndedWithError => ErrorPanel.Visibility == Visibility.Visible || sleepClosed;

        public PlayerView()
        {
            InitializeComponent();
            player = new MediaPlayer { AutoPlay = true, AudioCategory = MediaPlayerAudioCategory.Movie };
            // Événements d'un élément déjà remplacé ou libéré (source nulle) : ignorés
            player.MediaOpened += (s, e) =>
            {
                var source = s.Source;
                Ui(() => { if (source != null && ReferenceEquals(source, item)) OnOpened(); });
            };
            player.MediaFailed += (s, e) =>
            {
                var source = s.Source;
                var error = e.Error;
                var code = e.ExtendedErrorCode?.HResult ?? 0;
                Ui(() => { if (source != null && ReferenceEquals(source, item)) OnFailed(error, code, 0); });
            };
            player.MediaEnded += (s, e) =>
            {
                var source = s.Source;
                Ui(() => { if (source != null && ReferenceEquals(source, item)) OnEnded(); });
            };
            player.PlaybackSession.PlaybackStateChanged += (s, e) => Ui(UpdateState);
            player.PlaybackSession.BufferingStarted += (s, e) => Ui(UpdateState);
            player.PlaybackSession.BufferingEnded += (s, e) => Ui(UpdateState);
            // Télécommande multimédia : chaîne ou épisode précédent / suivant
            player.CommandManager.NextBehavior.EnablingRule = MediaCommandEnablingRule.Always;
            player.CommandManager.PreviousBehavior.EnablingRule = MediaCommandEnablingRule.Always;
            player.CommandManager.NextReceived += (s, e) =>
            {
                e.Handled = true;
                Ui(() => Skip(+1));
            };
            player.CommandManager.PreviousReceived += (s, e) =>
            {
                e.Handled = true;
                Ui(() => Skip(-1));
            };
            // Télécommande multimédia, touches Lecture et Pause : mêmes règles que Ⓐ (une pause tient ; un flux qui
            // refuse la pause est fermé et rouvert à la même minute)
            player.CommandManager.PlayBehavior.EnablingRule = MediaCommandEnablingRule.Always;
            player.CommandManager.PauseBehavior.EnablingRule = MediaCommandEnablingRule.Always;
            player.CommandManager.PlayReceived += (s, e) =>
            {
                e.Handled = true;
                Ui(() => { if (current != null && IsPausedByUser()) ResumeByUser(); });
            };
            player.CommandManager.PauseReceived += (s, e) =>
            {
                e.Handled = true;
                Ui(() => { if (current != null && !IsPausedByUser()) PauseByUser(); });
            };
            Video.SetMediaPlayer(player);
            timer.Tick += (s, e) => OnTick();
            upNextTimer.Tick += (s, e) => OnUpNextTick();
            seekTimer.Tick += (s, e) => CommitSeek();
            digitTimer.Tick += (s, e) => CommitNumber();
            // Format d'image choisi la dernière fois (adapter, remplir ou étirer)
            Video.Stretch = StretchOf(app.Settings.VideoStretch);
            ControlsOut.Completed += (s, e) =>
            {
                if (overlay == Overlay.Hidden) Controls.Visibility = Visibility.Collapsed;
            };
            app.ProgrammesLoaded += OnProgrammes;
            // Retour du réseau pendant qu'une erreur est affichée : nouvel essai (désabonné dans Close)
            try { NetworkInformation.NetworkStatusChanged += OnNetworkStatusChanged; }
            catch (Exception) { }
            // Retour dans l'app (Guide refermé, télé qui change de mode…) : le focus revient au lecteur (désabonné dans Close)
            try { Window.Current.Activated += OnWindowActivated; }
            catch (Exception) { }
            Loaded += (s, e) => Focus(FocusState.Programmatic);
        }

        void Ui(Action a)
        {
            _ = Dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
            {
                if (!closed) a();
            });
        }

        /// <summary>Chaîne regardée en direct (null pendant un film, une série ou un replay).</summary>
        public string LiveChannelId => current != null && current.IsLive ? current.Ref?.Id : null;

        // ───────────────────────────── Ouverture ─────────────────────────────

        public void Load(PlayerRequest req)
        {
            if (closed || req?.Item == null) return;
            // Autre contenu demandé pendant une lecture : la position de l'élément en cours est gardée
            SaveProgress();
            if (SidePanel.Visibility == Visibility.Visible) ClosePanel();
            // Autre chaîne demandée pendant le direct : celle qu'on quitte devient la chaîne précédente (⧉)
            if (current != null && current.IsLive && req.Item.IsLive && current.Ref.Id != req.Item.Ref?.Id) previousLiveId = current.Ref.Id;
            // Replay lancé pendant le direct (« Depuis le début ») : la chaîne quittée et sa liste de zapping restent à
            // portée (Ⓑ, « Retour au direct ») ; un autre replay garde ce même direct ; tout autre contenu l'oublie
            if (!req.Item.IsReplay)
            {
                liveRequest = null;
                liveItem = null;
            }
            else if (current != null && current.IsLive && request != null)
            {
                liveRequest = request;
                liveItem = current;
            }
            request = req;
            focusLossNoted = false;
            windowNotes = 0;
            // Ⓐ qui vient de lancer la lecture est peut-être encore enfoncé : sa répétition n'est pas un nouvel appui
            acceptDown = true;
            acceptSeenAt = DateTime.UtcNow;
            acceptNotes = 0;
            var live = req.Item.IsLive;
            LiveInfo.Visibility = live ? Visibility.Visible : Visibility.Collapsed;
            VodInfo.Visibility = live ? Visibility.Collapsed : Visibility.Visible;
            // Voile du bas : plus haut pour le bloc du direct (logo, programme, horaires, « À suivre »)
            BottomShade.Height = live ? 340 : 300;
            Back10Button.Visibility = live ? Visibility.Collapsed : Visibility.Visible;
            Forward30Button.Visibility = live ? Visibility.Collapsed : Visibility.Visible;
            TracksText.Text = live ? Tr.T("Audio, sous-titres, veille", "Audio, subtitles, sleep") : Tr.T("Audio, sous-titres, vitesse", "Audio, subtitles, speed");
            UpdateChannelButtons();
            // Pendant un replay, le favori est celui de la chaîne (un replay ne se garde pas en favori)
            FavoriteButton.Visibility = live || app.Channel(req.Item.ChannelId) != null ? Visibility.Visible : Visibility.Collapsed;
            LiveHints.Visibility = live ? Visibility.Visible : Visibility.Collapsed;
            // « Depuis le début » : en direct seulement, selon le programme en cours (UpdateLiveInfo)
            RestartButton.Visibility = Visibility.Collapsed;
            // Replay lancé depuis le direct : « Retour au direct » (bouton, aide Ⓑ à droite, et sur le message d'erreur)
            var back = req.Item.IsReplay && liveRequest != null ? Visibility.Visible : Visibility.Collapsed;
            LiveButton.Visibility = back;
            ReplayHints.Visibility = back;
            ErrorLive.Visibility = back;
            timer.Start();
            Start(req.Item);
            ShowOverlay(Overlay.Banner);
            KeepFocusVisible();
        }

        /// <summary>
        /// Ouvre un élément. <paramref name="shift"/> : replay rouvert plus loin (flux où l'on ne peut pas se déplacer),
        /// secondes entre le début de son adresse d'origine et celui de la nouvelle (voir <see cref="replayShift"/>).
        /// </summary>
        /// <param name="sameItem">
        /// Même élément rouvert (reprise d'une pause sans flux) : le choix déjà fait entre FFmpeg et le lecteur de la
        /// console est gardé (un fichier que FFmpeg ne lit pas n'est pas réessayé avec lui, 30 s d'image figée de plus).
        /// </param>
        void Start(PlayItem pi, double shift = 0, bool sameItem = false)
        {
            if (closed || pi == null) return;
            var gen = ++generation;
            current = pi;
            replayShift = pi.IsReplay ? Math.Max(0, shift) : 0;
            opened = false;
            everOpened = false;
            attempting = false;
            endedHandled = false;
            failedShown = false;
            failures = 0;
            authRetried = false;
            if (!sameItem)
            {
                nativeFallback = false;
                ffmpegOpenFailed = false;
                ffmpegRetried = false;
            }
            fallback = new FormatFallback();
            playedWell = false;
            upNextSet = false;
            bufferingSince = default(DateTime);
            stallSince = default(DateTime);
            earlyEndAt = -1;
            lastPosition = 0;
            liveSeconds = 0;
            historyAdded = false;
            upNextOffered = false;
            livePausedAt = default(DateTime);
            startCheck = 0;
            pausedForRate = false;
            userPaused = false;
            pauseReleased = false;
            heldPosition = heldDuration = 0;
            heldSeekable = false;
            CancelSeek();
            CancelNumber();
            HideError();
            HideUpNext();
            // Direct sans calage de la fréquence (réglage) : la télé revient à son mode d'origine (après un film à 24 Hz)
            if (pi.IsLive && !RateMatching(pi)) _ = DisplayRate.RestoreAsync();
            // Format du direct retenu : oublié si la source ou le réglage « Format du direct » a changé
            if (!object.Equals(workingLiveSource, app.Source) || workingLiveFormat != app.Settings.LiveFormat) workingLiveExt = null;
            currentUrl = pi.Url;
            if (pi.IsLive && workingLiveExt != null && pi.Url != null && !pi.Url.EndsWith("." + workingLiveExt, StringComparison.OrdinalIgnoreCase))
            {
                var alt = AlternateUrl(pi.Url);
                if (alt != null && alt.EndsWith("." + workingLiveExt, StringComparison.OrdinalIgnoreCase)) currentUrl = alt;
            }
            // Chaîne (ou replay) que seul FFmpeg a su lire pendant cette session : directement avec lui
            if (!object.Equals(ffmpegChannelsSource, app.Source))
            {
                ffmpegChannelsSource = app.Source;
                ffmpegChannels.Clear();
            }
            channelFFmpeg = ffmpegChannels.TryGetValue(ChannelKey(pi), out var known);
            if (channelFFmpeg && pi.IsLive) currentUrl = known;
            startUrl = currentUrl;
            retryBaseUrl = currentUrl;
            if (pi.IsReplay) ShowReplayTitle(pi);
            else
            {
                TitleText.Text = pi.Title ?? "";
                SubtitleText.Text = pi.Subtitle ?? "";
            }
            LoadingArt.Url = pi.Artwork;
            CoverVideo(true);
            LoadingText.Text = pi.IsLive ? Tr.T("Connexion à la chaîne…", "Connecting to channel…") : Tr.T("Chargement…", "Loading…");
            SetLoading(true);
            NextButton.Visibility = NextEpisode() != null ? Visibility.Visible : Visibility.Collapsed;
            UpdateInfo();
            KeepFocusVisible();
            // L'élément précédent est coupé et libéré tout de suite (dans OpenAsync, avant la première attente)
            _ = OpenAsync(gen, currentUrl);
        }

        /// <summary>
        /// Coupe l'élément en cours (image et son) et ferme ses objets : la connexion au serveur est libérée
        /// avant d'en ouvrir une autre (fournisseurs limités à une connexion).
        /// </summary>
        void ReleaseSource()
        {
            var oldSource = mediaSource;
            var oldAdaptive = adaptive;
            var oldHttp = httpClient;
            var oldFFmpeg = ffmpeg;
            item = null;
            rateItem = null;
            audioPickedFor = null;
            subtitlePickedFor = null;
            mediaSource = null;
            adaptive = null;
            httpClient = null;
            ffmpeg = null;
            viaFFmpeg = false;
            averageBitrate = 0;
            subtitlesStyled = false;
            styledTrack = null;
            TechPanel.Visibility = Visibility.Collapsed;
            HideRadio();
            try
            {
                player.Pause();
                // Lecture par FFmpeg (celle-ci, ou une précédente dont la fermeture n'est pas finie) : l'élément reste dans le
                // lecteur, en pause, jusqu'à ce que FFmpeg soit fermé ; DetachAfterAsync le retire ensuite
                if (oldFFmpeg == null && ffmpegClosing.IsCompleted) player.Source = null;
            }
            catch (Exception) { }
            Free(oldSource);
            Free(oldAdaptive);
            Free(oldHttp);
            if (oldFFmpeg != null) _ = DetachAfterAsync(CloseFFmpeg(oldFFmpeg));
        }

        /// <summary>
        /// Ferme une source FFmpeg hors du fil de l'interface : sa fermeture attend la fin de sa lecture réseau
        /// (interrompue tout de suite) et, faite sur le fil de l'interface ou après le retrait de l'élément du lecteur,
        /// elle peut faire planter l'app (ordre conseillé par les auteurs de la bibliothèque). L'ouverture suivante attend
        /// la fin de cette fermeture : connexion au serveur libérée avant d'en ouvrir une autre.
        /// </summary>
        Task CloseFFmpeg(FFmpegMediaSource source)
        {
            var closing = Task.Run(() => Free(source));
            ffmpegClosing = ffmpegClosing.IsCompleted ? closing : Task.WhenAll(ffmpegClosing, closing);
            return closing;
        }

        /// <summary>FFmpeg fermé : son élément est retiré du lecteur, sauf si un autre l'y a remplacé entre-temps.</summary>
        async Task DetachAfterAsync(Task closing)
        {
            await closing;
            if (closed || item != null) return;
            try { player.Source = null; }
            catch (Exception) { }
        }

        /// <summary>Lecteur fermé : libéré une fois les sources FFmpeg fermées (voir <see cref="CloseFFmpeg"/>).</summary>
        async Task DisposePlayerAfterAsync()
        {
            await ffmpegClosing;
            try { player.Dispose(); }
            catch (Exception) { }
        }

        /// <summary>Ferme un objet du système (source, client HTTP), sans risque d'erreur.</summary>
        static void Free(object o)
        {
            try { (o as IDisposable)?.Dispose(); }
            catch (Exception) { }
        }

        /// <summary>Pendant l'ouverture ou une erreur, le visuel du contenu remplace l'image (l'ancienne vidéo ne reste pas figée).</summary>
        void CoverVideo(bool covered)
        {
            Video.Opacity = covered ? 0 : 1;
            LoadingArt.Visibility = covered ? Visibility.Visible : Visibility.Collapsed;
        }

        static bool IsHls(string url)
        {
            var path = url;
            var q = path.IndexOf('?');
            if (q >= 0) path = path.Substring(0, q);
            return path.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".m3u", StringComparison.OrdinalIgnoreCase);
        }

        async Task OpenAsync(int gen, string url)
        {
            // L'élément précédent (ou l'essai précédent) est coupé avant d'ouvrir celui-ci
            ReleaseSource();
            attempting = true;
            attemptAt = DateTime.UtcNow;
            // Source FFmpeg précédente encore en cours de fermeture : sa connexion est libérée avant d'en ouvrir une autre
            if (!ffmpegClosing.IsCompleted)
            {
                await ffmpegClosing;
                if (gen != generation || closed) return;
            }
            // Films et épisodes : FFmpeg d'abord (formats et sons que le lecteur de la console refuse) ; s'il n'ouvre pas
            // le fichier, le lecteur de la console prend le relais tout de suite. Chaînes et replays : l'inverse
            if (UsesFFmpeg(url) && await OpenWithFFmpegAsync(gen, url)) return;
            if (gen != generation || closed) return;
            if (RefuseChannelsForTest && IsChannel)
            {
                OnFailed(MediaPlayerError.SourceNotSupported, 0, 0);
                return;
            }
            MediaSource source;
            AdaptiveMediaSource ams = null;
            Windows.Web.Http.HttpClient http = null;
            try
            {
                var uri = new Uri(url);
                if (IsHls(url))
                {
                    http = new Windows.Web.Http.HttpClient();
                    http.DefaultRequestHeaders.UserAgent.TryParseAdd(current.UserAgent ?? HttpLoader.UserAgent);
                    var result = await AdaptiveMediaSource.CreateFromUriAsync(uri, http);
                    if (gen != generation || closed)
                    {
                        // Chaîne changée (ou lecteur fermé) entre-temps : rien ne reste ouvert
                        Free(result.MediaSource);
                        Free(http);
                        return;
                    }
                    if (result.Status == AdaptiveMediaSourceCreationStatus.Success)
                    {
                        ams = result.MediaSource;
                        // Meilleure qualité dès le départ (télé sur une bonne connexion)
                        if (ams.AvailableBitrates.Count > 0) ams.InitialBitrate = ams.AvailableBitrates.Max();
                        ApplyLiveBuffer(ams);
                        source = MediaSource.CreateFromAdaptiveMediaSource(ams);
                    }
                    else
                    {
                        Free(result.MediaSource);
                        Free(http);
                        http = null;
                        if (result.Status == AdaptiveMediaSourceCreationStatus.ManifestDownloadFailure)
                        {
                            var status = result.HttpResponseMessage != null ? (int)result.HttpResponseMessage.StatusCode : 0;
                            Free(result.HttpResponseMessage);
                            OnFailed(MediaPlayerError.NetworkError, result.ExtendedError?.HResult ?? 0, status);
                            return;
                        }
                        // Pas une vraie playlist HLS : lecture directe
                        source = MediaSource.CreateFromUri(uri);
                    }
                }
                else
                {
                    source = MediaSource.CreateFromUri(uri);
                }
            }
            catch (Exception e)
            {
                Free(ams);
                Free(http);
                if (gen == generation && !closed) OnFailed(MediaPlayerError.SourceNotSupported, e.HResult, 0);
                return;
            }
            if (gen != generation || closed)
            {
                Free(source);
                Free(ams);
                Free(http);
                return;
            }
            var start = StartPosition();
            mediaSource = source;
            adaptive = ams;
            httpClient = http;
            Begin(start > 0 ? new MediaPlaybackItem(source, TimeSpan.FromSeconds(start)) : new MediaPlaybackItem(source), start);
        }

        /// <summary>
        /// Reprise d'un film ou d'un épisode : la lecture commence directement à la bonne position (avant : le début, puis
        /// un saut visible). 0 : depuis le début.
        /// </summary>
        double StartPosition() => !current.IsLive && current.StartAt is double at && at > 0 ? at : 0;

        /// <summary>Lance l'élément ouvert (lecteur de la console ou FFmpeg).</summary>
        void Begin(MediaPlaybackItem playback, double start)
        {
            ApplyDisplayProperties(playback, current);
            playback.VideoTracksChanged += (s, e) => Ui(() => { if (ReferenceEquals(s, item) && !(opened && TakenOverByFFmpeg())) MatchFrameRate(); });
            // Langues préférées appliquées aussi aux pistes qui arrivent après l'ouverture (HLS)
            playback.AudioTracksChanged += (s, e) => Ui(() => { if (ReferenceEquals(s, item) && !(opened && TakenOverByFFmpeg())) ApplyAudioPreference(); });
            playback.TimedMetadataTracksChanged += (s, e) => Ui(() => { if (ReferenceEquals(s, item)) ApplySubtitlePreference(); });
            item = playback;
            startCheck = start;
            ApplySpeed();
            player.Source = playback;
            player.Play();
        }

        /// <summary>L'élément en cours est une chaîne ou un replay (pas un film ni un épisode).</summary>
        bool IsChannel => current != null && (current.IsLive || current.IsReplay);

        /// <summary>Nom d'une chaîne, ou de ses replays, dans <see cref="ffmpegChannels"/> (vide pour un film ou un épisode).</summary>
        static string ChannelKey(PlayItem pi) => (pi.IsReplay ? "replay " + pi.ChannelId : pi.IsLive ? pi.Ref?.Id : null) ?? "";

        /// <summary>
        /// Films et épisodes (MKV, MP4, AVI… en http ou https) : lus par FFmpeg, qui comprend les formats et les sons que le
        /// lecteur de la console refuse (DTS, TrueHD, AC3 dans un MKV…). Leurs listes HLS restent au lecteur de la console,
        /// comme FFmpeg après un échec sur cet élément. Chaînes et replays : le lecteur de la console d'abord (ouverture plus
        /// rapide), FFmpeg seulement quand il en refuse le format (voir <see cref="FormatFallback"/>).
        /// </summary>
        bool UsesFFmpeg(string url) =>
            !ffmpegBroken && current != null && IsWeb(url) && (IsChannel ? channelFFmpeg : !nativeFallback && !IsHls(url));

        static bool IsWeb(string url) =>
            url != null && (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Ouvre l'élément avec FFmpeg. false : FFmpeg n'a pas pu ouvrir ce film ou cet épisode (le lecteur de la console
        /// prend le relais) ; true : lecture lancée, ou devenue inutile (élément changé ou lecteur fermé entre-temps), ou
        /// échec d'une chaîne ou d'un replay, déjà traité.
        /// </summary>
        async Task<bool> OpenWithFFmpegAsync(int gen, string url)
        {
            viaFFmpeg = true;
            var start = StartPosition();
            FFmpegMediaSource source = null;
            MediaPlaybackItem playback;
            try
            {
                source = await FFmpegMediaSource.CreateFromUriAsync(url, FFmpegConfig(url, current.UserAgent ?? HttpLoader.UserAgent, IsChannel));
                if (gen != generation || closed)
                {
                    // Élément changé (ou lecteur fermé) pendant l'ouverture : rien ne reste ouvert
                    _ = CloseFFmpeg(source);
                    return true;
                }
                playback = start > 0 ? source.CreateMediaPlaybackItem(TimeSpan.FromSeconds(start)) : source.CreateMediaPlaybackItem();
            }
            catch (Exception e)
            {
                if (source != null) _ = CloseFFmpeg(source);
                if (gen != generation || closed) return true;
                if (IsChannel)
                {
                    if (LibraryMissing(e)) ffmpegBroken = true;
                    // Déjà lue par FFmpeg : la connexion ou le serveur ; sinon, un format que lui non plus ne connaît pas
                    OnFailed(ffmpegChannels.ContainsKey(ChannelKey(current)) ? MediaPlayerError.NetworkError : MediaPlayerError.SourceNotSupported, e.HResult, 0);
                    return true;
                }
                viaFFmpeg = false;
                nativeFallback = true;
                ffmpegOpenFailed = true;
                // Bibliothèque absente ou inutilisable sur cet appareil : plus essayée de la session
                if (LibraryMissing(e)) ffmpegBroken = true;
                Journal.Write("FFmpeg n’ouvre pas ce fichier (0x" + e.HResult.ToString("X8") + ")" + (ffmpegBroken ? ", bibliothèque absente" : "")
                              + " : lecteur de la console");
                return false;
            }
            ffmpeg = source;
            Begin(playback, start);
            return true;
        }

        /// <summary>
        /// Réglages de FFmpeg : image décodée par la console elle-même (son décodeur matériel, comme avant ; le décodage
        /// graphique propre à FFmpeg fige l'image sur certaines Xbox), son décodé par FFmpeg, jusqu'à 30 s d'avance en
        /// mémoire. Film ou épisode : reconnexion automatique quand le serveur coupe. Chaîne ou replay
        /// (<paramref name="channel"/>) : analyse plus courte, et une coupure est reprise par le lecteur (OnFailed).
        /// </summary>
        MediaSourceConfig FFmpegConfig(string url, string userAgent, bool channel)
        {
            var config = new MediaSourceConfig();
            var options = new PropertySet
            {
                // Même identification que le reste de l'app (certains fournisseurs refusent celle de FFmpeg)
                { "user_agent", userAgent },
                // Serveur muet plus de 15 s : échec au lieu d'une attente sans fin (en microsecondes)
                { "rw_timeout", "15000000" },
            };
            if (channel)
            {
                // Formats cherchés dans les 3 premières secondes du flux (en microsecondes)
                options.Add("analyzeduration", "3000000");
            }
            else
            {
                // Connexion coupée ou perdue : reprise automatique au même endroit du fichier (essais pendant 4 s au plus)
                options.Add("reconnect", "1");
                options.Add("reconnect_streamed", "1");
                options.Add("reconnect_on_network_error", "1");
                options.Add("reconnect_delay_max", "4");
            }
            if (IsHls(url))
            {
                // Depuis sa version 8, FFmpeg refuse toute une liste HLS si un seul de ses morceaux porte un nom inhabituel
                // (« .php », « .jpg », des sous-titres en « .mp4 »…), et la chaîne ne s'ouvrait pas : ces noms sont acceptés
                options.Add("extension_picky", "0");
            }
            config.FFmpegOptions = options;
            config.Video.VideoDecoderMode = SystemDecoderForTest ? VideoDecoderMode.ForceSystemDecoder : VideoDecoderMode.AutomaticSystemDecoder;
            // H.264 au-delà du niveau 4.1 (courant en 1080p) : décodé par la console aussi, comme avec son lecteur
            config.Video.SystemDecoderH264MaxLevel = -1;
            config.General.ReadAheadBufferEnabled = true;
            config.General.ReadAheadBufferDuration = TimeSpan.FromSeconds(30);
            config.General.ReadAheadBufferSize = 32 * 1024 * 1024;
            config.General.MaxSupportedPlaybackRate = PlaybackSpeed.All.Max();
            // Taille et fond des sous-titres choisis (sinon : l'aspect prévu par la vidéo)
            if (OwnSubtitleLook)
            {
                ShapeSubtitles(config.Subtitles.SubtitleStyle);
                config.Subtitles.OverrideSubtitleStyles = subtitlesStyled = true;
            }
            return config;
        }

        /// <summary>Erreur d'une bibliothèque absente du paquet (FFmpeg ou son interface) : inutile de réessayer.</summary>
        static bool LibraryMissing(Exception e)
        {
            if (e is TypeLoadException || e is System.IO.FileNotFoundException || e is DllNotFoundException) return true;
            var hr = unchecked((uint)e.HResult);
            // Classe non enregistrée, module ou procédure introuvable
            return hr == 0x80040154u || hr == 0x8007007Eu || hr == 0x8007007Fu;
        }

        /// <summary>
        /// Échec d'une lecture par FFmpeg qui semble venir du fichier plutôt que du réseau : refus avant le démarrage,
        /// format refusé dans les 10 premières secondes, ou fichier ouvert par FFmpeg dont l'image n'a jamais démarré.
        /// </summary>
        bool FFmpegGaveUp(MediaPlayerError error, int code, bool wasOpened)
        {
            if (code == TimeoutCode) return ffmpeg != null && (!wasOpened || !advanced);
            if (!wasOpened) return true;
            return (error == MediaPlayerError.DecodingError || error == MediaPlayerError.SourceNotSupported)
                   && DateTime.UtcNow - openedAt < TimeSpan.FromSeconds(10);
        }

        /// <summary>
        /// Formats lus par FFmpeg pour le journal : « vidéo hevc 1920×1080 (SystemDecoder), son dts 6 canaux, ac3 6 canaux,
        /// 2 sous-titre(s) ». Seulement des listes que FFmpeg donne sans attendre sa lecture réseau.
        /// </summary>
        string FFmpegSummary()
        {
            try
            {
                var videos = ffmpeg.VideoStreams;
                var video = videos.Count > 0 ? videos[0] : null;
                var sounds = ffmpeg.AudioStreams;
                return "vidéo " + (video == null ? "aucune" : video.CodecName + " " + video.PixelWidth + "×" + video.PixelHeight + " (" + video.DecoderEngine + ")")
                       + ", son " + (sounds.Count == 0 ? "aucun" : string.Join(", ", sounds.Take(4).Select(a => a.CodecName + " " + a.Channels + " canaux")))
                       + ", " + ffmpeg.SubtitleStreams.Count + " sous-titre(s)";
            }
            catch (Exception)
            {
                return "formats inconnus";
            }
        }

        /// <summary>
        /// Direct HLS : retard voulu sur le direct (réglage « mémoire tampon du direct ») ; plus grand = moins de
        /// coupures sur une connexion irrégulière. 0 : celui du flux.
        /// </summary>
        void ApplyLiveBuffer(AdaptiveMediaSource ams)
        {
            var seconds = app.Settings.LiveBufferSeconds;
            if (current == null || !current.IsLive || seconds <= 0) return;
            try
            {
                if (ams.IsLive) ams.DesiredLiveOffset = TimeSpan.FromSeconds(seconds);
            }
            catch (Exception) { }
        }

        void ApplyDisplayProperties(MediaPlaybackItem playback, PlayItem pi)
        {
            try
            {
                var props = playback.GetDisplayProperties();
                props.Type = MediaPlaybackType.Video;
                props.VideoProperties.Title = pi.Title ?? "";
                props.VideoProperties.Subtitle = pi.Subtitle ?? "";
                if (Uri.TryCreate(pi.Artwork ?? "", UriKind.Absolute, out var art) && (art.Scheme == "http" || art.Scheme == "https"))
                    props.Thumbnail = RandomAccessStreamReference.CreateFromUri(art);
                playback.ApplyDisplayProperties(props);
            }
            catch (Exception) { }
        }

        /// <summary>
        /// Chaîne ou replay que le lecteur de la console ouvre sans savoir en décoder l'image, ou aucun des sons (chaîne
        /// noire, ou muette) : FFmpeg la reprend, une fois. true : c'est lancé.
        /// </summary>
        bool TakenOverByFFmpeg()
        {
            if (viaFFmpeg || ffmpegBroken || playedWell || !IsChannel || fallback.Done || !IsWeb(currentUrl)) return false;
            try
            {
                bool Refused(MediaDecoderStatus s) => s == MediaDecoderStatus.UnsupportedSubtype || s == MediaDecoderStatus.UnsupportedEncoderProperties;
                var sounds = item.AudioTracks;
                var pictures = item.VideoTracks;
                var mute = sounds.Count > 0 && sounds.All(t => Refused(t.SupportInfo.DecoderStatus));
                if (!mute && !(pictures.Count > 0 && pictures.All(t => Refused(t.SupportInfo.DecoderStatus)))) return false;
                Journal.Write((mute ? "Son" : "Image") + " que le lecteur de la console ne décode pas : FFmpeg");
            }
            catch (Exception)
            {
                return false;
            }
            fallback.TakeOver();
            channelFFmpeg = true;
            opened = false;
            RetryLater(300, false);
            return true;
        }

        void OnOpened()
        {
            if (TakenOverByFFmpeg()) return;
            opened = true;
            attempting = false;
            advanced = false;
            openedAt = DateTime.UtcNow;
            CoverVideo(false);
            if (IsChannel && ffmpeg != null) ffmpegChannels[ChannelKey(current)] = currentUrl;
            else if (current.IsLive && !everOpened && !string.Equals(currentUrl, startUrl, StringComparison.Ordinal))
            {
                // L'ouverture a échoué dans le format d'origine et réussi dans l'autre : il servira pour les chaînes suivantes
                workingLiveExt = currentUrl.EndsWith(".ts", StringComparison.OrdinalIgnoreCase) ? "ts" : "m3u8";
                workingLiveSource = app.Source;
                workingLiveFormat = app.Settings.LiveFormat;
            }
            if (ffmpeg != null)
            {
                // Déplacements (avance, recul, reprise) calés sur l'image clé la plus proche : plus rapides sur le réseau.
                // Hors du fil de l'interface : FFmpeg peut être occupé un moment par sa lecture réseau.
                var source = ffmpeg;
                var session = current.IsLive ? null : player.PlaybackSession;
                _ = Task.Run(() =>
                {
                    long bitrate = 0;
                    try
                    {
                        if (session != null) source.PlaybackSession = session;
                        bitrate = source.FormatInfo?.Bitrate ?? 0;
                    }
                    catch (Exception) { }
                    // Débit moyen du fichier : pour les infos techniques
                    Ui(() => { if (ReferenceEquals(source, ffmpeg)) averageBitrate = bitrate; });
                });
                // Journal : formats lus et décodeur utilisé (aucune adresse), pour comprendre un fichier qui pose problème
                if (!everOpened) Journal.Write("Lecture par FFmpeg : " + FFmpegSummary());
            }
            everOpened = true;
            // Reprise : l'élément démarre déjà à la bonne position (voir OpenAsync ; vérifié par CheckStartPosition)
            UpdateState();
            ApplySpeed();
            ApplyAudioPreference();
            ApplySubtitlePreference();
            StyleSubtitles(true);
            MatchFrameRate();
            UpdateInfo();
            UpdateRadio();
        }

        /// <summary>Fréquence de la télé calée sur la vidéo : films et séries (réglage), direct seulement si « aussi en direct ».</summary>
        bool RateMatching(PlayItem pi) =>
            pi != null && app.Settings.MatchFrameRate && Device.IsXbox && (!pi.IsLive || app.Settings.MatchFrameRateLive);

        /// <summary>
        /// Fréquence de la télé calée sur celle de la vidéo (une fois par élément) : s'il faut changer le mode de
        /// l'écran, la lecture est mise en pause le temps que la télé se resynchronise, puis reprend.
        /// </summary>
        async void MatchFrameRate()
        {
            var it = item;
            if (it == null || ReferenceEquals(rateItem, it) || !RateMatching(current)) return;
            double fps;
            try
            {
                if (it.VideoTracks.Count == 0) return;
                var rate = it.VideoTracks[0].GetEncodingProperties()?.FrameRate;
                if (rate != null && rate.Numerator != 0 && rate.Denominator != 0) fps = rate.Numerator / (double)rate.Denominator;
                // Fichier lu par FFmpeg : fréquence donnée par FFmpeg si le lecteur ne la connaît pas
                else if (ffmpeg != null && ffmpeg.VideoStreams.Count > 0 && ffmpeg.VideoStreams[0].FramesPerSecond > 0)
                    fps = ffmpeg.VideoStreams[0].FramesPerSecond;
                else return;
            }
            catch (Exception) { return; }
            rateItem = it;
            try
            {
                await DisplayRate.MatchAsync(fps, () =>
                {
                    // Juste avant le changement de mode (sur ce fil, avant toute attente)
                    if (closed || !ReferenceEquals(it, item)) return;
                    try
                    {
                        player.Pause();
                        pausedForRate = true;
                        UpdateState();
                    }
                    catch (Exception) { }
                });
            }
            catch (Exception) { }
            // Élément changé ou lecteur fermé pendant le changement de mode : rien à reprendre ici
            if (closed || !ReferenceEquals(it, item) || !pausedForRate) return;
            pausedForRate = false;
            // Pause demandée pendant le changement de mode : la lecture reste en pause
            if (!userPaused)
            {
                try { player.Play(); }
                catch (Exception) { }
            }
            UpdateState();
            // Télé passée dans un autre mode : le focus est vérifié tout de suite (puis chaque seconde, OnTick)
            if (!FocusInside())
            {
                NoteFocusLoss("après le changement de fréquence de la télé", FocusManager.GetFocusedElement() as DependencyObject);
                RestoreFocus();
            }
        }

        // ───────────────────────────── États ─────────────────────────────

        void UpdateState()
        {
            var state = player.PlaybackSession.PlaybackState;
            // Changement de fréquence de la télé en cours : la pause est la nôtre, le chargement reste affiché
            // Pause sans flux (fermé pendant la pause) : rien ne charge
            // Ouverture en cours (aucun élément, ou le nouveau) : chargement affiché, même si l'élément FFmpeg précédent est
            // encore en pause dans le lecteur le temps de sa fermeture
            var busy = !failedShown && !pauseReleased && (pausedForRate || state == MediaPlaybackState.Opening || state == MediaPlaybackState.Buffering
                                        || (!opened && (item == null || state != MediaPlaybackState.Paused)));
            SetLoading(busy);
            PlayPauseGlyph.Text = IsPausedByUser() ? "" : "";
            KeepDisplayOn(pausedForRate || state == MediaPlaybackState.Playing || state == MediaPlaybackState.Buffering || state == MediaPlaybackState.Opening);
            TrackLivePause(state);
        }

        /// <summary>
        /// Direct : pause notée ; une lecture reprise après plus de 30 s de pause (bouton, ou télécommande
        /// multimédia) revient au direct au lieu de garder le retard accumulé.
        /// </summary>
        void TrackLivePause(MediaPlaybackState state)
        {
            if (current == null || !current.IsLive || !opened || pausedForRate || failedShown) return;
            if (state == MediaPlaybackState.Paused)
            {
                if (livePausedAt == default(DateTime)) livePausedAt = DateTime.UtcNow;
            }
            else if (state == MediaPlaybackState.Playing && livePausedAt != default(DateTime))
            {
                var paused = (DateTime.UtcNow - livePausedAt).TotalSeconds;
                livePausedAt = default(DateTime);
                if (paused > LivePauseSeconds) BackToLive();
            }
        }

        /// <summary>Reprise après une longue pause du direct : la chaîne est rouverte en temps réel.</summary>
        void BackToLive()
        {
            if (current == null || !current.IsLive) return;
            ShowFlash(Tr.T("Retour au direct", "Back to live"));
            Start(current);
        }

        void SetLoading(bool busy)
        {
            LoadingPanel.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            BufferRing.IsActive = busy;
        }

        void KeepDisplayOn(bool on)
        {
            if (on == displayActive) return;
            try
            {
                if (on) display.RequestActive();
                else display.RequestRelease();
                displayActive = on;
            }
            catch (Exception) { }
        }

        void OnFailed(MediaPlayerError error, int code, int httpStatus)
        {
            if (closed || failedShown || current == null) return;
            // Pause en cours : une connexion coupée par le serveur pendant la pause ne relance pas la lecture toute seule
            // (avant : reconnexion aussitôt, et le film repartait) ; Lecture rouvrira le flux à la position gardée
            if (userPaused && opened)
            {
                Journal.Write("Connexion coupée pendant la pause (0x" + code.ToString("X8") + ")" + (current.IsLive ? ", direct" : ""));
                HoldWithoutStream();
                return;
            }
            var live = current.IsLive;
            var wasOpened = opened;
            // Code HTTP : celui de la playlist HLS, sinon celui contenu dans le code d'erreur du lecteur
            var status = httpStatus > 0 ? httpStatus : HttpStatusOf(code);
            // Une lecture qui a bien marché un moment a de nouveau droit à tous ses essais. Film, épisode, replay : seulement
            // si l'image a avancé (une image figée à chaque ouverture ne fait pas recommencer sans fin : message au 3e essai)
            if (opened && (live || advanced) && DateTime.UtcNow - openedAt > TimeSpan.FromSeconds(30)) failures = 0;
            if (!live && opened)
            {
                // Film ou épisode : position gardée, la lecture reprendra là où elle s'est arrêtée
                var at = CurrentPosition();
                SaveProgress();
                // Replay : rouvert à la minute de l'échec (un flux TS du serveur ne repart pas d'une position donnée)
                var shown = replayShift + at;
                if (current.IsReplay && ReplayAt(shown, shown, out var shift) is PlayItem again)
                {
                    current = again;
                    replayShift = shift;
                    currentUrl = startUrl = retryBaseUrl = again.Url;
                }
                else if (at > 0) current = current.With(at);
            }
            opened = false;
            attempting = false;
            bufferingSince = default(DateTime);
            stallSince = default(DateTime);
            Journal.Write("Lecture impossible : " + error + " (0x" + code.ToString("X8") + (status > 0 ? ", HTTP " + status : "") + ")"
                          + (live ? ", direct" : "") + (viaFFmpeg ? ", FFmpeg" : ""));
            // Chaîne ou replay dont le lecteur de la console refuse le format : l'autre format, puis FFmpeg, tout de suite
            if (IsChannel && TryOtherFormat(error, status)) return;
            if (viaFFmpeg && !IsChannel && !nativeFallback && FFmpegGaveUp(error, code, wasOpened))
            {
                // FFmpeg ne lit pas ce fichier (refusé à l'ouverture ou juste après, ou image jamais démarrée) : le lecteur
                // de la console prend le relais tout de suite, sans compter d'essai. Blocage : peut-être le réseau, FFmpeg
                // pourra réessayer si le lecteur de la console refuse le format.
                nativeFallback = true;
                if (code == TimeoutCode) ffmpegOpenFailed = true;
                Journal.Write("FFmpeg ne lit pas ce fichier : lecteur de la console");
                RetryLater(300, false);
                return;
            }
            if (!viaFFmpeg && nativeFallback && ffmpegOpenFailed && !ffmpegRetried && !ffmpegBroken
                && (error == MediaPlayerError.DecodingError || error == MediaPlayerError.SourceNotSupported))
            {
                // FFmpeg n'avait pas pu ouvrir le fichier (réseau, serveur), et le lecteur de la console n'en lit pas le
                // format : FFmpeg réessaie une fois, puisque le serveur répond maintenant
                ffmpegRetried = true;
                nativeFallback = false;
                Journal.Write("Format refusé par le lecteur de la console : nouvel essai avec FFmpeg");
                RetryLater(300, false);
                return;
            }
            // Accès refusé. Direct : seulement pour la playlist HLS (un flux TS refusé suit les reconnexions
            // habituelles, l'autre format compris, comme avant)
            var denied = (status == 401 || status == 403) && (!live || httpStatus > 0);
            // Films et séries : pas de nouvel essai pour un format refusé dès l'ouverture, ni pour une erreur 4xx
            var retryable = live || (status > 0 ? status >= 500 : wasOpened || error == MediaPlayerError.NetworkError || error == MediaPlayerError.Unknown);
            if (denied)
            {
                // Juste après un changement de chaîne ou d'épisode, un fournisseur limité à une connexion refuse la
                // nouvelle tant qu'il n'a pas vu l'ancienne se fermer : un seul nouvel essai, 1,5 s plus tard
                if (!everOpened && !authRetried)
                {
                    authRetried = true;
                    RetryLater(1500, false);
                    return;
                }
            }
            else if (failures < (live ? 3 : 2) && retryable)
            {
                failures++;
                if (live)
                {
                    // Direct : même format d'abord, puis l'autre (HLS ↔ TS), en alternance (FFmpeg : toujours l'adresse qu'il a lue)
                    if (failures == 1) retryBaseUrl = currentUrl;
                    var alt = channelFFmpeg ? null : AlternateUrl(retryBaseUrl);
                    currentUrl = failures % 2 == 0 && alt != null ? alt : retryBaseUrl;
                }
                // Films et séries : nouveaux essais silencieux, à la position courante
                RetryLater(1200 * failures, true);
                return;
            }
            ShowError(error, code, status);
        }

        /// <summary>
        /// Échec d'une chaîne ou d'un replay que le lecteur de la console n'a pas encore vraiment lu. S'il en refuse le
        /// format : l'autre format du direct tout de suite, puis FFmpeg (voir <see cref="FormatFallback"/>). false : essais
        /// habituels, puis message d'erreur. Une chaîne qui marche ne passe jamais par ici.
        /// </summary>
        bool TryOtherFormat(MediaPlayerError error, int status)
        {
            if (viaFFmpeg)
            {
                // FFmpeg a déjà lu cette chaîne : panne passagère, les essais habituels se font avec lui
                if (ffmpegChannels.ContainsKey(ChannelKey(current))) return false;
                // Il ne la lit pas non plus : essais habituels, avec le lecteur de la console
                channelFFmpeg = false;
                Journal.Write("FFmpeg ne lit pas non plus ce flux : lecteur de la console");
                return false;
            }
            if (playedWell || ffmpegBroken || !IsWeb(currentUrl)) return false;
            var refused = status == 0 && (error == MediaPlayerError.SourceNotSupported || error == MediaPlayerError.DecodingError);
            var alternate = current.IsLive ? AlternateUrl(currentUrl) : null;
            if (!(fallback.After(currentUrl, alternate, refused) is (string Url, bool FFmpeg) next)) return false;
            if (next.FFmpeg) Journal.Write("Format refusé par le lecteur de la console : FFmpeg");
            else failures++;
            channelFFmpeg = next.FFmpeg;
            currentUrl = next.Url;
            RetryLater(300, false);
            return true;
        }

        /// <summary>Nouvel essai un peu plus tard ; l'essai raté est coupé tout de suite.</summary>
        void RetryLater(int ms, bool reconnecting)
        {
            ReleaseSource();
            CoverVideo(true);
            if (reconnecting) LoadingText.Text = Tr.T("Reconnexion…", "Reconnecting…");
            SetLoading(true);
            _ = RetryLaterAsync(++generation, ms);
        }

        async Task RetryLaterAsync(int gen, int ms)
        {
            await Task.Delay(ms);
            if (gen != generation || closed) return;
            await OpenAsync(gen, currentUrl);
        }

        /// <summary>Code HTTP contenu dans un code d'erreur du lecteur (HTTP_E_STATUS_… = 0x8019xxxx), sinon 0.</summary>
        static int HttpStatusOf(int code)
        {
            var u = unchecked((uint)code);
            if ((u & 0xFFFF0000u) != 0x80190000u) return 0;
            var status = (int)(u & 0xFFFFu);
            return status >= 100 && status < 600 ? status : 0;
        }

        /// <summary>Position de lecture actuelle (film, épisode), ou la dernière connue.</summary>
        double CurrentPosition()
        {
            try
            {
                var p = player.PlaybackSession.Position.TotalSeconds;
                return p > 0 ? p : lastPosition;
            }
            catch (Exception)
            {
                return lastPosition;
            }
        }

        /// <summary>
        /// Chien de garde : compte comme un échec (qui relance les nouveaux essais, à la même position pour un film) une
        /// ouverture trop longue (15 s, 30 s par FFmpeg qui analyse d'abord le fichier), un direct bloqué plus de 15 s en
        /// mise en mémoire tampon, ou un film, un épisode ou un replay dont l'image n'avance plus depuis 30 s (chargement
        /// sans fin).
        /// </summary>
        void Watchdog(DateTime now, MediaPlaybackState state)
        {
            // App suspendue un moment (écart entre deux passages) : l'attente en cours repart de zéro
            var resumed = watchdogTick != default(DateTime) && (now - watchdogTick).TotalSeconds > 5;
            watchdogTick = now;
            if (failedShown || current == null) return;
            if (resumed)
            {
                bufferingSince = default(DateTime);
                stallSince = default(DateTime);
                if (attempting) attemptAt = now;
            }
            if (current.IsLive && opened && state == MediaPlaybackState.Buffering)
            {
                if (bufferingSince == default(DateTime)) bufferingSince = now;
                else if ((now - bufferingSince).TotalSeconds > WatchdogSeconds)
                {
                    OnFailed(MediaPlayerError.NetworkError, TimeoutCode, 0);
                    return;
                }
            }
            else bufferingSince = default(DateTime);
            if (!current.IsLive && opened && !pausedForRate && (state == MediaPlaybackState.Playing || state == MediaPlaybackState.Buffering))
            {
                double position;
                try { position = player.PlaybackSession.Position.TotalSeconds; }
                catch (Exception) { position = stallPosition; }
                if (stallSince == default(DateTime) || Math.Abs(position - stallPosition) > 0.25)
                {
                    if (stallSince != default(DateTime)) advanced = true;
                    stallSince = now;
                    stallPosition = position;
                }
                else if ((now - stallSince).TotalSeconds > VodWatchdogSeconds)
                {
                    OnFailed(MediaPlayerError.NetworkError, TimeoutCode, 0);
                    return;
                }
            }
            else stallSince = default(DateTime);
            if (attempting && (now - attemptAt).TotalSeconds > (viaFFmpeg && !current.IsLive ? VodWatchdogSeconds : WatchdogSeconds))
                OnFailed(MediaPlayerError.NetworkError, TimeoutCode, 0);
        }

        /// <summary>Réseau de la console changé (appelé hors du fil de l'interface).</summary>
        void OnNetworkStatusChanged(object sender)
        {
            if (closed || !IsOnline()) return;
            _ = RetryWhenOnlineAsync();
        }

        async Task RetryWhenOnlineAsync()
        {
            // Un instant pour que la connexion se stabilise
            await Task.Delay(2000);
            Ui(() =>
            {
                // Le réseau revient pendant que l'erreur est affichée : nouvel essai automatique
                if (failedShown && SidePanel.Visibility != Visibility.Visible) Retry();
            });
        }

        static bool IsOnline()
        {
            try
            {
                var level = NetworkInformation.GetInternetConnectionProfile()?.GetNetworkConnectivityLevel();
                return level == NetworkConnectivityLevel.InternetAccess || level == NetworkConnectivityLevel.ConstrainedInternetAccess;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>Même chaîne Xtream dans l'autre format (…/123.m3u8 ↔ …/123.ts).</summary>
        static string AlternateUrl(string url)
        {
            if (AppState.Current.Source?.Kind != SourceKind.Xtream || url == null || url.Contains("?")) return null;
            if (url.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase)) return url.Substring(0, url.Length - 5) + ".ts";
            if (url.EndsWith(".ts", StringComparison.OrdinalIgnoreCase)) return url.Substring(0, url.Length - 3) + ".m3u8";
            return null;
        }

        void ShowError(MediaPlayerError error, int code, int httpStatus)
        {
            failedShown = true;
            attempting = false;
            // « Réessayer » repartira du lecteur de la console
            ffmpegChannels.Remove(ChannelKey(current));
            // Plus d'image ni de son derrière le message, et une ouverture encore en cours n'aboutira pas
            generation++;
            ReleaseSource();
            CoverVideo(true);
            KeepDisplayOn(false);
            SetLoading(false);
            CancelSeek();
            HideUpNext();
            ErrorTitle.Text = current.IsLive ? LiveErrorTitle(CurrentChannel?.Name ?? current.Title) : VodErrorTitle(current);
            // Replay introuvable : le serveur n'a pas (ou plus) ce programme dans ses archives
            ErrorText.Text = current.IsReplay && httpStatus == 404
                ? Tr.T("Ce replay n’est pas disponible sur le serveur (code 404).", "This replay isn’t available on the server (code 404).")
                : Describe(error, code, httpStatus, current.IsLive);
            // Panneau latéral ouvert : le message s'affichera quand il se refermera (ClosePanel)
            if (SidePanel.Visibility == Visibility.Visible) return;
            HideOverlay();
            ErrorPanel.Visibility = Visibility.Visible;
            RetryButton.Focus(FocusState.Keyboard);
        }

        /// <summary>
        /// Titre du message d'erreur du direct, avec le nom de la chaîne : après quelques zaps, on sait laquelle ne
        /// marche pas (sans nom : « cette chaîne »).
        /// </summary>
        static string LiveErrorTitle(string name)
        {
            name = name?.Trim();
            return string.IsNullOrEmpty(name)
                ? Tr.T("Impossible de lire cette chaîne", "Can’t play this channel")
                : Tr.T("Impossible de lire «\u00A0" + name + "\u00A0»", "Can’t play “" + name + "”", "Não é possível reproduzir “" + name + "”");
        }

        /// <summary>
        /// Titre du message d'erreur d'un film ou d'un épisode, avec son nom (« Impossible de lire « Série · S01E04 » ») :
        /// on sait tout de suite lequel ne marche pas.
        /// </summary>
        static string VodErrorTitle(PlayItem pi)
        {
            var name = pi.Title?.Trim();
            var r = pi.Ref;
            if (!string.IsNullOrEmpty(name) && r != null && r.Kind == ContentKind.Episode && r.Season is int s && r.Episode is int n)
                name += " · " + string.Format(CultureInfo.InvariantCulture, "S{0:00}E{1:00}", s, n);
            return string.IsNullOrEmpty(name) ? Tr.T("Impossible de lire cette vidéo", "Can’t play this video") : LiveErrorTitle(name);
        }

        static string Describe(MediaPlayerError error, int code, int httpStatus, bool live)
        {
            if (httpStatus == 401 || httpStatus == 403)
                return Tr.T("Le serveur refuse l’accès (code " + httpStatus + ")\u00A0: abonnement expiré, ou trop d’écrans connectés en même temps.",
                    "The server denied access (code " + httpStatus + "): subscription expired, or too many screens connected at once.",
                    "O servidor recusou o acesso (código " + httpStatus + "): assinatura expirada ou telas demais conectadas ao mesmo tempo.");
            if (httpStatus == 404) return Tr.T("Ce flux est introuvable sur le serveur (code 404).", "This stream wasn’t found on the server (code 404).");
            if (httpStatus >= 500)
                return Tr.T("Le serveur du fournisseur ne répond pas correctement (code " + httpStatus + "). Réessaie dans un instant.",
                    "The provider’s server isn’t responding properly (code " + httpStatus + "). Try again in a moment.",
                    "O servidor do provedor não está respondendo corretamente (código " + httpStatus + "). Tente de novo daqui a pouco.");
            switch (error)
            {
                case MediaPlayerError.NetworkError:
                    return Tr.T("La connexion au flux a échoué. Vérifie la connexion de la console, ou réessaie dans un instant.",
                        "Couldn’t connect to the stream. Check the console’s connection, or try again in a moment.");
                case MediaPlayerError.DecodingError:
                    return Tr.T("Le format de cette vidéo n’est pas pris en charge par le lecteur de la Xbox.", "This video format isn’t supported by the Xbox player.");
                case MediaPlayerError.SourceNotSupported:
                    return live
                        ? Tr.T("Cette chaîne n’envoie rien de lisible\u00A0: elle est peut-être hors service en ce moment. Réessaie plus tard.",
                            "This channel isn’t sending anything playable: it may be off air right now. Try again later.")
                        : Tr.T("Ce fichier n’est pas lisible par le lecteur de la Xbox (format ou codec non pris en charge).",
                            "The Xbox player can’t play this file (format or codec not supported).");
                case MediaPlayerError.Aborted:
                    return Tr.T("La lecture a été interrompue.", "Playback was interrupted.");
                default:
                    return Tr.T("Erreur de lecture (code 0x", "Playback error (code 0x") + code.ToString("X8") + ").";
            }
        }

        void HideError()
        {
            if (ErrorPanel.Visibility != Visibility.Visible) return;
            ErrorPanel.Visibility = Visibility.Collapsed;
            KeepFocusVisible();
        }

        /// <summary>Le focus ne reste jamais sur un élément masqué (bouton d'un panneau refermé) : il revient au lecteur.</summary>
        void KeepFocusVisible()
        {
            var focused = FocusManager.GetFocusedElement() as DependencyObject;
            if (focused == null || ReferenceEquals(focused, this)) return;
            var hidden = false;
            for (var p = focused; p != null; p = VisualTreeHelper.GetParent(p))
            {
                if (ReferenceEquals(p, this))
                {
                    if (hidden) Focus(FocusState.Programmatic);
                    return;
                }
                if (p is UIElement u && u.Visibility != Visibility.Visible) hidden = true;
            }
        }

        void OnRetry(object sender, RoutedEventArgs e) => Retry();

        /// <summary>Nouvel essai après une erreur (bouton Réessayer, ou retour du réseau).</summary>
        void Retry()
        {
            if (current == null) return;
            // Films et séries : la position de l'échec est déjà dans current (StartAt) ; replay rouvert plus loin : son décalage reste
            Start(current, replayShift);
            if (SidePanel.Visibility != Visibility.Visible) Focus(FocusState.Programmatic);
        }

        void OnClose(object sender, RoutedEventArgs e) => Close();

        /// <summary>
        /// Film ou épisode arrivé au bout plus d'une minute (et 3 %) avant sa durée. Un second arrêt au même endroit est
        /// accepté comme la vraie fin (durée annoncée fausse dans le fichier).
        /// </summary>
        bool EndedEarly()
        {
            if (current.IsReplay) return false;
            try
            {
                var duration = player.PlaybackSession.NaturalDuration.TotalSeconds;
                var position = CurrentPosition();
                if (duration <= 0 || position <= 0 || duration - position <= Math.Max(60, duration * 0.03)) return false;
                if (earlyEndAt >= 0 && Math.Abs(position - earlyEndAt) < 15) return false;
                earlyEndAt = position;
                Journal.Write("Fin anticipée à " + (int)position + " s sur " + (int)duration + " s : reprise");
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        void OnEnded()
        {
            if (endedHandled) return;
            // Fin du flux pendant une pause : connexion coupée par le serveur (la lecture n'avançait pas)
            if (userPaused && opened)
            {
                Journal.Write("Fin du flux pendant la pause" + (current.IsLive ? ", direct" : ""));
                HoldWithoutStream();
                return;
            }
            if (current.IsLive)
            {
                // Flux coupé : reconnexion
                OnFailed(MediaPlayerError.NetworkError, 0, 0);
                return;
            }
            // Film ou épisode « terminé » bien avant sa fin : connexion perdue ou fermée par le serveur (FFmpeg la signale
            // ainsi ; souvent après une longue pause). Ni marqué « vu », ni fermé : reprise à la même position (un second
            // arrêt au même endroit est la vraie fin, voir EndedEarly)
            if (EndedEarly())
            {
                OnFailed(MediaPlayerError.NetworkError, 0, 0);
                return;
            }
            endedHandled = true;
            // Replay lancé depuis le direct, arrivé au bout (programme fini, ou rattrapé) : retour à la chaîne
            if (current.IsReplay && liveRequest != null)
            {
                EndReplay();
                return;
            }
            SaveProgress(true);
            var next = NextEpisode();
            // Épisode fini : le suivant est proposé dans « Continuer à regarder » (même si on s'arrête là)
            if (next != null && !upNextSet && EpisodeRef(next) is ContentRef up)
            {
                upNextSet = true;
                app.Library.SetUpNext(up);
            }
            if (next != null && UpNext.Visibility == Visibility.Visible && upNextMode == UpNextMode.Credits)
            {
                // Carte du générique encore affichée : enchaînement tout de suite (réglage), sinon fermeture comme avant
                if (app.Settings.AutoplayNext) PlayUpNext();
                else
                {
                    HideUpNext();
                    Close();
                }
                return;
            }
            if (next != null && app.Settings.AutoplayNext) ShowUpNext(next, UpNextMode.End);
            else Close();
        }

        // ───────────────────────────── Fermeture ─────────────────────────────

        /// <summary>Position enregistrée (reprise), ou contenu marqué vu à la fin. Jamais pour un replay (ni reprise, ni « vu »).</summary>
        public void SaveProgress(bool finished = false)
        {
            if (current == null || current.IsLive || current.IsReplay || closed) return;
            // Pause sans flux : la position gardée (peut-être déplacée pendant la pause avec ⬅➡)
            if (pauseReleased)
            {
                if (heldDuration > 0 && !double.IsInfinity(heldDuration)) app.Library.SavePosition(current.Ref, heldPosition, heldDuration);
                lastSave = DateTime.UtcNow;
                return;
            }
            if (!opened) return;
            var session = player.PlaybackSession;
            var duration = session.NaturalDuration.TotalSeconds;
            if (duration <= 0 || double.IsInfinity(duration) || double.IsNaN(duration)) return;
            var position = finished ? duration : session.Position.TotalSeconds;
            var done = app.Library.SavePosition(current.Ref, position, duration);
            lastSave = DateTime.UtcNow;
            // Épisode terminé (ou presque : générique) : le suivant est proposé dans « Continuer à regarder »
            if (done && !upNextSet && NextEpisode() is Episode next && EpisodeRef(next) is ContentRef r)
            {
                upNextSet = true;
                app.Library.SetUpNext(r);
            }
        }

        public void Close()
        {
            if (closed) return;
            SaveProgress();
            FlushWatched();
            closed = true;
            generation++;
            timer.Stop();
            upNextTimer.Stop();
            seekTimer.Stop();
            digitTimer.Stop();
            app.ProgrammesLoaded -= OnProgrammes;
            try { NetworkInformation.NetworkStatusChanged -= OnNetworkStatusChanged; }
            catch (Exception) { }
            try { Window.Current.Activated -= OnWindowActivated; }
            catch (Exception) { }
            KeepDisplayOn(false);
            ReleaseSource();
            Video.SetMediaPlayer(null);
            // Film lu par FFmpeg : le lecteur n'est libéré qu'une fois FFmpeg fermé (voir CloseFFmpeg)
            if (ffmpegClosing.IsCompleted) player.Dispose();
            else _ = DisposePlayerAfterAsync();
            _ = DisplayRate.RestoreAsync();
            Closed?.Invoke();
        }

        /// <summary>
        /// Ⓑ : panneau, puis commandes, puis lecteur. Replay lancé depuis le direct : après le panneau, retour à la
        /// chaîne (l'aide « Ⓑ Retour au direct » le rappelle).
        /// </summary>
        public void HandleBack()
        {
            // Numéro de chaîne en cours de saisie : abandonné
            if (digits.Length > 0) CancelNumber();
            else if (UpNext.Visibility == Visibility.Visible)
            {
                // Pendant le générique : la carte se ferme et l'épisode continue ; à la fin : le lecteur se ferme
                if (upNextMode == UpNextMode.Credits) DismissUpNext();
                else
                {
                    HideUpNext();
                    Close();
                }
            }
            else if (SidePanel.Visibility == Visibility.Visible)
            {
                // Catégories : retour à la liste des chaînes
                if (PanelCategories.Visibility == Visibility.Visible) ShowPanelCategory(panelCategory);
                else ClosePanel();
            }
            // Message d'erreur compris
            else if (current != null && current.IsReplay && liveRequest != null) EndReplay();
            else if (ErrorPanel.Visibility == Visibility.Visible) Close();
            else if (overlay != Overlay.Hidden) HideOverlay();
            else Close();
        }

        /// <summary>Essais automatiques : commandes, liste des chaînes ou options affichées et gardées à l'écran.</summary>
        public void ShowForTest(string what)
        {
            // Lecture impossible : la capture montre le message, sans les commandes par-dessus (comme avec la manette)
            if (failedShown) return;
            holdOverlay = true;
            if (what == "channels" || what == "categories")
            {
                OpenChannels();
                if (what == "categories") OpenPanelCategories();
            }
            else if (what == "options") OpenOptions();
            else if (what == "speed")
            {
                // Vitesse 1,25× choisie, et infos techniques affichées
                speed = 1.25;
                ApplySpeed();
                techInfo = true;
                OpenOptions();
                Tv.Later(() => _ = Tv.FocusItemAsync(SpeedList, ((List<OptionItem>)SpeedList.ItemsSource).First(o => o.IsCurrent)));
            }
            else if (what == "subtitles") ShowSubtitlesForTest();
            else if (what == "radio")
            {
                radioForTest = true;
                HideOverlay();
                UpdateRadio();
            }
            else
            {
                techInfo = what == "infos";
                ShowOverlay(Overlay.Full);
            }
        }

        /// <summary>Première piste de sous-titres en texte, en grand sur fond sombre (réglages remis aussitôt : rien n'est gardé).</summary>
        void ShowSubtitlesForTest()
        {
            var tracks = item?.TimedMetadataTracks;
            for (int i = 0; tracks != null && i < tracks.Count; i++)
            {
                if (!IsTextSubtitle(tracks[i])) continue;
                tracks.SetPresentationMode((uint)i, TimedMetadataTrackPresentationMode.PlatformPresented);
                break;
            }
            app.Settings.SubtitleSize = "large";
            app.Settings.SubtitleBackground = true;
            StyleSubtitles(true);
            app.Settings.SubtitleSize = SubtitleSizes.Normal;
            app.Settings.SubtitleBackground = false;
        }

        /// <summary>Retour de veille : le direct reprend en temps réel.</summary>
        public void OnResuming()
        {
            if (closed || current == null || !current.IsLive) return;
            Start(current);
        }

        // ───────────────────────────── Commandes ─────────────────────────────

        /// <summary>
        /// Affiche le bandeau ou les commandes complètes. <paramref name="focus"/> faux : le focus n'y va pas encore
        /// (Ⓐ : il y va au relâchement de la touche, voir <see cref="OnPreviewKeyUp"/>).
        /// </summary>
        void ShowOverlay(Overlay o, bool focus = true)
        {
            lastInteraction = DateTime.UtcNow;
            if (o == Overlay.Hidden)
            {
                HideOverlay();
                return;
            }
            if (overlay == Overlay.Full && o == Overlay.Banner) o = Overlay.Full;
            Buttons.Visibility = o == Overlay.Full ? Visibility.Visible : Visibility.Collapsed;
            if (overlay == Overlay.Hidden)
            {
                Controls.Visibility = Visibility.Visible;
                ControlsIn.Begin();
            }
            overlay = o;
            UpdateInfo();
            UpdateRadio();
            if (o == Overlay.Full && focus)
            {
                var focused = FocusManager.GetFocusedElement() as DependencyObject;
                if (!Tv.IsInside(focused, Controls)) FocusDefaultButton();
            }
        }

        /// <summary>Commandes complètes : focus sur « Chaînes » en direct, sinon sur Lecture/Pause.</summary>
        void FocusDefaultButton()
        {
            if (current != null && current.IsLive && ChannelsButton.Visibility == Visibility.Visible) ChannelsButton.Focus(FocusState.Keyboard);
            else PlayPauseButton.Focus(FocusState.Keyboard);
        }

        void HideOverlay()
        {
            if (overlay == Overlay.Hidden) return;
            overlay = Overlay.Hidden;
            ControlsOut.Begin();
            Focus(FocusState.Programmatic);
            UpdateRadio();
        }

        void OnTick()
        {
            if (closed || current == null) return;
            // Focus sorti du lecteur (perdu, ou pris ailleurs) : il revient, sinon seul Ⓑ répondrait encore à la manette
            if (!FocusInside())
            {
                NoteFocusLoss("contrôle régulier", FocusManager.GetFocusedElement() as DependencyObject);
                RestoreFocus();
            }
            else
            {
                KeepFocusVisible();
                // Commandes affichées, focus resté sur le lecteur lui-même (Ⓐ rattrapé par la fenêtre, relâchement jamais reçu) :
                // il va sur Lecture/Pause, sinon ⬅➡ avanceraient et ⬆⬇ zapperaient au lieu de circuler entre les boutons
                if (overlay == Overlay.Full && !AcceptHeld() && SidePanel.Visibility != Visibility.Visible
                    && ErrorPanel.Visibility != Visibility.Visible && UpNext.Visibility != Visibility.Visible
                    && ReferenceEquals(FocusManager.GetFocusedElement(), this))
                    FocusDefaultButton();
            }
            var now = DateTime.UtcNow;
            // Minuterie de mise en veille : prévient 1 min avant, puis ferme le lecteur
            if (CheckSleep()) return;
            ClockText.Text = Format.Hour(DateTimeOffset.Now);
            if (overlay != Overlay.Hidden) UpdateInfo();
            // Liste des chaînes ouverte : programme en cours et avancement des lignes remis à jour toutes les 30 s
            if (panelChannels.Count > 0 && (now - panelRefreshedAt).TotalSeconds >= 30) RefreshPanelProgrammes();
            var state = player.PlaybackSession.PlaybackState;
            var playing = state == MediaPlaybackState.Playing;
            if (overlay != Overlay.Hidden && playing && SidePanel.Visibility != Visibility.Visible && !holdOverlay)
            {
                var idle = (now - lastInteraction).TotalSeconds;
                if (idle > (overlay == Overlay.Banner ? 4.5 : 7)) HideOverlay();
            }
            if (!current.IsLive && opened && playing)
            {
                lastPosition = player.PlaybackSession.Position.TotalSeconds;
                CheckStartPosition();
                if ((now - lastSave).TotalSeconds > 15) SaveProgress();
                CheckCredits(lastPosition, player.PlaybackSession.NaturalDuration.TotalSeconds);
            }
            if (IsChannel && opened && playing && !viaFFmpeg && (now - openedAt).TotalSeconds > 10) playedWell = true;
            UpdateRadio();
            UpdateTechInfo(now);
            StyleSubtitles(false);
            // Temps regardé (invitation à noter l'app) : seulement pendant la lecture, sans compter la veille
            var step = (now - lastTick).TotalSeconds;
            if (playing && lastTick != default(DateTime) && step > 0 && step < 3)
            {
                WatchedSeconds += step;
                unsentSeconds += step;
                // Chaîne ajoutée à l'historique après une dizaine de secondes de lecture, pas à chaque zap
                // (sans prévenir les écrans : ils se mettent à jour à la fermeture du lecteur)
                if (current.IsLive && !historyAdded)
                {
                    liveSeconds += step;
                    if (liveSeconds >= 10)
                    {
                        historyAdded = true;
                        app.Library.AddHistory(current.Ref, notify: false);
                    }
                }
            }
            lastTick = now;
            if (unsentSeconds >= 60) FlushWatched();
            Watchdog(now, state);
        }

        /// <summary>Temps regardé transmis au compteur de l'invitation à noter (aussi à la mise en veille).</summary>
        public void FlushWatched()
        {
            if (unsentSeconds <= 0) return;
            Rating.AddWatched(unsentSeconds);
            unsentSeconds = 0;
        }

        void UpdateInfo()
        {
            if (current == null) return;
            if (current.IsLive) UpdateLiveInfo();
            else UpdateVodInfo();
            if (current.IsReplay) UpdateFavorite();
        }

        LiveChannel CurrentChannel =>
            request != null && request.ChannelIndex >= 0 && request.ChannelIndex < request.Channels.Count
                ? request.Channels[request.ChannelIndex]
                : app.Channel(current?.Ref.Id);

        void UpdateLiveInfo()
        {
            var ch = CurrentChannel;
            LiveLogo.Url = ch?.Logo ?? current.Artwork;
            LiveNumber.Text = ch != null && ch.Num > 0 ? Tr.T("N° ", "Ch. ") + ch.Num : "";
            TitleText.Text = ch?.Name ?? current.Title;
            SubtitleText.Text = ch != null ? app.CategoryName(ch.CategoryId) ?? "" : current.Subtitle ?? "";
            if (ch != null) app.RequestProgrammes(ch);
            var (now, next) = app.NowNext(ch);
            LiveNow.Text = now?.Title ?? GuideText.Missing(app.ProgrammeGap(ch));
            // Sans guide : le message reste discret (gris), un vrai titre de programme est en blanc
            LiveNow.Foreground = now != null ? Palette.Text : Palette.TextDim;
            LiveProgress.Visibility = now != null ? Visibility.Visible : Visibility.Collapsed;
            LiveProgress.Value = now?.Progress(DateTimeOffset.UtcNow) ?? 0;
            LiveTimes.Text = now != null ? Format.Hour(now.Start) + " – " + Format.Hour(now.Stop) : "";
            LiveNext.Text = next != null ? Tr.T("À suivre · ", "Up next · ") + Format.Hour(next.Start) + "  " + next.Title : "";
            // Commandes complètes : résumé du programme (2 lignes), voile du bas agrandi d'autant
            var desc = overlay == Overlay.Full ? now?.Desc?.Trim() : null;
            LiveDesc.Text = desc ?? "";
            LiveDesc.Visibility = string.IsNullOrEmpty(desc) ? Visibility.Collapsed : Visibility.Visible;
            BottomShade.Height = LiveDesc.Visibility == Visibility.Visible ? 400 : 340;
            UpdateFavorite();
            UpdateRestartButton();
        }

        /// <summary>Étoile de la chaîne en direct, ou de celle dont le replay est lu.</summary>
        void UpdateFavorite()
        {
            var id = current.IsReplay ? current.ChannelId : current.Ref.Id;
            var fav = app.Library.IsFavorite(id);
            FavoriteGlyph.Text = fav ? "" : "";
            FavoriteGlyph.Foreground = fav ? Palette.Gold : Palette.Text;
        }

        /// <summary>Programme en cours de la chaîne, s'il peut être rejoué depuis son début (« Depuis le début ») ; sinon null.</summary>
        Programme RestartableProgramme()
        {
            if (current == null || !current.IsLive) return null;
            var ch = CurrentChannel;
            var now = app.NowNext(ch).Now;
            var repo = app.Repo;
            return now != null && repo != null && repo.CanReplay(ch, now) ? now : null;
        }

        /// <summary>« Depuis le début » : affiché en direct tant que le programme en cours peut être rejoué.</summary>
        void UpdateRestartButton()
        {
            var visible = RestartableProgramme() != null;
            if (visible == (RestartButton.Visibility == Visibility.Visible)) return;
            // Programme suivant sans replay : le focus ne reste pas sur le bouton qui disparaît
            var focused = !visible && ReferenceEquals(FocusManager.GetFocusedElement(), RestartButton);
            RestartButton.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (focused) FocusDefaultButton();
        }

        void OnProgrammes(string channelId)
        {
            if (closed || channelId == null) return;
            // Liste des chaînes ouverte : le programme en cours d'une ligne s'affiche dès que le guide de sa chaîne arrive
            foreach (var c in panelChannels)
                if (c.Channel.Id == channelId) ApplyProgramme(c);
            if (current != null && current.IsLive && current.Ref.Id == channelId && overlay != Overlay.Hidden) UpdateLiveInfo();
        }

        void UpdateVodInfo()
        {
            // Épisodes de la série parfois connus après l'ouverture du lecteur (reprise depuis l'accueil)
            if (NextButton.Visibility == Visibility.Collapsed && NextEpisode() != null) NextButton.Visibility = Visibility.Visible;
            var actual = ShownPosition();
            // Avance ou recul en attente : la barre montre déjà la cible
            var position = seekTarget ?? actual;
            var duration = ShownDuration();
            PositionText.Text = Format.Clock(Math.Max(0, actual));
            if (duration > 0)
            {
                var left = Math.Max(0, duration - position);
                // Durée fausse et démesurée dans certains fichiers : l'heure de fin reste calculable (10 jours au plus)
                RemainText.Text = "−" + Format.Clock(left) + Tr.T(" · fin à ", " · ends at ") + Format.Hour(DateTimeOffset.Now.AddSeconds(Math.Min(left, 864000) / speed));
                var width = SeekTrack.ActualWidth;
                var fill = Math.Max(0, Math.Min(1, position / duration)) * width;
                SeekFill.Width = fill;
                SeekKnob.Margin = new Thickness(Math.Max(0, fill - 8), 0, 0, 0);
                ShowSeekTarget(actual, fill, width);
            }
            else
            {
                RemainText.Text = "";
                SeekFill.Width = 0;
                SeekTarget.Visibility = Visibility.Collapsed;
            }
            UpdateKnob();
        }

        /// <summary>Cible d'une avance ou d'un recul en attente : « → 1:02:30 » au-dessus du curseur.</summary>
        void ShowSeekTarget(double actual, double fill, double width)
        {
            if (!(seekTarget is double target))
            {
                SeekTarget.Visibility = Visibility.Collapsed;
                return;
            }
            SeekTargetText.Text = (target >= actual ? "→ " : "← ") + Format.Clock(target);
            SeekTarget.Visibility = Visibility.Visible;
            var w = SeekTarget.ActualWidth > 0 ? SeekTarget.ActualWidth : 96;
            Canvas.SetLeft(SeekTarget, Math.Max(0, Math.Min(width - w, fill - w / 2)));
        }

        void OnSeekFocus(object sender, RoutedEventArgs e)
        {
            var focused = ReferenceEquals(FocusManager.GetFocusedElement(), SeekBar);
            SeekTrack.Height = focused ? 7 : 5;
            SeekFill.Height = focused ? 7 : 5;
            UpdateKnob();
        }

        /// <summary>Curseur visible quand la barre a le focus, ou pendant une avance ou un recul en attente.</summary>
        void UpdateKnob() =>
            SeekKnob.Opacity = seekTarget != null || ReferenceEquals(FocusManager.GetFocusedElement(), SeekBar) ? 1 : 0;

        /// <summary>Message bref au centre ; <paramref name="longer"/> : 4 s à l'écran (message à ne pas manquer).</summary>
        void ShowFlash(string text, bool longer = false)
        {
            FlashText.Text = text;
            FlashAnim.Stop();
            FlashLongAnim.Stop();
            if (longer) FlashLongAnim.Begin();
            else FlashAnim.Begin();
        }

        /// <summary>Ⓐ, bouton Lecture/Pause : pause, ou reprise.</summary>
        void TogglePause()
        {
            if (current == null) return;
            if (IsPausedByUser()) ResumeByUser();
            else PauseByUser();
        }

        /// <summary>
        /// En pause pour l'utilisateur : pause demandée, flux fermé pendant la pause, ou élément ouvert en pause (sauf pendant
        /// le changement de fréquence de la télé : le chargement reste affiché, la lecture va reprendre). Pendant une
        /// ouverture, non : l'élément FFmpeg précédent reste en pause dans le lecteur le temps de sa fermeture, et Ⓐ ou
        /// Lecture ne doivent pas le relancer.
        /// </summary>
        bool IsPausedByUser() =>
            userPaused || pauseReleased
            || (opened && !pausedForRate && player.PlaybackSession.PlaybackState == MediaPlaybackState.Paused);

        /// <summary>
        /// Pause demandée. Avant, elle ne se faisait que si le flux disait l'accepter, et une reconnexion pendant la pause
        /// relançait le film : désormais elle tient jusqu'à Lecture (voir <see cref="userPaused"/>).
        /// </summary>
        void PauseByUser()
        {
            // Ouverture en cours : rien (comme avant), la lecture démarre d'elle-même
            if (!opened) return;
            userPaused = true;
            heldPosition = ShownPosition();
            heldDuration = ShownDuration();
            heldSeekable = current.IsReplay || CanSeekNow();
            // Changement de fréquence de la télé en cours : la lecture ne reprendra pas à la fin du changement
            if (pausedForRate)
            {
                UpdateState();
                return;
            }
            try { player.Pause(); }
            catch (Exception) { }
            if (current.IsLive && livePausedAt == default(DateTime)) livePausedAt = DateTime.UtcNow;
            SaveProgress();
            UpdateState();
            // Flux qui refuse la pause : vu un instant plus tard
            _ = CheckPausedAsync(generation);
        }

        /// <summary>Reprise demandée (Lecture).</summary>
        void ResumeByUser()
        {
            userPaused = false;
            if (pauseReleased)
            {
                ReopenAfterPause();
                return;
            }
            // Changement de fréquence de la télé en cours : la lecture reprend d'elle-même à la fin du changement
            if (pausedForRate)
            {
                UpdateState();
                return;
            }
            // Direct en pause depuis plus de 30 s : la reprise revient au direct (pas au retard accumulé)
            if (current.IsLive && livePausedAt != default(DateTime) && (DateTime.UtcNow - livePausedAt).TotalSeconds > LivePauseSeconds)
            {
                livePausedAt = default(DateTime);
                BackToLive();
                return;
            }
            try { player.Play(); }
            catch (Exception) { }
            UpdateState();
        }

        /// <summary>
        /// Pause vérifiée un instant après la demande. Un flux qui continue (il refuse la pause) est fermé à cette
        /// position et rouvert là par Lecture ; s'il ne permet pas de s'y replacer, la lecture continue et on le dit.
        /// </summary>
        async Task CheckPausedAsync(int gen)
        {
            for (var i = 0; i < 3; i++)
            {
                await Task.Delay(800);
                if (closed || gen != generation || current == null || !userPaused || pauseReleased || pausedForRate || !opened) return;
                var state = player.PlaybackSession.PlaybackState;
                if (state == MediaPlaybackState.Paused) return;
                // Mise en mémoire tampon : revu un peu plus tard
                if (state != MediaPlaybackState.Playing) continue;
                if (current.IsLive || current.IsReplay || CanSeekNow())
                {
                    Journal.Write("Pause refusée par le flux : fermé, rouvert à la reprise" + (current.IsLive ? ", direct" : ""));
                    HoldWithoutStream();
                }
                else
                {
                    userPaused = false;
                    UpdateState();
                    ShowFlash(Tr.T("Ce flux ne peut pas être mis en pause", "This stream can’t be paused"), true);
                }
                return;
            }
        }

        /// <summary>
        /// Pause sans flux ouvert : flux qui refuse la pause, ou connexion coupée par le serveur pendant la pause. La
        /// position est gardée et la connexion au serveur fermée ; le visuel du contenu remplace l'image. Lecture rouvre
        /// le flux à cette position (le direct : en temps réel).
        /// </summary>
        void HoldWithoutStream()
        {
            if (current == null || pauseReleased) return;
            if (!current.IsLive)
            {
                var p = ShownPosition();
                if (p > 0) heldPosition = p;
                var d = ShownDuration();
                if (d > 0) heldDuration = d;
                // Flux qui permettait de se déplacer (vu à la pause : après une coupure, il ne le dit plus)
                heldSeekable = heldSeekable || current.IsReplay || CanSeekNow();
                SaveProgress();
            }
            CancelSeek();
            ReleaseSource();
            opened = false;
            attempting = false;
            bufferingSince = default(DateTime);
            livePausedAt = default(DateTime);
            pausedForRate = false;
            userPaused = true;
            pauseReleased = true;
            CoverVideo(true);
            UpdateState();
            UpdateInfo();
        }

        /// <summary>Reprise d'une pause sans flux : le direct revient en temps réel ; film, épisode ou replay rouvert à la position gardée.</summary>
        void ReopenAfterPause()
        {
            pauseReleased = false;
            if (current.IsLive)
            {
                BackToLive();
                return;
            }
            var shown = heldPosition;
            if (current.IsReplay && ReplayAt(shown, shown, out var shift) is PlayItem again)
            {
                Start(again, shift, true);
                return;
            }
            var at = shown - replayShift;
            Start(current.With(at > 0 ? at : (double?)null), replayShift, true);
        }

        bool CanSeekNow()
        {
            try { return player.PlaybackSession.CanSeek; }
            catch (Exception) { return false; }
        }

        /// <summary>
        /// Avance ou recul : la cible s'affiche sur la barre (« → 1:02:30 ») et se cumule tant que les appuis
        /// s'enchaînent ; un seul déplacement a lieu 500 ms après le dernier (avant : une requête au serveur par
        /// répétition de la touche).
        /// </summary>
        void SeekBy(double delta)
        {
            // Pause sans flux : la position gardée se déplace, Lecture rouvrira le flux là
            if (pauseReleased)
            {
                if (current == null || current.IsLive || !heldSeekable) return;
                var before = heldPosition;
                var end = heldDuration > 0 ? Math.Max(0, heldDuration - 2) : double.MaxValue;
                var moved = Math.Min(Math.Max(0, heldPosition + delta), end);
                if (current.IsReplay) moved = Math.Min(moved, Math.Max(0, ReplayRecorded()));
                heldPosition = moved;
                if (Math.Abs(moved - before) >= 1) ShowFlash(Offset(moved - before));
                ShowOverlay(Overlay.Banner);
                UpdateVodInfo();
                return;
            }
            var session = player.PlaybackSession;
            if (current == null || current.IsLive || !opened) return;
            // Replay dont le flux ne permet pas de se déplacer : rouvert à la bonne minute (CommitSeek)
            if (!session.CanSeek && !current.IsReplay) return;
            var actual = ShownPosition();
            var duration = ShownDuration();
            var target = Math.Max(0, (seekTarget ?? actual) + delta);
            if (duration > 0) target = Math.Min(target, Math.Max(0, duration - 2));
            // Replay d'un programme encore en cours : pas au-delà de ce que le serveur a déjà enregistré ; une avance
            // depuis une position déjà au plus loin n'y ramène pas en arrière
            if (current.IsReplay)
            {
                var limit = Math.Max(0, ReplayRecorded());
                if (target > limit) target = delta > 0 ? Math.Max(limit, seekTarget ?? actual) : limit;
            }
            seekTarget = target;
            seekTimer.Stop();
            seekTimer.Start();
            ShowFlash(Offset(target - actual));
            ShowOverlay(Overlay.Banner);
            UpdateVodInfo();
        }

        /// <summary>
        /// Déplacement vers la cible, une fois les appuis terminés. Replay dont le flux ne le permet pas : nouvelle
        /// adresse, à la minute visée.
        /// </summary>
        void CommitSeek()
        {
            seekTimer.Stop();
            if (!(seekTarget is double target)) return;
            seekTarget = null;
            if (closed || current == null || current.IsLive || !opened) return;
            var session = player.PlaybackSession;
            var shown = ShownPosition();
            // Cible dans le flux en cours (replay rouvert plus loin : depuis le début de sa nouvelle adresse)
            var local = target - replayShift;
            if (session.CanSeek && local >= 0)
            {
                try
                {
                    session.Position = TimeSpan.FromSeconds(local);
                    lastPosition = local;
                }
                catch (Exception) { }
            }
            else if (current.IsReplay && Math.Abs(target - shown) >= 1 && ReplayAt(target, shown, out var shift) is PlayItem again)
            {
                Start(again, shift);
                return;
            }
            UpdateVodInfo();
        }

        /// <summary>Position affichée, en secondes : celle du flux, plus le décalage d'un replay rouvert plus loin ; pendant une pause sans flux, la position gardée.</summary>
        double ShownPosition() => pauseReleased ? heldPosition : replayShift + Math.Max(0, player.PlaybackSession.Position.TotalSeconds);

        /// <summary>
        /// Durée affichée : celle du flux (plus le décalage d'un replay rouvert plus loin) ; replay dont le flux ne la
        /// donne pas (TS du serveur) : celle du programme, depuis la minute de son début. 0 si elle est inconnue.
        /// </summary>
        double ShownDuration()
        {
            if (pauseReleased && heldDuration > 0) return heldDuration;
            var d = player.PlaybackSession.NaturalDuration.TotalSeconds;
            if (d > 0 && !double.IsInfinity(d) && !double.IsNaN(d)) return replayShift + d;
            var p = current != null && current.IsReplay ? current.Programme : null;
            return p == null ? 0 : Math.Max(0, (p.Stop - MinuteOf(p.Start)).TotalSeconds);
        }

        /// <summary>
        /// Replay : secondes déjà enregistrées par le serveur depuis le début de l'adresse d'origine (tout le programme
        /// s'il est fini ; sinon jusqu'à une minute avant maintenant).
        /// </summary>
        double ReplayRecorded()
        {
            var p = current?.Programme;
            if (p == null) return double.MaxValue;
            var end = DateTimeOffset.UtcNow.AddMinutes(-1);
            if (p.Stop < end) end = p.Stop;
            return (end - MinuteOf(p.Start)).TotalSeconds;
        }

        /// <summary>Début de la minute : l'adresse d'un replay donne son début à la minute près.</summary>
        static DateTimeOffset MinuteOf(DateTimeOffset d) => new DateTimeOffset(d.UtcTicks - d.UtcTicks % TimeSpan.TicksPerMinute, TimeSpan.Zero);

        /// <summary>
        /// Replay rouvert à une autre minute : <paramref name="target"/> et <paramref name="from"/> (position actuelle) en
        /// secondes depuis le début de l'adresse d'origine. La minute d'avant la cible ; pour une avance, celle d'après
        /// tant qu'elle reste dans ce que le serveur a enregistré, et jamais une minute qui ramènerait en arrière (null :
        /// pas d'avance possible). Titre et horaire restent ceux du programme entier. Null aussi si la chaîne a quitté
        /// les listes, ou au-delà du programme.
        /// </summary>
        PlayItem ReplayAt(double target, double from, out double shift)
        {
            shift = 0;
            var p = current?.Programme;
            var ch = app.Channel(current?.ChannelId);
            var repo = app.Repo;
            if (p == null || ch == null || repo == null) return null;
            target = Math.Max(0, target);
            var origin = MinuteOf(p.Start);
            var minutes = Math.Floor(target / 60);
            if (target > from)
            {
                var limit = Math.Min((p.Stop - origin).TotalSeconds, ReplayRecorded());
                var up = Math.Ceiling(target / 60);
                if (up * 60 <= limit) minutes = up;
                if (minutes * 60 <= from) return null;
            }
            var at = origin.AddMinutes(minutes);
            if (at >= p.Stop) return null;
            var item = repo.ReplayItem(ch, new Programme(at, p.Stop, p.Title, p.Desc, p.Archive));
            if (item == null) return null;
            item.Programme = p;
            shift = minutes * 60;
            // Flux où l'on peut se déplacer : à la seconde près dans la minute (sinon, ignoré)
            var within = target - shift;
            item.StartAt = within > 5 ? within : (double?)null;
            return item;
        }

        /// <summary>Avance ou recul en attente oublié (autre élément, erreur).</summary>
        void CancelSeek()
        {
            seekTimer.Stop();
            seekTarget = null;
        }

        /// <summary>Écart lisible : « +40 s », « −2 min », « +1 min 30 s ».</summary>
        static string Offset(double seconds)
        {
            var s = (int)Math.Round(Math.Abs(seconds));
            var text = s < 60 ? s + " s" : s % 60 == 0 ? s / 60 + " min" : s / 60 + " min " + s % 60 + " s";
            return (seconds < 0 ? "−" : "+") + text;
        }

        /// <summary>
        /// Pas d'avance : 10 s ; 30 s puis 60 s seulement si la touche reste enfoncée (des appuis séparés, même
        /// rapides, restent à 10 s chacun, cumulés sur la cible).
        /// </summary>
        double SeekStep(bool repeat)
        {
            seekRepeat = repeat ? seekRepeat + 1 : 0;
            return seekRepeat > 14 ? 60 : seekRepeat > 5 ? 30 : 10;
        }

        void OnPlayPause(object sender, RoutedEventArgs e)
        {
            TogglePause();
            lastInteraction = DateTime.UtcNow;
        }

        void OnBack10(object sender, RoutedEventArgs e) => SeekBy(-10);

        void OnForward30(object sender, RoutedEventArgs e) => SeekBy(30);

        void OnFavorite(object sender, RoutedEventArgs e)
        {
            var ch = current?.IsReplay == true ? app.Channel(current.ChannelId) : CurrentChannel;
            if (ch == null) return;
            app.ToggleFavorite(ch.Ref(app.CategoryName(ch.CategoryId)));
            UpdateInfo();
        }

        void Skip(int delta)
        {
            if (current == null) return;
            if (current.IsLive) Zap(delta);
            else if (delta > 0 && NextEpisode() is Episode next) PlayEpisode(next);
        }

        // ───────────────────────────── Direct : zapping ─────────────────────────────

        void Zap(int delta)
        {
            if (request == null || !current.IsLive || request.Channels.Count < 2) return;
            var n = request.Channels.Count;
            var i = request.ChannelIndex < 0 ? 0 : request.ChannelIndex;
            ZapTo(((i + delta) % n + n) % n);
        }

        /// <summary>
        /// Change de chaîne. <paramref name="deliberate"/> : choix précis (liste, numéro, chaîne précédente) ; la chaîne
        /// quittée devient alors la chaîne précédente, même regardée quelques secondes. En zappant, seule une chaîne
        /// regardée une dizaine de secondes le devient : ⧉ ne ramène pas sur une chaîne juste traversée.
        /// </summary>
        void ZapTo(int index, bool deliberate = false)
        {
            if (index < 0 || index >= request.Channels.Count) return;
            var ch = request.Channels[index];
            var pi = app.ItemFor(ch);
            if (pi == null) return;
            if (current != null && current.IsLive && current.Ref.Id != ch.Id && (deliberate || historyAdded)) previousLiveId = current.Ref.Id;
            request.ChannelIndex = index;
            // Historique : seulement après une dizaine de secondes de lecture (OnTick)
            Start(pi);
            // Zap pendant que la liste des chaînes est ouverte (touches multimédia) : la chaîne en cours y reste signalée
            MarkPlayingChannel();
            ShowOverlay(Overlay.Banner);
        }

        void UpdateChannelButtons()
        {
            var live = request?.Item != null && request.Item.IsLive;
            ChannelsButton.Visibility = live && HasOtherChannels ? Visibility.Visible : Visibility.Collapsed;
            ErrorChannels.Visibility = ChannelsButton.Visibility;
        }

        /// <summary>
        /// Chaîne choisie précisément (chaîne précédente, numéro) : jouée dans la liste en cours si elle y est, sinon dans
        /// la liste de sa catégorie (⬆⬇ zappent alors dans cette catégorie, comme en l'ouvrant depuis l'accueil).
        /// </summary>
        void PlayChannel(LiveChannel ch)
        {
            if (request == null || ch == null) return;
            var index = request.Channels.FindIndex(c => c.Id == ch.Id);
            if (index < 0)
            {
                var list = app.ZapList(ch);
                index = list.FindIndex(c => c.Id == ch.Id);
                if (index < 0) return;
                request.Channels = list;
                UpdateChannelButtons();
            }
            ZapTo(index, true);
        }

        // ───────────────────────────── Direct : chaîne précédente et numéro ─────────────────────────────

        /// <summary>⧉ : retour à la chaîne précédente (un deuxième appui ramène à celle de départ).</summary>
        void GoToPreviousChannel()
        {
            var target = PreviousChannel();
            if (target == null)
            {
                ShowFlash(Tr.T("Pas de chaîne précédente", "No previous channel"));
                return;
            }
            ShowFlash("↩ " + ChannelLabel(target));
            PlayChannel(target);
        }

        /// <summary>
        /// Chaîne précédente : la dernière quittée pendant cette lecture, sinon la dernière regardée avant celle-ci
        /// (historique des chaînes) ; jamais une chaîne masquée (contenus pour adultes).
        /// </summary>
        LiveChannel PreviousChannel()
        {
            if (request == null || current == null || !current.IsLive) return null;
            var id = current.Ref.Id;
            if (previousLiveId != null && previousLiveId != id)
            {
                var ch = request.Channels.FirstOrDefault(c => c.Id == previousLiveId) ?? app.Channel(previousLiveId);
                if (ch != null && !app.IsHidden(ch)) return ch;
            }
            return app.RecentChannels.FirstOrDefault(c => c.Id != id);
        }

        /// <summary>« N° 12 » (« Ch. 12 »), ou le nom d'une chaîne sans numéro.</summary>
        static string ChannelLabel(LiveChannel ch) => ch.Num > 0 ? Tr.T("N° ", "Ch. ") + ch.Num : ch.Name;

        /// <summary>Direct : chiffres (numéro de chaîne) et ⧉ (chaîne précédente). Renvoie true si la touche est traitée.</summary>
        bool HandleChannelKeys(Windows.System.VirtualKey k, bool repeat)
        {
            var digit = DigitOf(k);
            if (digit >= 0)
            {
                // Touche maintenue : un seul chiffre
                if (!repeat) AddDigit(digit);
                return true;
            }
            if (digits.Length > 0)
            {
                // Saisie en cours : Ⓐ (Entrée) valide tout de suite ; une autre touche l'abandonne (et garde son effet)
                if (Keys.IsAccept(k))
                {
                    CommitNumber();
                    return true;
                }
                CancelNumber();
            }
            if (Keys.IsView(k))
            {
                if (!repeat) GoToPreviousChannel();
                return true;
            }
            return false;
        }

        /// <summary>Chiffre d'une touche (rangée du clavier, pavé numérique, télécommande multimédia), sinon -1.</summary>
        static int DigitOf(Windows.System.VirtualKey k)
        {
            if (k >= Windows.System.VirtualKey.Number0 && k <= Windows.System.VirtualKey.Number9) return k - Windows.System.VirtualKey.Number0;
            if (k >= Windows.System.VirtualKey.NumberPad0 && k <= Windows.System.VirtualKey.NumberPad9) return k - Windows.System.VirtualKey.NumberPad0;
            return -1;
        }

        /// <summary>
        /// Chiffre tapé en direct : le numéro s'affiche (« 12_ ») avec la chaîne trouvée ; le zap a lieu 1,5 s après le
        /// dernier chiffre (tout de suite au 5e chiffre, ou avec Ⓐ).
        /// </summary>
        void AddDigit(int digit)
        {
            if (digits.Length >= MaxDigits) digits = "";
            digits += digit.ToString(CultureInfo.InvariantCulture);
            digitTimer.Stop();
            if (digits.Length >= MaxDigits)
            {
                CommitNumber();
                return;
            }
            NumberEntryText.Text = digits + "_";
            NumberEntryName.Text = ChannelByNumber(ParseNumber(digits))?.Name ?? Tr.T("Aucune chaîne", "No channel");
            NumberEntry.Visibility = Visibility.Visible;
            digitTimer.Start();
        }

        void CommitNumber()
        {
            var typed = digits;
            CancelNumber();
            if (closed || request == null || current == null || !current.IsLive || typed.Length == 0) return;
            var n = ParseNumber(typed);
            var ch = ChannelByNumber(n);
            if (ch == null)
            {
                ShowFlash(Tr.T("Aucune chaîne N° ", "No channel ") + n);
                return;
            }
            // Chaîne déjà en cours (sans erreur) : simple rappel du bandeau
            if (IsCurrentChannel(ch) && !failedShown)
            {
                ShowOverlay(Overlay.Banner);
                return;
            }
            PlayChannel(ch);
        }

        void CancelNumber()
        {
            digitTimer.Stop();
            digits = "";
            NumberEntry.Visibility = Visibility.Collapsed;
        }

        static int ParseNumber(string text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;

        /// <summary>
        /// Chaîne d'un numéro : dans la liste en cours, sinon dans tout le direct (chaînes visibles) ; pour une liste
        /// sans aucun numéro (playlist), la chaîne à cette position.
        /// </summary>
        LiveChannel ChannelByNumber(int n)
        {
            if (request == null || n <= 0) return null;
            var ch = request.Channels.FirstOrDefault(c => c.Num == n) ?? app.VisibleChannels().FirstOrDefault(c => c.Num == n);
            if (ch != null) return ch;
            return n <= request.Channels.Count && request.Channels.All(c => c.Num <= 0) ? request.Channels[n - 1] : null;
        }

        // ───────────────────────────── Replay ─────────────────────────────

        void OnRestart(object sender, RoutedEventArgs e) => StartOver();

        void OnBackToLive(object sender, RoutedEventArgs e) => EndReplay();

        /// <summary>
        /// « Depuis le début » (direct) : le programme en cours est rejoué depuis son début, comme un film ; la chaîne
        /// reste à portée (Ⓑ ou « Retour au direct »). Rien n'est ajouté à l'historique ni aux reprises.
        /// </summary>
        void StartOver()
        {
            var p = RestartableProgramme();
            var item = p != null ? app.Repo.ReplayItem(CurrentChannel, p) : null;
            if (item == null)
            {
                UpdateRestartButton();
                ShowFlash(Tr.T("Replay indisponible", "Replay unavailable"));
                return;
            }
            var full = overlay == Overlay.Full;
            Load(new PlayerRequest { Item = item });
            // Commandes restées affichées : le focus sur Lecture/Pause (le bouton choisi a disparu avec le direct)
            if (full) FocusDefaultButton();
            else Focus(FocusState.Programmatic);
        }

        /// <summary>
        /// Fin d'un replay lancé depuis le direct (Ⓑ, « Retour au direct », ou bout du replay) : retour à la chaîne, en
        /// temps réel, dans la même liste de zapping.
        /// </summary>
        void EndReplay()
        {
            var back = liveRequest;
            var item = liveItem;
            if (back == null || item == null) return;
            // Chaîne relue (programme en cours, format du direct actuel) ; telle quelle si elle a quitté les listes
            var ch = app.Channel(item.Ref.Id);
            var fresh = ch != null ? app.ItemFor(ch) : null;
            var full = overlay == Overlay.Full;
            ShowFlash(Tr.T("Retour au direct", "Back to live"));
            Load(new PlayerRequest { Item = fresh ?? item, Channels = back.Channels, ChannelIndex = back.ChannelIndex });
            // Le bouton choisi (commandes, message d'erreur) a disparu : focus sur les commandes, sinon sur le lecteur
            if (full) FocusDefaultButton();
            else Focus(FocusState.Programmatic);
        }

        /// <summary>
        /// Replay : « Replay · France 2 » en titre ; dessous, le programme et son horaire, avec le jour s'il n'est pas
        /// d'aujourd'hui (« Le Journal · hier 20:00–20:45 »).
        /// </summary>
        void ShowReplayTitle(PlayItem pi)
        {
            var channel = (app.Channel(pi.ChannelId)?.Name ?? pi.Ref?.Group)?.Trim();
            TitleText.Text = string.IsNullOrEmpty(channel) ? "Replay" : "Replay · " + channel;
            var p = pi.Programme;
            var when = p == null ? "" : DayPrefix(p.Start) + Format.Hour(p.Start) + "–" + Format.Hour(p.Stop);
            var name = (p?.Title ?? pi.Title)?.Trim();
            SubtitleText.Text = string.IsNullOrEmpty(name) ? when : when.Length == 0 ? name : name + " · " + when;
        }

        /// <summary>Jour d'un replay devant son horaire : rien pour aujourd'hui, « hier », sinon « lun. 30 nov. ».</summary>
        static string DayPrefix(DateTimeOffset start)
        {
            var local = start.ToLocalTime();
            var today = DateTimeOffset.Now.Date;
            if (local.Date == today) return "";
            if (local.Date == today.AddDays(-1)) return Tr.T("hier ", "yesterday ");
            return local.ToString(Tr.T("ddd d MMM ", "ddd, MMM d "), Tr.Culture);
        }

        // ───────────────────────────── Séries : épisode suivant ─────────────────────────────

        Episode NextEpisode()
        {
            if (request?.Episodes == null || current?.Ref.Kind != ContentKind.Episode) return null;
            var i = request.Episodes.FindIndex(e => e.Id == current.Ref.Id);
            if (i < 0 || i + 1 >= request.Episodes.Count) return null;
            var next = request.Episodes[i + 1];
            // Les épisodes spéciaux (saison 0) sont rangés après la série : on ne les enchaîne pas après le dernier épisode
            return next.Season == 0 && request.Episodes[i].Season != 0 ? null : next;
        }

        /// <summary>Référence d'un épisode de la série en cours (null hors d'une série).</summary>
        ContentRef EpisodeRef(Episode e)
        {
            var s = request?.Series;
            return s == null || e == null ? null : app.RefOf(e, s, request.Cover);
        }

        /// <summary>Passage à l'épisode suivant (bouton, fin du compte à rebours, touche « suivant »).</summary>
        void PlayEpisode(Episode e)
        {
            var s = request?.Series;
            var r = EpisodeRef(e);
            if (s == null || r == null) return;
            // Position de l'épisode en cours gardée : il passe en « vu » s'il n'en restait que le générique
            SaveProgress();
            var cover = request.Cover ?? s.Cover;
            var url = PlaybackResolver.Url(r, app.Source, app.LiveExtension);
            if (url == null) return;
            var resume = app.Library.Resume(r.Id)?.Position;
            app.Library.AddHistory(r);
            // Tant qu'il n'a pas de reprise, l'épisode lancé reste proposé comme « épisode suivant »
            if (resume == null) app.Library.SetUpNext(r);
            Start(new PlayItem
            {
                Ref = r, Url = url, Title = s.Name, Subtitle = e.Label + " · " + e.Title, Artwork = e.Image ?? cover,
                StartAt = resume, UserAgent = PlaybackResolver.UserAgent(r, app.Source),
            });
            ShowOverlay(Overlay.Banner);
        }

        void OnNextEpisode(object sender, RoutedEventArgs e)
        {
            if (NextEpisode() is Episode next) PlayEpisode(next);
        }

        /// <summary>
        /// Carte « Épisode suivant ». Pendant le générique (<see cref="UpNextMode.Credits"/>) : « Lire maintenant » ou
        /// « Regarder le générique » ; à la fin de l'épisode (<see cref="UpNextMode.End"/>) : « Lire maintenant » ou
        /// « Annuler ». Compte à rebours seulement si l'enchaînement automatique est activé (10 s pendant le générique,
        /// 8 s à la fin) ; sinon, la carte attend un choix.
        /// </summary>
        void ShowUpNext(Episode e, UpNextMode mode)
        {
            upNextEpisode = e;
            upNextMode = mode;
            upNextLeft = !app.Settings.AutoplayNext ? 0 : mode == UpNextMode.End ? 8 : 10;
            UpNextTitle.Text = string.IsNullOrWhiteSpace(e.Title) ? e.Label : e.Label + " · " + e.Title;
            UpNextCancel.Content = mode == UpNextMode.Credits ? Tr.T("Regarder le générique", "Watch credits") : Tr.T("Annuler", "Cancel");
            UpNextCountdown.Visibility = upNextLeft > 0 ? Visibility.Visible : Visibility.Collapsed;
            UpdateCountdown();
            UpNext.Visibility = Visibility.Visible;
            HideOverlay();
            UpNextPlay.Focus(FocusState.Keyboard);
            if (upNextLeft > 0) upNextTimer.Start();
            else upNextTimer.Stop();
        }

        void UpdateCountdown() => UpNextCountdown.Text = Tr.T("Lecture dans ", "Playing in ") + upNextLeft + " s";

        void HideUpNext()
        {
            upNextTimer.Stop();
            upNextMode = UpNextMode.None;
            if (UpNext.Visibility != Visibility.Visible) return;
            UpNext.Visibility = Visibility.Collapsed;
            KeepFocusVisible();
        }

        /// <summary>« Regarder le générique » (ou Ⓑ) : la carte se ferme, l'épisode continue jusqu'au bout.</summary>
        void DismissUpNext()
        {
            HideUpNext();
            Focus(FocusState.Programmatic);
        }

        /// <summary>
        /// Épisode : carte « Épisode suivant » dès le générique, à 40 s de la fin (à 95 % pour un épisode de moins de
        /// 13 min), jamais plus tôt : l'enchaînement automatique ne coupe pas la fin d'un épisode long. Une fois par
        /// épisode.
        /// </summary>
        void CheckCredits(double position, double duration)
        {
            if (upNextOffered || current == null || current.Ref.Kind != ContentKind.Episode) return;
            if (double.IsNaN(duration) || double.IsInfinity(duration) || duration < 120) return;
            if (position < Math.Max(duration * 0.95, duration - 40)) return;
            if (SidePanel.Visibility == Visibility.Visible || ErrorPanel.Visibility == Visibility.Visible || UpNext.Visibility == Visibility.Visible) return;
            var next = NextEpisode();
            if (next == null) return;
            upNextOffered = true;
            ShowUpNext(next, UpNextMode.Credits);
        }

        void OnUpNextTick()
        {
            upNextLeft--;
            if (upNextLeft > 0)
            {
                UpdateCountdown();
                return;
            }
            PlayUpNext();
        }

        void PlayUpNext()
        {
            var e = upNextEpisode;
            HideUpNext();
            if (e == null) return;
            Focus(FocusState.Programmatic);
            PlayEpisode(e);
        }

        void OnUpNextPlay(object sender, RoutedEventArgs e) => PlayUpNext();

        void OnUpNextCancel(object sender, RoutedEventArgs e)
        {
            if (upNextMode == UpNextMode.Credits)
            {
                DismissUpNext();
                return;
            }
            HideUpNext();
            Close();
        }

        // ───────────────────────────── Panneaux ─────────────────────────────

        void OnChannels(object sender, RoutedEventArgs e) => OpenChannels();

        void OnTracks(object sender, RoutedEventArgs e) => OpenOptions();

        /// <summary>D'autres chaînes à proposer : dans la liste en cours, sinon dans les catégories.</summary>
        bool HasOtherChannels => request.Channels.Count > 1 || app.VisibleChannels().Count > 1;

        /// <summary>
        /// Liste des chaînes, sur celle où ⬆⬇ zappent ; LB/RB et ☰ mènent aux autres catégories. Une chaîne choisie dans une
        /// autre catégorie y emmène aussi le zapping.
        /// </summary>
        void OpenChannels()
        {
            if (request == null || !current.IsLive || !HasOtherChannels) return;
            HideOverlay();
            HideError();
            ListPanelCategories();
            PanelOptions.Visibility = Visibility.Collapsed;
            SidePanel.Visibility = Visibility.Visible;
            ShowPanelCategory(panelCategory);
        }

        /// <summary>
        /// Catégories du Direct (favoris, récentes, toutes, puis celles du fournisseur). La liste en cours est celle qui a les
        /// mêmes chaînes ; si aucune ne les a (recherche, ancien ordre des favoris…), elle est proposée en premier.
        /// </summary>
        void ListPanelCategories()
        {
            panelCategories.Clear();
            panelCategory = -1;
            void Add(string name, List<LiveChannel> channels)
            {
                if (channels.Count == 0) return;
                if (panelCategory < 0 && channels.Count == request.Channels.Count && channels.SequenceEqual(request.Channels))
                {
                    panelCategory = panelCategories.Count;
                    channels = request.Channels;
                }
                panelCategories.Add((new CategoryItem { Name = name, Count = channels.Count.ToString() }, channels));
            }
            Add(Tr.T("Favoris", "Favorites"), app.FavoriteChannels);
            Add(Tr.T("Récentes", "Recent"), app.RecentChannels);
            Add(Tr.T("Toutes les chaînes", "All channels"), app.VisibleChannels());
            if (app.Live != null)
                foreach (var c in app.Visible(app.Live.Categories, ContentKind.Live)) Add(c.Name, app.VisibleChannels(c.Id));
            if (panelCategory >= 0) return;
            panelCategory = 0;
            panelCategories.Insert(0, (new CategoryItem { Name = Tr.T("Liste en cours", "Current list"), Count = request.Channels.Count.ToString() }, request.Channels));
        }

        /// <summary>Chaînes d'une catégorie ; le focus va sur la chaîne en cours si elle y est, sinon sur la première.</summary>
        void ShowPanelCategory(int index)
        {
            panelCategory = index;
            var (category, channels) = panelCategories[index];
            foreach (var c in panelCategories) c.Item.IsCurrent = ReferenceEquals(c.Item, category);
            PanelTitle.Text = category.Name;
            var several = panelCategories.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            PanelPagesHint.Visibility = PanelCategoriesHint.Visibility = several;
            PanelAcceptHint.Text = Tr.T("Regarder", "Watch");
            PanelFavoriteHint.Visibility = Visibility.Visible;
            // Pas la place pour les quatre aides
            PanelBackHint.Visibility = panelCategories.Count > 1 ? Visibility.Collapsed : Visibility.Visible;
            var numberWidth = ChannelItem.NumberWidthOf(channels);
            // Programmes : posés sur chaque ligne à son affichage (OnPanelChannelRealized)
            panelChannels = channels.Select(ch => new ChannelItem(ch)
            {
                NumberWidth = numberWidth,
                IsFavorite = app.Library.IsFavorite(ch.Id),
                IsPlaying = IsCurrentChannel(ch),
            }).ToList();
            panelRefreshedAt = DateTime.UtcNow;
            PanelChannels.ItemsSource = panelChannels;
            PanelChannels.Visibility = Visibility.Visible;
            var target = ReferenceEquals(channels, request.Channels) && request.ChannelIndex >= 0 && request.ChannelIndex < panelChannels.Count
                ? panelChannels[request.ChannelIndex]
                : panelChannels.FirstOrDefault(c => c.IsPlaying) ?? panelChannels.FirstOrDefault();
            _ = Tv.FocusItemAsync(PanelChannels, target);
            // Une fois le focus parti d'elle
            PanelCategories.Visibility = Visibility.Collapsed;
            PanelCategories.ItemsSource = null;
        }

        /// <summary>☰ dans la liste des chaînes : toutes les catégories, celle affichée sous le focus.</summary>
        void OpenPanelCategories()
        {
            if (panelCategories.Count < 2) return;
            PanelTitle.Text = Tr.T("Catégories", "Categories");
            PanelPagesHint.Visibility = PanelCategoriesHint.Visibility = PanelFavoriteHint.Visibility = Visibility.Collapsed;
            PanelAcceptHint.Text = Tr.T("Choisir", "Select");
            PanelBackHint.Visibility = Visibility.Visible;
            PanelCategories.ItemsSource = panelCategories.Select(c => c.Item).ToList();
            PanelCategories.Visibility = Visibility.Visible;
            _ = Tv.FocusItemAsync(PanelCategories, panelCategories[panelCategory].Item);
            PanelChannels.Visibility = Visibility.Collapsed;
        }

        void OnPanelCategory(object sender, ItemClickEventArgs e)
        {
            var index = panelCategories.FindIndex(c => ReferenceEquals(c.Item, e.ClickedItem));
            if (index >= 0) ShowPanelCategory(index);
        }

        /// <summary>Chaîne en cours de lecture (signalée dans la liste des chaînes, distincte du focus).</summary>
        bool IsCurrentChannel(LiveChannel ch) => ch != null && current != null && current.IsLive && ch.Id == current.Ref.Id;

        void MarkPlayingChannel()
        {
            foreach (var c in panelChannels) c.IsPlaying = IsCurrentChannel(c.Channel);
        }

        /// <summary>Programme en cours d'une ligne de la liste des chaînes (titre et avancement).</summary>
        void ApplyProgramme(ChannelItem c)
        {
            var now = app.NowNext(c.Channel).Now;
            c.NowTitle = now?.Title;
            c.Progress = now?.Progress(DateTimeOffset.UtcNow) ?? 0;
        }

        void RefreshPanelProgrammes()
        {
            panelRefreshedAt = DateTime.UtcNow;
            foreach (var c in panelChannels) ApplyProgramme(c);
        }

        void OnPanelChannelRealized(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            // Modèle de ligne en plusieurs phases (x:Phase) : l'événement revient à chaque phase, la première suffit
            if (args.InRecycleQueue || args.Phase != 0 || !(args.Item is ChannelItem c)) return;
            // Guide demandé à l'affichage de la ligne ; la ligne se met à jour à son arrivée (OnProgrammes)
            app.RequestProgrammes(c.Channel);
            ApplyProgramme(c);
        }

        void OnPanelChannel(object sender, ItemClickEventArgs e)
        {
            if (!(e.ClickedItem is ChannelItem c)) return;
            var list = panelCategories[panelCategory].Channels;
            var index = list.IndexOf(c.Channel);
            ClosePanel();
            // Autre catégorie : ⬆⬇ y zappent désormais, même si la chaîne en cours a été choisie
            if (index >= 0 && !ReferenceEquals(list, request.Channels))
            {
                request.Channels = list;
                request.ChannelIndex = c.IsPlaying ? index : -1;
                UpdateChannelButtons();
            }
            // La chaîne en cours (signalée dans la liste) n'est pas relancée, sauf pour un nouvel essai après une erreur
            if (index >= 0 && index != request.ChannelIndex && !c.IsPlaying) ZapTo(index, true);
            else if (failedShown) Start(current);
        }

        /// <summary>Ⓨ sur une ligne de la liste des chaînes : favori ajouté ou retiré, comme dans le Direct.</summary>
        void TogglePanelFavorite(ChannelItem c)
        {
            var ch = c.Channel;
            app.ToggleFavorite(ch.Ref(app.CategoryName(ch.CategoryId)));
            var fav = app.Library.IsFavorite(ch.Id);
            foreach (var x in panelChannels)
                if (x.Channel.Id == ch.Id) x.IsFavorite = fav;
        }

        void OpenOptions()
        {
            HideOverlay();
            PanelTitle.Text = Tr.T("Options de lecture", "Playback options");
            PanelAcceptHint.Text = Tr.T("Choisir", "Select");
            PanelFavoriteHint.Visibility = PanelCategoriesHint.Visibility = Visibility.Collapsed;
            PanelBackHint.Visibility = PanelPagesHint.Visibility = Visibility.Visible;
            // Pistes inhabituelles d'un fichier : le panneau s'ouvre quand même (liste de secours), l'erreur va au journal
            AudioList.ItemsSource = SafeOptions("son", AudioOptions, Tr.T("Piste par défaut", "Default track"), -1);
            SubtitleList.ItemsSource = SafeOptions("sous-titres", SubtitleOptions, Tr.T("Désactivés", "Off"), -1);
            // Taille et fond : seulement s'il y a des sous-titres en texte (ceux en images gardent les leurs)
            SubtitleLookList.ItemsSource = SubtitleLookOptions();
            SubtitleLookList.Visibility = HasTextSubtitles() ? Visibility.Visible : Visibility.Collapsed;
            ImageList.ItemsSource = ImageOptions();
            SpeedList.ItemsSource = SpeedOptions();
            SpeedTitle.Visibility = SpeedList.Visibility = current != null && current.IsLive ? Visibility.Collapsed : Visibility.Visible;
            SleepList.ItemsSource = SafeOptions("minuterie", SleepOptions, Tr.T("Désactivée", "Off"), 0);
            MoreList.ItemsSource = new List<OptionItem> { new OptionItem { Title = Tr.T("Infos techniques", "Technical info"), Detail = Tr.T("Image, son, débit", "Picture, sound, bitrate"), IsCurrent = techInfo } };
            PanelChannels.Visibility = Visibility.Collapsed;
            PanelOptions.Visibility = Visibility.Visible;
            SidePanel.Visibility = Visibility.Visible;
            PanelOptions.ChangeView(null, 0, null, true);
            var audio = (List<OptionItem>)AudioList.ItemsSource;
            _ = Tv.FocusItemAsync(AudioList, audio.FirstOrDefault(o => o.IsCurrent) ?? audio.FirstOrDefault());
        }

        void ClosePanel()
        {
            SidePanel.Visibility = Visibility.Collapsed;
            PanelChannels.ItemsSource = null;
            panelChannels = new List<ChannelItem>();
            PanelCategories.Visibility = Visibility.Collapsed;
            PanelCategories.ItemsSource = null;
            panelCategories.Clear();
            if (failedShown)
            {
                // Le message d'erreur, masqué par le panneau (« Autre chaîne »), revient avec le focus sur Réessayer
                HideOverlay();
                ErrorPanel.Visibility = Visibility.Visible;
                RetryButton.Focus(FocusState.Keyboard);
            }
            else Focus(FocusState.Programmatic);
        }

        /// <summary>Liste d'options qui ne bloque jamais le panneau : en cas d'erreur, un seul choix (et une ligne au journal).</summary>
        static List<OptionItem> SafeOptions(string what, Func<List<OptionItem>> build, string fallback, int index)
        {
            try
            {
                return build();
            }
            catch (Exception e)
            {
                Journal.Write("Options de lecture (" + what + ") : " + e.GetType().Name + " (0x" + e.HResult.ToString("X8") + ")");
                return new List<OptionItem> { new OptionItem { Title = fallback, Index = index, IsCurrent = true } };
            }
        }

        List<OptionItem> AudioOptions()
        {
            var list = new List<OptionItem>();
            var tracks = item?.AudioTracks;
            if (tracks != null)
            {
                for (int i = 0; i < tracks.Count; i++)
                {
                    var t = tracks[i];
                    var language = LanguageLabel(t.Language);
                    var label = t.Label?.Trim();
                    // « Français · Dolby Digital 5.1 » : langue (sinon nom de la piste), puis format du son
                    var name = language ?? (string.IsNullOrEmpty(label) ? Tr.T("Piste ", "Track ") + (i + 1) : label);
                    var format = AudioFormat(t, i);
                    list.Add(new OptionItem
                    {
                        Title = format != null ? name + " · " + format : name,
                        Detail = language != null && Informative(label, language, t.Language) ? label : null,
                        Index = i,
                        IsCurrent = i == tracks.SelectedIndex,
                    });
                }
            }
            if (list.Count == 0) list.Add(new OptionItem { Title = Tr.T("Piste par défaut", "Default track"), Index = -1, IsCurrent = true });
            return list;
        }

        List<OptionItem> SubtitleOptions()
        {
            var list = new List<OptionItem>();
            var tracks = item?.TimedMetadataTracks;
            var anyShown = false;
            if (tracks != null)
            {
                for (int i = 0; i < tracks.Count; i++)
                {
                    var t = tracks[i];
                    if (!IsSubtitle(t)) continue;
                    var shown = tracks.GetPresentationMode((uint)i) == TimedMetadataTrackPresentationMode.PlatformPresented;
                    anyShown |= shown;
                    var language = LanguageLabel(t.Language);
                    var label = t.Label?.Trim();
                    var title = language ?? (string.IsNullOrEmpty(label) ? Tr.T("Sous-titres ", "Subtitles ") + (list.Count + 1) : label);
                    list.Add(new OptionItem
                    {
                        Title = title,
                        Detail = language != null && Informative(label, language, t.Language) ? label : null,
                        Index = i,
                        IsCurrent = shown,
                    });
                }
            }
            list.Insert(0, new OptionItem { Title = Tr.T("Désactivés", "Off"), Index = -1, IsCurrent = !anyShown });
            return list;
        }

        List<OptionItem> ImageOptions()
        {
            var s = Video.Stretch;
            return new List<OptionItem>
            {
                new OptionItem { Title = Tr.T("Adapter à l’écran", "Fit to screen"), Detail = Tr.T("Image entière", "Whole picture"), Index = (int)Stretch.Uniform, IsCurrent = s == Stretch.Uniform },
                new OptionItem { Title = Tr.T("Remplir l’écran", "Fill screen"), Detail = Tr.T("Sans bandes noires, bords coupés", "No black bars, edges cropped"), Index = (int)Stretch.UniformToFill, IsCurrent = s == Stretch.UniformToFill },
                new OptionItem { Title = Tr.T("Étirer", "Stretch"), Detail = Tr.T("Image déformée", "Distorted picture"), Index = (int)Stretch.Fill, IsCurrent = s == Stretch.Fill },
            };
        }

        void OnAudioClick(object sender, ItemClickEventArgs e)
        {
            if (!(e.ClickedItem is OptionItem o) || o.Index < 0 || item == null) return;
            try
            {
                var tracks = item.AudioTracks;
                tracks.SelectedIndex = o.Index;
                audioPickedFor = item;
                // Choix mémorisé : la même langue sera prise pour les prochains films, épisodes et chaînes
                var key = PreferenceKey(tracks[o.Index].Language);
                if (key.Length > 0 && !app.TestMode) app.Settings.PreferredAudioLanguage = key;
            }
            catch (Exception) { }
            foreach (var x in (List<OptionItem>)AudioList.ItemsSource) x.IsCurrent = x == o;
        }

        void OnSubtitleClick(object sender, ItemClickEventArgs e)
        {
            if (!(e.ClickedItem is OptionItem o) || item == null) return;
            var tracks = item.TimedMetadataTracks;
            try
            {
                // Seulement les sous-titres (les autres pistes de données du flux ne sont pas touchées)
                for (int i = 0; i < tracks.Count; i++)
                    if (IsSubtitle(tracks[i]))
                        tracks.SetPresentationMode((uint)i, i == o.Index ? TimedMetadataTrackPresentationMode.PlatformPresented : TimedMetadataTrackPresentationMode.Disabled);
                subtitlePickedFor = item;
                // Choix mémorisé : « Désactivés » (off), ou la langue de la piste (rien si la piste n'en indique pas)
                var pref = o.Index < 0 ? "off" : PreferenceKey(tracks[o.Index].Language);
                if (pref.Length > 0 && !app.TestMode) app.Settings.PreferredSubtitleLanguage = pref;
            }
            catch (Exception) { }
            foreach (var x in (List<OptionItem>)SubtitleList.ItemsSource) x.IsCurrent = x == o;
        }

        void OnImageClick(object sender, ItemClickEventArgs e)
        {
            if (!(e.ClickedItem is OptionItem o)) return;
            var stretch = (Stretch)o.Index;
            Video.Stretch = stretch;
            // Format gardé pour les prochaines lectures
            if (!app.TestMode) app.Settings.VideoStretch = StretchKey(stretch);
            ShowFlash(o.Title);
            foreach (var x in (List<OptionItem>)ImageList.ItemsSource) x.IsCurrent = x == o;
        }

        /// <summary>LB, RB : début de la rubrique précédente ou suivante des options (son, sous-titres, image, vitesse, veille…).</summary>
        void MoveOptionSection(int step)
        {
            var lists = new[] { AudioList, SubtitleList, ImageList, SpeedList, SleepList, MoreList }.Where(l => l.Visibility == Visibility.Visible).ToList();
            var focused = FocusManager.GetFocusedElement() as DependencyObject;
            // « Taille » et « Fond » suivent la liste des sous-titres : même rubrique
            var at = Tv.IsInside(focused, SubtitleLookList) ? lists.IndexOf(SubtitleList) : lists.FindIndex(l => Tv.IsInside(focused, l));
            if (at < 0 || at + step < 0 || at + step >= lists.Count) return;
            var list = lists[at + step];
            if (list.ItemsSource is List<OptionItem> options && options.Count > 0) _ = Tv.FocusItemAsync(list, options.FirstOrDefault(o => o.IsCurrent) ?? options[0]);
        }

        // ───────────────────────────── Vitesse ─────────────────────────────

        /// <summary>Vitesse des films, épisodes et replays : gardée d'une vidéo à l'autre tant que le lecteur est ouvert. Toujours 1 en direct.</summary>
        double speed = 1;

        List<OptionItem> SpeedOptions() =>
            PlaybackSpeed.All.Select((s, i) => new OptionItem { Title = PlaybackSpeed.Label(s), Index = i, IsCurrent = s == speed }).ToList();

        /// <summary>Vitesse choisie donnée au lecteur (à chaque ouverture : il ne la garde pas forcément d'un élément à l'autre).</summary>
        void ApplySpeed()
        {
            var wanted = current == null || current.IsLive ? 1 : speed;
            try
            {
                if (player.PlaybackSession.PlaybackRate != wanted) player.PlaybackSession.PlaybackRate = wanted;
            }
            catch (Exception) { }
        }

        void OnSpeedClick(object sender, ItemClickEventArgs e)
        {
            if (!(e.ClickedItem is OptionItem o) || current == null || current.IsLive) return;
            var wanted = PlaybackSpeed.All[o.Index];
            bool possible;
            try { possible = wanted == 1 || player.PlaybackSession.IsSupportedPlaybackRateRange(wanted, wanted); }
            catch (Exception) { possible = true; }
            if (!possible)
            {
                ShowFlash(Tr.T("Cette vidéo ne se lit qu’à la vitesse normale", "This video only plays at normal speed"), true);
                return;
            }
            speed = wanted;
            ApplySpeed();
            ShowFlash(wanted == 1 ? Tr.T("Vitesse normale", "Normal speed") : Tr.T("Vitesse ", "Speed ") + o.Title);
            foreach (var x in (List<OptionItem>)SpeedList.ItemsSource) x.IsCurrent = x == o;
        }

        // ───────────────────────────── Taille et fond des sous-titres ─────────────────────────────

        /// <summary>Style des sous-titres du lecteur de la console, quand une taille ou un fond est choisi (celui de FFmpeg est dans ses réglages).</summary>
        TimedTextStyle consoleSubtitles;
        /// <summary>Les sous-titres de l'élément en cours ont reçu une taille ou un fond choisi.</summary>
        bool subtitlesStyled;
        /// <summary>Piste dont les répliques ont le style choisi, et combien d'entre elles l'ont reçu.</summary>
        TimedMetadataTrack styledTrack;
        int styledCues;

        /// <summary>Une taille ou un fond a été choisi ; sinon, les sous-titres gardent l'aspect prévu par la vidéo et par la console.</summary>
        bool OwnSubtitleLook => app.Settings.SubtitleSize != SubtitleSizes.Normal || app.Settings.SubtitleBackground;

        /// <summary>Donne à un style la taille et le fond choisis (le reste ne change pas).</summary>
        void ShapeSubtitles(TimedTextStyle style)
        {
            style.FontSize = new TimedTextDouble { Value = Math.Round(100 * SubtitleSizes.Scale(app.Settings.SubtitleSize)), Unit = TimedTextUnit.Percentage };
            style.Background = app.Settings.SubtitleBackground ? Color.FromArgb(0xB3, 0, 0, 0) : Color.FromArgb(0, 0, 0, 0);
        }

        /// <summary>
        /// Taille et fond choisis donnés aux répliques en texte de la piste affichée : à l'ouverture et à chaque changement
        /// (<paramref name="all"/>), puis aux nouvelles répliques, à mesure qu'elles arrivent. Rien à faire tant que rien n'a
        /// été choisi ; taille et fond remis à la normale : les répliques déjà modifiées aussi.
        /// </summary>
        void StyleSubtitles(bool all)
        {
            var it = item;
            var own = OwnSubtitleLook;
            if (it == null || (!own && !subtitlesStyled)) return;
            subtitlesStyled = own;
            try
            {
                TimedTextStyle style;
                if (ffmpeg != null)
                {
                    var config = ffmpeg.Configuration.Subtitles;
                    if (all)
                    {
                        ShapeSubtitles(config.SubtitleStyle);
                        config.OverrideSubtitleStyles = own;
                    }
                    style = config.SubtitleStyle;
                }
                else
                {
                    if (consoleSubtitles == null)
                    {
                        consoleSubtitles = new TimedTextStyle
                        {
                            FontFamily = "default",
                            FontWeight = TimedTextWeight.Normal,
                            Foreground = Colors.White,
                            LineAlignment = TimedTextLineAlignment.Center,
                            FlowDirection = TimedTextFlowDirection.LeftToRight,
                            OutlineColor = Color.FromArgb(0x80, 0, 0, 0),
                            OutlineRadius = new TimedTextDouble { Value = 1, Unit = TimedTextUnit.Percentage },
                            OutlineThickness = new TimedTextDouble { Value = 4.5, Unit = TimedTextUnit.Percentage },
                        };
                    }
                    if (all) ShapeSubtitles(consoleSubtitles);
                    style = consoleSubtitles;
                }
                TimedMetadataTrack shown = null;
                var tracks = it.TimedMetadataTracks;
                for (int i = 0; i < tracks.Count && shown == null; i++)
                    if (IsTextSubtitle(tracks[i]) && tracks.GetPresentationMode((uint)i) == TimedMetadataTrackPresentationMode.PlatformPresented) shown = tracks[i];
                if (shown == null) return;
                var cues = shown.Cues;
                if (!all && ReferenceEquals(shown, styledTrack) && cues.Count == styledCues) return;
                foreach (var cue in cues)
                    if (cue is TimedTextCue text && !ReferenceEquals(text.CueStyle, style)) text.CueStyle = style;
                styledTrack = shown;
                styledCues = cues.Count;
            }
            catch (Exception) { }
        }

        static bool IsTextSubtitle(TimedMetadataTrack t) => IsSubtitle(t) && t.TimedMetadataKind != TimedMetadataKind.ImageSubtitle;

        bool HasTextSubtitles()
        {
            try { return item != null && item.TimedMetadataTracks.Any(IsTextSubtitle); }
            catch (Exception) { return false; }
        }

        static List<OptionItem> SubtitleLookOptions()
        {
            var settings = AppState.Current.Settings;
            return new List<OptionItem>
            {
                new OptionItem { Title = Tr.T("Taille", "Size"), Detail = SubtitleSizes.Label(settings.SubtitleSize), Index = 0 },
                new OptionItem { Title = Tr.T("Fond", "Background"), Detail = settings.SubtitleBackground ? Tr.T("Sombre", "Dark") : Tr.T("Aucun", "None"), Index = 1 },
            };
        }

        /// <summary>« Taille », « Fond » : chaque appui passe au choix suivant, vu tout de suite et gardé pour les prochaines vidéos.</summary>
        void OnSubtitleLookClick(object sender, ItemClickEventArgs e)
        {
            if (!(e.ClickedItem is OptionItem o)) return;
            var settings = app.Settings;
            if (o.Index == 0) settings.SubtitleSize = SubtitleSizes.Next(settings.SubtitleSize);
            else settings.SubtitleBackground = !settings.SubtitleBackground;
            o.Detail = SubtitleLookOptions()[o.Index].Detail;
            StyleSubtitles(true);
        }

        // ───────────────────────────── Radio ─────────────────────────────

        bool radioForTest;
        /// <summary>La carte de la radio est affichée (et pas effacée derrière les commandes) ; ses barres de son bougent.</summary>
        bool radioCardShown, radioPlaying;
        /// <summary>Dernier changement de place de la carte.</summary>
        DateTime radioMovedAt;
        static readonly Random Chance = new Random();

        /// <summary>Radio, ou chaîne qui n'envoie que du son : aucune piste d'image.</summary>
        bool IsSoundOnly()
        {
            if (radioForTest) return true;
            try { return item.AudioTracks.Count > 0 && item.VideoTracks.Count == 0 && player.PlaybackSession.NaturalVideoWidth == 0; }
            catch (Exception) { return false; }
        }

        /// <summary>
        /// Radio : logo, nom et programme (ou catégorie) au lieu d'un écran noir. La carte s'efface quand les commandes, qui
        /// disent la même chose, ou un panneau s'affichent ; elle change de place toutes les 20 s, sans sortir de la zone sûre.
        /// </summary>
        void UpdateRadio()
        {
            if (!opened || item == null || !IsSoundOnly())
            {
                HideRadio();
                return;
            }
            var ch = current.IsReplay ? app.Channel(current.ChannelId) : current.IsLive ? CurrentChannel : null;
            if (current.IsLive && ch != null) app.RequestProgrammes(ch);
            var programme = current.IsReplay ? current.Programme : current.IsLive ? app.NowNext(ch).Now : null;
            RadioLogo.Url = ch?.Logo ?? current.Artwork;
            RadioName.Text = ch?.Name ?? current.Title ?? "";
            var now = programme?.Title ?? (ch != null ? app.CategoryName(ch.CategoryId) : current.Subtitle) ?? "";
            RadioNow.Text = now;
            RadioNow.Visibility = now.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (Radio.Visibility != Visibility.Visible)
            {
                Radio.Visibility = Visibility.Visible;
                radioMovedAt = DateTime.UtcNow;
            }
            var playing = player.PlaybackSession.PlaybackState == MediaPlaybackState.Playing;
            if (playing != radioPlaying)
            {
                radioPlaying = playing;
                if (playing) RadioBars.Begin();
                else RadioBars.Pause();
            }
            ShowRadioCard(overlay == Overlay.Hidden && SidePanel.Visibility != Visibility.Visible && UpNext.Visibility != Visibility.Visible
                          && LoadingPanel.Visibility != Visibility.Visible);
            if ((DateTime.UtcNow - radioMovedAt).TotalSeconds < 20) return;
            radioMovedAt = DateTime.UtcNow;
            ((DoubleAnimation)RadioDrift.Children[0]).To = (Chance.NextDouble() * 2 - 1) * Math.Max(0, (Radio.ActualWidth - RadioCard.ActualWidth) / 2 - 48);
            ((DoubleAnimation)RadioDrift.Children[1]).To = (Chance.NextDouble() * 2 - 1) * Math.Max(0, (Radio.ActualHeight - RadioCard.ActualHeight) / 2 - 27);
            RadioDrift.Begin();
        }

        void ShowRadioCard(bool shown)
        {
            if (shown == radioCardShown) return;
            radioCardShown = shown;
            ((DoubleAnimation)RadioFade.Children[0]).To = shown ? 1 : 0;
            RadioFade.Begin();
        }

        void HideRadio()
        {
            if (Radio.Visibility != Visibility.Visible) return;
            Radio.Visibility = Visibility.Collapsed;
            ShowRadioCard(false);
            radioPlaying = false;
            RadioBars.Stop();
            // La prochaine fois, la carte repart du centre
            RadioDrift.Stop();
        }

        // ───────────────────────────── Infos techniques ─────────────────────────────

        /// <summary>Infos techniques demandées (options, « Infos techniques ») : gardées tant que le lecteur est ouvert.</summary>
        bool techInfo;
        DateTime techInfoAt;
        /// <summary>Débit moyen du fichier donné par FFmpeg (0 : inconnu).</summary>
        long averageBitrate;

        void OnMoreClick(object sender, ItemClickEventArgs e)
        {
            if (!(e.ClickedItem is OptionItem o)) return;
            o.IsCurrent = techInfo = !techInfo;
            techInfoAt = default(DateTime);
            UpdateTechInfo(DateTime.UtcNow);
        }

        /// <summary>Panneau des infos techniques, en haut à gauche, relu chaque seconde.</summary>
        void UpdateTechInfo(DateTime now)
        {
            if (!techInfo || !opened || item == null)
            {
                TechPanel.Visibility = Visibility.Collapsed;
                return;
            }
            if ((now - techInfoAt).TotalMilliseconds < 900) return;
            techInfoAt = now;
            var lines = ReadMediaInfo().Lines();
            TechTitles.Text = string.Join("\n", lines.Select(l => l.Title));
            TechValues.Text = string.Join("\n", lines.Select(l => l.Value));
            TechPanel.Visibility = Visibility.Visible;
        }

        /// <summary>
        /// Ce que le lecteur sait de la vidéo en cours. Avec FFmpeg : ses formats d'origine (le lecteur, lui, ne voit que le son
        /// déjà décodé), lus dans des listes qu'il donne sans attendre sa lecture réseau.
        /// </summary>
        MediaInfo ReadMediaInfo()
        {
            var info = new MediaInfo
            {
                Player = ffmpeg != null ? "FFmpeg" : Device.IsXbox ? "Xbox" : "Windows",
                Container = Extension(currentUrl),
                AverageBitrate = averageBitrate,
            };
            try
            {
                var session = player.PlaybackSession;
                info.Width = (int)session.NaturalVideoWidth;
                info.Height = (int)session.NaturalVideoHeight;
                info.ReceivedBitrate = adaptive?.InboundBitsPerSecond ?? 0;
                var at = session.Position;
                foreach (var r in session.GetBufferedRanges())
                    if (r.Start <= at && r.End > at) info.Buffered = (r.End - at).TotalSeconds;
            }
            catch (Exception) { }
            try
            {
                var tracks = item.VideoTracks;
                if (tracks.Count > 0)
                {
                    var p = tracks[Math.Max(0, tracks.SelectedIndex)].GetEncodingProperties();
                    info.VideoCodec = p.Subtype;
                    if (p.FrameRate != null && p.FrameRate.Denominator > 0) info.FrameRate = p.FrameRate.Numerator / (double)p.FrameRate.Denominator;
                    if (info.AverageBitrate <= 0) info.AverageBitrate = p.Bitrate;
                }
                var streams = ffmpeg?.VideoStreams;
                if (streams != null && streams.Count > 0)
                {
                    var s = streams.FirstOrDefault(v => v.IsActive) ?? streams[0];
                    info.VideoCodec = s.CodecName;
                    if (s.FramesPerSecond > 0) info.FrameRate = s.FramesPerSecond;
                }
            }
            catch (Exception) { }
            try
            {
                var tracks = item.AudioTracks;
                if (tracks.Count > 0)
                {
                    var index = Math.Max(0, tracks.SelectedIndex);
                    var p = tracks[index].GetEncodingProperties();
                    info.AudioCodec = p.Subtype;
                    info.Channels = (int)p.ChannelCount;
                    info.SampleRate = (int)p.SampleRate;
                    var streams = ffmpeg?.AudioStreams;
                    if (streams != null && index < streams.Count)
                    {
                        info.AudioCodec = streams[index].CodecName;
                        info.Channels = streams[index].Channels;
                        info.SampleRate = streams[index].SampleRate;
                    }
                }
            }
            catch (Exception) { }
            return info;
        }

        /// <summary>Extension du fichier d'une adresse (« mkv », « ts », « m3u8 ») ; null si elle n'en a pas.</summary>
        static string Extension(string url)
        {
            var path = (url ?? "").Split('?')[0];
            var dot = path.LastIndexOf('.');
            var ext = dot > path.LastIndexOf('/') ? path.Substring(dot + 1) : "";
            return ext.Length > 0 && ext.Length <= 5 && ext.All(char.IsLetterOrDigit) ? ext : null;
        }

        // ───────────────────────────── Langues et format des pistes ─────────────────────────────

        /// <summary>Codes ISO 639-2 (et anciens codes) ramenés au code à 2 lettres, pour comparer les langues des pistes.</summary>
        static readonly Dictionary<string, string> LongCodes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["fre"] = "fr", ["fra"] = "fr", ["eng"] = "en", ["spa"] = "es", ["ger"] = "de", ["deu"] = "de", ["ita"] = "it",
            ["por"] = "pt", ["dut"] = "nl", ["nld"] = "nl", ["ara"] = "ar", ["tur"] = "tr", ["rus"] = "ru", ["pol"] = "pl",
            ["jpn"] = "ja", ["chi"] = "zh", ["zho"] = "zh", ["kor"] = "ko", ["hin"] = "hi", ["swe"] = "sv", ["dan"] = "da",
            ["nor"] = "no", ["nob"] = "no", ["nno"] = "no", ["nb"] = "no", ["nn"] = "no", ["fin"] = "fi", ["gre"] = "el",
            ["ell"] = "el", ["heb"] = "he", ["iw"] = "he", ["rum"] = "ro", ["ron"] = "ro", ["hun"] = "hu", ["cze"] = "cs",
            ["ces"] = "cs", ["slo"] = "sk", ["slk"] = "sk", ["hrv"] = "hr", ["srp"] = "sr", ["bul"] = "bg", ["ukr"] = "uk",
            ["cat"] = "ca", ["tha"] = "th", ["vie"] = "vi", ["ind"] = "id", ["may"] = "ms", ["msa"] = "ms", ["per"] = "fa",
            ["fas"] = "fa", ["urd"] = "ur", ["ben"] = "bn", ["tam"] = "ta", ["alb"] = "sq", ["sqi"] = "sq", ["slv"] = "sl",
            ["est"] = "et", ["lav"] = "lv", ["lit"] = "lt", ["ice"] = "is", ["isl"] = "is", ["baq"] = "eu", ["eus"] = "eu",
            ["glg"] = "gl", ["kur"] = "ku", ["mac"] = "mk", ["mkd"] = "mk", ["wel"] = "cy", ["cym"] = "cy", ["gle"] = "ga",
            ["bos"] = "bs",
        };

        /// <summary>Langue comparable d'une piste (« fre », « fra », « fr-FR » → « fr ») ; vide si la piste n'en indique pas.</summary>
        static string LangKey(string code)
        {
            var key = (code ?? "").Trim().ToLowerInvariant();
            var cut = key.IndexOfAny(new[] { '-', '_' });
            if (cut >= 0) key = key.Substring(0, cut);
            return LongCodes.TryGetValue(key, out var two) ? two : key;
        }

        /// <summary>Langue mémorisable comme préférence : vide pour « indéterminée », « plusieurs langues », « VO »…</summary>
        static string PreferenceKey(string code)
        {
            var key = LangKey(code);
            return key == "und" || key == "mul" || key == "zxx" || key == "mis" || key == "qaa" ? "" : key;
        }

        /// <summary>Nom de la langue d'une piste dans la langue de l'app (« Français (Canada) ») ; null si elle n'en indique pas.</summary>
        static string LanguageLabel(string code)
        {
            var raw = (code ?? "").Trim();
            if (raw.Length == 0) return null;
            switch (LangKey(raw))
            {
                case "und": case "zxx": case "mis": return null;
                case "qaa": return Tr.T("Version originale", "Original version");
                case "mul": return Tr.T("Plusieurs langues", "Multiple languages");
            }
            return Languages.Name(raw) ?? raw;
        }

        /// <summary>Nom de piste qui apporte quelque chose à côté de la langue (« Audiodescription », « Forcés »).</summary>
        static bool Informative(string label, string language, string code) =>
            !string.IsNullOrEmpty(label)
            && !string.Equals(label, language, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(label, code?.Trim(), StringComparison.OrdinalIgnoreCase)
            && LangKey(label) != LangKey(code);

        /// <summary>Sous-titres en texte, ou en images (PGS des Blu-ray, DVD : pistes des MKV lus par FFmpeg).</summary>
        static bool IsSubtitle(TimedMetadataTrack t) =>
            t.TimedMetadataKind == TimedMetadataKind.Subtitle || t.TimedMetadataKind == TimedMetadataKind.Caption
            || t.TimedMetadataKind == TimedMetadataKind.ImageSubtitle;

        /// <summary>
        /// Format du son de la piste n° <paramref name="index"/> : celui du fichier quand FFmpeg le lit (le lecteur, lui,
        /// ne voit que le son déjà décodé), sinon celui que donne le lecteur.
        /// </summary>
        string AudioFormat(AudioTrack t, int index)
        {
            try
            {
                var streams = ffmpeg?.AudioStreams;
                if (streams != null && index < streams.Count)
                {
                    var s = streams[index];
                    var codec = CodecName(s.CodecName);
                    var channels = ChannelsName(s.Channels > 0 ? (uint)s.Channels : 0);
                    if (codec != null || channels != null) return codec == null ? channels : channels == null ? codec : codec + " " + channels;
                }
            }
            catch (Exception) { }
            return AudioFormat(t);
        }

        /// <summary>Format du son d'une piste : « Dolby Digital 5.1 », « AAC stéréo » ; null si le lecteur ne le donne pas.</summary>
        static string AudioFormat(AudioTrack t)
        {
            try
            {
                var p = t.GetEncodingProperties();
                if (p == null) return null;
                var codec = CodecName(p.Subtype);
                var channels = ChannelsName(p.ChannelCount);
                if (codec == null) return channels;
                return channels == null ? codec : codec + " " + channels;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>Nom courant d'un format de son (« Dolby Digital » pour AC3) ; null s'il n'est pas lisible.</summary>
        static string CodecName(string subtype)
        {
            var s = (subtype ?? "").Trim();
            if (s.Length == 0 || s.StartsWith("{", StringComparison.Ordinal)) return null;
            // Noms de FFmpeg : « pcm_s16le », « pcm_bluray »…
            if (s.StartsWith("pcm_", StringComparison.OrdinalIgnoreCase)) return "PCM";
            switch (s.ToUpperInvariant())
            {
                case "AC3": case "AC-3": return "Dolby Digital";
                case "EAC3": case "E-AC3": case "E-AC-3": case "EC3": return "Dolby Digital Plus";
                case "TRUEHD": case "MLP": return "Dolby TrueHD";
                case "AAC": case "AACADTS": case "AAC-ADTS": case "HEAAC": return "AAC";
                case "MP3": return "MP3";
                case "MPEG": case "MP2": return "MPEG";
                case "DTS": case "DTS-HD": case "DTSHD": return "DTS";
                case "FLAC": return "FLAC";
                case "ALAC": return "ALAC";
                case "OPUS": return "Opus";
                case "VORBIS": return "Vorbis";
                case "PCM": case "LPCM": case "FLOAT": return "PCM";
                default: return s.Length <= 8 ? s.ToUpperInvariant() : null;
            }
        }

        static string ChannelsName(uint count)
        {
            switch (count)
            {
                case 0: return null;
                case 1: return "mono";
                case 2: return Tr.T("stéréo", "stereo");
                case 6: return "5.1";
                case 8: return "7.1";
                default: return count + Tr.T(" canaux", " channels");
            }
        }

        /// <summary>
        /// Langue audio préférée (dernier choix, ou réglage) sélectionnée dès que les pistes sont connues : à l'ouverture
        /// et à leur arrivée. Rien ne change si la piste en cours est déjà dans cette langue (le choix entre deux pistes
        /// de même langue est respecté), ni après un choix de l'utilisateur sur cet élément.
        /// </summary>
        void ApplyAudioPreference()
        {
            var it = item;
            if (it == null || ReferenceEquals(audioPickedFor, it)) return;
            var pref = PreferenceKey(app.Settings.PreferredAudioLanguage);
            if (pref.Length == 0) return;
            try
            {
                var tracks = it.AudioTracks;
                if (tracks.Count < 2) return;
                var selected = tracks.SelectedIndex;
                if (selected >= 0 && selected < tracks.Count && LangKey(tracks[selected].Language) == pref) return;
                for (int i = 0; i < tracks.Count; i++)
                {
                    if (LangKey(tracks[i].Language) != pref) continue;
                    tracks.SelectedIndex = i;
                    return;
                }
            }
            catch (Exception) { }
        }

        /// <summary>
        /// Sous-titres préférés : « off » les désactive ; une langue affiche la première piste dans cette langue (sauf si
        /// une piste de cette langue est déjà affichée) ; vide : choix du flux. Pas après un choix de l'utilisateur.
        /// </summary>
        void ApplySubtitlePreference()
        {
            var it = item;
            if (it == null || ReferenceEquals(subtitlePickedFor, it)) return;
            var pref = (app.Settings.PreferredSubtitleLanguage ?? "").Trim();
            if (pref.Length == 0) return;
            var off = string.Equals(pref, "off", StringComparison.OrdinalIgnoreCase);
            var key = off ? "" : PreferenceKey(pref);
            if (!off && key.Length == 0) return;
            try
            {
                var tracks = it.TimedMetadataTracks;
                var match = -1;
                for (int i = 0; i < tracks.Count; i++)
                {
                    var t = tracks[i];
                    if (!IsSubtitle(t)) continue;
                    var shown = tracks.GetPresentationMode((uint)i) == TimedMetadataTrackPresentationMode.PlatformPresented;
                    if (off)
                    {
                        if (shown) tracks.SetPresentationMode((uint)i, TimedMetadataTrackPresentationMode.Disabled);
                    }
                    else if (LangKey(t.Language) == key)
                    {
                        if (shown) return;
                        if (match < 0) match = i;
                    }
                }
                if (match < 0) return;
                for (int i = 0; i < tracks.Count; i++)
                    if (IsSubtitle(tracks[i]))
                        tracks.SetPresentationMode((uint)i, i == match ? TimedMetadataTrackPresentationMode.PlatformPresented : TimedMetadataTrackPresentationMode.Disabled);
            }
            catch (Exception) { }
        }

        /// <summary>Format d'image enregistré (réglage <c>VideoStretch</c>) → étirement de la vidéo.</summary>
        static Stretch StretchOf(string key)
        {
            switch (key)
            {
                case "uniformToFill": return Stretch.UniformToFill;
                case "fill": return Stretch.Fill;
                default: return Stretch.Uniform;
            }
        }

        static string StretchKey(Stretch s) => s == Stretch.UniformToFill ? "uniformToFill" : s == Stretch.Fill ? "fill" : "uniform";

        /// <summary>
        /// Reprise : si le flux a ignoré la position de départ (lecture partie du début), déplacement à la bonne position
        /// comme avant. Vérifié une fois, dès les premières secondes de lecture.
        /// </summary>
        void CheckStartPosition()
        {
            if (startCheck <= 0) return;
            var start = startCheck;
            startCheck = 0;
            try
            {
                var session = player.PlaybackSession;
                if (session.Position.TotalSeconds < start - 20 && session.CanSeek) session.Position = TimeSpan.FromSeconds(start);
            }
            catch (Exception) { }
        }

        // ───────────────────────────── Minuterie de mise en veille ─────────────────────────────

        /// <summary>Choix « fin du programme » (direct) dans la liste de la minuterie.</summary>
        const int SleepEndOfProgramme = -2;

        /// <summary>Désactivée, 30, 60 ou 90 min ; en direct, fin du programme en cours (si le guide le connaît).</summary>
        List<OptionItem> SleepOptions()
        {
            var active = sleepAt != null;
            var stops = sleepAt is DateTimeOffset at ? Tr.T("Arrêt à ", "Stops at ") + Format.Hour(at) : null;
            var list = new List<OptionItem> { new OptionItem { Title = Tr.T("Désactivée", "Off"), Index = 0, IsCurrent = !active } };
            foreach (var minutes in new[] { 30, 60, 90 })
            {
                var on = active && sleepChoice == minutes;
                list.Add(new OptionItem { Title = minutes + " min", Detail = on ? stops : null, Index = minutes, IsCurrent = on });
            }
            var programme = current != null && current.IsLive ? app.NowNext(CurrentChannel).Now : null;
            var endOn = active && sleepChoice == SleepEndOfProgramme;
            if (programme != null || endOn)
            {
                list.Add(new OptionItem
                {
                    Title = Tr.T("Fin du programme", "End of programme"),
                    Detail = endOn ? stops : Tr.T("Fin à ", "Ends at ") + Format.Hour(programme.Stop)
                                             + (string.IsNullOrWhiteSpace(programme.Title) ? "" : " · " + programme.Title.Trim()),
                    Index = SleepEndOfProgramme,
                    IsCurrent = endOn,
                });
            }
            return list;
        }

        void OnSleepClick(object sender, ItemClickEventArgs e)
        {
            if (!(e.ClickedItem is OptionItem o)) return;
            SetSleep(o.Index);
            foreach (var x in (List<OptionItem>)SleepList.ItemsSource) x.IsCurrent = sleepAt == null ? x.Index == 0 : x.Index == sleepChoice;
        }

        void SetSleep(int choice)
        {
            sleepWarned = false;
            if (choice == SleepEndOfProgramme)
            {
                var programme = current != null && current.IsLive ? app.NowNext(CurrentChannel).Now : null;
                if (programme == null) return;
                sleepAt = programme.Stop;
            }
            else if (choice > 0)
            {
                sleepAt = DateTimeOffset.UtcNow.AddMinutes(choice);
            }
            else
            {
                sleepAt = null;
                sleepChoice = 0;
                ShowFlash(Tr.T("Mise en veille désactivée", "Sleep timer off"));
                return;
            }
            sleepChoice = choice;
            ShowFlash(Tr.T("Arrêt du lecteur à ", "Player stops at ") + Format.Hour(sleepAt.Value));
        }

        /// <summary>Minuterie : message de 4 s 1 min avant l'arrêt, puis fermeture du lecteur. Renvoie true s'il est fermé.</summary>
        bool CheckSleep()
        {
            if (!(sleepAt is DateTimeOffset at)) return false;
            var left = (at - DateTimeOffset.UtcNow).TotalSeconds;
            if (left <= 0)
            {
                sleepAt = null;
                sleepClosed = true;
                Close();
                return true;
            }
            if (left <= 60 && !sleepWarned)
            {
                sleepWarned = true;
                ShowFlash(Tr.T("Arrêt du lecteur dans 1 min", "Player stops in 1 min"), true);
            }
            return false;
        }

        // ───────────────────────────── Manette ─────────────────────────────

        void OnPreviewKeyDown(object sender, KeyRoutedEventArgs e)
        {
            keysSeen++;
            try
            {
                if (HandleKey(e.Key, e.KeyStatus.WasKeyDown, FocusManager.GetFocusedElement() as DependencyObject)) e.Handled = true;
            }
            catch (Exception ex)
            {
                // Une erreur ne coupe jamais la manette : notée au journal (touche, type d'erreur), sans message à l'écran
                e.Handled = true;
                Journal.Write("Lecteur, touche " + e.Key + " : " + ex.GetType().Name + " (0x" + ex.HResult.ToString("X8") + ")");
            }
        }

        /// <summary>
        /// Touche de la manette pendant la lecture : reçue par le lecteur, ou rattrapée par la fenêtre quand le focus n'est
        /// plus chez lui (<see cref="OnWindowKey"/>). <paramref name="focused"/> : élément qui a le focus. true : touche traitée.
        /// </summary>
        bool HandleKey(Windows.System.VirtualKey k, bool repeat, DependencyObject focused)
        {
            lastInteraction = DateTime.UtcNow;
            if (Keys.IsAccept(k))
            {
                var held = IsAcceptRepeat();
                if (!held) NoteAccept("touche " + k + (repeat ? ", annoncée déjà enfoncée" : "") + ", " + Describe(focused));
                repeat = held;
            }
            // Nouvel appui sur Ⓐ : son relâchement ira là où il est appuyé (bouton, liste), sauf si Ⓐ affiche les commandes
            if (Keys.IsAccept(k) && !repeat) focusOnAcceptUp = false;
            if (k == Windows.System.VirtualKey.GamepadB || k == Windows.System.VirtualKey.Escape) return false;
            if (SidePanel.Visibility == Visibility.Visible)
            {
                // Touche maintenue : une seule action, pas une rafale
                if (PanelChannels.Visibility == Visibility.Visible)
                {
                    // Ⓨ : la chaîne choisie en favori, ou retirée, comme dans le Direct
                    if (Keys.IsFavorite(k) && Tv.FocusedItem(PanelChannels) is ChannelItem row)
                    {
                        if (!repeat) TogglePanelFavorite(row);
                        return true;
                    }
                    if (Keys.IsMenu(k))
                    {
                        if (!repeat) OpenPanelCategories();
                        return true;
                    }
                    if (Keys.IsPreviousPage(k) || Keys.IsNextPage(k))
                    {
                        var next = panelCategory + (Keys.IsNextPage(k) ? 1 : -1);
                        if (!repeat && next >= 0 && next < panelCategories.Count) ShowPanelCategory(next);
                        return true;
                    }
                }
                else if (PanelCategories.Visibility == Visibility.Visible && Keys.IsMenu(k))
                {
                    if (!repeat) ShowPanelCategory(panelCategory);
                    return true;
                }
                // Options : LB/RB d'une rubrique à l'autre
                else if (PanelOptions.Visibility == Visibility.Visible && (Keys.IsPreviousPage(k) || Keys.IsNextPage(k)))
                {
                    if (!repeat) MoveOptionSection(Keys.IsNextPage(k) ? 1 : -1);
                    return true;
                }
                return false;
            }
            if (UpNext.Visibility == Visibility.Visible || current == null) return false;
            var live = current.IsLive;
            // Direct : chiffres (numéro de chaîne) et ⧉ (chaîne précédente), même sur un message d'erreur
            if (live && HandleChannelKeys(k, repeat)) return true;
            if (ErrorPanel.Visibility == Visibility.Visible) return false;

            // Raccourcis valables partout
            if (Keys.IsPreviousPage(k))
            {
                if (live) Zap(-1);
                else SeekBy(-30);
                return true;
            }
            if (Keys.IsNextPage(k))
            {
                if (live) Zap(+1);
                else SeekBy(+30);
                return true;
            }
            if (Keys.IsLeftTrigger(k) || Keys.IsRightTrigger(k))
            {
                if (!live) SeekBy(Keys.IsLeftTrigger(k) ? -300 : 300);
                return true;
            }
            if (Keys.IsX(k))
            {
                if (live) OpenChannels();
                else OpenOptions();
                return true;
            }
            if (Keys.IsFavorite(k) || Keys.IsMenu(k))
            {
                OpenOptions();
                return true;
            }
            // Films et séries : ⧉ affiche le bandeau (en direct : chaîne précédente, plus haut)
            if (Keys.IsView(k))
            {
                ShowOverlay(overlay == Overlay.Hidden ? Overlay.Banner : overlay);
                return true;
            }

            if (overlay == Overlay.Full && ReferenceEquals(focused, SeekBar))
            {
                if (Keys.IsLeft(k)) { SeekBy(-SeekStep(repeat)); return true; }
                if (Keys.IsRight(k)) { SeekBy(SeekStep(repeat)); return true; }
                return false;
            }
            // Commandes affichées : la manette circule entre les boutons
            if (overlay == Overlay.Full && Tv.IsInside(focused, Controls)) return false;

            if (live)
            {
                if (Keys.IsUp(k)) { Zap(-1); return true; }
                if (Keys.IsDown(k)) { Zap(+1); return true; }
                if (Keys.IsAccept(k))
                {
                    // Commandes affichées ; le focus y va au relâchement (sinon le bouton « Chaînes » le recevrait)
                    if (!repeat) ShowOverlay(Overlay.Full, false);
                    focusOnAcceptUp = true;
                    acceptDownAt = DateTime.UtcNow;
                    return true;
                }
                if (Keys.IsLeft(k) || Keys.IsRight(k)) { ShowOverlay(Overlay.Full); return true; }
                return false;
            }
            if (Keys.IsLeft(k)) { SeekBy(-SeekStep(repeat)); return true; }
            if (Keys.IsRight(k)) { SeekBy(SeekStep(repeat)); return true; }
            if (Keys.IsAccept(k))
            {
                // Pause (ou reprise) à l'appui, une seule fois si la touche reste enfoncée. Le focus va sur Lecture/Pause
                // au relâchement de Ⓐ seulement : avant, ce bouton pouvait recevoir le relâchement et relancer aussitôt
                // la lecture (le film ne se mettait pas en pause)
                if (!repeat)
                {
                    TogglePause();
                    ShowOverlay(Overlay.Full, false);
                }
                focusOnAcceptUp = true;
                acceptDownAt = DateTime.UtcNow;
                return true;
            }
            if (Keys.IsUp(k) || Keys.IsDown(k)) { ShowOverlay(Overlay.Full); return true; }
            return false;
        }

        /// <summary>
        /// Ⓐ maintenu : vu il y a moins de 0,8 s sans avoir été relâché (la console répète la touche plus vite que cela).
        /// Un relâchement jamais reçu ne bloque donc Ⓐ qu'un instant.
        /// </summary>
        bool IsAcceptRepeat()
        {
            var now = DateTime.UtcNow;
            var held = acceptDown && (now - acceptSeenAt).TotalSeconds < 0.8;
            acceptDown = true;
            acceptSeenAt = now;
            return held;
        }

        /// <summary>Premiers appuis (touche ou clic) de chaque lecture notés au journal : ce que la console envoie vraiment.</summary>
        void NoteAccept(string what)
        {
            if (acceptNotes >= 6) return;
            acceptNotes++;
            Journal.Write("Lecteur, appui : " + what);
        }

        /// <summary>
        /// Clic sur l'image : film, épisode ou replay en pause (ou repris), commandes affichées en direct, comme Ⓐ. Sur une
        /// console qui affiche un curseur, Ⓐ n'arrive que sous cette forme. Boutons et listes gardent leur propre clic.
        /// </summary>
        void OnVideoTapped(object sender, TappedRoutedEventArgs e)
        {
            if (closed || current == null) return;
            if (SidePanel.Visibility == Visibility.Visible || UpNext.Visibility == Visibility.Visible
                || ErrorPanel.Visibility == Visibility.Visible) return;
            for (var p = e.OriginalSource as DependencyObject; p != null && !ReferenceEquals(p, this); p = VisualTreeHelper.GetParent(p))
            {
                if (p is Windows.UI.Xaml.Controls.Primitives.ButtonBase) return;
            }
            e.Handled = true;
            // Le même appui sur Ⓐ, déjà reçu comme touche : une seule action
            if ((DateTime.UtcNow - acceptSeenAt).TotalSeconds < 0.4) return;
            NoteAccept("clic " + e.PointerDeviceType);
            if (!current.IsLive) TogglePause();
            ShowOverlay(Overlay.Full);
        }

        // ───────────────────────────── Focus ─────────────────────────────

        /// <summary>
        /// Touche reçue par la fenêtre (App) alors que le focus n'est pas dans le lecteur (perdu, ou resté ailleurs) :
        /// sans cela, seul Ⓑ (retour du système) répondrait. Elle est traitée juste après, si le lecteur ne l'a pas reçue
        /// entre-temps, puis le focus revient dans le lecteur.
        /// </summary>
        public void OnWindowKey(Windows.System.VirtualKey k, bool repeat)
        {
            if (closed || k == Windows.System.VirtualKey.GamepadB || k == Windows.System.VirtualKey.Escape || FocusInside()) return;
            var seen = keysSeen;
            _ = Dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
            {
                // Touche arrivée jusqu'au lecteur entre-temps (focus revenu) : déjà traitée
                if (closed || keysSeen != seen) return;
                var focused = FocusManager.GetFocusedElement() as DependencyObject;
                NoteFocusLoss("touche " + k, focused);
                try { HandleKey(k, repeat, focused); }
                catch (Exception ex)
                {
                    Journal.Write("Lecteur, touche " + k + " : " + ex.GetType().Name + " (0x" + ex.HResult.ToString("X8") + ")");
                }
                if (!FocusInside()) RestoreFocus();
            });
        }

        /// <summary>
        /// Ⓐ qui a affiché les commandes est sans doute encore enfoncé : son dernier appui (ou sa répétition) date de moins
        /// d'une seconde. Un relâchement jamais reçu (focus parti ailleurs entre-temps) ne bloque donc pas le focus longtemps.
        /// </summary>
        bool AcceptHeld() => focusOnAcceptUp && (DateTime.UtcNow - acceptDownAt).TotalSeconds < 1;

        /// <summary>Le focus est dans le lecteur (lui-même ou l'un de ses éléments encore à l'écran).</summary>
        bool FocusInside()
        {
            var focused = FocusManager.GetFocusedElement() as DependencyObject;
            return focused != null && Tv.IsInside(focused, this);
        }

        /// <summary>
        /// Focus rendu au lecteur, sur l'élément attendu : liste du panneau ouvert, « Réessayer », « Lire maintenant »,
        /// Lecture/Pause si les commandes sont affichées, sinon le lecteur lui-même.
        /// </summary>
        void RestoreFocus()
        {
            if (closed) return;
            try
            {
                if (SidePanel.Visibility == Visibility.Visible)
                {
                    if (PanelChannels.Visibility == Visibility.Visible && panelChannels.Count > 0)
                    {
                        _ = Tv.FocusItemAsync(PanelChannels, panelChannels.FirstOrDefault(c => c.IsPlaying) ?? panelChannels[0]);
                        return;
                    }
                    if (PanelCategories.Visibility == Visibility.Visible && panelCategory < panelCategories.Count)
                    {
                        _ = Tv.FocusItemAsync(PanelCategories, panelCategories[panelCategory].Item);
                        return;
                    }
                    if (PanelOptions.Visibility == Visibility.Visible && AudioList.ItemsSource is List<OptionItem> audio && audio.Count > 0)
                    {
                        _ = Tv.FocusItemAsync(AudioList, audio.FirstOrDefault(o => o.IsCurrent) ?? audio[0]);
                        return;
                    }
                }
                else if (ErrorPanel.Visibility == Visibility.Visible)
                {
                    if (RetryButton.Focus(FocusState.Keyboard)) return;
                }
                else if (UpNext.Visibility == Visibility.Visible)
                {
                    if (UpNextPlay.Focus(FocusState.Keyboard)) return;
                }
                // Ⓐ encore enfoncé, qui vient d'afficher les commandes : le lecteur lui-même ; le focus ira sur Lecture/Pause au
                // relâchement (OnPreviewKeyUp), jamais sur un bouton qui recevrait ce relâchement et relancerait la lecture
                else if (overlay == Overlay.Full && !AcceptHeld())
                {
                    FocusDefaultButton();
                    if (FocusInside()) return;
                }
                Focus(FocusState.Programmatic);
            }
            catch (Exception) { }
        }

        /// <summary>Focus trouvé hors du lecteur : noté une fois par élément lu, avec l'endroit où il était (pour en trouver la cause).</summary>
        void NoteFocusLoss(string when, DependencyObject focused)
        {
            if (focusLossNoted) return;
            focusLossNoted = true;
            Journal.Write("Lecteur : focus hors du lecteur (" + when + ", " + Describe(focused) + ") : rendu au lecteur");
        }

        /// <summary>« Button RetryButton dans ErrorPanel » : type, nom et premier parent nommé d'un élément (rien de personnel).</summary>
        static string Describe(DependencyObject o)
        {
            if (o == null) return "aucun élément";
            try
            {
                var name = (o as FrameworkElement)?.Name;
                var text = o.GetType().Name + (string.IsNullOrEmpty(name) ? "" : " " + name);
                var parent = VisualTreeHelper.GetParent(o);
                if (parent == null) return text + " (retiré de l'écran)";
                for (var p = parent; p != null; p = VisualTreeHelper.GetParent(p))
                {
                    if (p is FrameworkElement fe && !string.IsNullOrEmpty(fe.Name)) return text + " dans " + fe.Name;
                }
                return text;
            }
            catch (Exception)
            {
                return "élément inconnu";
            }
        }

        /// <summary>
        /// Fenêtre de l'app activée ou désactivée pendant la lecture (Guide de la console, télé qui change de mode) :
        /// noté au journal (quelques fois par élément) ; au retour, le focus revient au lecteur s'il l'a perdu.
        /// </summary>
        void OnWindowActivated(object sender, WindowActivatedEventArgs e)
        {
            if (closed) return;
            var active = e.WindowActivationState != CoreWindowActivationState.Deactivated;
            if (windowNotes < 4)
            {
                windowNotes++;
                Journal.Write("Lecteur : fenêtre " + (active ? "réactivée" : "désactivée") + " pendant la lecture");
            }
            if (active) Tv.Later(() =>
            {
                if (closed || FocusInside()) return;
                NoteFocusLoss("retour dans l'app", FocusManager.GetFocusedElement() as DependencyObject);
                RestoreFocus();
            });
        }

        /// <summary>
        /// Relâchement de Ⓐ (ou Entrée, Espace) qui vient d'afficher les commandes : le focus va sur le bouton par défaut,
        /// et ce relâchement n'arrive à aucun bouton.
        /// </summary>
        void OnPreviewKeyUp(object sender, KeyRoutedEventArgs e)
        {
            if (!Keys.IsAccept(e.Key)) return;
            acceptDown = false;
            acceptSeenAt = DateTime.UtcNow;
            if (!focusOnAcceptUp) return;
            focusOnAcceptUp = false;
            e.Handled = true;
            if (closed || overlay != Overlay.Full || SidePanel.Visibility == Visibility.Visible) return;
            var focused = FocusManager.GetFocusedElement() as DependencyObject;
            if (!Tv.IsInside(focused, Controls)) FocusDefaultButton();
        }
    }
}
