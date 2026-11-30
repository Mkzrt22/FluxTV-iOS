using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluxTV.Core;
using FluxTV.Services;
using FluxTV.UI;
using Windows.Media;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Media.Streaming.Adaptive;
using Windows.Networking.Connectivity;
using Windows.Storage.Streams;
using Windows.System.Display;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;

namespace FluxTV.Views
{
    /// <summary>
    /// Lecteur plein écran (lecteur vidéo de la console : HLS, MP4, MKV, Dolby).
    /// Direct : ⬆⬇ ou LB/RB zappent, Ⓧ ouvre la liste des chaînes (où Ⓨ met une chaîne en favori). Films et
    /// séries : ⬅➡ reculent ou avancent, Ⓐ met en pause. Ⓨ : audio, sous-titres et format d'image. Ⓑ : masque, puis ferme.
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
        DateTime lastSeekKey;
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
        /// <summary>Dernière position connue (film, épisode) : reprise après un échec.</summary>
        double lastPosition;
        // Direct : l'historique n'est complété qu'après une dizaine de secondes de lecture
        double liveSeconds;
        bool historyAdded;
        Episode upNextEpisode;
        int upNextLeft;
        /// <summary>Lignes de la liste des chaînes du lecteur (vide quand elle est fermée).</summary>
        List<ChannelItem> panelChannels = new List<ChannelItem>();
        /// <summary>Dernière remise à jour des programmes de la liste des chaînes ouverte.</summary>
        DateTime panelRefreshedAt;
        bool holdOverlay;
        DateTime lastTick;
        double unsentSeconds;

        /// <summary>Temps réellement regardé depuis l'ouverture du lecteur, en secondes (pauses et attentes exclues).</summary>
        public double WatchedSeconds { get; private set; }

        /// <summary>Le lecteur se ferme sur un message d'erreur (pas le moment d'inviter à noter l'app).</summary>
        public bool EndedWithError => ErrorPanel.Visibility == Visibility.Visible;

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
            Video.SetMediaPlayer(player);
            timer.Tick += (s, e) => OnTick();
            upNextTimer.Tick += (s, e) => OnUpNextTick();
            ControlsOut.Completed += (s, e) =>
            {
                if (overlay == Overlay.Hidden) Controls.Visibility = Visibility.Collapsed;
            };
            app.ProgrammesLoaded += OnProgrammes;
            // Retour du réseau pendant qu'une erreur est affichée : nouvel essai (désabonné dans Close)
            try { NetworkInformation.NetworkStatusChanged += OnNetworkStatusChanged; }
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

        // ───────────────────────────── Ouverture ─────────────────────────────

        public void Load(PlayerRequest req)
        {
            if (closed || req?.Item == null) return;
            // Autre contenu demandé pendant une lecture : la position de l'élément en cours est gardée
            SaveProgress();
            if (SidePanel.Visibility == Visibility.Visible) ClosePanel();
            request = req;
            var live = req.Item.IsLive;
            LiveInfo.Visibility = live ? Visibility.Visible : Visibility.Collapsed;
            VodInfo.Visibility = live ? Visibility.Collapsed : Visibility.Visible;
            // Voile du bas : plus haut pour le bloc du direct (logo, programme, horaires, « À suivre »)
            BottomShade.Height = live ? 340 : 300;
            Back10Button.Visibility = live ? Visibility.Collapsed : Visibility.Visible;
            Forward30Button.Visibility = live ? Visibility.Collapsed : Visibility.Visible;
            ChannelsButton.Visibility = live && req.Channels.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            ErrorChannels.Visibility = ChannelsButton.Visibility;
            FavoriteButton.Visibility = live ? Visibility.Visible : Visibility.Collapsed;
            timer.Start();
            Start(req.Item);
            ShowOverlay(Overlay.Banner);
            KeepFocusVisible();
        }

        void Start(PlayItem pi)
        {
            if (closed || pi == null) return;
            var gen = ++generation;
            current = pi;
            opened = false;
            everOpened = false;
            attempting = false;
            endedHandled = false;
            failedShown = false;
            failures = 0;
            authRetried = false;
            upNextSet = false;
            bufferingSince = default(DateTime);
            lastPosition = 0;
            liveSeconds = 0;
            historyAdded = false;
            HideError();
            HideUpNext();
            // Format du direct retenu : oublié si la source ou le réglage « Format du direct » a changé
            if (!object.Equals(workingLiveSource, app.Source) || workingLiveFormat != app.Settings.LiveFormat) workingLiveExt = null;
            currentUrl = pi.Url;
            if (pi.IsLive && workingLiveExt != null && pi.Url != null && !pi.Url.EndsWith("." + workingLiveExt, StringComparison.OrdinalIgnoreCase))
            {
                var alt = AlternateUrl(pi.Url);
                if (alt != null && alt.EndsWith("." + workingLiveExt, StringComparison.OrdinalIgnoreCase)) currentUrl = alt;
            }
            startUrl = currentUrl;
            retryBaseUrl = currentUrl;
            TitleText.Text = pi.Title ?? "";
            SubtitleText.Text = pi.Subtitle ?? "";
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
            item = null;
            mediaSource = null;
            adaptive = null;
            httpClient = null;
            try
            {
                player.Pause();
                player.Source = null;
            }
            catch (Exception) { }
            Free(oldSource);
            Free(oldAdaptive);
            Free(oldHttp);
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
            var playback = new MediaPlaybackItem(source);
            ApplyDisplayProperties(playback, current);
            playback.VideoTracksChanged += (s, e) => Ui(() => { if (ReferenceEquals(s, item)) MatchFrameRate(); });
            item = playback;
            mediaSource = source;
            adaptive = ams;
            httpClient = http;
            player.Source = playback;
            player.Play();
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

        void OnOpened()
        {
            opened = true;
            attempting = false;
            openedAt = DateTime.UtcNow;
            CoverVideo(false);
            if (current.IsLive && !everOpened && !string.Equals(currentUrl, startUrl, StringComparison.Ordinal))
            {
                // L'ouverture a échoué dans le format d'origine et réussi dans l'autre : il servira pour les chaînes suivantes
                workingLiveExt = currentUrl.EndsWith(".ts", StringComparison.OrdinalIgnoreCase) ? "ts" : "m3u8";
                workingLiveSource = app.Source;
                workingLiveFormat = app.Settings.LiveFormat;
            }
            everOpened = true;
            var session = player.PlaybackSession;
            var duration = session.NaturalDuration.TotalSeconds;
            if (!current.IsLive && current.StartAt is double start && start > 0 && (duration <= 0 || start < duration - 15))
            {
                try { session.Position = TimeSpan.FromSeconds(start); }
                catch (Exception) { }
            }
            UpdateState();
            MatchFrameRate();
            UpdateInfo();
        }

        async void MatchFrameRate()
        {
            if (!app.Settings.MatchFrameRate || !Device.IsXbox || item == null) return;
            try
            {
                if (item.VideoTracks.Count == 0) return;
                var props = item.VideoTracks[0].GetEncodingProperties();
                var rate = props?.FrameRate;
                if (rate == null || rate.Numerator == 0 || rate.Denominator == 0) return;
                await DisplayRate.MatchAsync(rate.Numerator / (double)rate.Denominator);
            }
            catch (Exception) { }
        }

        // ───────────────────────────── États ─────────────────────────────

        void UpdateState()
        {
            var state = player.PlaybackSession.PlaybackState;
            var busy = !failedShown && (state == MediaPlaybackState.Opening || state == MediaPlaybackState.Buffering || (!opened && state != MediaPlaybackState.Paused));
            SetLoading(busy);
            PlayPauseGlyph.Text = state == MediaPlaybackState.Paused ? "" : "";
            KeepDisplayOn(state == MediaPlaybackState.Playing || state == MediaPlaybackState.Buffering || state == MediaPlaybackState.Opening);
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
            var live = current.IsLive;
            var wasOpened = opened;
            // Code HTTP : celui de la playlist HLS, sinon celui contenu dans le code d'erreur du lecteur
            var status = httpStatus > 0 ? httpStatus : HttpStatusOf(code);
            // Une lecture qui a bien marché un moment a de nouveau droit à tous ses essais
            if (opened && DateTime.UtcNow - openedAt > TimeSpan.FromSeconds(30)) failures = 0;
            if (!live && opened)
            {
                // Film ou épisode : position gardée, la lecture reprendra là où elle s'est arrêtée
                var at = CurrentPosition();
                SaveProgress();
                if (at > 0) current = current.With(at);
            }
            opened = false;
            attempting = false;
            bufferingSince = default(DateTime);
            Journal.Write("Lecture impossible : " + error + " (0x" + code.ToString("X8") + (status > 0 ? ", HTTP " + status : "") + ")"
                          + (live ? ", direct" : ""));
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
                    // Direct : même format d'abord, puis l'autre (HLS ↔ TS), en alternance
                    if (failures == 1) retryBaseUrl = currentUrl;
                    var alt = AlternateUrl(retryBaseUrl);
                    currentUrl = failures % 2 == 0 && alt != null ? alt : retryBaseUrl;
                }
                // Films et séries : nouveaux essais silencieux, à la position courante
                RetryLater(1200 * failures, true);
                return;
            }
            ShowError(error, code, status);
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
        /// Chien de garde : une ouverture de plus de 15 s, ou un direct bloqué plus de 15 s en mise en mémoire
        /// tampon, compte comme un échec (qui relance les nouveaux essais).
        /// </summary>
        void Watchdog(DateTime now, MediaPlaybackState state)
        {
            if (failedShown || current == null) return;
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
            if (attempting && (now - attemptAt).TotalSeconds > WatchdogSeconds) OnFailed(MediaPlayerError.NetworkError, TimeoutCode, 0);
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
            // Plus d'image ni de son derrière le message, et une ouverture encore en cours n'aboutira pas
            generation++;
            ReleaseSource();
            CoverVideo(true);
            KeepDisplayOn(false);
            SetLoading(false);
            ErrorTitle.Text = current.IsLive ? LiveErrorTitle(CurrentChannel?.Name ?? current.Title) : Tr.T("Impossible de lire cette vidéo", "Can’t play this video");
            ErrorText.Text = Describe(error, code, httpStatus, current.IsLive);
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
                : Tr.T("Impossible de lire «\u00A0" + name + "\u00A0»", "Can’t play “" + name + "”");
        }

        static string Describe(MediaPlayerError error, int code, int httpStatus, bool live)
        {
            if (httpStatus == 401 || httpStatus == 403)
                return Tr.T("Le serveur refuse l’accès (code " + httpStatus + ")\u00A0: abonnement expiré, ou trop d’écrans connectés en même temps.",
                    "The server denied access (code " + httpStatus + "): subscription expired, or too many screens connected at once.");
            if (httpStatus == 404) return Tr.T("Ce flux est introuvable sur le serveur (code 404).", "This stream wasn’t found on the server (code 404).");
            if (httpStatus >= 500)
                return Tr.T("Le serveur du fournisseur ne répond pas correctement (code " + httpStatus + "). Réessaie dans un instant.",
                    "The provider’s server isn’t responding properly (code " + httpStatus + "). Try again in a moment.");
            switch (error)
            {
                case MediaPlayerError.NetworkError:
                    return Tr.T("La connexion au flux a échoué. Vérifie la connexion de la console, ou réessaie dans un instant.",
                        "Couldn’t connect to the stream. Check the console’s connection, or try again in a moment.");
                case MediaPlayerError.DecodingError:
                    return Tr.T("Le format de cette vidéo n’est pas pris en charge par le lecteur de la Xbox.", "This video format isn’t supported by the Xbox player.");
                case MediaPlayerError.SourceNotSupported:
                    return live
                        ? Tr.T("Ce flux n’est pas lisible par le lecteur de la Xbox. Dans les réglages, essaie l’autre «\u00A0Format du direct\u00A0».",
                            "The Xbox player can’t play this stream. In Settings, try the other “Live format”.")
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
            // Films et séries : la position de l'échec est déjà dans current (StartAt)
            Start(current);
            if (SidePanel.Visibility != Visibility.Visible) Focus(FocusState.Programmatic);
        }

        void OnClose(object sender, RoutedEventArgs e) => Close();

        void OnEnded()
        {
            if (endedHandled) return;
            if (current.IsLive)
            {
                // Flux coupé : reconnexion
                OnFailed(MediaPlayerError.NetworkError, 0, 0);
                return;
            }
            endedHandled = true;
            SaveProgress(true);
            var next = NextEpisode();
            // Épisode fini : le suivant est proposé dans « Continuer à regarder » (même si on s'arrête là)
            if (next != null && !upNextSet && EpisodeRef(next) is ContentRef up)
            {
                upNextSet = true;
                app.Library.SetUpNext(up);
            }
            if (next != null && app.Settings.AutoplayNext) StartUpNext(next);
            else Close();
        }

        // ───────────────────────────── Fermeture ─────────────────────────────

        /// <summary>Position enregistrée (reprise), ou contenu marqué vu à la fin.</summary>
        public void SaveProgress(bool finished = false)
        {
            if (current == null || current.IsLive || !opened || closed) return;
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
            app.ProgrammesLoaded -= OnProgrammes;
            try { NetworkInformation.NetworkStatusChanged -= OnNetworkStatusChanged; }
            catch (Exception) { }
            KeepDisplayOn(false);
            ReleaseSource();
            Video.SetMediaPlayer(null);
            player.Dispose();
            _ = DisplayRate.RestoreAsync();
            Closed?.Invoke();
        }

        /// <summary>Ⓑ : panneau, puis commandes, puis lecteur.</summary>
        public void HandleBack()
        {
            if (UpNext.Visibility == Visibility.Visible)
            {
                HideUpNext();
                Close();
            }
            else if (SidePanel.Visibility == Visibility.Visible) ClosePanel();
            else if (ErrorPanel.Visibility == Visibility.Visible) Close();
            else if (overlay != Overlay.Hidden) HideOverlay();
            else Close();
        }

        /// <summary>Essais automatiques : commandes, liste des chaînes ou options affichées et gardées à l'écran.</summary>
        public void ShowForTest(string what)
        {
            holdOverlay = true;
            if (what == "channels") OpenChannels();
            else if (what == "options") OpenOptions();
            else ShowOverlay(Overlay.Full);
        }

        /// <summary>Retour de veille : le direct reprend en temps réel.</summary>
        public void OnResuming()
        {
            if (closed || current == null || !current.IsLive) return;
            Start(current);
        }

        // ───────────────────────────── Commandes ─────────────────────────────

        void ShowOverlay(Overlay o)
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
            if (o == Overlay.Full)
            {
                var focused = FocusManager.GetFocusedElement() as DependencyObject;
                if (!Tv.IsInside(focused, Controls))
                {
                    if (current.IsLive && ChannelsButton.Visibility == Visibility.Visible) ChannelsButton.Focus(FocusState.Keyboard);
                    else PlayPauseButton.Focus(FocusState.Keyboard);
                }
            }
        }

        void HideOverlay()
        {
            if (overlay == Overlay.Hidden) return;
            overlay = Overlay.Hidden;
            ControlsOut.Begin();
            Focus(FocusState.Programmatic);
        }

        void OnTick()
        {
            if (closed || current == null) return;
            var now = DateTime.UtcNow;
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
                if ((now - lastSave).TotalSeconds > 15) SaveProgress();
            }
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
            LiveNow.Text = now?.Title ?? Tr.T("Programme non communiqué", "No programme info");
            // Sans guide : le message reste discret (gris), un vrai titre de programme est en blanc
            LiveNow.Foreground = now != null ? Palette.Text : Palette.TextDim;
            LiveProgress.Visibility = now != null ? Visibility.Visible : Visibility.Collapsed;
            LiveProgress.Value = now?.Progress(DateTimeOffset.UtcNow) ?? 0;
            LiveTimes.Text = now != null ? Format.Hour(now.Start) + " – " + Format.Hour(now.Stop) : "";
            LiveNext.Text = next != null ? Tr.T("À suivre · ", "Up next · ") + Format.Hour(next.Start) + "  " + next.Title : "";
            var fav = app.Library.IsFavorite(current.Ref.Id);
            FavoriteGlyph.Text = fav ? "" : "";
            FavoriteGlyph.Foreground = fav ? Palette.Gold : Palette.Text;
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
            var session = player.PlaybackSession;
            var position = session.Position.TotalSeconds;
            var duration = session.NaturalDuration.TotalSeconds;
            PositionText.Text = Format.Clock(Math.Max(0, position));
            if (duration > 0 && !double.IsInfinity(duration))
            {
                var left = Math.Max(0, duration - position);
                RemainText.Text = "−" + Format.Clock(left) + Tr.T(" · fin à ", " · ends at ") + Format.Hour(DateTimeOffset.Now.AddSeconds(left));
                var width = SeekTrack.ActualWidth;
                var fill = Math.Max(0, Math.Min(1, position / duration)) * width;
                SeekFill.Width = fill;
                SeekKnob.Margin = new Thickness(Math.Max(0, fill - 8), 0, 0, 0);
            }
            else
            {
                RemainText.Text = "";
                SeekFill.Width = 0;
            }
        }

        void OnSeekFocus(object sender, RoutedEventArgs e)
        {
            var focused = ReferenceEquals(FocusManager.GetFocusedElement(), SeekBar);
            SeekKnob.Opacity = focused ? 1 : 0;
            SeekTrack.Height = focused ? 7 : 5;
            SeekFill.Height = focused ? 7 : 5;
        }

        void ShowFlash(string text)
        {
            FlashText.Text = text;
            FlashAnim.Stop();
            FlashAnim.Begin();
        }

        void TogglePause()
        {
            var state = player.PlaybackSession.PlaybackState;
            if (state == MediaPlaybackState.Paused)
            {
                player.Play();
            }
            else if (player.PlaybackSession.CanPause)
            {
                player.Pause();
                SaveProgress();
            }
        }

        void Seek(double delta)
        {
            var session = player.PlaybackSession;
            if (current.IsLive || !opened || !session.CanSeek) return;
            var duration = session.NaturalDuration.TotalSeconds;
            var target = Math.Max(0, session.Position.TotalSeconds + delta);
            if (duration > 0) target = Math.Min(target, Math.Max(0, duration - 2));
            session.Position = TimeSpan.FromSeconds(target);
            var amount = Math.Abs(delta) >= 60 ? (int)(Math.Abs(delta) / 60) + " min" : (int)Math.Abs(delta) + " s";
            ShowFlash((delta < 0 ? "−" : "+") + amount);
            ShowOverlay(Overlay.Banner);
            UpdateVodInfo();
        }

        /// <summary>Pas d'avance : 10 s, puis 30 s et 60 s si la touche reste enfoncée.</summary>
        double SeekStep(KeyRoutedEventArgs e)
        {
            var now = DateTime.UtcNow;
            seekRepeat = e.KeyStatus.WasKeyDown || (now - lastSeekKey).TotalMilliseconds < 450 ? seekRepeat + 1 : 0;
            lastSeekKey = now;
            return seekRepeat > 14 ? 60 : seekRepeat > 5 ? 30 : 10;
        }

        void OnPlayPause(object sender, RoutedEventArgs e)
        {
            TogglePause();
            lastInteraction = DateTime.UtcNow;
        }

        void OnBack10(object sender, RoutedEventArgs e) => Seek(-10);

        void OnForward30(object sender, RoutedEventArgs e) => Seek(30);

        void OnFavorite(object sender, RoutedEventArgs e)
        {
            var ch = CurrentChannel;
            if (ch == null) return;
            app.ToggleFavorite(ch.Ref(app.CategoryName(ch.CategoryId)));
            UpdateLiveInfo();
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

        void ZapTo(int index)
        {
            if (index < 0 || index >= request.Channels.Count) return;
            var ch = request.Channels[index];
            var pi = app.ItemFor(ch);
            if (pi == null) return;
            request.ChannelIndex = index;
            // Historique : seulement après une dizaine de secondes de lecture (OnTick)
            Start(pi);
            // Zap pendant que la liste des chaînes est ouverte (touches multimédia) : la chaîne en cours y reste signalée
            MarkPlayingChannel();
            ShowOverlay(Overlay.Banner);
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
            return s == null || e == null ? null : e.Ref(s.SeriesId, s.Name, request.Cover ?? s.Cover);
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
                StartAt = resume,
            });
            ShowOverlay(Overlay.Banner);
        }

        void OnNextEpisode(object sender, RoutedEventArgs e)
        {
            if (NextEpisode() is Episode next) PlayEpisode(next);
        }

        void StartUpNext(Episode e)
        {
            upNextEpisode = e;
            upNextLeft = 8;
            UpNextTitle.Text = e.Label + " · " + e.Title;
            UpNextCountdown.Text = Tr.T("Dans ", "In ") + upNextLeft + " s";
            UpNext.Visibility = Visibility.Visible;
            HideOverlay();
            UpNextPlay.Focus(FocusState.Keyboard);
            upNextTimer.Start();
        }

        void HideUpNext()
        {
            upNextTimer.Stop();
            if (UpNext.Visibility != Visibility.Visible) return;
            UpNext.Visibility = Visibility.Collapsed;
            KeepFocusVisible();
        }

        void OnUpNextTick()
        {
            upNextLeft--;
            if (upNextLeft > 0)
            {
                UpNextCountdown.Text = Tr.T("Dans ", "In ") + upNextLeft + " s";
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
            HideUpNext();
            Close();
        }

        // ───────────────────────────── Panneaux ─────────────────────────────

        void OnChannels(object sender, RoutedEventArgs e) => OpenChannels();

        void OnTracks(object sender, RoutedEventArgs e) => OpenOptions();

        void OpenChannels()
        {
            if (request == null || !current.IsLive || request.Channels.Count < 2) return;
            HideOverlay();
            HideError();
            PanelTitle.Text = Tr.T("Chaînes", "Channels");
            PanelAcceptHint.Text = Tr.T("Regarder", "Watch");
            PanelFavoriteHint.Visibility = Visibility.Visible;
            panelChannels = request.Channels.Select(ch =>
            {
                var c = new ChannelItem(ch)
                {
                    IsFavorite = app.Library.IsFavorite(ch.Id),
                    IsPlaying = IsCurrentChannel(ch),
                };
                ApplyProgramme(c);
                return c;
            }).ToList();
            panelRefreshedAt = DateTime.UtcNow;
            PanelChannels.ItemsSource = panelChannels;
            PanelChannels.Visibility = Visibility.Visible;
            PanelOptions.Visibility = Visibility.Collapsed;
            SidePanel.Visibility = Visibility.Visible;
            var target = request.ChannelIndex >= 0 && request.ChannelIndex < panelChannels.Count
                ? panelChannels[request.ChannelIndex]
                : panelChannels.FirstOrDefault(c => c.IsPlaying) ?? panelChannels.FirstOrDefault();
            _ = Tv.FocusItemAsync(PanelChannels, target);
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
            if (args.InRecycleQueue || !(args.Item is ChannelItem c)) return;
            // Guide demandé à l'affichage de la ligne ; la ligne se met à jour à son arrivée (OnProgrammes)
            app.RequestProgrammes(c.Channel);
            ApplyProgramme(c);
        }

        void OnPanelChannel(object sender, ItemClickEventArgs e)
        {
            if (!(e.ClickedItem is ChannelItem c)) return;
            var index = request.Channels.IndexOf(c.Channel);
            ClosePanel();
            // La chaîne en cours (signalée dans la liste) n'est pas relancée, sauf pour un nouvel essai après une erreur
            if (index >= 0 && index != request.ChannelIndex && !c.IsPlaying) ZapTo(index);
            else if (failedShown) Start(current);
        }

        /// <summary>Ⓨ (ou ☰) sur une ligne de la liste des chaînes : favori ajouté ou retiré, comme dans le Direct.</summary>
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
            PanelTitle.Text = Tr.T("Audio, sous-titres, image", "Audio, subtitles, picture");
            PanelAcceptHint.Text = Tr.T("Choisir", "Select");
            PanelFavoriteHint.Visibility = Visibility.Collapsed;
            AudioList.ItemsSource = AudioOptions();
            SubtitleList.ItemsSource = SubtitleOptions();
            ImageList.ItemsSource = ImageOptions();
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
            if (failedShown)
            {
                // Le message d'erreur, masqué par le panneau (« Autre chaîne »), revient avec le focus sur Réessayer
                HideOverlay();
                ErrorPanel.Visibility = Visibility.Visible;
                RetryButton.Focus(FocusState.Keyboard);
            }
            else Focus(FocusState.Programmatic);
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
                    var language = LanguageName(t.Language);
                    var title = !string.IsNullOrWhiteSpace(t.Label) ? t.Label : language ?? Tr.T("Piste ", "Track ") + (i + 1);
                    list.Add(new OptionItem
                    {
                        Title = title,
                        Detail = language != null && language != title ? language : null,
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
                    if (t.TimedMetadataKind != TimedMetadataKind.Subtitle && t.TimedMetadataKind != TimedMetadataKind.Caption) continue;
                    var shown = tracks.GetPresentationMode((uint)i) == TimedMetadataTrackPresentationMode.PlatformPresented;
                    anyShown |= shown;
                    var language = LanguageName(t.Language);
                    var title = !string.IsNullOrWhiteSpace(t.Label) ? t.Label : language ?? Tr.T("Sous-titres ", "Subtitles ") + (list.Count + 1);
                    list.Add(new OptionItem
                    {
                        Title = title,
                        Detail = language != null && language != title ? language : null,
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
            try { item.AudioTracks.SelectedIndex = o.Index; }
            catch (Exception) { }
            foreach (var x in (List<OptionItem>)AudioList.ItemsSource) x.IsCurrent = x == o;
        }

        void OnSubtitleClick(object sender, ItemClickEventArgs e)
        {
            if (!(e.ClickedItem is OptionItem o) || item == null) return;
            var tracks = item.TimedMetadataTracks;
            try
            {
                for (int i = 0; i < tracks.Count; i++)
                    tracks.SetPresentationMode((uint)i, i == o.Index ? TimedMetadataTrackPresentationMode.PlatformPresented : TimedMetadataTrackPresentationMode.Disabled);
            }
            catch (Exception) { }
            foreach (var x in (List<OptionItem>)SubtitleList.ItemsSource) x.IsCurrent = x == o;
        }

        void OnImageClick(object sender, ItemClickEventArgs e)
        {
            if (!(e.ClickedItem is OptionItem o)) return;
            Video.Stretch = (Stretch)o.Index;
            foreach (var x in (List<OptionItem>)ImageList.ItemsSource) x.IsCurrent = x == o;
        }

        // Langues des pistes (codes ISO 639-1 et 639-2) : nom français et nom anglais. Les tableaux sont déclarés
        // avant le dictionnaire, qui les reprend (ordre d'initialisation des champs statiques)
        static readonly string[] Fr = { "Français", "French" }, En = { "Anglais", "English" }, De = { "Allemand", "German" },
            Es = { "Espagnol", "Spanish" }, It = { "Italien", "Italian" }, Pt = { "Portugais", "Portuguese" }, Ar = { "Arabe", "Arabic" },
            Tu = { "Turc", "Turkish" }, Nl = { "Néerlandais", "Dutch" }, Pl = { "Polonais", "Polish" }, Ru = { "Russe", "Russian" },
            Ja = { "Japonais", "Japanese" }, Zh = { "Chinois", "Chinese" }, Ko = { "Coréen", "Korean" };

        static readonly Dictionary<string, string[]> Languages = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["fr"] = Fr, ["fre"] = Fr, ["fra"] = Fr,
            ["en"] = En, ["eng"] = En,
            ["de"] = De, ["ger"] = De, ["deu"] = De,
            ["es"] = Es, ["spa"] = Es,
            ["it"] = It, ["ita"] = It,
            ["pt"] = Pt, ["por"] = Pt,
            ["ar"] = Ar, ["ara"] = Ar,
            ["tr"] = Tu, ["tur"] = Tu,
            ["nl"] = Nl, ["dut"] = Nl, ["nld"] = Nl,
            ["pl"] = Pl, ["pol"] = Pl,
            ["ru"] = Ru, ["rus"] = Ru,
            ["ja"] = Ja, ["jpn"] = Ja,
            ["zh"] = Zh, ["chi"] = Zh, ["zho"] = Zh,
            ["ko"] = Ko, ["kor"] = Ko,
            ["qaa"] = new[] { "Version originale", "Original version" }, ["mul"] = new[] { "Plusieurs langues", "Multiple languages" }, ["und"] = null,
        };

        static string LanguageName(string code)
        {
            if (string.IsNullOrWhiteSpace(code)) return null;
            var key = code.Trim();
            var dash = key.IndexOf('-');
            if (dash > 0) key = key.Substring(0, dash);
            if (!Languages.TryGetValue(key, out var name)) return code.Trim();
            return name == null ? null : Tr.T(name[0], name[1]);
        }

        // ───────────────────────────── Manette ─────────────────────────────

        void OnPreviewKeyDown(object sender, KeyRoutedEventArgs e)
        {
            var k = e.Key;
            lastInteraction = DateTime.UtcNow;
            if (k == Windows.System.VirtualKey.GamepadB || k == Windows.System.VirtualKey.Escape) return;
            if (SidePanel.Visibility == Visibility.Visible)
            {
                // Liste des chaînes : Ⓨ (ou ☰) met la chaîne choisie en favori ou l'en retire, comme dans le Direct
                if (PanelChannels.Visibility == Visibility.Visible && (Keys.IsFavorite(k) || Keys.IsMenu(k))
                    && Tv.FocusedItem(PanelChannels) is ChannelItem row)
                {
                    e.Handled = true;
                    // Touche maintenue : une seule action, pas une rafale
                    if (!e.KeyStatus.WasKeyDown) TogglePanelFavorite(row);
                }
                return;
            }
            if (ErrorPanel.Visibility == Visibility.Visible || UpNext.Visibility == Visibility.Visible || current == null)
                return;
            var live = current.IsLive;

            // Raccourcis valables partout
            if (Keys.IsPreviousPage(k))
            {
                if (live) Zap(-1);
                else Seek(-30);
                e.Handled = true;
                return;
            }
            if (Keys.IsNextPage(k))
            {
                if (live) Zap(+1);
                else Seek(+30);
                e.Handled = true;
                return;
            }
            if (Keys.IsLeftTrigger(k) || Keys.IsRightTrigger(k))
            {
                if (!live) Seek(Keys.IsLeftTrigger(k) ? -300 : 300);
                e.Handled = true;
                return;
            }
            if (Keys.IsX(k))
            {
                if (live) OpenChannels();
                else OpenOptions();
                e.Handled = true;
                return;
            }
            if (Keys.IsFavorite(k) || Keys.IsMenu(k))
            {
                OpenOptions();
                e.Handled = true;
                return;
            }
            if (Keys.IsView(k))
            {
                ShowOverlay(overlay == Overlay.Hidden ? Overlay.Banner : overlay);
                e.Handled = true;
                return;
            }

            var focused = FocusManager.GetFocusedElement() as DependencyObject;
            if (overlay == Overlay.Full && ReferenceEquals(focused, SeekBar))
            {
                if (Keys.IsLeft(k)) { Seek(-SeekStep(e)); e.Handled = true; }
                else if (Keys.IsRight(k)) { Seek(SeekStep(e)); e.Handled = true; }
                return;
            }
            // Commandes affichées : la manette circule entre les boutons
            if (overlay == Overlay.Full && Tv.IsInside(focused, Controls)) return;

            if (live)
            {
                if (Keys.IsUp(k)) { Zap(-1); e.Handled = true; }
                else if (Keys.IsDown(k)) { Zap(+1); e.Handled = true; }
                else if (Keys.IsLeft(k) || Keys.IsRight(k) || Keys.IsAccept(k)) { ShowOverlay(Overlay.Full); e.Handled = true; }
            }
            else
            {
                if (Keys.IsLeft(k)) { Seek(-SeekStep(e)); e.Handled = true; }
                else if (Keys.IsRight(k)) { Seek(SeekStep(e)); e.Handled = true; }
                else if (Keys.IsAccept(k))
                {
                    TogglePause();
                    ShowOverlay(Overlay.Full);
                    e.Handled = true;
                }
                else if (Keys.IsUp(k) || Keys.IsDown(k)) { ShowOverlay(Overlay.Full); e.Handled = true; }
            }
        }
    }
}
