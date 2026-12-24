using System;
using System.Threading;
using System.Threading.Tasks;
using FluxTV.Core;
using FluxTV.Services;
using FluxTV.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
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

        readonly AppState app = AppState.Current;
        bool busy;
        bool adding;
        /// <summary>Connexion en cours : « Annuler » ou Ⓑ l'arrête (la source en place ne change pas).</summary>
        CancellationTokenSource connecting;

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
            }
            PhoneForm.SourceReceived += OnPhoneSource;
            PhoneForm.BackRequested += () => HandleBack();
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
            PhoneForm.Stop();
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
            else if (PhoneForm.Visibility == Visibility.Visible) PhoneForm.FocusDefault();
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
            PhoneForm.Stop();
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
            PhoneForm.Start(PhoneLinkPurpose.Source);
        }

        /// <summary>Captures d'écran : le QR code d'une adresse type, sans ouvrir de page (avec l'aide, si demandé).</summary>
        public void ShowPhoneForTest(bool help = false)
        {
            ShowForm(PhoneForm);
            PhoneForm.ShowForTest(PhoneLinkPurpose.Source, help);
        }

        async void OnPhoneSource(PhoneLinkServer server, Source source)
        {
            if (!PhoneForm.IsCurrent(server))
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
            PhoneForm.Show(PhoneScreen.Step.Working, Tr.T("Infos reçues\u00A0: connexion à ton abonnement…", "Details received: connecting to your subscription…"));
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
                if (PhoneForm.IsCurrent(server)) PhoneForm.Show(PhoneScreen.Step.Waiting);
            }
            catch (Exception ex)
            {
                var message = FluxException.MessageOf(ex);
                server.Link.Report(PhoneLinkState.Failed, message);
                if (PhoneForm.IsCurrent(server)) PhoneForm.Show(PhoneScreen.Step.Failed, message + " " + Tr.T("Tu peux corriger sur ton téléphone.", "You can fix it on your phone."));
            }
            finally
            {
                if (ReferenceEquals(connecting, cancel)) connecting = null;
                busy = false;
            }
        }
    }
}
