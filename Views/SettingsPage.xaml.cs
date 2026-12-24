using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using FluxTV.Core;
using FluxTV.Services;
using FluxTV.UI;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Navigation;

namespace FluxTV.Views
{
    /// <summary>Réglages : source, langue, lecture, direct, contrôle parental, données, aide de la manette, version.</summary>
    public sealed partial class SettingsPage : TvPage
    {
        static readonly string[] Formats = { "auto", "m3u8", "ts" };
        /// <summary>Mémoire tampon du direct, en secondes (0 : celle du flux).</summary>
        static readonly int[] Buffers = { 0, 3, 8, 15 };

        readonly AppState app = AppState.Current;
        bool loading;
        bool confirmRemove;
        bool confirmClearHistory;
        bool confirmClearFavorites;
        bool checkingAccount;
        bool focusLanguage;
        bool buying;
        bool rating;
        bool refreshing;
        /// <summary>Pavé du code parental ouvert depuis cette page (une demande à la fois).</summary>
        bool pinBusy;
        /// <summary>Lignes affichées des catégories masquées : leurs clés et leurs boutons « Réafficher », dans l'ordre.</summary>
        readonly List<string> hiddenKeys = new List<string>();
        readonly List<Button> hiddenButtons = new List<Button>();
        /// <summary>Contenu de la liste affichée (clés et noms) : elle n'est refaite que s'il change (le focus y reste).</summary>
        string hiddenShown;

        public SettingsPage()
        {
            InitializeComponent();
            NavigationCacheMode = NavigationCacheMode.Required;
            VersionText.Text = (app.ConsoleTexts ? Tr.T("FluxTV Player pour Xbox · version ", "FluxTV Player for Xbox · version ") : Tr.T("FluxTV Player · version ", "FluxTV Player · version "))
                               + AppInfo.Version;
            // Crédits des films, séries et chaînes de la démonstration (tous les films, pas seulement les deux premiers)
            DemoCredits.Text = Demo.Credits;
            StreamCredits.Text = Demo.StreamCredits;
            if (!app.ConsoleTexts)
            {
                // Sur PC : pas de console, pas de fréquence de télé à adapter, et les touches du clavier
                RefreshRatePanel.Visibility = Visibility.Collapsed;
                PrivacyText.Text = Tr.T("Tes identifiants restent chiffrés sur cet appareil.", "Your credentials stay encrypted on this device.");
                DataText.Text = Tr.T("Favoris, reprises et historique restent uniquement sur cet appareil.", "Favorites, resume points and history stay on this device only.");
                ConfirmText.Text = Tr.T("Appuie encore sur «\u00A0Supprimer la source\u00A0» pour confirmer\u00A0: la source et ses listes seront effacées de cet appareil, tu reviendras à l’écran de bienvenue. Tes favoris et tes reprises sont gardés et reviendront avec elle.",
                                        "Press “Remove source” again to confirm: the source and its lists will be erased from this device and you’ll go back to the welcome screen. Your favorites and progress are kept and will come back with it.");
                FileBackup.Visibility = Visibility.Visible;
                ControllerTitle.Text = Tr.T("MANETTE ET CLAVIER", "CONTROLLER AND KEYBOARD");
                KeyboardText.Visibility = Visibility.Visible;
            }
            var language = Lang.Current;
            FrenchMark.Visibility = language == Lang.Fr ? Visibility.Visible : Visibility.Collapsed;
            EnglishMark.Visibility = language == Lang.En ? Visibility.Visible : Visibility.Collapsed;
            PortugueseMark.Visibility = language == Lang.Pt ? Visibility.Visible : Visibility.Collapsed;
            // Langue choisie visible de loin : pastille teintée et liserée d'accent, en plus de la coche
            var chosen = LanguageButton(language);
            chosen.Background = Palette.AccentSoft;
            chosen.BorderBrush = Palette.AccentBright;
            chosen.BorderThickness = new Thickness(1.5);
            app.AccountChanged += () => { if (IsLoaded) Fill(); };
            app.SourceChanged += () => { if (IsLoaded) Fill(); };
            Loaded += (s, e) =>
            {
                confirmRemove = false;
                ConfirmText.Visibility = Visibility.Collapsed;
                confirmClearHistory = confirmClearFavorites = false;
                ClearConfirmText.Visibility = Visibility.Collapsed;
                Fill();
                Support.Changed += FillSupport;
                FillSupport();
            };
            Unloaded += (s, e) => Support.Changed -= FillSupport;
            RemoveButton.LostFocus += (s, e) =>
            {
                confirmRemove = false;
                ConfirmText.Visibility = Visibility.Collapsed;
            };
            // Effacement des données : la confirmation ne vaut que tant que le focus reste sur le bouton
            ClearHistoryButton.LostFocus += (s, e) => ResetClearConfirm();
            ClearFavoritesButton.LostFocus += (s, e) => ResetClearConfirm();
        }

        public override void FocusDefault()
        {
            if (focusLanguage)
            {
                focusLanguage = false;
                LanguageButton(Lang.Current).Focus(FocusState.Keyboard);
                return;
            }
            RefreshButton.Focus(FocusState.Keyboard);
        }

        /// <summary>Ⓑ pendant que le pavé du code parental est ouvert (ou juste refermé par ce même appui) : pour le pavé.</summary>
        public override bool HandleBack() => PinPad.HandleBack();

        /// <summary>Retour sur les réglages après un changement de langue : le focus revient sur le choix de langue.</summary>
        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            focusLanguage = e.Parameter as string == "language";
        }

        void OnChoices(object sender, RoutedEventArgs e) => ChoicesPanel.Show();

        void OnFrench(object sender, RoutedEventArgs e) => App.ChangeLanguage(Lang.Fr);

        void OnEnglish(object sender, RoutedEventArgs e) => App.ChangeLanguage(Lang.En);

        void OnPortuguese(object sender, RoutedEventArgs e) => App.ChangeLanguage(Lang.Pt);

        /// <summary>Pastille d'une langue (« fr », « en » ou « pt »).</summary>
        Button LanguageButton(string code) => code == Lang.En ? EnglishButton : code == Lang.Pt ? PortugueseButton : FrenchButton;

        void OnTopFocus(object sender, RoutedEventArgs e) => Scroller.ChangeView(null, 0, null);

        void OnBottomFocus(object sender, RoutedEventArgs e) => Scroller.ChangeView(null, Scroller.ScrollableHeight, null);

        void OnAssistance(object sender, RoutedEventArgs e) => AssistanceScreen.Show();

        async void OnCredits(object sender, RoutedEventArgs e)
        {
            var show = Credits.Visibility != Visibility.Visible;
            Credits.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            CreditsLabel.Text = show ? Tr.T("Masquer les crédits", "Hide credits") : Tr.T("Crédits et licences", "Credits and licenses");
            if (!show) return;
            // Après le défilement dû au focus : la page descend tout en bas, les crédits et le bas de leur carte
            // entiers à l'écran (pas collés au bord)
            await Task.Delay(200);
            Scroller.UpdateLayout();
            Scroller.ChangeView(null, Scroller.ScrollableHeight, null);
        }

        /// <summary>Captures automatiques : crédits affichés.</summary>
        public void ShowCreditsForTest()
        {
            CreditsButton.Focus(FocusState.Keyboard);
            OnCredits(null, null);
        }

        /// <summary>Captures automatiques : écran d'ambiance (carte « Accueil ») ou sous-titres (carte « Lecture ») au milieu.</summary>
        public void ShowSectionForTest(bool home)
        {
            var control = home ? (Control)AmbientSwitch : SubtitleSizeButton;
            control.Focus(FocusState.Keyboard);
            control.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.5, AnimationDesired = false });
        }

        /// <summary>Captures automatiques : carte « Soutenir FluxTV » au milieu de l'écran.</summary>
        public void ShowSupportForTest()
        {
            FillSupport();
            if (Support.Owned) GoldSwitch.Focus(FocusState.Keyboard);
            else SupportButton.Focus(FocusState.Keyboard);
            SupportCard.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.5, AnimationDesired = false });
        }

        // ───────────────────────────── Pack Soutien ─────────────────────────────

        /// <summary>Carte « Soutenir FluxTV » : proposition du Pack Soutien, ou remerciement et choix du thème Or.</summary>
        async void FillSupport()
        {
            var owned = Support.Owned;
            SupportTitle.Text = owned ? Tr.T("Merci pour ton soutien\u00A0!", "Thank you for your support!") : Tr.T("Pack Soutien", "Supporter Pack");
            SupportText.Text = owned
                ? Tr.T("Le thème Or et le badge Soutien sont à toi, pour toujours, sur toutes tes consoles et tous\u00A0tes\u00A0PC.",
                    "The Gold theme and the Supporter badge are yours, forever, on all your consoles and\u00A0PCs.")
                : Tr.T("FluxTV est gratuit et le restera. Si l’app te plaît, le Pack Soutien aide à la faire vivre. En remerciement, il débloque le thème Or et le badge Soutien.",
                    "FluxTV is free and will stay free. If you enjoy the app, the Supporter Pack helps keep it going. As a thank-you, it unlocks the Gold theme and the Supporter badge.");
            SupportButton.Visibility = owned ? Visibility.Collapsed : Visibility.Visible;
            GoldSwitch.Visibility = owned ? Visibility.Visible : Visibility.Collapsed;
            loading = true;
            GoldSwitch.IsOn = Support.GoldTheme;
            loading = false;
            if (owned) return;
            SupportLabel.Text = Tr.T("Soutenir FluxTV", "Support FluxTV");
            // Prix dans la monnaie du compte, dès que le Store répond
            var price = await Support.PriceAsync();
            if (price != null && !Support.Owned) SupportLabel.Text = Tr.T("Soutenir FluxTV · ", "Support FluxTV · ") + price;
        }

        async void OnSupport(object sender, RoutedEventArgs e)
        {
            if (buying) return;
            buying = true;
            var result = await Support.BuyAsync();
            buying = false;
            switch (result)
            {
                case SupportResult.Done:
                    app.Toast(Tr.T("Merci\u00A0! Le thème Or est activé.", "Thank you! The Gold theme is on."));
                    GoldSwitch.Focus(FocusState.Keyboard);
                    break;
                case SupportResult.Network:
                    app.Toast(Tr.T("Pas de connexion au Microsoft Store. Réessaie dans un instant.", "Can’t reach the Microsoft Store. Try again in a moment."));
                    break;
                case SupportResult.Unavailable:
                    app.Toast(Tr.T("Le Pack Soutien n’est pas disponible pour le moment.", "The Supporter Pack isn’t available right now."));
                    break;
                case SupportResult.Error:
                    app.Toast(Tr.T("L’achat n’a pas abouti. Réessaie plus tard.", "The purchase didn’t go through. Try again later."));
                    break;
            }
        }

        /// <summary>« Noter FluxTV » : fenêtre de note du Microsoft Store (l'invitation ne sera plus proposée).</summary>
        async void OnRate(object sender, RoutedEventArgs e)
        {
            if (rating) return;
            rating = true;
            Rating.MarkAsked();
            var message = Rating.MessageOf(await Rating.RateAsync(), true);
            rating = false;
            if (message != null) app.Toast(message);
        }

        void OnGoldToggled(object sender, RoutedEventArgs e)
        {
            if (loading) return;
            Support.GoldTheme = GoldSwitch.IsOn;
        }

        void Fill()
        {
            loading = true;
            var s = app.Source;
            var guideError = app.Repo?.LastGuideError;
            SetLine(UserDetail, s?.Kind == SourceKind.Xtream ? Tr.T("Identifiant\u00A0: ", "Username: ") + s.Account.Username : "");
            CheckAccountButton.Visibility = s?.Kind == SourceKind.Xtream ? Visibility.Visible : Visibility.Collapsed;
            if (s == null)
            {
                SourceTitle.Text = Tr.T("Aucune source", "No source");
                SourceDetail.Text = "";
                SetLine(AccountDetail, "");
                SetLine(ConnectionsDetail, "");
                guideError = null;
            }
            else
            {
                switch (s.Kind)
                {
                    case SourceKind.Xtream:
                        SourceGlyph.Text = "";
                        SourceTitle.Text = ReferenceEquals(s, app.Embedded) || s.Equals(app.Embedded) ? Tr.T("Mon compte", "My account") : Tr.T("Compte Xtream", "Xtream account");
                        SourceDetail.Text = Tr.T("Serveur\u00A0: ", "Server: ") + s.DisplayName;
                        break;
                    case SourceKind.Playlist:
                        SourceGlyph.Text = "";
                        SourceTitle.Text = Tr.T("Playlist M3U", "M3U playlist");
                        SourceDetail.Text = Tr.T("Adresse\u00A0: ", "Address: ") + s.DisplayName
                            + (s.EpgUrl == null ? "" : guideError == null ? Tr.T(" · guide TV ajouté", " · TV guide added") : Tr.T(" · guide TV indisponible", " · TV guide unavailable"));
                        break;
                    default:
                        SourceGlyph.Text = "";
                        SourceTitle.Text = Tr.T("Démonstration", "Demo");
                        SourceDetail.Text = Tr.T("Chaînes et films libres de droits, pour essayer l’app.", "Free-licensed channels and movies, to try the app.");
                        break;
                }
                SetLine(AccountDetail, ExpiryLine());
                SetLine(ConnectionsDetail, ConnectionsLine());
            }
            // Guide en panne, ou playlist qui n'en a pas : dit ici, avec quoi faire
            var guideLine = guideError != null ? Tr.T("Guide TV\u00A0: ", "TV guide: ") + guideError
                : s?.Kind == SourceKind.Playlist && app.Repo?.NoGuide == true
                    ? Tr.T("Guide TV\u00A0: aucun. Ajoute son adresse avec «\u00A0Changer de source\u00A0».", "TV guide: none. Add its URL with “Change source”.")
                : "";
            GuideDetail.Text = guideLine;
            GuideDetail.Visibility = guideLine.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            // Abonnement expiré ou refusé : expliqué ici, « Changer de source » juste en dessous
            var problem = s == null ? null : app.AccountProblem;
            ProblemText.Text = problem ?? "";
            ProblemPanel.Visibility = problem == null ? Visibility.Collapsed : Visibility.Visible;
            EmbeddedButton.Visibility = app.Embedded != null && !app.Embedded.Equals(s) ? Visibility.Visible : Visibility.Collapsed;
            RemoveButton.Visibility = s == null ? Visibility.Collapsed : Visibility.Visible;

            ChoicesTitle.Visibility = ChoicesCard.Visibility = RemoveButton.Visibility;
            ChoicesSummary.Text = Countries.Summary(app.Choices.Countries)
                + (app.Choices.HasAnyOrder ? Tr.T(" · catégories dans ton ordre", " · categories in your order") : "");

            AutoplaySwitch.IsOn = app.Settings.AutoplayNext;
            AmbientSwitch.IsOn = app.Settings.AmbientScreen;
            RefreshRateSwitch.IsOn = app.Settings.MatchFrameRate;
            RefreshRateLiveSwitch.IsOn = app.Settings.MatchFrameRateLive;
            RefreshRateLivePanel.Visibility = RefreshRateSwitch.IsOn ? Visibility.Visible : Visibility.Collapsed;
            AdultSwitch.IsOn = app.Settings.HideAdult;
            FillParental();
            FillFormat();
            FillStart();
            FillBuffer();
            FillTracks();
            FillSubtitles();
            loading = false;
        }

        /// <summary>Ligne d'information : cachée quand elle est vide (pas d'espace laissé).</summary>
        static void SetLine(TextBlock line, string text)
        {
            line.Text = text ?? "";
            line.Visibility = line.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>« Expire le 12 octobre 2026 (dans 5 j) », « Abonnement expiré le 3 novembre 2026 », sans date de fin…</summary>
        string ExpiryLine()
        {
            var a = app.Account;
            if (a == null) return "";
            string line;
            if (a.Expiry is DateTimeOffset exp)
            {
                var date = Format.Date(exp);
                var days = a.DaysLeft(DateTimeOffset.UtcNow) ?? 0;
                if (exp <= DateTimeOffset.UtcNow) line = Tr.T("Abonnement expiré le " + date, "Subscription expired on " + date, "Assinatura expirada em " + date);
                else line = Tr.T("Expire le " + date + " (dans " + days + "\u00A0j)", "Expires on " + date + " (in " + days + (days == 1 ? " day)" : " days)"), "Expira em " + date + " (daqui a " + days + (days == 1 ? " dia)" : " dias)"));
            }
            else
            {
                line = Tr.T("Abonnement sans date de fin", "Subscription with no end date");
            }
            if (a.IsTrial) line += Tr.T(" · essai", " · trial");
            return line;
        }

        /// <summary>« 1 connexion utilisée sur 2 » (au moment de la dernière vérification du compte).</summary>
        string ConnectionsLine()
        {
            var a = app.Account;
            if (!(a?.MaxConnections is int max) || max <= 0) return "";
            if (!(a.ActiveConnections is int used))
                return Format.Count(max, "connexion simultanée", "connexions simultanées", "simultaneous connection", "simultaneous connections",
                    "conexão simultânea", "conexões simultâneas");
            return Tr.T(used + (used > 1 ? " connexions utilisées" : " connexion utilisée") + " sur " + max,
                        used + " of " + max + (max == 1 ? " connection" : " connections") + " in use",
                        used + " de " + max + (max == 1 ? " conexão em uso" : " conexões em uso"));
        }

        /// <summary>« Vérifier le compte » : le serveur est interrogé de nouveau, puis un message dit ce qu'il en est.</summary>
        async void OnCheckAccount(object sender, RoutedEventArgs e)
        {
            if (checkingAccount) return;
            checkingAccount = true;
            var repo = app.Repo;
            CheckAccountLabel.Text = Tr.T("Vérification…", "Checking…");
            string problem;
            try { problem = await app.RefreshAccountAsync(); }
            finally
            {
                checkingAccount = false;
                CheckAccountLabel.Text = Tr.T("Vérifier le compte", "Check account");
            }
            if (!ReferenceEquals(repo, app.Repo)) return;
            if (problem != null) app.Toast(problem);
            else if (app.Account?.Expiry is DateTimeOffset exp) app.Toast(Tr.T("Compte actif jusqu’au " + Format.Date(exp), "Account active until " + Format.Date(exp), "Conta ativa até " + Format.Date(exp)));
            else app.Toast(Tr.T("Compte actif", "Account active"));
        }

        // ───────────────────────────── Lecture, direct ─────────────────────────────

        /// <summary>« Au lancement » : l'accueil, ou la dernière chaîne regardée (après l'intro).</summary>
        void FillStart()
        {
            var last = app.Settings.StartOnLastChannel;
            StartText.Text = last ? Tr.T("Dernière chaîne regardée", "Last watched channel") : Tr.T("Accueil", "Home");
            StartDetail.Text = !last
                ? Tr.T("L’app s’ouvre sur l’accueil.", "The app opens on Home.")
                : app.ConsoleTexts
                    ? Tr.T("Après l’animation, la dernière chaîne regardée démarre. Ⓑ ramène à l’accueil.", "After the intro, the last watched channel starts. Ⓑ takes you to Home.")
                    : Tr.T("Après l’animation, la dernière chaîne regardée démarre. Échap ramène à l’accueil.", "After the intro, the last watched channel starts. Esc takes you to Home.");
        }

        void OnStartChoice(object sender, RoutedEventArgs e)
        {
            app.Settings.StartOnLastChannel = !app.Settings.StartOnLastChannel;
            FillStart();
        }

        void FillBuffer()
        {
            switch (app.Settings.LiveBufferSeconds)
            {
                case 3: BufferText.Text = Tr.T("Courte (3\u00A0s)", "Short (3\u00A0s)"); break;
                case 8: BufferText.Text = Tr.T("Normale (8\u00A0s)", "Normal (8\u00A0s)"); break;
                case 15: BufferText.Text = Tr.T("Longue (15\u00A0s)", "Long (15\u00A0s)"); break;
                default: BufferText.Text = Tr.T("Automatique", "Automatic"); break;
            }
        }

        /// <summary>Mémoire tampon suivante (prise en compte à la prochaine chaîne ouverte).</summary>
        void OnBuffer(object sender, RoutedEventArgs e)
        {
            var i = Array.IndexOf(Buffers, app.Settings.LiveBufferSeconds);
            app.Settings.LiveBufferSeconds = Buffers[(i + 1 + Buffers.Length) % Buffers.Length];
            FillBuffer();
        }

        /// <summary>Langues audio et sous-titres retenues par le lecteur (« Français », « Désactivés »…).</summary>
        void FillTracks()
        {
            var audio = app.Settings.PreferredAudioLanguage;
            var subtitles = app.Settings.PreferredSubtitleLanguage;
            var any = !string.IsNullOrEmpty(audio) || !string.IsNullOrEmpty(subtitles);
            TracksDetail.Text = any
                ? Tr.T("Audio\u00A0: ", "Audio: ") + TrackName(audio) + " · " + Tr.T("Sous-titres\u00A0: ", "Subtitles: ")
                  + (subtitles == "off" ? Tr.T("Désactivés", "Off") : TrackName(subtitles))
                : Tr.T("Pistes par défaut de chaque vidéo.", "Each video’s default tracks.");
            ResetTracksButton.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>« Taille : normale », « Fond : aucun » : les mêmes choix que dans les options du lecteur.</summary>
        void FillSubtitles()
        {
            SubtitleSizeText.Text = Tr.T("Taille\u00A0: ", "Size: ") + SubtitleSizes.Label(app.Settings.SubtitleSize).ToLower(Tr.Culture);
            SubtitleBackgroundText.Text = app.Settings.SubtitleBackground ? Tr.T("Fond\u00A0: sombre", "Background: dark") : Tr.T("Fond\u00A0: aucun", "Background: none");
        }

        void OnSubtitleSize(object sender, RoutedEventArgs e)
        {
            app.Settings.SubtitleSize = SubtitleSizes.Next(app.Settings.SubtitleSize);
            FillSubtitles();
        }

        void OnSubtitleBackground(object sender, RoutedEventArgs e)
        {
            app.Settings.SubtitleBackground = !app.Settings.SubtitleBackground;
            FillSubtitles();
        }

        static string TrackName(string code) =>
            string.IsNullOrEmpty(code) ? Tr.T("Par défaut", "Default") : Languages.Name(code) ?? code.Trim().ToUpperInvariant();

        void OnResetTracks(object sender, RoutedEventArgs e)
        {
            app.Settings.PreferredAudioLanguage = "";
            app.Settings.PreferredSubtitleLanguage = "";
            // Le bouton disparaît : le focus passe au réglage suivant (ou au précédent sur PC)
            if (!Tv.FocusControl(RefreshRateSwitch)) AutoplaySwitch.Focus(FocusState.Keyboard);
            FillTracks();
            app.Toast(Tr.T("Pistes par défaut rétablies", "Default tracks restored"));
        }

        // ───────────────────────────── Mes données ─────────────────────────────

        void OnPhoneBackup(object sender, RoutedEventArgs e) => _ = BackUpAsync(null, () =>
        {
            BackupScreen.Show();
            return Task.CompletedTask;
        });

        void OnSaveBackup(object sender, RoutedEventArgs e) => _ = BackUpAsync(Tr.T("La sauvegarde n’a pas pu être enregistrée. Réessaie.", "The backup couldn’t be saved. Try again."), async () =>
        {
            var picker = new FileSavePicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary, SuggestedFileName = Path.GetFileNameWithoutExtension(Backup.FileName) };
            picker.FileTypeChoices.Add(Tr.T("Sauvegarde FluxTV", "FluxTV backup"), new List<string> { ".json" });
            var file = await picker.PickSaveFileAsync();
            if (file == null) return;
            await FileIO.WriteTextAsync(file, app.MakeBackup());
            app.Toast(Tr.T("Sauvegarde enregistrée", "Backup saved"));
        });

        void OnOpenBackup(object sender, RoutedEventArgs e) => _ = BackUpAsync(Backup.Result(null), async () =>
        {
            var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.Downloads };
            picker.FileTypeFilter.Add(".json");
            picker.FileTypeFilter.Add(".txt");
            var file = await picker.PickSingleFileAsync();
            if (file == null) return;
            var tooBig = (await file.GetBasicPropertiesAsync()).Size > Backup.MaxBytes;
            app.Toast(Backup.Result(tooBig ? null : await app.RestoreBackupAsync((await FileIO.ReadBufferAsync(file)).ToArray())));
            FillTracks();
        });

        /// <summary>
        /// Sauvegarde ou restauration, après le code parental s'il existe ; une demande à la fois. <paramref name="failure"/> : à
        /// dire si le fichier n'a pas pu être écrit ou ouvert.
        /// </summary>
        async Task BackUpAsync(string failure, Func<Task> work)
        {
            if (pinBusy) return;
            pinBusy = true;
            try
            {
                if (await PinPad.AskAsync(Tr.T("Pour ouvrir la sauvegarde.", "To open the backup."))) await work();
            }
            catch (Exception ex)
            {
                Journal.Write("Sauvegarde : " + ex.GetType().Name);
                if (failure != null) app.Toast(failure);
            }
            finally { pinBusy = false; }
        }

        /// <summary>Captures d'écran : la carte « Mes données » au milieu de l'écran.</summary>
        public void ShowBackupForTest()
        {
            PhoneBackupButton.Focus(FocusState.Keyboard);
            BackupTitle.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.3, AnimationDesired = false });
        }

        void ResetClearConfirm()
        {
            confirmClearHistory = confirmClearFavorites = false;
            ClearConfirmText.Visibility = Visibility.Collapsed;
        }

        /// <summary>Deux appuis : « Continuer à regarder », dernières chaînes et reprises oubliés (les favoris restent).</summary>
        void OnClearHistory(object sender, RoutedEventArgs e)
        {
            if (!confirmClearHistory)
            {
                ResetClearConfirm();
                confirmClearHistory = true;
                ClearConfirmText.Text = Tr.T("Appuie encore pour confirmer\u00A0: «\u00A0Continuer à regarder\u00A0», les dernières chaînes et les reprises seront effacés. Les favoris restent.",
                                             "Press again to confirm: “Continue watching”, recent channels and resume points will be erased. Favorites are kept.");
                ClearConfirmText.Visibility = Visibility.Visible;
                return;
            }
            ResetClearConfirm();
            app.Library.ClearHistory();
            app.Toast(Tr.T("Historique et reprises effacés", "History and resume points cleared"));
        }

        /// <summary>Deux appuis : tous les favoris et les marques « vu » oubliés (l'historique reste).</summary>
        void OnClearFavorites(object sender, RoutedEventArgs e)
        {
            if (!confirmClearFavorites)
            {
                ResetClearConfirm();
                confirmClearFavorites = true;
                ClearConfirmText.Text = Tr.T("Appuie encore pour confirmer\u00A0: tous les favoris et les marques «\u00A0vu\u00A0» seront effacés. L’historique et les reprises restent.",
                                             "Press again to confirm: all favorites and “watched” marks will be erased. History and resume points are kept.");
                ClearConfirmText.Visibility = Visibility.Visible;
                return;
            }
            ResetClearConfirm();
            app.Library.ClearWatchedAndFavorites();
            app.Toast(Tr.T("Favoris et contenus vus effacés", "Favorites and watched items cleared"));
        }

        void FillFormat()
        {
            switch (app.Settings.LiveFormat)
            {
                case "m3u8":
                    FormatText.Text = "HLS (m3u8)";
                    FormatDetail.Text = app.ConsoleTexts
                        ? Tr.T("Le plus compatible avec le lecteur de la Xbox.", "The most compatible with the Xbox player.")
                        : Tr.T("Le plus compatible avec le lecteur de Windows.", "The most compatible with the Windows player.");
                    break;
                case "ts":
                    FormatText.Text = "MPEG-TS (ts)";
                    FormatDetail.Text = Tr.T("À essayer si une chaîne ne démarre pas en HLS.", "Try this if a channel doesn’t start in HLS.");
                    break;
                default:
                    FormatText.Text = Tr.T("Automatique (", "Automatic (") + (app.LiveExtension == "ts" ? "TS" : "HLS") + ")";
                    FormatDetail.Text = Tr.T("HLS quand le serveur le permet, sinon TS. En cas d’échec, l’autre format est essayé.",
                        "HLS when the server allows it, otherwise TS. If it fails, the other format is tried.");
                    break;
            }
        }

        void OnFormat(object sender, RoutedEventArgs e)
        {
            var i = Array.IndexOf(Formats, app.Settings.LiveFormat);
            app.Settings.LiveFormat = Formats[(i + 1 + Formats.Length) % Formats.Length];
            FillFormat();
        }

        void OnToggled(object sender, RoutedEventArgs e)
        {
            if (loading) return;
            app.Settings.AutoplayNext = AutoplaySwitch.IsOn;
            app.Settings.AmbientScreen = AmbientSwitch.IsOn;
            app.Settings.MatchFrameRate = RefreshRateSwitch.IsOn;
            app.Settings.MatchFrameRateLive = RefreshRateLiveSwitch.IsOn;
            // « Aussi pour le direct » n'a de sens que si la fréquence est adaptée
            RefreshRateLivePanel.Visibility = RefreshRateSwitch.IsOn ? Visibility.Visible : Visibility.Collapsed;
        }

        // ───────────────────────────── Contrôle parental ─────────────────────────────

        /// <summary>État du code (« Code actif » ou « Aucun code »), ses boutons, et les catégories masquées.</summary>
        void FillParental()
        {
            var has = app.Parental.HasPin;
            // Cadenas fermé ou ouvert
            PinGlyph.Text = has ? "" : "";
            PinTitle.Text = has ? Tr.T("Code actif", "PIN active") : Tr.T("Aucun code", "No PIN");
            PinDetail.Text = has
                ? Tr.T("Il est demandé pour changer ou supprimer la source, ouvrir la sauvegarde, afficher les contenus pour adultes, et masquer ou réafficher une catégorie.",
                       "It’s required to change or remove the source, open the backup, show adult content, and hide or unhide a category.")
                : Tr.T("Crée un code à 4 chiffres pour protéger la source, les contenus pour adultes et les catégories masquées.",
                       "Create a 4-digit PIN to protect the source, adult content and hidden categories.");
            PinCreateButton.Visibility = has ? Visibility.Collapsed : Visibility.Visible;
            PinChangeButton.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
            PinRemoveButton.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
            FillHidden();
        }

        /// <summary>Focus sur un bouton qui vient d'apparaître (mise en page faite d'abord, sinon juste après).</summary>
        static void FocusShown(Control c)
        {
            c.UpdateLayout();
            if (!c.Focus(FocusState.Keyboard)) Tv.Later(() => c.Focus(FocusState.Keyboard));
        }

        async void OnCreatePin(object sender, RoutedEventArgs e)
        {
            if (pinBusy) return;
            pinBusy = true;
            try
            {
                if (!await PinPad.CreateAsync()) return;
                // « Créer un code » laisse sa place à « Changer le code », qui prend le focus
                PinChangeButton.Visibility = Visibility.Visible;
                FocusShown(PinChangeButton);
                FillParental();
                app.Toast(Tr.T("Code parental créé", "Parental PIN created"));
            }
            finally { pinBusy = false; }
        }

        /// <summary>« Changer le code » : le code actuel, puis deux fois le nouveau.</summary>
        async void OnChangePin(object sender, RoutedEventArgs e)
        {
            if (pinBusy) return;
            pinBusy = true;
            try
            {
                if (!await PinPad.ChangeAsync()) return;
                FillParental();
                app.Toast(Tr.T("Code parental changé", "Parental PIN changed"));
            }
            finally { pinBusy = false; }
        }

        /// <summary>« Supprimer le code » : le code actuel est demandé ; ensuite, plus rien n'est protégé.</summary>
        async void OnRemovePin(object sender, RoutedEventArgs e)
        {
            if (pinBusy) return;
            pinBusy = true;
            try
            {
                if (!await PinPad.RemoveAsync()) return;
                // « Changer » et « Supprimer » laissent la place à « Créer un code », qui prend le focus
                PinCreateButton.Visibility = Visibility.Visible;
                FocusShown(PinCreateButton);
                FillParental();
                app.Toast(Tr.T("Code parental supprimé", "Parental PIN removed"));
            }
            finally { pinBusy = false; }
        }

        /// <summary>
        /// « Masquer les contenus pour adultes » : l'activer est libre ; le désactiver demande le code parental s'il
        /// existe (refusé : l'interrupteur revient). Les listes sont refaites à partir de celles déjà chargées.
        /// </summary>
        async void OnAdultToggled(object sender, RoutedEventArgs e)
        {
            if (loading) return;
            var hide = AdultSwitch.IsOn;
            if (hide == app.Settings.HideAdult) return;
            if (!hide)
            {
                if (pinBusy)
                {
                    SetAdultSwitch(true);
                    return;
                }
                pinBusy = true;
                bool allowed;
                try { allowed = await PinPad.AskAsync(Tr.T("Pour afficher les contenus pour adultes.", "To show adult content.")); }
                finally { pinBusy = false; }
                if (!allowed)
                {
                    SetAdultSwitch(app.Settings.HideAdult);
                    return;
                }
            }
            app.Settings.HideAdult = hide;
            // Remis en place aussi s'il a été relu pendant la demande du code (listes actualisées entre-temps)
            SetAdultSwitch(hide);
            app.NotifyFilterChanged();
        }

        /// <summary>Interrupteur des contenus pour adultes placé sans déclencher son changement.</summary>
        void SetAdultSwitch(bool on)
        {
            loading = true;
            AdultSwitch.IsOn = on;
            loading = false;
        }

        /// <summary>
        /// Catégories masquées de la source en place : une ligne chacune (nom, là où elle était, « Réafficher »), ou un
        /// message si la liste est vide. Refaite seulement si elle a changé ; une ligne qui avait le focus le laisse à la
        /// même catégorie, sinon à celle qui prend sa place (liste vidée : à l'interrupteur des contenus pour adultes).
        /// </summary>
        void FillHidden()
        {
            var list = app.HiddenCategoryList();
            HiddenDetail.Text = list.Count == 0
                ? Tr.T("Aucune. Pour masquer une catégorie, appuie sur ☰ sur son nom.", "None. To hide a category, press ☰ on its name.")
                : Tr.T("Ni elles ni leurs contenus n’apparaissent dans l’app. Pour en masquer une autre, appuie sur ☰ sur son nom.",
                       "They and their content don’t appear anywhere in the app. To hide another one, press ☰ on its name.");
            var shown = string.Join("\n", list.Select(c => c.Key + "\u001F" + c.Name));
            if (shown == hiddenShown) return;
            hiddenShown = shown;
            var focusedAt = hiddenButtons.IndexOf(FocusManager.GetFocusedElement() as Button);
            var focusedKey = focusedAt >= 0 ? hiddenKeys[focusedAt] : null;
            HiddenList.Children.Clear();
            hiddenKeys.Clear();
            hiddenButtons.Clear();
            foreach (var c in list)
            {
                HiddenList.Children.Add(HiddenRow(c, out var button));
                hiddenKeys.Add(c.Key);
                hiddenButtons.Add(button);
            }
            if (focusedAt < 0) return;
            var same = hiddenKeys.IndexOf(focusedKey);
            var target = same >= 0 ? same : Math.Min(focusedAt, hiddenButtons.Count - 1);
            if (target >= 0) FocusShown(hiddenButtons[target]);
            else AdultSwitch.Focus(FocusState.Keyboard);
        }

        /// <summary>Ligne d'une catégorie masquée : son nom, là où elle était (« Films »), et « Réafficher ».</summary>
        Grid HiddenRow(HiddenCategory c, out Button button)
        {
            var row = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
            texts.Children.Add(new TextBlock { Text = c.Name ?? "", Style = (Style)Resources["SettingTitle"], TextWrapping = TextWrapping.NoWrap });
            texts.Children.Add(new TextBlock { Text = c.Place, Style = (Style)Resources["SettingText"], TextWrapping = TextWrapping.NoWrap });
            row.Children.Add(texts);
            var label = new StackPanel { Orientation = Orientation.Horizontal };
            label.Children.Add(new TextBlock
            {
                Text = "", Style = (Style)Application.Current.Resources["IconText"], FontSize = 13, Foreground = Palette.AccentBright,
            });
            label.Children.Add(new TextBlock { Text = Tr.T("Réafficher", "Unhide"), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            button = new Button
            {
                Style = (Style)Application.Current.Resources["ChipButton"],
                Content = label,
                VerticalAlignment = VerticalAlignment.Center,
            };
            AutomationProperties.SetName(button, Tr.T("Réafficher ", "Unhide ") + (c.Name ?? ""));
            Grid.SetColumn(button, 1);
            button.Click += (s, e) => ShowHidden(c);
            row.Children.Add(button);
            return row;
        }

        /// <summary>« Réafficher » : la catégorie et ses contenus reviennent partout (code parental demandé s'il existe).</summary>
        async void ShowHidden(HiddenCategory c)
        {
            if (pinBusy) return;
            pinBusy = true;
            try
            {
                if (!await PinPad.AskAsync(Tr.T("Pour réafficher «\u00A0" + c.Name + "\u00A0».", "To unhide “" + c.Name + "”.", "Para reexibir “" + c.Name + "”."))) return;
                var shown = app.ShowCategory(c.Key);
                // Listes refaites partout (app.ShowCategory) ; ici, la ligne disparaît et le focus passe à sa voisine
                FillHidden();
                app.Toast(shown
                    ? Tr.T("«\u00A0" + c.Name + "\u00A0» est de nouveau visible", "“" + c.Name + "” is visible again", "“" + c.Name + "” está visível de novo")
                    : Tr.T("La catégorie n’a pas pu être réaffichée", "The category couldn’t be unhidden"));
            }
            finally { pinBusy = false; }
        }

        async void OnRefresh(object sender, RoutedEventArgs e)
        {
            // Un seul rechargement à la fois (rien n'est effacé : les listes en place restent en cas d'échec)
            if (refreshing) return;
            refreshing = true;
            try { await app.RefreshAllAsync(); }
            finally { refreshing = false; }
        }

        async void OnUseEmbedded(object sender, RoutedEventArgs e)
        {
            if (app.Embedded == null || pinBusy) return;
            pinBusy = true;
            try
            {
                if (!await PinPad.AskAsync(Tr.T("Pour changer de source.", "To change the source."))) return;
                EmbeddedButton.IsEnabled = false;
                await app.ConnectAsync(app.Embedded);
                app.Toast(app.SourceNotice ?? Tr.T("Ton compte est utilisé", "Your account is now in use"));
            }
            catch (Exception ex)
            {
                app.Toast(FluxException.MessageOf(ex));
            }
            finally { pinBusy = false; }
            EmbeddedButton.IsEnabled = true;
            Fill();
        }

        /// <summary>
        /// Choix d'une nouvelle source, annulable (Ⓑ revient ici) : elle ne remplace celle en place que si elle
        /// fonctionne.
        /// </summary>
        void OnChangeSource(object sender, RoutedEventArgs e) => ShellPage.Current?.ShowAddSource();

        /// <summary>
        /// Deux appuis (puis le code parental, s'il existe) : la source enregistrée est oubliée, retour à l'écran de bienvenue.
        /// </summary>
        async void OnRemoveSource(object sender, RoutedEventArgs e)
        {
            if (pinBusy) return;
            if (!confirmRemove)
            {
                confirmRemove = true;
                ConfirmText.Visibility = Visibility.Visible;
                return;
            }
            confirmRemove = false;
            ConfirmText.Visibility = Visibility.Collapsed;
            pinBusy = true;
            try
            {
                if (await PinPad.AskAsync(Tr.T("Pour supprimer la source.", "To remove the source."))) app.SignOut();
            }
            finally { pinBusy = false; }
        }
    }
}
