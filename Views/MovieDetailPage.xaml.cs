using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluxTV.Core;
using FluxTV.Services;
using FluxTV.UI;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Navigation;

namespace FluxTV.Views
{
    /// <summary>
    /// Fiche d'un film : résumé, distribution, lecture ou reprise, favori, vu, bande-annonce. Ⓨ : favori ; Ⓧ : depuis le
    /// début (s'il y a une reprise).
    /// </summary>
    public sealed partial class MovieDetailPage : TvPage
    {
        readonly AppState app = AppState.Current;
        Movie movie;
        string group;
        MovieInfo info;

        public MovieDetailPage()
        {
            InitializeComponent();
            // Pas d'image de fond large : l'affiche verticale n'est pas étirée en fond (tache floue), elle reste à droite
            Backdrop.Opened += (img, w, h) => Backdrop.Opacity = h > w * 1.15 ? 0 : 0.9;
            Loaded += (s, e) =>
            {
                app.Library.Changed += Refresh;
                Refresh();
            };
            Unloaded += (s, e) => app.Library.Changed -= Refresh;
            Plot.Opened += () => Reader.Show(movie.Name, Plot.Text, CreditsText.Text);
            Plot.GotFocus += (s, e) => UpdateHint();
            PlayButton.GotFocus += (s, e) => UpdateHint();
            RestartButton.GotFocus += (s, e) => UpdateHint();
            FavoriteButton.GotFocus += (s, e) => UpdateHint();
            WatchedButton.GotFocus += (s, e) => UpdateHint();
            TrailerButton.GotFocus += (s, e) => UpdateHint();
            KeyDown += OnPageKeyDown;
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            if (movie != null || !(e.Parameter is MovieArgs args)) return;
            movie = args.Movie;
            group = args.Group;
            Fill();
            _ = LoadInfoAsync();
        }

        public override void FocusDefault() => PlayButton.Focus(FocusState.Keyboard);

        async Task LoadInfoAsync()
        {
            InfoRing.IsActive = true;
            try
            {
                var repo = app.Repo;
                if (repo != null) info = await repo.MovieInfoAsync(movie);
            }
            catch (Exception e)
            {
                Journal.Write("Fiche du film : " + FluxException.MessageOf(e));
            }
            InfoRing.IsActive = false;
            InfoRing.Visibility = Visibility.Collapsed;
            Fill();
        }

        void Fill()
        {
            TitleText.Text = movie.Name;
            var parts = new List<string>();
            var year = info?.Year ?? movie.Year;
            if (year != null) parts.Add(year.Value.ToString());
            if (info?.DurationSecs is int d && d > 0) parts.Add(Format.Duration(d));
            var rating = info?.Rating ?? movie.Rating;
            if (rating is double r && r > 0) parts.Add(Format.Rating(r));
            if (!string.IsNullOrWhiteSpace(info?.Genre)) parts.Add(info.Genre);
            MetaText.Text = string.Join(" · ", parts);
            MetaText.Visibility = parts.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

            BadgePanel.Children.Clear();
            foreach (var b in movie.Badges) BadgePanel.Children.Add(MakeBadge(b));
            BadgePanel.Visibility = movie.Badges.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

            Plot.Text = info?.Plot;
            var credits = new List<string>();
            if (!string.IsNullOrWhiteSpace(info?.Director)) credits.Add(Tr.T("Réalisation : ", "Director: ") + info.Director);
            if (!string.IsNullOrWhiteSpace(info?.Cast)) credits.Add(Tr.T("Avec : ", "Starring: ") + info.Cast);
            CreditsText.Text = string.Join("\n", credits);
            CreditsText.Visibility = credits.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

            // Bande-annonce : seulement si la fiche du fournisseur en donne une
            TrailerButton.Visibility = TrailerUri(info?.Trailer) != null ? Visibility.Visible : Visibility.Collapsed;

            var poster = info?.Cover ?? movie.Poster;
            Poster.Url = poster;
            Backdrop.Url = info?.Backdrop ?? poster;
            Refresh();
        }

        internal static Border MakeBadge(string text) => new Border
        {
            Padding = new Thickness(7, 1, 7, 1),
            Margin = new Thickness(0, 0, 6, 0),
            CornerRadius = new CornerRadius(6),
            Background = Tv.Brush(0x14FFFFFF),
            BorderBrush = Tv.Brush(0x1FFFFFFF),
            BorderThickness = new Thickness(1),
            Child = new TextBlock
            {
                Text = text.ToUpperInvariant(),
                Style = (Style)Application.Current.Resources["FaintText"],
                FontSize = 13,
                CharacterSpacing = 40,
                Foreground = Palette.TextDim,
            },
        };

        void Refresh()
        {
            if (movie == null) return;
            var p = app.Library.Resume(movie.Id);
            if (p != null)
            {
                PlayText.Text = Format.Resume(p.Position);
                RestartButton.Visibility = Visibility.Visible;
                ResumePanel.Visibility = p.Duration > 0 ? Visibility.Visible : Visibility.Collapsed;
                ResumeBar.Value = p.Fraction;
                ResumeText.Text = p.Duration > 0 ? Format.Remaining(Math.Max(0, p.Duration - p.Position)) : "";
            }
            else
            {
                // Le focus ne reste pas sur « Depuis le début » qui disparaît
                if (RestartButton.FocusState != FocusState.Unfocused) PlayButton.Focus(FocusState.Keyboard);
                PlayText.Text = Tr.T("Lecture", "Play");
                RestartButton.Visibility = Visibility.Collapsed;
                ResumePanel.Visibility = Visibility.Collapsed;
            }
            var fav = app.Library.IsFavorite(movie.Id);
            FavoriteGlyph.Text = fav ? "" : "";
            FavoriteGlyph.Foreground = fav ? Palette.Gold : Palette.Text;
            var watched = app.Library.IsWatched(movie.Id);
            WatchedGlyph.Foreground = watched ? Tv.Brush(0xFF34D399) : Palette.Text;
            // Narrateur : les boutons ronds n'ont qu'une icône
            AutomationProperties.SetName(PlayButton, PlayText.Text);
            AutomationProperties.SetName(FavoriteButton, FavoriteAction(fav));
            AutomationProperties.SetName(WatchedButton, WatchedAction(watched));
            UpdateHint();
        }

        static string FavoriteAction(bool favorite) =>
            favorite ? Tr.T("Retirer des favoris", "Remove from favorites") : Tr.T("Ajouter aux favoris", "Add to favorites");

        static string WatchedAction(bool watched) =>
            watched ? Tr.T("Marquer comme non vu", "Mark as unwatched") : Tr.T("Marquer comme vu", "Mark as watched");

        /// <summary>
        /// Captures automatiques : résumé plus long que la place, avec le focus (« Lire la suite »), ou ouvert en entier.
        /// </summary>
        internal async void ShowSummaryForTest(bool open)
        {
            if (info == null) return;
            info.Plot = string.Join(" ", Demo.MovieInfos.Values.Select(x => x.Plot).Where(x => !string.IsNullOrWhiteSpace(x)));
            Fill();
            await Task.Delay(500);
            Tv.FocusFirst(Plot);
            if (open) Reader.Show(movie.Name, Plot.Text, CreditsText.Text);
        }

        /// <summary>
        /// Aides de la barre du bas : Ⓐ dit ce que fait l'élément sous le focus (Favori, Vu et Bande-annonce n'ont qu'une
        /// icône) ; Ⓧ (depuis le début, s'il y a une reprise) et Ⓨ (favori) valent partout, sans répéter Ⓐ.
        /// </summary>
        void UpdateHint()
        {
            if (movie == null) return;
            var focused = FocusManager.GetFocusedElement();
            if (ReferenceEquals(focused, FavoriteButton))
                OpenHint.Text = FavoriteAction(app.Library.IsFavorite(movie.Id));
            else if (ReferenceEquals(focused, WatchedButton))
                OpenHint.Text = WatchedAction(app.Library.IsWatched(movie.Id));
            else if (ReferenceEquals(focused, RestartButton))
                OpenHint.Text = Tr.T("Depuis le début", "From the start");
            else if (ReferenceEquals(focused, TrailerButton))
                OpenHint.Text = Tr.T("Bande-annonce", "Trailer");
            else if (Tv.IsInside(focused as DependencyObject, Plot))
                OpenHint.Text = Tr.T("Lire la suite", "Read more");
            else
                OpenHint.Text = PlayText.Text;
            var resume = app.Library.Resume(movie.Id) != null;
            RestartHint.Visibility = resume && !ReferenceEquals(focused, RestartButton) ? Visibility.Visible : Visibility.Collapsed;
            FavoriteHint.Visibility = ReferenceEquals(focused, FavoriteButton) ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>Ⓨ : favori ; Ⓧ : depuis le début (s'il y a une reprise). Touche maintenue : une seule fois.</summary>
        void OnPageKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (movie == null) return;
            if (Keys.IsFavorite(e.Key))
            {
                e.Handled = true;
                if (!e.KeyStatus.WasKeyDown) OnFavorite(this, null);
            }
            else if (Keys.IsX(e.Key) && app.Library.Resume(movie.Id) != null)
            {
                e.Handled = true;
                if (!e.KeyStatus.WasKeyDown) OnRestart(this, null);
            }
        }

        void OnPlay(object sender, RoutedEventArgs e) => app.Play(movie, group);

        void OnRestart(object sender, RoutedEventArgs e) => app.Play(movie, group, fromStart: true);

        void OnFavorite(object sender, RoutedEventArgs e) => app.ToggleFavorite(movie.Ref(group));

        void OnWatched(object sender, RoutedEventArgs e)
        {
            var watched = !app.Library.IsWatched(movie.Id);
            app.Library.SetWatched(movie.Id, watched);
            app.Toast(watched ? Tr.T("Marqué comme vu", "Marked as watched") : Tr.T("Marqué comme non vu", "Marked as unwatched"));
        }

        /// <summary>Bande-annonce ouverte par Windows (YouTube ou le navigateur) ; sinon un message clair.</summary>
        async void OnTrailer(object sender, RoutedEventArgs e)
        {
            var uri = TrailerUri(info?.Trailer);
            if (uri == null) return;
            var opened = false;
            try
            {
                opened = await Launcher.LaunchUriAsync(uri);
            }
            catch (Exception ex)
            {
                Journal.Write("Bande-annonce : " + ex.Message);
            }
            if (!opened)
                app.Toast(Tr.T("Impossible d’ouvrir la bande-annonce : ni YouTube ni le navigateur n’ont répondu.",
                    "Couldn’t open the trailer: neither YouTube nor the browser responded."));
        }

        /// <summary>
        /// Adresse de la bande-annonce : un identifiant YouTube (« zSWdZVtXT7E ») donne sa page YouTube ; une adresse
        /// complète (avec ou sans « https:// ») est ouverte telle quelle. Null si rien d'utilisable.
        /// </summary>
        internal static Uri TrailerUri(string trailer)
        {
            var t = (trailer ?? "").Trim();
            if (t.Length == 0) return null;
            if (t.IndexOf("://", StringComparison.Ordinal) < 0 && (t.IndexOf('/') >= 0 || t.IndexOf('.') >= 0))
                t = "https://" + t.TrimStart('/');
            if (t.IndexOf("://", StringComparison.Ordinal) >= 0)
                return Uri.TryCreate(t, UriKind.Absolute, out var u) && (u.Scheme == "https" || u.Scheme == "http") ? u : null;
            // Identifiant YouTube : lettres et chiffres latins, « - » et « _ » (11 caractères en général)
            if (t.Length < 8 || t.Length > 16 || !t.All(c => (c < 128 && char.IsLetterOrDigit(c)) || c == '-' || c == '_')) return null;
            return new Uri("https://www.youtube.com/watch?v=" + t);
        }
    }
}
