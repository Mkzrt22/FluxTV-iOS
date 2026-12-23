using System;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using FluxTV.Core;
using FluxTV.Services;
using FluxTV.UI;
using Windows.Graphics.Display;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;
using Windows.UI.Xaml.Navigation;

namespace FluxTV.Views
{
    /// <summary>
    /// Bienvenue : choix de la source (mon compte, depuis mon téléphone, compte Xtream, playlist M3U,
    /// démonstration). Ouverte depuis l'app (« Changer de source »), elle est annulable : la source en place
    /// ne change que si la nouvelle fonctionne.
    /// </summary>
    public sealed partial class SetupPage : TvPage
    {
        /// <summary>Paramètre d'ouverture : ajout d'une source depuis l'app, annulable.</summary>
        public const string AddMode = "add";

        /// <summary>Adresse montrée sur les captures (aucune page ouverte en essai).</summary>
        const string TestUrl = "http://192.168.1.20:8765/K7P2QX";

        enum PhoneStep { Starting, Waiting, Connecting, Failed, NoNetwork, CannotOpen, TooManyAttempts, Expired }

        readonly AppState app = AppState.Current;
        bool busy;
        bool adding;
        /// <summary>Connexion en cours : « Annuler » ou Ⓑ l'arrête (la source en place ne change pas).</summary>
        CancellationTokenSource connecting;
        PhoneLinkServer phone;
        int phoneGeneration;
        DispatcherTimer phoneHintTimer;

        public SetupPage()
        {
            InitializeComponent();
            // Entrée (clavier virtuel de la console, clavier du PC) : champ suivant, puis la connexion. Reçue même si
            // le champ l'a déjà traitée.
            foreach (var field in new UIElement[] { ServerBox, UserBox, PassBox, PlaylistBox, EpgBox })
                field.AddHandler(KeyDownEvent, new KeyEventHandler(OnFieldKeyDown), true);
            // Du champ « Identifiant », ⬇ va au mot de passe ; la case « Afficher » est au-dessus de lui, à droite
            UserBox.XYFocusDown = PassBox;
            PassBox.XYFocusUp = ShowPasswordCheck;
            ShowPasswordCheck.XYFocusDown = PassBox;
            ShowPasswordCheck.XYFocusUp = UserBox;
            // Sur PC : pas de console
            if (!app.ConsoleTexts)
            {
                WelcomeText.Text = Tr.T("La TV en direct, le guide des programmes, les films et les séries de ton abonnement IPTV, sur ton PC.",
                                        "Live TV, the TV guide, movies and series from your IPTV subscription, on your PC.");
                PrivacyText.Text = Tr.T("Tes identifiants restent chiffrés sur cet appareil.", "Your credentials stay encrypted on this device.");
                PhoneStep1.Text = Tr.T("Connecte ton téléphone au même Wi-Fi que ton PC.", "Connect your phone to the same Wi-Fi as your PC.");
            }
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            adding = e.Parameter as string == AddMode && app.Source != null;
            // « Mon compte » : inutile s'il est déjà la source en place
            EmbeddedChoice.Visibility = app.Embedded != null && !app.Embedded.Equals(app.Source) ? Visibility.Visible : Visibility.Collapsed;
            CancelChoice.Visibility = adding ? Visibility.Visible : Visibility.Collapsed;
            if (adding)
            {
                WelcomeTitle.Text = Tr.T("Changer de source", "Change source");
                WelcomeText.Text = app.ConsoleTexts
                    ? Tr.T("Ta source actuelle reste en place tant que la nouvelle ne fonctionne pas. Appuie sur Ⓑ pour annuler.",
                           "Your current source stays in place until the new one works. Press Ⓑ to cancel.")
                    : Tr.T("Ta source actuelle reste en place tant que la nouvelle ne fonctionne pas. Appuie sur Échap pour annuler.",
                           "Your current source stays in place until the new one works. Press Esc to cancel.");
                // Guide TV ajouté à la playlist en place : pas besoin de retaper son adresse
                if (KeepsPlaylist) PlaylistBox.PlaceholderText = Tr.T("Laisse vide pour garder ta playlist", "Leave empty to keep your playlist");
            }
            ShowChoices();
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            StopPhone();
        }

        /// <summary>« Annuler » ou Ⓑ pendant la connexion : elle s'arrête, rien ne change.</summary>
        void CancelConnect()
        {
            try { connecting?.Cancel(); }
            catch (Exception) { }
        }

        void OnCancelConnect(object sender, RoutedEventArgs e) => CancelConnect();

        /// <summary>Entrée dans un champ : le suivant, puis « Se connecter » (ou « Ajouter ») depuis le dernier.</summary>
        void OnFieldKeyDown(object sender, KeyRoutedEventArgs e)
        {
            // Vraie touche Entrée seulement (Ⓐ ouvre le clavier virtuel, il ne doit pas changer de champ)
            if (e.Key != Windows.System.VirtualKey.Enter || e.OriginalKey != Windows.System.VirtualKey.Enter || e.KeyStatus.WasKeyDown) return;
            e.Handled = true;
            if (ReferenceEquals(sender, ServerBox)) UserBox.Focus(FocusState.Keyboard);
            else if (ReferenceEquals(sender, UserBox)) PassBox.Focus(FocusState.Keyboard);
            else if (ReferenceEquals(sender, PlaylistBox)) EpgBox.Focus(FocusState.Keyboard);
            else if (ReferenceEquals(sender, PassBox))
            {
                XtreamConnect.Focus(FocusState.Keyboard);
                OnConnectXtream(XtreamConnect, null);
            }
            else if (ReferenceEquals(sender, EpgBox))
            {
                PlaylistConnect.Focus(FocusState.Keyboard);
                OnConnectPlaylist(PlaylistConnect, null);
            }
        }

        /// <summary>Un champ change : l'erreur affichée ne le concerne plus.</summary>
        void OnFieldChanged(object sender, TextChangedEventArgs e) => HideError();

        void OnPasswordChanged(object sender, RoutedEventArgs e) => HideError();

        void HideError() => ErrorText.Visibility = Visibility.Collapsed;

        void OnShowPassword(object sender, RoutedEventArgs e) =>
            PassBox.PasswordRevealMode = ShowPasswordCheck.IsChecked == true ? PasswordRevealMode.Visible : PasswordRevealMode.Hidden;

        public override void FocusDefault()
        {
            if (XtreamForm.Visibility == Visibility.Visible) ServerBox.Focus(FocusState.Keyboard);
            else if (PlaylistForm.Visibility == Visibility.Visible) PlaylistBox.Focus(FocusState.Keyboard);
            else if (PhoneForm.Visibility == Visibility.Visible) (PhoneRetry.Visibility == Visibility.Visible ? PhoneRetry : PhoneBack).Focus(FocusState.Keyboard);
            else if (EmbeddedChoice.Visibility == Visibility.Visible) EmbeddedChoice.Focus(FocusState.Keyboard);
            else PhoneChoice.Focus(FocusState.Keyboard);
        }

        public override bool HandleBack()
        {
            if (busy)
            {
                // Ⓑ pendant la connexion : elle est annulée, on reste sur le formulaire
                CancelConnect();
                return true;
            }
            if (Choices.Visibility == Visibility.Visible)
            {
                // Changement de source annulé : retour dans l'app, rien n'a changé
                if (!adding) return false;
                ShellPage.Current?.CancelAddSource();
                return true;
            }
            ShowChoices();
            FocusDefault();
            return true;
        }

        void ShowChoices()
        {
            StopPhone();
            Presentation.Visibility = Visibility.Visible;
            Choices.Visibility = Visibility.Visible;
            XtreamForm.Visibility = Visibility.Collapsed;
            PlaylistForm.Visibility = Visibility.Collapsed;
            PhoneForm.Visibility = Visibility.Collapsed;
            ErrorText.Visibility = Visibility.Collapsed;
        }

        void ShowForm(FrameworkElement form)
        {
            Choices.Visibility = Visibility.Collapsed;
            Presentation.Visibility = form == PhoneForm ? Visibility.Collapsed : Visibility.Visible;
            form.Visibility = Visibility.Visible;
            ErrorText.Visibility = Visibility.Collapsed;
            Tv.Later(FocusDefault);
        }

        void OnXtream(object sender, RoutedEventArgs e) => ShowForm(XtreamForm);

        void OnPlaylist(object sender, RoutedEventArgs e) => ShowForm(PlaylistForm);

        void OnBackToChoices(object sender, RoutedEventArgs e) => HandleBack();

        void OnCancelAdd(object sender, RoutedEventArgs e)
        {
            if (!busy) ShellPage.Current?.CancelAddSource();
        }

        async void OnEmbedded(object sender, RoutedEventArgs e)
        {
            if (app.Embedded != null) await ConnectAsync(app.Embedded, EmbeddedChoice);
        }

        async void OnDemo(object sender, RoutedEventArgs e) => await ConnectAsync(Source.Demo, DemoChoice);

        async void OnConnectXtream(object sender, RoutedEventArgs e)
        {
            // Lien complet de playlist Xtream collé dans « Serveur » : identifiants repris du lien
            var account = XtreamAccount.FromPlaylistUrl(ServerBox.Text)
                          ?? new XtreamAccount(ServerBox.Text, UserBox.Text, PassBox.Password);
            if (!account.IsComplete)
            {
                ShowError(Tr.T("Remplis le serveur, l’identifiant et le mot de passe.", "Fill in the server, username and password."));
                return;
            }
            await ConnectAsync(Source.Xtream(account), XtreamConnect);
        }

        /// <summary>Changement de source depuis une playlist : son adresse laissée vide la garde, avec un autre guide TV.</summary>
        bool KeepsPlaylist => adding && app.Source?.Kind == SourceKind.Playlist;

        async void OnConnectPlaylist(object sender, RoutedEventArgs e)
        {
            var url = (PlaylistBox.Text ?? "").Trim();
            if (url.Length == 0 && KeepsPlaylist)
            {
                if (string.IsNullOrWhiteSpace(EpgBox.Text))
                {
                    ShowError(Tr.T("Indique l’adresse de la playlist, ou celle du guide TV.", "Enter the playlist URL, or the TV guide URL."));
                    return;
                }
                await ConnectAsync(Source.Playlist(app.Source.PlaylistUrl, EpgBox.Text), PlaylistConnect);
                return;
            }
            if (url.Length == 0)
            {
                ShowError(Tr.T("Indique l’adresse de la playlist.", "Enter the playlist URL."));
                return;
            }
            if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                url = "http://" + url;
            // Playlist d'un serveur Xtream : on passe par l'API (plus rapide, guide TV inclus)
            var xtream = XtreamAccount.FromPlaylistUrl(url);
            var source = xtream != null ? Source.Xtream(xtream) : Source.Playlist(url, EpgBox.Text);
            await ConnectAsync(source, PlaylistConnect);
        }

        async Task ConnectAsync(Source source, Control from)
        {
            if (busy) return;
            busy = true;
            var cancel = new CancellationTokenSource();
            connecting = cancel;
            ErrorText.Visibility = Visibility.Collapsed;
            BusyPanel.Visibility = Visibility.Visible;
            BusyRing.IsActive = true;
            BusyText.Text = source.Kind == SourceKind.Playlist ? Tr.T("Chargement de la playlist…", "Loading playlist…") : Tr.T("Connexion…", "Connecting…");
            try
            {
                await app.ConnectAsync(source, cancel: cancel.Token);
            }
            catch (OperationCanceledException)
            {
                // Annulée : le formulaire reste tel quel, sans message (le focus quitte « Annuler », qui disparaît)
                from?.Focus(FocusState.Keyboard);
            }
            catch (Exception ex)
            {
                ShowError(FluxException.MessageOf(ex));
                from?.Focus(FocusState.Keyboard);
            }
            finally
            {
                if (ReferenceEquals(connecting, cancel)) connecting = null;
                busy = false;
                BusyRing.IsActive = false;
                BusyPanel.Visibility = Visibility.Collapsed;
            }
        }

        void ShowError(string text)
        {
            ErrorText.Text = text;
            ErrorText.Visibility = Visibility.Visible;
        }

        // ───────────────────────────── Depuis mon téléphone ─────────────────────────────

        void OnPhone(object sender, RoutedEventArgs e)
        {
            ShowForm(PhoneForm);
            StartPhone();
        }

        void OnPhoneRetry(object sender, RoutedEventArgs e)
        {
            StartPhone();
            PhoneBack.Focus(FocusState.Keyboard);
        }

        /// <summary>Captures d'écran : le QR code d'une adresse type, sans ouvrir de page (avec l'aide, si demandé).</summary>
        public void ShowPhoneForTest(bool hint = false)
        {
            ShowForm(PhoneForm);
            DrawQr(TestUrl);
            SetPhoneStep(PhoneStep.Waiting);
            if (hint) ShowPhoneHint();
        }

        /// <summary>Ouvre la page du téléphone (un nouveau code à chaque fois) et affiche son QR code.</summary>
        async void StartPhone()
        {
            StopPhone();
            int generation = phoneGeneration;
            SetPhoneStep(PhoneStep.Starting);
            PhoneLinkServer server = null;
            bool failed = false;
            try
            {
                server = await PhoneLinkServer.StartAsync();
            }
            catch (Exception ex)
            {
                failed = true;
                Journal.Write("Téléphone\u00A0: page impossible à ouvrir\u00A0: " + ex.Message);
            }
            // Retour, ou autre essai, pendant l'ouverture : cette page-là ne sert plus
            if (generation != phoneGeneration || PhoneForm.Visibility != Visibility.Visible)
            {
                server?.Stop();
                return;
            }
            if (server == null)
            {
                SetPhoneStep(failed ? PhoneStep.CannotOpen : PhoneStep.NoNetwork);
                return;
            }
            phone = server;
            var dispatcher = Dispatcher;
            server.SourceReceived += s => _ = dispatcher.RunAsync(CoreDispatcherPriority.Normal, () => OnPhoneSource(server, s));
            server.Ended += reason => _ = dispatcher.RunAsync(CoreDispatcherPriority.Normal, () => OnPhoneEnded(server, reason));
            DrawQr(server.Url);
            SetPhoneStep(PhoneStep.Waiting);
            // Toujours rien au bout de 45 secondes : la raison la plus courante est affichée
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(45) };
            timer.Tick += (sender, args) =>
            {
                timer.Stop();
                if (server == phone && !server.Link.Visited && server.Link.State == PhoneLinkState.Waiting) ShowPhoneHint();
            };
            phoneHintTimer = timer;
            timer.Start();
        }

        void ShowPhoneHint()
        {
            PhoneHint.Text = (app.ConsoleTexts
                                 ? Tr.T("Le téléphone n’arrive pas à ouvrir la page\u00A0? Vérifie qu’il est sur le même Wi-Fi que la console, et pas en 4G ou 5G.",
                                        "Your phone can’t open the page? Make sure it’s on the same Wi-Fi as the console, not on 4G or 5G.")
                                 : Tr.T("Le téléphone n’arrive pas à ouvrir la page\u00A0? Vérifie qu’il est sur le même Wi-Fi que le PC, et pas en 4G ou 5G.",
                                        "Your phone can’t open the page? Make sure it’s on the same Wi-Fi as the PC, not on 4G or 5G."))
                             + (Device.IsXbox ? "" : " " + Tr.T("Sur PC, le réseau Wi-Fi doit aussi être «\u00A0Privé\u00A0» dans les paramètres de Windows.",
                                                                "On a PC, the Wi-Fi network must also be set to “Private” in Windows settings."));
            PhoneHint.Visibility = Visibility.Visible;
        }

        /// <summary>
        /// Ferme la page du téléphone. Si la source vient d'être ajoutée depuis le téléphone, elle reste
        /// ouverte quelques secondes : le téléphone a le temps d'afficher « C'est fait ».
        /// </summary>
        void StopPhone()
        {
            phoneGeneration++;
            phoneHintTimer?.Stop();
            phoneHintTimer = null;
            var server = phone;
            phone = null;
            if (server == null) return;
            var state = server.Link.State;
            if (state == PhoneLinkState.Connecting || state == PhoneLinkState.Connected) server.StopAfter(TimeSpan.FromSeconds(12));
            else server.Stop();
        }

        async void OnPhoneSource(PhoneLinkServer server, Source source)
        {
            if (server != phone)
            {
                server.Link.Report(PhoneLinkState.Failed, Tr.T("La télé a quitté cet écran\u00A0: scanne à nouveau le QR code.", "The TV left this screen: scan the QR code again."));
                return;
            }
            if (busy)
            {
                server.Link.Report(PhoneLinkState.Failed, app.ConsoleTexts
                    ? Tr.T("La console est occupée\u00A0: réessaie dans un instant.", "The console is busy: try again in a moment.")
                    : Tr.T("Le PC est occupé\u00A0: réessaie dans un instant.", "The PC is busy: try again in a moment."));
                return;
            }
            busy = true;
            var cancel = new CancellationTokenSource();
            connecting = cancel;
            SetPhoneStep(PhoneStep.Connecting);
            try
            {
                // Source acceptée : le téléphone affiche « C'est fait », la console passe à l'accueil
                await app.ConnectAsync(source, () => server.Link.Report(PhoneLinkState.Connected), cancel.Token);
                server.StopAfter(TimeSpan.FromSeconds(12));
            }
            catch (OperationCanceledException)
            {
                // Annulée à la manette (Ⓑ) : le téléphone peut renvoyer ses infos, la télé l'attend toujours
                server.Link.Report(PhoneLinkState.Failed, app.ConsoleTexts
                    ? Tr.T("Connexion annulée sur la télé. Tu peux renvoyer tes infos.", "Connection cancelled on the TV. You can send your details again.")
                    : Tr.T("Connexion annulée sur le PC. Tu peux renvoyer tes infos.", "Connection cancelled on the PC. You can send your details again."));
                if (server == phone) SetPhoneStep(PhoneStep.Waiting);
            }
            catch (Exception ex)
            {
                var message = FluxException.MessageOf(ex);
                server.Link.Report(PhoneLinkState.Failed, message);
                if (server == phone) SetPhoneStep(PhoneStep.Failed, message);
            }
            finally
            {
                if (ReferenceEquals(connecting, cancel)) connecting = null;
                busy = false;
            }
        }

        void OnPhoneEnded(PhoneLinkServer server, PhoneLinkEnd reason)
        {
            if (server != phone) return;
            phone = null;
            bool focusInside = FocusManager.GetFocusedElement() == PhoneBack;
            SetPhoneStep(reason == PhoneLinkEnd.TooManyAttempts ? PhoneStep.TooManyAttempts : PhoneStep.Expired);
            if (focusInside) PhoneRetry.Focus(FocusState.Keyboard);
        }

        void SetPhoneStep(PhoneStep step, string message = null)
        {
            bool open = step == PhoneStep.Waiting || step == PhoneStep.Connecting || step == PhoneStep.Failed;
            bool working = step == PhoneStep.Starting || step == PhoneStep.Waiting || step == PhoneStep.Connecting;
            PhoneRing.IsActive = working;
            PhoneRing.Visibility = working ? Visibility.Visible : Visibility.Collapsed;
            PhoneRetry.Visibility = open || step == PhoneStep.Starting ? Visibility.Collapsed : Visibility.Visible;
            PhoneRetry.Content = step == PhoneStep.NoNetwork || step == PhoneStep.CannotOpen ? Tr.T("Réessayer", "Try again") : Tr.T("Nouveau QR code", "New QR code");
            // Page fermée : QR code estompé (plus personne ne le scanne), adresse masquée
            QrCard.Visibility = step == PhoneStep.NoNetwork || step == PhoneStep.CannotOpen ? Visibility.Collapsed : Visibility.Visible;
            QrCard.Opacity = open ? 1 : step == PhoneStep.Starting ? 0 : 0.18;
            PhoneAddress.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            if (step != PhoneStep.Waiting) PhoneHint.Visibility = Visibility.Collapsed;
            PhoneStatus.Foreground = (Brush)Application.Current.Resources[step == PhoneStep.Failed || !open && !working ? "ErrorBrush" : "TextDimBrush"];
            switch (step)
            {
                case PhoneStep.Starting:
                    PhoneStatus.Text = Tr.T("Préparation du QR code…", "Preparing the QR code…");
                    break;
                case PhoneStep.Waiting:
                    PhoneStatus.Text = Tr.T("En attente de ton téléphone…", "Waiting for your phone…");
                    break;
                case PhoneStep.Connecting:
                    PhoneStatus.Text = Tr.T("Infos reçues\u00A0: connexion à ton abonnement…", "Details received: connecting to your subscription…");
                    break;
                case PhoneStep.Failed:
                    PhoneStatus.Text = message + " " + Tr.T("Tu peux corriger sur ton téléphone.", "You can fix it on your phone.");
                    break;
                case PhoneStep.NoNetwork:
                    PhoneStatus.Text = app.ConsoleTexts
                        ? Tr.T("Ta console n’est connectée à aucun réseau local. Branche-la en Wi-Fi ou par câble, puis réessaie.",
                               "Your console isn’t connected to a local network. Connect it with Wi-Fi or a cable, then try again.")
                        : Tr.T("Ton PC n’est connecté à aucun réseau local. Connecte-le en Wi-Fi ou par câble, puis réessaie.",
                               "Your PC isn’t connected to a local network. Connect it with Wi-Fi or a cable, then try again.");
                    break;
                case PhoneStep.CannotOpen:
                    PhoneStatus.Text = app.ConsoleTexts
                        ? Tr.T("La console n’a pas pu ouvrir la page pour le téléphone. Réessaie, ou ajoute ta source avec la manette.",
                               "The console couldn’t open the page for your phone. Try again, or add your source with the controller.")
                        : Tr.T("Le PC n’a pas pu ouvrir la page pour le téléphone. Réessaie, ou ajoute ta source au clavier.",
                               "The PC couldn’t open the page for your phone. Try again, or add your source with the keyboard.");
                    break;
                case PhoneStep.TooManyAttempts:
                    PhoneStatus.Text = Tr.T("Page fermée\u00A0: trop d’essais avec un mauvais code. Affiche un nouveau QR code pour recommencer.",
                                            "Page closed: too many tries with a wrong code. Show a new QR code to start again.");
                    break;
                case PhoneStep.Expired:
                    PhoneStatus.Text = Tr.T("Page fermée au bout de 15 minutes. Affiche un nouveau QR code pour recommencer.",
                                            "Page closed after 15 minutes. Show a new QR code to start again.");
                    break;
            }
        }

        /// <summary>
        /// QR code net à l'écran : chaque module fait un nombre entier de pixels réels, et l'image est
        /// affichée à sa taille exacte (aucun lissage qui gênerait la lecture).
        /// </summary>
        void DrawQr(string url)
        {
            PhoneUrl.Text = url;
            var qr = QrCode.Encode(url, QrCode.Correction.M);
            double scale = DisplayInformation.GetForCurrentView().RawPixelsPerViewPixel;
            if (scale <= 0) scale = 1;
            if (!Device.IsXbox)
            {
                // Sur PC, l'interface télé (960 × 540) est mise à l'échelle de la fenêtre
                var window = Window.Current.Bounds;
                if (window.Width > 0 && window.Height > 0) scale *= Math.Min(window.Width / 960, window.Height / 540);
            }
            double box = QrCard.Width - QrCard.Padding.Left - QrCard.Padding.Right;
            const int quiet = 2;   // + la marge blanche de la carte : zone claire d'au moins 4 modules
            int modules = qr.Size + 2 * quiet;
            int px = Math.Max(1, (int)Math.Floor(box * scale / modules));
            int size = px * modules;
            var pixels = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
            {
                int my = y / px - quiet;
                for (int x = 0; x < size; x++)
                {
                    int mx = x / px - quiet;
                    byte v = mx >= 0 && my >= 0 && mx < qr.Size && my < qr.Size && qr[mx, my] ? (byte)0 : (byte)255;
                    int i = (y * size + x) * 4;
                    pixels[i] = v;
                    pixels[i + 1] = v;
                    pixels[i + 2] = v;
                    pixels[i + 3] = 255;
                }
            }
            var bitmap = new WriteableBitmap(size, size);
            using (var stream = bitmap.PixelBuffer.AsStream()) stream.Write(pixels, 0, pixels.Length);
            bitmap.Invalidate();
            QrImage.Source = bitmap;
            QrImage.Width = size / scale;
            QrImage.Height = size / scale;
        }
    }
}
