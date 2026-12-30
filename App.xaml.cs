using System;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using FluxTV.Core;
using FluxTV.Services;
using FluxTV.UI;
using FluxTV.Views;
using Windows.ApplicationModel;
using Windows.ApplicationModel.Activation;
using Windows.ApplicationModel.Core;
using Windows.Foundation;
using Windows.UI.Core;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;

namespace FluxTV
{
    sealed partial class App : Application
    {
        bool started;
        DateTime openedAt = DateTime.UtcNow;
        /// <summary>Dernière place connue de la souris (PC).</summary>
        Point? pointer;
        /// <summary>App passée en arrière-plan (tableau de bord, autre app) : à son retour, les listes périmées sont mises à jour.</summary>
        bool inBackground;

        public App()
        {
            InitializeComponent();
            // Xbox : pas de curseur, la manette circule d'un élément à l'autre. Déjà demandé dans App.xaml ; répété ici, là où
            // la documentation de Microsoft le place (un curseur a été vu sur une console malgré App.xaml)
            RequiresPointerMode = ApplicationRequiresPointerMode.WhenRequested;
            Suspending += OnSuspending;
            Resuming += OnResuming;
            EnteredBackground += OnEnteredBackground;
            LeavingBackground += OnLeavingBackground;
            UnhandledException += OnUnhandledException;
            TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        }

        protected override void OnLaunched(LaunchActivatedEventArgs e) => Open(e.Arguments ?? "", e.PreviousExecutionState);

        /// <summary>Notification d'un rappel touchée dans Windows (PC) : l'app s'ouvre, ou revient, sur la chaîne.</summary>
        protected override void OnActivated(IActivatedEventArgs e)
        {
            Open("", e.PreviousExecutionState);
            if (e is ToastNotificationActivatedEventArgs toast && Notices.ChannelOf(toast.Argument) is string channel) ShellPage.Current?.OpenChannel(channel);
        }

        void Open(string args, ApplicationExecutionState previous)
        {
            if (!started)
            {
                started = true;
                openedAt = DateTime.UtcNow;
                Journal.Write("FluxTV " + Core.AppInfo.Version + " : ouverture");
                // Tout l'écran de la télé : les marges de sécurité sont gérées par les pages
                ApplicationView.GetForCurrentView().SetDesiredBoundsMode(ApplicationViewBoundsMode.UseCoreWindow);
                // Focus perdu (élément retiré de l'écran) : il revient à la première touche ; pendant la lecture, la touche
                // elle-même est confiée au lecteur (ShellPage.RouteKeyToPlayer)
                Window.Current.CoreWindow.KeyDown += OnCoreKeyDown;
                // PC : la souris, le pavé tactile ou un doigt comptent aussi comme un geste (écran d'ambiance)
                Window.Current.CoreWindow.PointerMoved += OnCorePointerMoved;
                Window.Current.CoreWindow.PointerPressed += (s, e) => ShellPage.Current?.NoteInput();
                Window.Current.CoreWindow.PointerWheelChanged += (s, e) => ShellPage.Current?.NoteInput();
                // Pack Soutien : thème Or dès le premier écran, puis à chaque changement
                Accent.Apply(Support.GoldActive);
                Support.Changed += () => Accent.Apply(Support.GoldActive);
                // Version du Store : les essais automatiques n'existent pas (« test:home-or » donnerait le thème Or sans achat)
                if (args.StartsWith("test:", StringComparison.Ordinal) && Support.IsStorePackage) args = "";
                // Relance après une fermeture par le système (mémoire) : intro courte, retour sur la dernière page
                var restored = previous == ApplicationExecutionState.Terminated;
                if (args.StartsWith("test:", StringComparison.Ordinal))
                {
                    // Captures d'écran automatiques du serveur de compilation : « test:home@en » en anglais,
                    // « test:home@pt » en portugais du Brésil
                    ApplicationView.GetForCurrentView().TryEnterFullScreenMode();
                    var screen = args.Substring(5).Trim();
                    var at = screen.LastIndexOf('@');
                    Lang.Use(at >= 0 ? screen.Substring(at + 1) : Lang.Fr);
                    if (at >= 0) screen = screen.Substring(0, at);
                    if (screen == "language") Show(new LanguagePage());
                    else NewShell().StartTest(screen);
                }
                else if (Lang.Chosen == null)
                {
                    // Premier lancement : la langue d'abord (celle de l'appareil proposée), puis l'app dans cette langue
                    Lang.Apply();
                    var page = new LanguagePage();
                    page.Chosen += () => NewShell().Start();
                    Show(page);
                }
                else
                {
                    Lang.Apply();
                    NewShell().Start(restored);
                }
                // Licence du pack relue en arrière-plan (achat sur une autre console, remboursement)
                if (!args.StartsWith("test:", StringComparison.Ordinal)) _ = Support.RefreshAsync();
            }
            Window.Current.Activate();
        }

        static ShellPage NewShell()
        {
            var shell = new ShellPage();
            Show(shell);
            return shell;
        }

        /// <summary>Écran de l'app : toute la télé sur Xbox ; sur PC, l'interface télé (960 × 540) mise à l'échelle de la fenêtre.</summary>
        static void Show(UIElement content)
        {
            if (Device.IsXbox)
            {
                Window.Current.Content = content;
                return;
            }
            var root = new Grid { Background = new SolidColorBrush(Windows.UI.Colors.Black) };
            root.Children.Add(Tv.Stage(content));
            Window.Current.Content = root;
        }

        /// <summary>
        /// Langue changée dans les réglages : toute l'interface est refaite dans la nouvelle langue, sans
        /// redémarrer, et revient sur les réglages.
        /// </summary>
        public static void ChangeLanguage(string code)
        {
            if (code == Lang.Current) return;
            Lang.Save(code);
            ShellPage.Current?.Detach();
            AppState.Current.Relocalize();
            NewShell().Resume("settings", "language");
        }

        /// <summary>
        /// Retour de veille : l'évènement n'arrive pas sur le fil de l'interface, le lecteur est relancé depuis
        /// celui-ci.
        /// </summary>
        void OnResuming(object sender, object e)
        {
            try
            {
                var dispatcher = CoreApplication.MainView?.CoreWindow?.Dispatcher;
                if (dispatcher == null) return;
                _ = dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
                {
                    try { ShellPage.Current?.OnResuming(); }
                    catch (Exception ex) { Journal.Write("Reprise : " + Clean(ex.ToString())); }
                });
            }
            catch (Exception ex)
            {
                Journal.Write("Reprise : " + Clean(ex.ToString()));
            }
        }

        /// <summary>
        /// App passée en arrière-plan : les rappels sont confiés à Windows (PC) et, hors lecture, les grosses listes sont libérées
        /// (relues du disque à la demande), pour que la console ne ferme pas l'app faute de mémoire. Fait sur le fil de
        /// l'interface, avant la mise en veille.
        /// </summary>
        void OnEnteredBackground(object sender, EnteredBackgroundEventArgs e)
        {
            inBackground = true;
            Windows.Foundation.Deferral deferral = null;
            try
            {
                deferral = e.GetDeferral();
                OnInterface(() =>
                {
                    try
                    {
                        AppState.Current.HandRemindersOver();
                        if (ShellPage.Current?.IsPlaying != true) AppState.Current.ReleaseMemory();
                    }
                    catch (Exception ex) { Journal.Write("Arrière-plan : " + Clean(ex.ToString())); }
                    finally { deferral?.Complete(); }
                });
            }
            catch (Exception ex)
            {
                deferral?.Complete();
                Journal.Write("Arrière-plan : " + Clean(ex.ToString()));
            }
        }

        /// <summary>Retour au premier plan (après la veille ou une autre app) : les listes périmées sont mises à jour en arrière-plan.</summary>
        void OnLeavingBackground(object sender, LeavingBackgroundEventArgs e)
        {
            // App à l'écran : ses rappels y paraissent, plus besoin de ceux de Windows
            Notices.Clear();
            // Au lancement, l'évènement arrive aussi : rien à mettre à jour
            if (!inBackground) return;
            inBackground = false;
            try { OnInterface(() => AppState.Current.RefreshStale()); }
            catch (Exception ex) { Journal.Write("Premier plan : " + Clean(ex.ToString())); }
        }

        /// <summary>Exécute sur le fil de l'interface (tout de suite si l'on y est déjà).</summary>
        static void OnInterface(Action action)
        {
            var dispatcher = CoreApplication.MainView?.CoreWindow?.Dispatcher;
            if (dispatcher == null || dispatcher.HasThreadAccess)
            {
                action();
                return;
            }
            _ = dispatcher.RunAsync(CoreDispatcherPriority.Normal, () => action());
        }

        void OnCoreKeyDown(CoreWindow sender, KeyEventArgs args)
        {
            try
            {
                var shell = ShellPage.Current;
                shell?.NoteInput();
                // Lecteur ouvert : une touche qui ne lui parvient pas (focus perdu, ou resté ailleurs) lui est rendue
                if (shell != null && shell.RouteKeyToPlayer(args.VirtualKey, args.KeyStatus.WasKeyDown)) return;
                if (FocusManager.GetFocusedElement() == null) shell?.RecoverFocus();
            }
            catch (Exception) { }
        }

        /// <summary>Souris vraiment déplacée (un tremblement ne compte pas).</summary>
        void OnCorePointerMoved(CoreWindow sender, PointerEventArgs args)
        {
            var at = args.CurrentPoint.Position;
            var first = pointer == null;
            if (pointer is Point from && Math.Abs(at.X - from.X) + Math.Abs(at.Y - from.Y) < 4) return;
            pointer = at;
            if (!first) ShellPage.Current?.NoteInput();
        }

        void OnSuspending(object sender, SuspendingEventArgs e)
        {
            var deferral = e.SuspendingOperation.GetDeferral();
            try
            {
                ShellPage.Current?.OnSuspending();
                AppState.Current.Library.FlushNow();
            }
            finally
            {
                deferral.Complete();
            }
        }

        /// <summary>Erreur imprévue : notée dans le journal (sans adresse), l'app continue.</summary>
        void OnUnhandledException(object sender, Windows.UI.Xaml.UnhandledExceptionEventArgs e)
        {
            e.Handled = true;
            // Le filet lui-même ne doit pas lever d'erreur (elle fermerait l'app)
            try
            {
                // Code, écran et temps depuis l'ouverture : « Unspecified error » seul ne dit pas d'où vient l'erreur
                Journal.Write("Erreur imprévue (0x" + (e.Exception?.HResult ?? 0).ToString("X8") + ", " + (ShellPage.Current?.Place ?? "avant l'accueil")
                              + ", " + (int)(DateTime.UtcNow - openedAt).TotalSeconds + " s après l'ouverture) : " + Clean(e.Exception?.ToString() ?? e.Message ?? ""));
                AppState.Current.Toast(Tr.T("Une erreur est survenue", "Something went wrong"));
            }
            catch (Exception) { }
        }

        /// <summary>Erreur d'une tâche en arrière-plan que personne n'a attendue : notée, sans fermer l'app.</summary>
        static void OnUnobservedTaskException(object sender, UnobservedTaskExceptionEventArgs e)
        {
            try
            {
                e.SetObserved();
                Journal.Write("Tâche en erreur : " + Clean(e.Exception?.ToString() ?? ""));
            }
            catch (Exception) { }
        }

        /// <summary>Texte d'erreur sans adresse (elle peut contenir des identifiants).</summary>
        static string Clean(string text) => Regex.Replace(text ?? "", @"\w+://\S+", "<adresse>");
    }
}
