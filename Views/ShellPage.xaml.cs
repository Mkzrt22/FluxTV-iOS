using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FluxTV.Core;
using FluxTV.Services;
using FluxTV.UI;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Automation.Peers;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;

namespace FluxTV.Views
{
    /// <summary>Paramètre d'ouverture d'une fiche de film.</summary>
    public sealed class MovieArgs
    {
        public Movie Movie;
        public string Group;
    }

    /// <summary>Paramètre d'ouverture d'une fiche de série.</summary>
    public sealed class SeriesArgs
    {
        public Series Series;
        public string Group;
    }

    /// <summary>
    /// Coque de l'app : menu latéral, pages, lecteur par-dessus, messages. Ⓑ revient en arrière, puis au menu,
    /// puis quitte l'app après confirmation.
    /// </summary>
    public sealed partial class ShellPage : Page
    {
        public static ShellPage Current { get; private set; }

        readonly AppState app = AppState.Current;
        readonly DispatcherTimer toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.6) };
        /// <summary>Rappels et écran d'ambiance.</summary>
        readonly DispatcherTimer quietTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        readonly Ambience ambience = new Ambience();
        /// <summary>Rappel affiché (null : aucun), et moment où il s'efface tout seul.</summary>
        Reminder reminder;
        DateTime reminderUntil;
        /// <summary>Le bandeau ne répond qu'à partir de cette heure : un appui parti juste avant lui garde son effet habituel.</summary>
        DateTime reminderReadyAt;
        /// <summary>Dernier ⧉ pris par le bandeau : la fenêtre reçoit le même appui, il ne va pas aussi au lecteur.</summary>
        DateTime reminderKeyAt;
        /// <summary>Notification de Windows touchée : chaîne à ouvrir à la fin de l'intro.</summary>
        string channelToOpen;
        string currentKey = "home";
        bool setupMode;
        /// <summary>Ajout d'une source depuis l'app : page où revenir si on annule (null sinon).</summary>
        string addingFrom;
        bool railOpen;
        Control lastContentFocus;
        DateTime railQuietUntil;
        PlayerView player;
        (object Element, object Item) focusBeforePlayer;
        IntroView intro;
        bool introBlocking;
        bool rateOpen;
        object focusBeforeRate;
        /// <summary>Ⓑ sur l'accueil : un second appui avant cette heure quitte l'app.</summary>
        DateTime exitUntil;
        /// <summary>Invitation à noter : ses boutons ne répondent qu'à partir de cette heure (pas de choix par accident).</summary>
        DateTime rateReadyAt;
        /// <summary>Dépôt en place quand l'écran de la source s'est ouvert : seul un autre dépôt est une nouvelle source.</summary>
        Repository setupRepo;
        /// <summary>« Au lancement : dernière chaîne » : à démarrer à la fin de l'intro.</summary>
        bool startChannelPending;
        /// <summary>Changements de page : une lecture prévue au lancement n'a pas lieu si l'utilisateur est déjà parti ailleurs.</summary>
        int navigations;

        /// <summary>Pages principales qu'une relance après une fermeture par le système peut rouvrir.</summary>
        static readonly string[] MainPages = { "home", "live", "guide", "movies", "series", "search", "settings" };
        const string LastPageKey = "lastPage";

        public ShellPage()
        {
            InitializeComponent();
            Current = this;
            toastTimer.Tick += (s, e) =>
            {
                toastTimer.Stop();
                ToastHide.Begin();
            };
            quietTimer.Tick += (s, e) =>
            {
                CheckReminders();
                CheckAmbience();
            };
            quietTimer.Start();
            app.ToastRequested += ShowToast;
            app.PlayRequested += OpenPlayer;
            app.SourceChanged += OnSourceChanged;
            app.ListsUpdatedInBackground += OnListsUpdatedInBackground;
            FocusManager.GotFocus += OnGlobalGotFocus;
            FocusManager.GettingFocus += OnGlobalGettingFocus;
            SystemNavigationManager.GetForCurrentView().BackRequested += OnBackRequested;
            Support.Changed += UpdateBadge;
            // Barre de la page en cours : cachée sous la pastille blanche du focus, remise quand il part
            foreach (var (button, _) in NavItems)
            {
                button.GotFocus += (s, e) => UpdateRail();
                button.LostFocus += (s, e) => UpdateRail();
            }
            UpdateRail();
            UpdateBadge();
        }

        /// <summary>Badge Soutien au coin du logo, pour qui a pris le Pack Soutien.</summary>
        void UpdateBadge() => SupporterBadge.Visibility = Support.Owned ? Visibility.Visible : Visibility.Collapsed;

        /// <summary>
        /// Animation de lancement pendant que les chaînes se chargent, puis accueil si une source est connue,
        /// sinon choix de la source. <paramref name="restored"/> : relance après une fermeture par le système
        /// (manque de mémoire) : intro courte et retour sur la dernière page ouverte.
        /// </summary>
        public void Start(bool restored = false)
        {
            var ready = app.Start();
            // Animation complète la première fois, version courte ensuite
            var full = !app.Settings.IntroSeen && !restored;
            app.Settings.IntroSeen = true;
            PlayIntro(false, full);
            if (!ready)
            {
                ShowSetup();
                return;
            }
            ShowApp(restored ? LastPage() : "home");
            // « Au lancement : dernière chaîne » : elle démarre à la fin de l'intro, si elle existe encore
            startChannelPending = app.Settings.StartOnLastChannel && !string.IsNullOrEmpty(app.Library.Data.LastLiveId);
        }

        /// <summary>Dernière page principale ouverte avant la mise en veille (l'accueil si elle est inconnue).</summary>
        static string LastPage()
        {
            try
            {
                var key = Windows.Storage.ApplicationData.Current.LocalSettings.Values[LastPageKey] as string;
                return Array.IndexOf(MainPages, key) >= 0 ? key : "home";
            }
            catch (Exception) { return "home"; }
        }

        /// <summary>
        /// « Au lancement : dernière chaîne » : à la fin de l'intro, la dernière chaîne regardée démarre si elle est
        /// dans le direct chargé (attendu 5 s au plus) ; Ⓑ dans le lecteur ramène à la page d'où l'app est partie.
        /// Rien si l'utilisateur a déjà changé de page ou lancé autre chose entre-temps.
        /// </summary>
        async void PlayLastChannelSoon()
        {
            var id = app.Library.Data.LastLiveId;
            var repo = app.Repo;
            var moves = navigations;
            if (string.IsNullOrEmpty(id) || repo == null || app.TestMode || setupMode) return;
            var until = DateTime.UtcNow.AddSeconds(5);
            while (app.LiveLoading && DateTime.UtcNow < until) await Task.Delay(150);
            if (Current != this || !ReferenceEquals(repo, app.Repo) || setupMode || player != null || rateOpen || moves != navigations) return;
            var ch = app.Channel(id);
            if (ch == null || app.IsHidden(ch)) return;
            app.Play(ch, app.ZapList(ch));
        }

        /// <summary>Interface refaite (changement de langue) : l'app tourne déjà, pas d'animation de lancement.</summary>
        public void Resume(string key, object parameter = null)
        {
            if (app.Source == null) ShowSetup();
            else ShowApp(key, parameter);
        }

        /// <summary>Coque remplacée par une nouvelle : elle ne réagit plus à la manette ni au focus.</summary>
        public void Detach()
        {
            toastTimer.Stop();
            quietTimer.Stop();
            app.ToastRequested -= ShowToast;
            app.PlayRequested -= OpenPlayer;
            app.SourceChanged -= OnSourceChanged;
            app.ListsUpdatedInBackground -= OnListsUpdatedInBackground;
            FocusManager.GotFocus -= OnGlobalGotFocus;
            FocusManager.GettingFocus -= OnGlobalGettingFocus;
            SystemNavigationManager.GetForCurrentView().BackRequested -= OnBackRequested;
            Support.Changed -= UpdateBadge;
        }

        // ───────────────────────────── Intro ─────────────────────────────

        void PlayIntro(bool hold, bool full = true)
        {
            // L'app reste affichée derrière le fond opaque de l'intro : elle est déjà dessinée (images
            // comprises) quand elle apparaît, sans à-coup
            introBlocking = true;
            intro = new IntroView();
            intro.Revealing += OnIntroRevealing;
            intro.Finished += OnIntroFinished;
            IntroHost.Children.Add(intro);
            intro.Play(IntroReady, IntroStatus, hold, full);
        }

        /// <summary>Chaînes chargées et page prête à recevoir le focus (l'intro attend 6 s au plus).</summary>
        bool IntroReady()
        {
            if (app.Source == null) return true;
            if (app.LiveLoading) return false;
            return !(ContentFrame.Content is TvPage page) || page.CanTakeFocus;
        }

        string IntroStatus()
        {
            if (app.Source == null) return Tr.T("Bienvenue", "Welcome");
            if (app.LiveLoading) return Tr.T("Chargement des chaînes…", "Loading channels…");
            return Tr.T("Prêt", "Ready");
        }

        /// <summary>La plongée commence : l'app sort de l'éclair et reçoit le focus.</summary>
        void OnIntroRevealing()
        {
            introBlocking = false;
            if (intro != null) intro.IsHitTestVisible = false;
            RevealMain.Begin();
            FocusContentSoon();
        }

        void OnIntroFinished()
        {
            var v = intro;
            intro = null;
            if (v == null) return;
            v.Revealing -= OnIntroRevealing;
            v.Finished -= OnIntroFinished;
            // Focus encore sur l'intro (page pas prête à temps) : il va sur la page, et si le système le
            // replace sur le menu en retirant l'intro, le menu reste fermé
            var focused = FocusManager.GetFocusedElement() as DependencyObject;
            if (focused == null || Tv.IsInside(focused, v))
            {
                railQuietUntil = DateTime.UtcNow.AddMilliseconds(1500);
                (ContentFrame.Content as TvPage)?.FocusDefault();
            }
            v.Release();
            IntroHost.Children.Remove(v);
            if (channelToOpen != null) OpenChannel(channelToOpen);
            else if (startChannelPending) PlayLastChannelSoon();
            startChannelPending = false;
            channelToOpen = null;
        }

        public bool IsPlaying => player != null;

        /// <summary>Écran en cours, pour le journal (nom de la page seulement, rien de personnel).</summary>
        public string Place => player != null ? "lecteur" : ContentFrame.CurrentSourcePageType?.Name ?? "aucune page";

        void OnSourceChanged()
        {
            // Rappel de la source d'avant
            HideReminder();
            if (app.Source == null)
            {
                if (!setupMode || addingFrom != null) ShowSetup();
            }
            // Nouvelle source seulement (un autre dépôt) : des listes actualisées n'interrompent pas le choix en cours
            else if (setupMode && !ReferenceEquals(app.Repo, setupRepo))
            {
                var added = addingFrom != null;
                ShowApp("home");
                if (app.SourceNotice != null) ShowToast(app.SourceNotice);
                else if (added) ShowToast(Tr.T("Nouvelle source en place", "New source in use"));
            }
        }

        /// <summary>
        /// Listes mises à jour en arrière-plan : montrées tout de suite sur les réglages et l'écran de la source ;
        /// ailleurs, le direct seulement (les rangées de l'accueil gardent le focus) et le reste au prochain
        /// changement de section ; sur le Direct et le guide TV, tout attend (la liste serait refaite sous la manette).
        /// </summary>
        void OnListsUpdatedInBackground()
        {
            if (player == null && (setupMode || currentKey == "settings")) _ = app.ShowUpdatedListsAsync(false);
            else if (setupMode || (currentKey != "live" && currentKey != "guide")) _ = app.ShowUpdatedListsAsync(true);
        }

        void ShowSetup()
        {
            setupMode = true;
            addingFrom = null;
            setupRepo = app.Repo;
            navigations++;
            SetRailOpen(false);
            Rail.Visibility = Visibility.Collapsed;
            ContentFrame.Margin = new Thickness(0);
            ContentFrame.Navigate(typeof(SetupPage));
            ContentFrame.BackStack.Clear();
            FocusContentSoon();
        }

        void ShowApp(string key, object parameter = null)
        {
            setupMode = false;
            addingFrom = null;
            Rail.Visibility = Visibility.Visible;
            ContentFrame.Margin = new Thickness(112, 0, 0, 0);
            Navigate(key, parameter);
        }

        /// <summary>
        /// Ajout d'une source depuis l'app (réglages, bandeau de l'accueil) : la source en place reste tant que la
        /// nouvelle n'est pas acceptée, et Ⓑ revient sur la page d'où l'on vient. Code parental demandé s'il existe.
        /// </summary>
        public async void ShowAddSource()
        {
            if (setupMode || player != null) return;
            var moves = navigations;
            if (!await PinPad.AskAsync(Tr.T("Pour changer de source.", "To change the source."))) return;
            if (Current != this || setupMode || player != null || moves != navigations) return;
            addingFrom = currentKey;
            setupMode = true;
            setupRepo = app.Repo;
            navigations++;
            SetRailOpen(false);
            Rail.Visibility = Visibility.Collapsed;
            ContentFrame.Margin = new Thickness(0);
            ContentFrame.Navigate(typeof(SetupPage), SetupPage.AddMode);
            ContentFrame.BackStack.Clear();
            FocusContentSoon();
        }

        /// <summary>Ajout annulé : retour sur la page d'où il a été demandé, sans rien changer.</summary>
        public void CancelAddSource()
        {
            if (addingFrom == null) return;
            ShowApp(addingFrom);
        }

        // ───────────────────────────── Navigation ─────────────────────────────

        static Type PageOf(string key)
        {
            switch (key)
            {
                case "live": return typeof(LivePage);
                case "guide": return typeof(GuidePage);
                case "movies": return typeof(MoviesPage);
                case "series": return typeof(SeriesPage);
                case "search": return typeof(SearchPage);
                case "settings": return typeof(SettingsPage);
                default: return typeof(HomePage);
            }
        }

        /// <summary>Page principale (menu) : l'historique de navigation repart de zéro.</summary>
        public void Navigate(string key, object parameter = null, bool focusContent = true)
        {
            navigations++;
            // Listes mises à jour en arrière-plan pas encore montrées : en changeant de section, sans gêner personne
            if (app.UpdatePending) _ = app.ShowUpdatedListsAsync(false);
            currentKey = key;
            UpdateRail();
            var type = PageOf(key);
            if (ContentFrame.CurrentSourcePageType != type || parameter != null) ContentFrame.Navigate(type, parameter);
            ContentFrame.BackStack.Clear();
            if (focusContent) FocusContentSoon();
        }

        public void OpenMovie(Movie m, string group)
        {
            navigations++;
            ContentFrame.Navigate(typeof(MovieDetailPage), new MovieArgs { Movie = m, Group = group });
            FocusContentSoon();
        }

        public void OpenSeries(Series s, string group)
        {
            navigations++;
            ContentFrame.Navigate(typeof(SeriesDetailPage), new SeriesArgs { Series = s, Group = group });
            FocusContentSoon();
        }

        void FocusContentSoon()
        {
            // Pendant l'intro, le focus attend la fin de l'animation
            if (introBlocking) return;
            // Pendant le changement de page, le focus peut passer un instant sur le menu : il reste fermé
            railQuietUntil = DateTime.UtcNow.AddMilliseconds(600);
            (ContentFrame.Content as TvPage)?.RequestFocus();
        }

        void OnNavClick(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement f && f.Tag is string key) Navigate(key);
        }

        // ───────────────────────────── Menu latéral ─────────────────────────────

        IEnumerable<Button> NavButtons => new[] { NavHome, NavLive, NavGuide, NavMovies, NavSeries, NavSearch, NavSettings };

        /// <summary>Boutons du menu et barre d'accent qui signale la page en cours.</summary>
        IEnumerable<(Button Button, Border Mark)> NavItems => new[]
        {
            (NavHome, MarkHome), (NavLive, MarkLive), (NavGuide, MarkGuide), (NavMovies, MarkMovies),
            (NavSeries, MarkSeries), (NavSearch, MarkSearch), (NavSettings, MarkSettings),
        };

        Button CurrentNavButton
        {
            get
            {
                switch (currentKey)
                {
                    case "live": return NavLive;
                    case "guide": return NavGuide;
                    case "movies": return NavMovies;
                    case "series": return NavSeries;
                    case "search": return NavSearch;
                    case "settings": return NavSettings;
                    default: return NavHome;
                }
            }
        }

        /// <summary>
        /// Page en cours bien visible à 3 m : icône (et libellé) en blanc, les autres en gris, et barre d'accent à
        /// gauche de l'icône, sauf sous le focus (pastille blanche).
        /// </summary>
        void UpdateRail()
        {
            var current = CurrentNavButton;
            var white = (Brush)Application.Current.Resources["WhiteBrush"];
            foreach (var (button, mark) in NavItems)
            {
                var isCurrent = ReferenceEquals(button, current);
                button.Foreground = isCurrent ? white : Palette.TextDim;
                mark.Visibility = isCurrent && button.FocusState == FocusState.Unfocused ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        public void FocusRail()
        {
            if (setupMode) return;
            railQuietUntil = DateTime.MinValue;
            CurrentNavButton.Focus(FocusState.Keyboard);
            SetRailOpen(true);
        }

        void SetRailOpen(bool open)
        {
            if (open == railOpen) return;
            railOpen = open;
            foreach (var b in NavButtons)
                if (b.Content is StackPanel sp && sp.Children.Count > 1)
                    sp.Children[1].Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            if (open) RailOpenAnim.Begin();
            else RailCloseAnim.Begin();
        }

        void OnGlobalGotFocus(object sender, FocusManagerGotFocusEventArgs e)
        {
            if (introBlocking) return;
            var el = e.NewFocusedElement;
            var inRail = Tv.IsInside(el, Rail);
            if (!setupMode && player == null)
            {
                // Focus déplacé par l'app (page qui change) : le menu ne s'ouvre pas pour autant
                if (!inRail) SetRailOpen(false);
                else if (DateTime.UtcNow >= railQuietUntil) SetRailOpen(true);
            }
            if (!inRail && el is Control c && Tv.IsInside(el, ContentFrame)) lastContentFocus = c;
        }

        /// <summary>En entrant dans le menu à la manette, le focus va sur la page en cours.</summary>
        void OnGlobalGettingFocus(object sender, GettingFocusEventArgs e)
        {
            // Pendant l'intro, l'app (encore invisible) ne prend pas le focus
            if (introBlocking)
            {
                if (e.NewFocusedElement != null && !Tv.IsInside(e.NewFocusedElement, IntroHost)) e.TryCancel();
                return;
            }
            // Invitation à noter ouverte : le focus reste sur ses deux boutons
            if (rateOpen)
            {
                if (e.NewFocusedElement != null && !Tv.IsInside(e.NewFocusedElement, RateHost)) e.TryCancel();
                return;
            }
            if (setupMode || player != null || e.Direction == FocusNavigationDirection.None) return;
            var target = e.NewFocusedElement;
            if (target == null || !Tv.IsInside(target, Rail) || Tv.IsInside(e.OldFocusedElement, Rail)) return;
            var current = CurrentNavButton;
            if (!ReferenceEquals(target, current)) e.TrySetNewFocusedElement(current);
        }

        void OnRailKeyDown(object sender, KeyRoutedEventArgs e)
        {
            var focused = FocusManager.GetFocusedElement();
            if (Keys.IsRight(e.Key))
            {
                e.Handled = true;
                if (!Tv.FocusControl(lastContentFocus)) (ContentFrame.Content as TvPage)?.FocusDefault();
            }
            else if (Keys.IsLeft(e.Key))
            {
                e.Handled = true;
            }
            else if (Keys.IsUp(e.Key) && ReferenceEquals(focused, NavHome))
            {
                e.Handled = true;
            }
            else if (Keys.IsDown(e.Key) && ReferenceEquals(focused, NavSettings))
            {
                e.Handled = true;
            }
        }

        // ───────────────────────────── Retour ─────────────────────────────

        void OnBackRequested(object sender, BackRequestedEventArgs e)
        {
            if (!e.Handled) e.Handled = Back();
        }

        void OnRootKeyDown(object sender, KeyRoutedEventArgs e)
        {
            // Clavier (PC) : Échap fait comme Ⓑ
            if (e.Key == Windows.System.VirtualKey.Escape && !e.Handled) e.Handled = Back();
        }

        public bool Back()
        {
            // Pavé du code parental ou panneau par-dessus tout l'écran, ouvert (ou refermé par ce même appui) : Ⓑ est pour lui
            if (PinPad.HandleBack() || Modal.HandleBack()) return true;
            // Rappel affiché : « Plus tard »
            if (reminder != null && DateTime.UtcNow >= reminderReadyAt)
            {
                HideReminder();
                return true;
            }
            if (introBlocking)
            {
                // Ⓑ pendant l'intro : elle se termine dès que l'app est prête
                intro?.Skip();
                return true;
            }
            if (rateOpen)
            {
                CloseRate();
                return true;
            }
            if (player != null)
            {
                player.HandleBack();
                return true;
            }
            if (ContentFrame.Content is TvPage page && page.HandleBack()) return true;
            if (setupMode) return ConfirmExit();
            if (ContentFrame.CanGoBack)
            {
                railQuietUntil = DateTime.UtcNow.AddMilliseconds(600);
                ContentFrame.GoBack();
                return true;
            }
            if (!railOpen)
            {
                FocusRail();
                return true;
            }
            if (currentKey != "home")
            {
                Navigate("home", focusContent: false);
                NavHome.Focus(FocusState.Keyboard);
                return true;
            }
            return ConfirmExit();
        }

        /// <summary>
        /// Ⓑ sur l'accueil ou l'écran de bienvenue : le premier appui prévient, le second (dans les 2 s) quitte
        /// l'app. Sur PC, Échap ne ferme pas la fenêtre : rien à confirmer.
        /// </summary>
        bool ConfirmExit()
        {
            if (!Device.IsXbox) return false;
            var now = DateTime.UtcNow;
            if (now < exitUntil) return false;
            exitUntil = now.AddSeconds(2);
            // Message visible juste le temps où le second appui quitte
            ShowToast(Tr.T("Appuie encore sur Ⓑ pour quitter", "Press Ⓑ again to exit"), 2);
            return true;
        }

        /// <summary>
        /// Essai « play-mkv-focus » : un élément invisible, hors du lecteur et sans action propre, reprend le focus quatre
        /// fois par seconde (focus parti ailleurs, comme sur la console) ; les touches doivent quand même commander le lecteur.
        /// </summary>
        void StealFocusForTest()
        {
            var thief = new ContentControl
            {
                IsTabStop = true,
                Width = 2,
                Height = 2,
                Opacity = 0,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
            };
            Root.Children.Add(thief);
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            timer.Tick += (s, e) =>
            {
                if (player == null)
                {
                    timer.Stop();
                    Root.Children.Remove(thief);
                    return;
                }
                thief.Focus(FocusState.Programmatic);
            };
            timer.Start();
        }

        /// <summary>
        /// Focus perdu (élément retiré de l'écran) : la manette ne commanderait plus rien. Il revient sur la page,
        /// le lecteur ou l'invitation ouverte.
        /// </summary>
        public void RecoverFocus()
        {
            if (introBlocking || FocusManager.GetFocusedElement() != null || Modal.Recover()) return;
            if (rateOpen) RateLaterButton.Focus(FocusState.Keyboard);
            else if (player != null) player.Focus(FocusState.Programmatic);
            else if (!Tv.FocusControl(lastContentFocus)) (ContentFrame.Content as TvPage)?.FocusDefault();
        }

        /// <summary>
        /// Touche reçue par la fenêtre (App) pendant la lecture : confiée au lecteur, qui la traite si le focus n'est pas
        /// chez lui (sinon seul Ⓑ répondrait). false : pas de lecteur ouvert, ou un écran passe avant lui.
        /// </summary>
        public bool RouteKeyToPlayer(Windows.System.VirtualKey key, bool repeat)
        {
            if (TakeReminderKey(key, repeat)) return true;
            if (player == null || introBlocking || rateOpen || PinPad.IsOpen || Modal.IsAnyOpen) return false;
            player.OnWindowKey(key, repeat);
            return true;
        }

        // ───────────────────────────── Lecteur ─────────────────────────────

        void OpenPlayer(PlayerRequest request)
        {
            if (player != null)
            {
                player.Load(request);
                return;
            }
            focusBeforePlayer = TvPage.CaptureFocus();
            SetRailOpen(false);
            player = new PlayerView();
            player.Closed += OnPlayerClosed;
            PlayerHost.Children.Add(player);
            PlayerHost.Visibility = Visibility.Visible;
            ContentFrame.Visibility = Visibility.Collapsed;
            Rail.Visibility = Visibility.Collapsed;
            player.Load(request);
        }

        void OnPlayerClosed()
        {
            var p = player;
            player = null;
            var watched = p?.WatchedSeconds ?? 0;
            var failed = p?.EndedWithError ?? false;
            if (p != null)
            {
                p.Closed -= OnPlayerClosed;
                PlayerHost.Children.Remove(p);
            }
            PlayerHost.Visibility = Visibility.Collapsed;
            ContentFrame.Visibility = Visibility.Visible;
            Rail.Visibility = setupMode ? Visibility.Collapsed : Visibility.Visible;
            app.Library.NotifyChanged();
            var target = focusBeforePlayer;
            focusBeforePlayer = default;
            // Carte d'où la lecture est partie, même si sa rangée a été refaite entre-temps (sinon la page choisit)
            Tv.Later(() =>
            {
                var page = ContentFrame.Content as TvPage;
                var back = page != null ? page.Refocus(target) : Tv.FocusControl(target.Element);
                if (!back) page?.FocusDefault();
            });
            // Lecture assez longue et sans erreur, après des jours d'usage : invitation à noter (une seule fois)
            if (Rating.ShouldAsk(watched, failed)) AskRatingSoon();
        }

        /// <summary>Retour de veille : le direct en cours est relancé.</summary>
        public void OnResuming() => player?.OnResuming();

        public void OnSuspending()
        {
            player?.SaveProgress();
            player?.FlushWatched();
            // Page à rouvrir si le système ferme l'app pendant sa veille (relance : intro courte, même page)
            if (setupMode || app.TestMode) return;
            try { Windows.Storage.ApplicationData.Current.LocalSettings.Values[LastPageKey] = currentKey; }
            catch (Exception) { }
        }

        // ───────────────────────────── Rappels ─────────────────────────────

        /// <summary>
        /// Toutes les 10 s : le bandeau d'un programme qui commence dans la minute (« Me prévenir »), puis son retrait. Il attend
        /// que rien ne passe devant lui : intro, choix de la source, code parental, fiche ouverte.
        /// </summary>
        void CheckReminders()
        {
            if (reminder != null)
            {
                if (DateTime.UtcNow >= reminderUntil) HideReminder();
                return;
            }
            if (app.TestMode || app.Library.Data.Reminders.Count == 0) return;
            if (introBlocking || setupMode || rateOpen || PinPad.IsOpen || (Modal.IsAnyOpen && !AmbientScreen.IsOpen)) return;
            var due = app.TakeDueReminder(player?.LiveChannelId);
            if (due == null) return;
            // Écran d'ambiance : il laisse d'abord la place
            AmbientScreen.CloseNow();
            ShowReminder(due);
        }

        /// <summary>Bandeau affiché jusqu'à 30 s après le début du programme (30 s au moins), par-dessus la page ou le lecteur.</summary>
        void ShowReminder(Reminder r)
        {
            reminder = r;
            var now = DateTime.UtcNow;
            var start = r.Start.UtcDateTime;
            reminderUntil = (start > now ? start : now).AddSeconds(30);
            reminderReadyAt = now.AddMilliseconds(700);
            ReminderTitle.Text = r.Title;
            ReminderText.Text = Format.Hour(r.Start) + " · " + r.Channel.Name;
            AutomationProperties.SetName(ReminderTitle, Spoken.Join(
                Tr.T("Rappel", "Reminder"), r.Title, Format.Hour(r.Start), r.Channel.Name,
                Tr.T("bouton Affichage pour regarder", "View button to watch")));
            ReminderHost.Visibility = Visibility.Visible;
            ReminderShow.Begin();
            Announce(ReminderTitle);
        }

        void HideReminder()
        {
            reminder = null;
            ReminderHost.Visibility = Visibility.Collapsed;
        }

        void OnReminderWatch(object sender, RoutedEventArgs e) => WatchReminder();

        void OnReminderLater(object sender, RoutedEventArgs e) => HideReminder();

        void WatchReminder()
        {
            var r = reminder;
            if (r == null) return;
            HideReminder();
            OpenChannel(r.Channel.Id);
        }

        /// <summary>⧉ avant la page ou le lecteur, où que soit le focus.</summary>
        void OnRootPreviewKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (TakeReminderKey(e.Key, e.KeyStatus.WasKeyDown)) e.Handled = true;
        }

        /// <summary>
        /// ⧉ pendant qu'un rappel est affiché : sa chaîne s'ouvre. Vrai si la touche est pour lui, ou si elle vient de l'être (la
        /// fenêtre et la page reçoivent le même appui). La lettre du clavier reste au champ où l'on écrit.
        /// </summary>
        bool TakeReminderKey(Windows.System.VirtualKey key, bool repeat)
        {
            if (!Keys.IsView(key)) return false;
            var now = DateTime.UtcNow;
            if (now - reminderKeyAt < TimeSpan.FromMilliseconds(300)) return true;
            if (reminder == null || now < reminderReadyAt || introBlocking || rateOpen || PinPad.IsOpen || Modal.IsAnyOpen) return false;
            if (key != Windows.System.VirtualKey.GamepadView && Tv.IsTyping) return false;
            reminderKeyAt = now;
            if (!repeat) WatchReminder();
            return true;
        }

        /// <summary>
        /// Chaîne d'un rappel (bandeau, ou notification de Windows touchée) : elle s'ouvre dès que le direct est chargé, après
        /// l'intro au lancement.
        /// </summary>
        public async void OpenChannel(string id)
        {
            if (introBlocking)
            {
                channelToOpen = id;
                return;
            }
            HideReminder();
            var until = DateTime.UtcNow.AddSeconds(5);
            while (app.LiveLoading && DateTime.UtcNow < until) await Task.Delay(150);
            if (Current != this || setupMode || introBlocking || player?.LiveChannelId == id) return;
            var ch = app.Channel(id);
            if (ch == null || app.IsHidden(ch))
            {
                ShowToast(Tr.T("Cette chaîne n’est plus disponible", "This channel is no longer available"));
                return;
            }
            if (rateOpen) CloseRate();
            Modal.CloseAll();
            app.Play(ch, app.ZapList(ch));
        }

        // ───────────────────────────── Écran d'ambiance ─────────────────────────────

        /// <summary>Touche (App), souris ou doigt : l'écran d'ambiance s'en va, ou attend de nouveau 5 minutes.</summary>
        public void NoteInput()
        {
            ambience.Touch();
            AmbientScreen.Wake();
        }

        /// <summary>Toutes les 10 s : l'écran d'ambiance vient après 5 minutes sans rien toucher, l'accueil seul à l'écran.</summary>
        void CheckAmbience()
        {
            var alone = ContentFrame.Content is HomePage && app.Settings.AmbientScreen && !app.TestMode && Window.Current.Visible
                        && player == null && reminder == null && !setupMode && !introBlocking && !rateOpen && !PinPad.IsOpen && !Modal.IsAnyOpen;
            if (ambience.Tick(alone, quietTimer.Interval)) ShowAmbience();
        }

        void ShowAmbience()
        {
            if (!(ContentFrame.Content is HomePage home)) return;
            var target = TvPage.CaptureFocus();
            AmbientScreen.Show(home.AmbientSlides(), () =>
            {
                ambience.Touch();
                // Accueil refait entre-temps (listes mises à jour) : le focus va sur la même carte, sinon la page choisit
                if (target.Element != null && ReferenceEquals(FocusManager.GetFocusedElement(), target.Element)) return;
                railQuietUntil = DateTime.UtcNow.AddMilliseconds(600);
                if (!home.Refocus(target)) home.FocusDefault();
            });
        }

        // ───────────────────────────── Note de l'app ─────────────────────────────

        /// <summary>Invitation à noter, un instant après le retour sur la page (sauf si une lecture a repris entre-temps).</summary>
        async void AskRatingSoon()
        {
            await Task.Delay(900);
            if (Current != this || player != null || setupMode || introBlocking || rateOpen) return;
            ShowRate();
        }

        /// <summary>
        /// Carte « Que penses-tu de FluxTV ? » par-dessus la page : « Noter FluxTV » ouvre la fenêtre de note du
        /// Microsoft Store (la note se choisit là-bas, librement), « Non merci » ou Ⓑ referme. Montrée une fois.
        /// Le focus est sur « Non merci » et les boutons ne répondent qu'après 700 ms : un appui sur Ⓐ resté en
        /// tête depuis la vidéo ne note pas l'app par accident.
        /// </summary>
        void ShowRate()
        {
            Rating.MarkAsked();
            rateOpen = true;
            rateReadyAt = DateTime.UtcNow.AddMilliseconds(700);
            focusBeforeRate = FocusManager.GetFocusedElement();
            SetRailOpen(false);
            RateHost.Visibility = Visibility.Visible;
            RateShow.Begin();
            Tv.Later(() =>
            {
                if (rateOpen) RateLaterButton.Focus(FocusState.Keyboard);
            });
        }

        /// <summary>Invitation refermée : le focus revient où il était, sans ouvrir le menu.</summary>
        void CloseRate()
        {
            if (!rateOpen) return;
            rateOpen = false;
            railQuietUntil = DateTime.UtcNow.AddMilliseconds(600);
            var target = focusBeforeRate;
            focusBeforeRate = null;
            if (!Tv.FocusControl(target)) (ContentFrame.Content as TvPage)?.FocusDefault();
            RateHost.Visibility = Visibility.Collapsed;
        }

        async void OnRateNow(object sender, RoutedEventArgs e)
        {
            if (DateTime.UtcNow < rateReadyAt) return;
            CloseRate();
            var message = Rating.MessageOf(await Rating.RateAsync(), false);
            if (message != null) app.Toast(message);
        }

        void OnRateLater(object sender, RoutedEventArgs e)
        {
            if (DateTime.UtcNow < rateReadyAt) return;
            CloseRate();
        }

        // ───────────────────────────── Messages ─────────────────────────────

        void ShowToast(string text) => ShowToast(text, null);

        /// <summary>
        /// Message bref, gardé le temps de le lire (2,6 s pour quelques mots, jusqu'à 7 s pour une phrase longue) et
        /// annoncé par le Narrateur. <paramref name="seconds"/> : durée imposée.
        /// </summary>
        void ShowToast(string text, double? seconds)
        {
            ToastText.Text = text ?? "";
            ToastHide.Stop();
            ToastShow.Begin();
            toastTimer.Stop();
            toastTimer.Interval = TimeSpan.FromSeconds(seconds ?? Math.Max(2.6, Math.Min(7, 1.6 + 0.055 * ToastText.Text.Length)));
            toastTimer.Start();
            Announce(ToastText);
        }

        /// <summary>Zone « vivante » (AutomationProperties.LiveSetting) : son nouveau texte est lu par le Narrateur.</summary>
        static void Announce(UIElement element)
        {
            try
            {
                var peer = FrameworkElementAutomationPeer.FromElement(element) ?? FrameworkElementAutomationPeer.CreatePeerForElement(element);
                peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
            catch (Exception) { }
        }

        // ───────────────────────────── Essais automatiques ─────────────────────────────

        void ShowReminderForTest()
        {
            var ch = Demo.Channels[1];
            var start = DateTimeOffset.UtcNow.AddMinutes(1);
            ShowReminder(new Reminder(ch.Ref(Demo.LiveCategory.Name), Demo.Movies[0].Name, start, start.AddHours(1)));
        }

        /// <summary>
        /// Captures d'écran automatiques (serveur de compilation) : l'app s'ouvre sur la démonstration, sans
        /// rien enregistrer, puis affiche l'écran demandé.
        /// </summary>
        public async void StartTest(string screen)
        {
            if (screen == "intro" || screen == "intro-sortie")
            {
                // « intro-sortie » : animation complète jusqu'à l'accueil (photographiée en rafale)
                app.UseForTest(Source.Demo);
                PlayIntro(screen == "intro");
                ShowApp("home");
                return;
            }
            if (screen == "setup" || screen == "telephone" || screen == "telephone-aide")
            {
                // « telephone » : ajout de la source depuis le téléphone (QR code d'une adresse type, aucune page
                // ouverte) ; « telephone-aide » : avec l'aide affichée quand le téléphone n'ouvre pas la page
                app.TestMode = true;
                ShowSetup();
                if (screen != "setup") Tv.Later(() => (ContentFrame.Content as SetupPage)?.ShowPhoneForTest(screen == "telephone-aide"));
                return;
            }
            app.UseForTest(Source.Demo);
            ShowApp("home");
            await Task.Delay(1500);
            switch (screen)
            {
                case "live":
                case "movies":
                case "series":
                case "settings":
                    Navigate(screen);
                    break;
                case "guide":
                case "guide-categories":
                    // Guide en grille, focus sur la 2ᵉ chaîne (Ciné libre) au programme en cours ; « guide-categories » : avec la
                    // liste des catégories (☰) ouverte
                    Navigate("guide");
                    await Task.Delay(1200);
                    (ContentFrame.Content as GuidePage)?.ShowForTest();
                    if (screen == "guide") break;
                    await Task.Delay(800);
                    (ContentFrame.Content as GuidePage)?.ShowCategoriesForTest();
                    break;
                case "programme":
                case "programme-demain":
                case "programme-fiche":
                case "programme-rappel":
                    // Programme d'une chaîne (Ⓧ sur le Direct), ouvert sur la première chaîne affichée ; puis le lendemain, la
                    // fiche du programme en cours, ou celle d'un programme du lendemain (« Me prévenir »)
                    Navigate("live");
                    await Task.Delay(1200);
                    (ContentFrame.Content as LivePage)?.ShowProgrammeForTest();
                    if (screen == "programme") break;
                    await Task.Delay(1000);
                    (ContentFrame.Content as LivePage)?.ShowProgrammeForTest(screen == "programme-fiche");
                    if (screen != "programme-rappel") break;
                    await Task.Delay(800);
                    (ContentFrame.Content as LivePage)?.ShowProgrammeForTest(true);
                    break;
                case "pin":
                    // Création du code parental (deux chiffres déjà tapés, rien n'est enregistré), par-dessus les réglages
                    Navigate("settings");
                    await Task.Delay(800);
                    PinPad.ShowForTest();
                    break;
                case "pays":
                case "pays-ordre":
                    // « Mes pays et catégories » par-dessus les réglages : pays d'un gros abonnement, ou une catégorie en déplacement
                    Navigate("settings");
                    await Task.Delay(800);
                    ChoicesPanel.ShowForTest(screen == "pays-ordre");
                    break;
                case "search":
                    Navigate("search", "in");
                    break;
                case "rail":
                    FocusRail();
                    break;
                case "movie":
                    OpenMovie(Demo.Movies[0], Demo.VodCategory.Name);
                    break;
                case "movie-more":
                case "movie-text":
                    // Fiche d'un film au résumé trop long : « Lire la suite » (« movie-more »), puis le résumé en entier (« movie-text »)
                    OpenMovie(Demo.Movies[0], Demo.VodCategory.Name);
                    await Task.Delay(1500);
                    (ContentFrame.Content as MovieDetailPage)?.ShowSummaryForTest(screen == "movie-text");
                    break;
                case "seriesdetail":
                    OpenSeries(Demo.SeriesList[0], Demo.SeriesCategory.Name);
                    break;
                case "switch":
                case "switch-pt":
                    // Réglages en français, puis passage à l'anglais (ou au portugais) : l'interface est refaite sur les réglages
                    Navigate("settings");
                    await Task.Delay(1500);
                    App.ChangeLanguage(screen == "switch-pt" ? Lang.Pt : Lang.En);
                    break;
                case "sauvegarde":
                case "sauvegarde-telephone":
                    // Carte « Mes données » des réglages, ou QR code de la page du téléphone (adresse type, aucune page ouverte)
                    Navigate("settings");
                    await Task.Delay(800);
                    (ContentFrame.Content as SettingsPage)?.ShowBackupForTest();
                    if (screen == "sauvegarde-telephone") BackupScreen.Show(test: true);
                    break;
                case "reglages-lecture":
                case "reglages-accueil":
                    Navigate("settings");
                    await Task.Delay(800);
                    (ContentFrame.Content as SettingsPage)?.ShowSectionForTest(screen == "reglages-accueil");
                    break;
                case "assistance":
                    Navigate("settings");
                    await Task.Delay(800);
                    AssistanceScreen.Show();
                    break;
                case "credits":
                    Navigate("settings");
                    await Task.Delay(800);
                    (ContentFrame.Content as SettingsPage)?.ShowCreditsForTest();
                    break;
                case "soutien":
                case "soutien-or":
                    // Pack Soutien sans passer par le Store : proposé (« soutien ») ou acheté, thème Or (« soutien-or »)
                    Support.UseForTest(screen == "soutien-or", Tr.T("1,99 €", "$1.99"));
                    Navigate("settings");
                    await Task.Delay(800);
                    (ContentFrame.Content as SettingsPage)?.ShowSupportForTest();
                    break;
                case "home-or":
                    Support.UseForTest(true, null);
                    break;
                case "noter":
                    // Invitation à noter l'app par-dessus l'accueil (en essai, rien n'est enregistré ni envoyé au Store)
                    ShowRate();
                    break;
                case "play-live":
                case "play-channels":
                case "play-categories":
                case "play-radio":
                    // « play-radio » : la chaîne comme si elle n'envoyait que du son
                    var channels = Demo.Channels;
                    app.Play(channels[screen == "play-live" ? 0 : 1], channels);
                    await Task.Delay(6000);
                    player?.ShowForTest(screen == "play-channels" ? "channels" : screen == "play-categories" ? "categories" : screen == "play-radio" ? "radio" : "controls");
                    break;
                case "ambiance":
                    // Écran d'ambiance (il vient d'ordinaire après 5 minutes sans rien toucher)
                    await Task.Delay(1500);
                    ShowAmbience();
                    break;
                case "rappel":
                    // Rappel d'un programme qui commence (« Me prévenir »), par-dessus l'accueil
                    ShowReminderForTest();
                    break;
                case "rappel-lecture":
                    app.Play(Demo.Movies[1], Demo.VodCategory.Name, true);
                    await Task.Delay(6000);
                    ShowReminderForTest();
                    break;
                case "play-movie":
                case "play-options":
                case "play-vitesse":
                    // « play-vitesse » : options à la rubrique Vitesse (1,25×), avec les infos techniques à gauche
                    app.Play(Demo.Movies[1], Demo.VodCategory.Name, true);
                    await Task.Delay(6000);
                    player?.ShowForTest(screen == "play-options" ? "options" : screen == "play-vitesse" ? "speed" : "controls");
                    break;
                case "play-direct-ffmpeg":
                    // Chaîne dont le lecteur de la console refuse le format (refus simulé) : FFmpeg prend le relais ; les infos
                    // techniques disent qui la lit
                    PlayerView.RefuseChannelsForTest = true;
                    app.Play(Demo.Channels[1], Demo.Channels);
                    await Task.Delay(10000);
                    player?.ShowForTest("infos");
                    break;
                case "play-file":
                    // Film de la démo en fichier (pas en HLS) : lu par FFmpeg, comme les films et épisodes des fournisseurs
                    app.Play(Demo.Movies[0], Demo.VodCategory.Name, true);
                    await Task.Delay(8000);
                    player?.ShowForTest("controls");
                    break;
                case "play-mkv":
                case "play-mkv-options":
                case "play-mkv-sous-titres":
                case "play-mkv-touches":
                case "play-mkv-focus":
                    // Film en MKV avec son Dolby Digital 5.1 (AC3) et 10 sous-titres (Sintel, Blender, licence CC-BY) : le
                    // genre de fichier des fournisseurs que le lecteur de la Xbox refusait. Image confiée au décodeur du
                    // système, comme sur la console ; son et sous-titres lus par FFmpeg (formats affichés par « options »).
                    // Copie de l'Internet Archive identique à l'original (même empreinte MD5, 89b52d27…) : depuis décembre
                    // 2026, download.blender.org ne propose plus ce fichier qu'en zip
                    PlayerView.SystemDecoderForTest = true;
                    var sintel = new Movie("test:sintel-mkv", null, "Sintel", null, null, null, "mkv", Demo.VodCategory.Id, 2010,
                                           "https://archive.org/download/satplus-sintel/Sintel.2010.1080p.mkv");
                    // Reprise à 2 min 30, comme depuis « Continuer à regarder » : la reprise est vérifiée aussi, et l'image
                    // est claire à ce moment-là (le film commence dans le noir)
                    // (« sous-titres » : à 1 min 45, début du dialogue ; sous-titres en grand, sur fond sombre)
                    app.Library.SavePosition(sintel.Ref(Demo.VodCategory.Name), screen == "play-mkv-sous-titres" ? 105 : 150, 888);
                    app.Play(sintel, Demo.VodCategory.Name);
                    // « touches » : la manette est simulée au clavier par le serveur de compilation (Entrée, puis M) ;
                    // « focus » : pareil, le focus étant sans cesse repris hors du lecteur (focus perdu sur la console)
                    if (screen == "play-mkv-focus") StealFocusForTest();
                    if (screen == "play-mkv-touches" || screen == "play-mkv-focus") break;
                    await Task.Delay(screen == "play-mkv-sous-titres" ? 6000 : 9000);
                    player?.ShowForTest(screen == "play-mkv-options" ? "options" : screen == "play-mkv-sous-titres" ? "subtitles" : "controls");
                    break;
                case "row":
                    if (ContentFrame.Content is HomePage home) home.FocusFirstRow();
                    break;
            }
        }
    }
}
