using System;
using System.Threading.Tasks;
using FluxTV.Core;
using FluxTV.Services;
using FluxTV.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace FluxTV.Views
{
    /// <summary>Réglages : source, langue, lecture, contenus, aide de la manette, version.</summary>
    public sealed partial class SettingsPage : TvPage
    {
        static readonly string[] Formats = { "auto", "m3u8", "ts" };

        readonly AppState app = AppState.Current;
        bool loading;
        bool confirmRemove;
        bool focusLanguage;
        bool buying;
        bool rating;
        bool refreshing;

        public SettingsPage()
        {
            InitializeComponent();
            NavigationCacheMode = NavigationCacheMode.Required;
            VersionText.Text = Tr.T("FluxTV Player pour Xbox · version ", "FluxTV Player for Xbox · version ") + AppInfo.Version;
            var english = Lang.Current == Lang.En;
            FrenchMark.Visibility = english ? Visibility.Collapsed : Visibility.Visible;
            EnglishMark.Visibility = english ? Visibility.Visible : Visibility.Collapsed;
            // Langue choisie visible de loin : pastille teintée et liserée d'accent, en plus de la coche
            var chosen = english ? EnglishButton : FrenchButton;
            chosen.Background = Palette.AccentSoft;
            chosen.BorderBrush = Palette.AccentBright;
            chosen.BorderThickness = new Thickness(1.5);
            app.AccountChanged += () => { if (IsLoaded) Fill(); };
            app.SourceChanged += () => { if (IsLoaded) Fill(); };
            Loaded += (s, e) =>
            {
                confirmRemove = false;
                ConfirmText.Visibility = Visibility.Collapsed;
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
        }

        public override void FocusDefault()
        {
            if (focusLanguage)
            {
                focusLanguage = false;
                (Lang.Current == Lang.En ? EnglishButton : FrenchButton).Focus(FocusState.Keyboard);
                return;
            }
            RefreshButton.Focus(FocusState.Keyboard);
        }

        /// <summary>Retour sur les réglages après un changement de langue : le focus revient sur le choix de langue.</summary>
        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            focusLanguage = e.Parameter as string == "language";
        }

        void OnFrench(object sender, RoutedEventArgs e) => App.ChangeLanguage(Lang.Fr);

        void OnEnglish(object sender, RoutedEventArgs e) => App.ChangeLanguage(Lang.En);

        void OnTopFocus(object sender, RoutedEventArgs e) => Scroller.ChangeView(null, 0, null);

        void OnBottomFocus(object sender, RoutedEventArgs e) => Scroller.ChangeView(null, Scroller.ScrollableHeight, null);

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
            if (s == null)
            {
                SourceTitle.Text = Tr.T("Aucune source", "No source");
                SourceDetail.Text = "";
                AccountDetail.Text = "";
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
                AccountDetail.Text = AccountLine();
                AccountDetail.Visibility = AccountDetail.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            }
            GuideDetail.Text = guideError == null ? "" : Tr.T("Guide TV\u00A0: ", "TV guide: ") + guideError;
            GuideDetail.Visibility = guideError == null ? Visibility.Collapsed : Visibility.Visible;
            // Abonnement expiré ou refusé : expliqué ici, « Changer de source » juste en dessous
            var problem = s == null ? null : app.AccountProblem;
            ProblemText.Text = problem ?? "";
            ProblemPanel.Visibility = problem == null ? Visibility.Collapsed : Visibility.Visible;
            EmbeddedButton.Visibility = app.Embedded != null && !app.Embedded.Equals(s) ? Visibility.Visible : Visibility.Collapsed;
            RemoveButton.Visibility = s == null ? Visibility.Collapsed : Visibility.Visible;

            AutoplaySwitch.IsOn = app.Settings.AutoplayNext;
            RefreshRateSwitch.IsOn = app.Settings.MatchFrameRate;
            AdultSwitch.IsOn = app.Settings.HideAdult;
            FillFormat();
            loading = false;
        }

        string AccountLine()
        {
            var a = app.Account;
            if (a == null) return "";
            var parts = new System.Collections.Generic.List<string>();
            if (a.Expiry is DateTimeOffset exp)
            {
                var days = a.DaysLeft(DateTimeOffset.UtcNow) ?? 0;
                parts.Add(Tr.T("Abonnement jusqu’au " + Format.Date(exp) + " (" + days + "\u00A0j)",
                    "Subscription until " + Format.Date(exp) + " (" + days + (days == 1 ? " day" : " days") + " left)"));
            }
            else
            {
                parts.Add(Tr.T("Abonnement sans date de fin", "Subscription with no end date"));
            }
            if (a.MaxConnections is int max) parts.Add(Format.Count(max, "écran", "écrans", "screen", "screens"));
            if (a.IsTrial) parts.Add(Tr.T("essai", "trial"));
            return string.Join(" · ", parts);
        }

        void FillFormat()
        {
            switch (app.Settings.LiveFormat)
            {
                case "m3u8":
                    FormatText.Text = "HLS (m3u8)";
                    FormatDetail.Text = Tr.T("Le plus compatible avec le lecteur de la Xbox.", "The most compatible with the Xbox player.");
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
            var hideAdultChanged = app.Settings.HideAdult != AdultSwitch.IsOn;
            app.Settings.AutoplayNext = AutoplaySwitch.IsOn;
            app.Settings.MatchFrameRate = RefreshRateSwitch.IsOn;
            app.Settings.HideAdult = AdultSwitch.IsOn;
            // Listes refaites sans (ou avec) les contenus pour adultes, à partir de celles déjà chargées
            if (hideAdultChanged) app.NotifyFilterChanged();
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
            if (app.Embedded == null) return;
            EmbeddedButton.IsEnabled = false;
            try
            {
                await app.ConnectAsync(app.Embedded);
                app.Toast(Tr.T("Ton compte est utilisé", "Your account is now in use"));
            }
            catch (Exception ex)
            {
                app.Toast(FluxException.MessageOf(ex));
            }
            EmbeddedButton.IsEnabled = true;
            Fill();
        }

        /// <summary>
        /// Choix d'une nouvelle source, annulable (Ⓑ revient ici) : elle ne remplace celle en place que si elle
        /// fonctionne.
        /// </summary>
        void OnChangeSource(object sender, RoutedEventArgs e) => ShellPage.Current?.ShowAddSource();

        /// <summary>Deux appuis : la source enregistrée est oubliée, retour à l'écran de bienvenue.</summary>
        void OnRemoveSource(object sender, RoutedEventArgs e)
        {
            if (!confirmRemove)
            {
                confirmRemove = true;
                ConfirmText.Visibility = Visibility.Visible;
                return;
            }
            confirmRemove = false;
            ConfirmText.Visibility = Visibility.Collapsed;
            app.SignOut();
        }
    }
}
