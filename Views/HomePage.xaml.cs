using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using FluxTV.Core;
using FluxTV.Services;
using FluxTV.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Navigation;

namespace FluxTV.Views
{
    /// <summary>
    /// Accueil : reprise en grand, puis rangées (reprises et épisodes suivants, chaînes, films, séries, favoris).
    /// Ⓨ : favori ; ☰ sur une reprise : la retirer (deux appuis).
    /// </summary>
    public sealed partial class HomePage : TvPage
    {
        readonly AppState app = AppState.Current;
        readonly DispatcherTimer clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        readonly Dictionary<string, List<CardItem>> channelCards = new Dictionary<string, List<CardItem>>();
        List<Movie> latestMovies = new List<Movie>();
        List<Series> featuredSeries = new List<Series>();
        string moviesGroup;
        string seriesGroup;
        string rowsLoadedFor;
        object heroTarget;
        bool shown;
        /// <summary>Dernière carte choisie : le focus y revient (même rangée, même contenu) quand l'accueil est refait.</summary>
        (CardRow Row, string Id, int Index)? focusMemory;
        /// <summary>Retrait d'une reprise demandé (☰) : un second appui avant cette heure le confirme.</summary>
        string removeId;
        DateTime removeUntil;

        CardRow[] Rows => new[] { ResumeRow, FavChannelsRow, RecentChannelsRow, DiscoverRow, MoviesRow, SeriesRow, FavMoviesRow, FavSeriesRow };

        public HomePage()
        {
            InitializeComponent();
            NavigationCacheMode = NavigationCacheMode.Required;
            clock.Tick += (s, e) => Tick();
            foreach (var row in Rows)
            {
                row.Invoked += OnCardInvoked;
                row.FavoriteRequested += OnCardFavorite;
                row.MenuRequested += OnCardMenu;
                row.Realized += OnCardRealized;
            }
            GotFocus += OnPageGotFocus;
            app.LiveChanged += OnLiveChanged;
            app.Library.Changed += OnDataChanged;
            app.AccountChanged += OnAccountChanged;
            app.ProgrammesLoaded += OnProgrammes;
            app.SourceChanged += OnSourceChanged;
            HeroImage.Opened += OnHeroImageOpened;
            Loaded += OnLoaded;
            Unloaded += (s, e) =>
            {
                shown = false;
                clock.Stop();
            };
        }

        void OnLoaded(object sender, RoutedEventArgs e)
        {
            shown = true;
            clock.Start();
            Tick();
            UpdateHeader();
            Refresh();
            _ = LoadRowsAsync();
        }

        void OnSourceChanged()
        {
            // Nouvelle source : la carte retenue n'existe plus (listes actualisées, filtre adultes : elle reste)
            if (rowsLoadedFor != null && rowsLoadedFor != app.Source?.CacheKey) focusMemory = null;
            rowsLoadedFor = null;
            latestMovies = new List<Movie>();
            featuredSeries = new List<Series>();
            if (shown)
            {
                Refresh();
                _ = LoadRowsAsync();
            }
        }

        void OnDataChanged()
        {
            if (shown) Refresh();
        }

        void OnLiveChanged()
        {
            if (!shown) return;
            Refresh();
            // Chaînes enfin chargées (réseau revenu, retour de veille) : les films et séries en échec sont redemandés
            if (rowsLoadedFor == null && app.Live != null && !app.LiveLoading) _ = LoadRowsAsync();
        }

        void OnAccountChanged()
        {
            UpdateHeader();
            UpdateProblem();
        }

        // ───────────────────────────── Focus ─────────────────────────────

        public override bool CanTakeFocus =>
            Hero.Visibility == Visibility.Visible || RetryButton.Visibility == Visibility.Visible
            || ProblemBanner.Visibility == Visibility.Visible
            || Rows.Any(r => r.Visibility == Visibility.Visible && r.Items.Count > 0);

        public override void FocusDefault()
        {
            if (FocusRemembered()) return;
            if (Hero.Visibility == Visibility.Visible && Hero.Focus(FocusState.Keyboard)) return;
            foreach (var r in Rows)
                if (r.Visibility == Visibility.Visible && r.FocusFirst()) return;
            if (ProblemBanner.Visibility == Visibility.Visible && ProblemButton.Focus(FocusState.Keyboard)) return;
            if (RetryButton.Visibility == Visibility.Visible) RetryButton.Focus(FocusState.Keyboard);
            else ShellPage.Current?.FocusRail();
        }

        /// <summary>Carte choisie en dernier : la même si elle est encore là, sinon sa voisine dans la même rangée.</summary>
        bool FocusRemembered()
        {
            if (!focusMemory.HasValue) return false;
            var (row, id, index) = focusMemory.Value;
            if (row.Visibility != Visibility.Visible || row.Items.Count == 0) return false;
            var i = -1;
            for (int k = 0; k < row.Items.Count && i < 0; k++)
                if (row.Items[k].Id == id) i = k;
            if (i < 0) i = Math.Min(index, row.Items.Count - 1);
            return Tv.FocusIndex(row.ListView, i);
        }

        /// <summary>Retient la carte qui reçoit le focus (sa rangée et son contenu) ; ailleurs, l'accueil s'ouvre en haut.</summary>
        void OnPageGotFocus(object sender, RoutedEventArgs e)
        {
            var focused = e.OriginalSource as DependencyObject;
            foreach (var r in Rows)
            {
                if (!Tv.IsInside(focused, r)) continue;
                if (Tv.ItemOf(r.ListView, focused) is CardItem card) focusMemory = (r, card.Id, Math.Max(0, r.Items.IndexOf(card)));
                return;
            }
            if (ReferenceEquals(focused, Hero) || ReferenceEquals(focused, ProblemButton) || ReferenceEquals(focused, RetryButton))
                focusMemory = null;
        }

        /// <summary>Essais automatiques : focus sur la première carte de la première rangée.</summary>
        public void FocusFirstRow()
        {
            foreach (var r in Rows)
                if (r.Visibility == Visibility.Visible && r.FocusFirst()) return;
        }

        void OnHeroFocus(object sender, RoutedEventArgs e) => Scroller.ChangeView(null, 0, null);

        // ───────────────────────────── Contenu ─────────────────────────────

        void Tick()
        {
            Clock.Text = Format.Hour(DateTimeOffset.Now);
            var h = DateTime.Now.Hour;
            Greeting.Text = h >= 5 && h < 12 ? Tr.T("Bonjour", "Good morning")
                : h >= 12 && h < 18 ? Tr.T("Bon après-midi", "Good afternoon") : Tr.T("Bonsoir", "Good evening");
            // Avancement des programmes en cours
            foreach (var pair in channelCards)
                foreach (var card in pair.Value)
                    ApplyProgramme(card);
        }

        /// <summary>Bandeau : abonnement expiré, suspendu ou refusé.</summary>
        void UpdateProblem()
        {
            var problem = app.AccountProblem;
            ProblemText.Text = problem ?? "";
            ProblemBanner.Visibility = problem == null ? Visibility.Collapsed : Visibility.Visible;
        }

        void OnProblemChangeSource(object sender, RoutedEventArgs e) => ShellPage.Current?.ShowAddSource();

        void UpdateHeader()
        {
            SourceName.Text = app.Source == null ? "" : app.Source.DisplayName;
            var days = app.Account?.DaysLeft(DateTimeOffset.UtcNow);
            if (days is int d && d <= 30)
            {
                SubscriptionText.Text = d == 0 ? Tr.T("Abonnement expiré", "Subscription expired")
                    : Tr.T("Abonnement : " + d + " j", "Subscription: " + d + (d == 1 ? " day" : " days"));
                SubscriptionText.Foreground = d <= 7 ? Palette.Gold : Palette.TextDim;
                SubscriptionChip.Visibility = Visibility.Visible;
            }
            else
            {
                SubscriptionChip.Visibility = Visibility.Collapsed;
            }
        }

        /// <summary>
        /// Refait les rangées (favoris, reprises, chaînes) et la mise en avant. Les rangées inchangées gardent
        /// leurs cartes, et le focus.
        /// </summary>
        void Refresh()
        {
            var focused = FocusManager.GetFocusedElement() as DependencyObject;
            var hadFocus = focused != null && Tv.IsInside(focused, this);
            channelCards.Clear();

            // Contenus pour adultes masqués partout, favoris et reprises compris
            var resume = app.ContinueWatching();
            ResumeRow.SetItems(resume.Select(ResumeCard).ToList());

            var favorites = app.FavoriteChannels;
            var favIds = new HashSet<string>(favorites.Select(c => c.Id));
            var recentAll = app.RecentChannels;
            var recent = recentAll.Where(c => !favIds.Contains(c.Id)).ToList();
            FavChannelsRow.SetItems(favorites.Select(c => ChannelCard(c, favorites)).ToList());
            RecentChannelsRow.SetItems(recent.Select(c => ChannelCard(c, recent)).ToList());
            var discover = favorites.Count == 0 && recent.Count == 0 ? app.VisibleChannels().Take(16).ToList() : new List<LiveChannel>();
            DiscoverRow.SetItems(discover.Select(c => ChannelCard(c, discover)).ToList());
            // Programmes : suivis sur les cartes affichées (une rangée inchangée garde les siennes)
            foreach (var row in new[] { FavChannelsRow, RecentChannelsRow, DiscoverRow })
                foreach (var card in row.Items) Track(card);

            MoviesRow.Title = moviesGroup ?? Tr.T("Films", "Movies");
            MoviesRow.SetItems(latestMovies.Where(m => !app.IsHidden(m)).Select(m => MovieCard(m, moviesGroup)).ToList());
            SeriesRow.Title = seriesGroup ?? Tr.T("Séries", "Series");
            SeriesRow.SetItems(featuredSeries.Where(s => !app.IsHidden(s)).Select(s => SeriesCard(s, seriesGroup)).ToList());
            FavMoviesRow.SetItems(app.Favorites(ContentKind.Movie).Select(r => MovieCard(Movie.FromRef(r), r.Group)).ToList());
            FavSeriesRow.SetItems(app.Favorites(ContentKind.Series).Select(r => SeriesCard(Series.FromRef(r), r.Group)).ToList());

            UpdateHero(resume, favorites.Count > 0 ? favorites : recentAll);
            UpdateLiveState();
            UpdateProblem();
            if (hadFocus) RestoreFocus();
        }

        void RestoreFocus()
        {
            // Focus perdu (rangée refaite) : la même carte, sinon la même position qu'avant
            Tv.Later(() =>
            {
                if (!shown || ShellPage.Current?.IsPlaying == true) return;
                if (FocusManager.GetFocusedElement() is DependencyObject d && Tv.IsInTree(d)) return;
                FocusDefault();
            });
        }

        void UpdateLiveState()
        {
            if (app.LiveLoading && app.Live == null)
            {
                LiveState.Visibility = Visibility.Visible;
                LiveRing.IsActive = true;
                LiveRing.Visibility = Visibility.Visible;
                LiveStateTitle.Text = Tr.T("Chargement des chaînes…", "Loading channels…");
                LiveStateText.Text = "";
                RetryButton.Visibility = Visibility.Collapsed;
            }
            else if (app.LiveError != null && app.Live == null)
            {
                LiveState.Visibility = Visibility.Visible;
                LiveRing.IsActive = false;
                LiveRing.Visibility = Visibility.Collapsed;
                LiveStateTitle.Text = Tr.T("Impossible de charger tes chaînes", "Couldn't load your channels");
                LiveStateText.Text = app.LiveError;
                RetryButton.Visibility = Visibility.Visible;
            }
            else
            {
                LiveState.Visibility = Visibility.Collapsed;
                LiveRing.IsActive = false;
                RetryButton.Visibility = Visibility.Collapsed;
            }
        }

        /// <summary>Réessayer : les chaînes, et les films et séries de l'accueil.</summary>
        void OnRetry(object sender, RoutedEventArgs e)
        {
            _ = app.LoadLiveAsync(true);
            rowsLoadedFor = null;
            _ = LoadRowsAsync();
        }

        // ───────────────────────────── Mise en avant ─────────────────────────────

        void OnHeroImageOpened(RemoteImage image, int width, int height)
        {
            if (heroTarget is LiveChannel) return;
            var portrait = height > width * 1.15;
            HeroPosterBox.Visibility = portrait ? Visibility.Visible : Visibility.Collapsed;
            HeroImage.Opacity = portrait ? 0.4 : 1;
            if (portrait) HeroPoster.Url = image.Url;
        }

        void UpdateHero(List<ContentRef> resume, List<LiveChannel> channels)
        {
            var previous = HeroImage.Url;
            HeroImage.ImageStretch = Stretch.UniformToFill;
            HeroImage.ImagePadding = new Thickness(0);
            HeroProgress.Visibility = Visibility.Collapsed;
            HeroProgress.Foreground = Palette.Accent;
            if (resume.Count > 0)
            {
                var r = resume[0];
                heroTarget = r;
                var p = app.Library.Resume(r.Id);
                var upNext = p == null && app.Library.Data.IsUpNext(r.Id);
                HeroEyebrow.Text = upNext ? Tr.T("ÉPISODE SUIVANT", "NEXT EPISODE")
                    : r.Kind == ContentKind.Episode ? Tr.T("REPRENDRE LA SÉRIE", "RESUME SERIES") : Tr.T("REPRENDRE", "RESUME");
                HeroTitle.Text = r.Kind == ContentKind.Episode ? (r.SeriesName ?? r.Name) : r.Name;
                HeroSubtitle.Text = ResumeSubtitle(r) ?? "";
                HeroImage.Url = r.Image;
                if (p != null && p.Fraction > 0)
                {
                    HeroProgress.Value = p.Fraction;
                    HeroProgress.Visibility = Visibility.Visible;
                }
                HeroAction.Text = upNext ? Tr.T("Lecture", "Play") : Tr.T("Reprendre", "Resume");
                Hero.Visibility = Visibility.Visible;
            }
            else if (channels.Count > 0)
            {
                var ch = channels[0];
                heroTarget = ch;
                app.RequestProgrammes(ch);
                var now = app.NowNext(ch).Now;
                HeroEyebrow.Text = Tr.T("EN DIRECT", "LIVE");
                HeroTitle.Text = now?.Title ?? ch.Name;
                HeroSubtitle.Text = now == null ? (app.CategoryName(ch.CategoryId) ?? "") : ch.Name + " · " + Format.Hour(now.Start) + " – " + Format.Hour(now.Stop);
                HeroImage.Url = ch.Logo;
                HeroImage.ImageStretch = Stretch.Uniform;
                HeroImage.ImagePadding = new Thickness(520, 44, 44, 44);
                if (now != null)
                {
                    HeroProgress.Value = now.Progress(DateTimeOffset.UtcNow);
                    HeroProgress.Foreground = Palette.OnAir;
                    HeroProgress.Visibility = Visibility.Visible;
                }
                HeroAction.Text = Tr.T("Regarder", "Watch");
                Hero.Visibility = Visibility.Visible;
            }
            else if (latestMovies.FirstOrDefault(x => x.Poster != null && !app.IsHidden(x)) is Movie featured)
            {
                heroTarget = featured;
                HeroEyebrow.Text = (moviesGroup ?? Tr.T("À voir", "Featured")).ToUpper(Tr.Culture);
                HeroTitle.Text = featured.Name;
                HeroSubtitle.Text = MovieSubtitle(featured);
                HeroImage.Url = featured.Poster;
                HeroAction.Text = Tr.T("Voir la fiche", "View details");
                Hero.Visibility = Visibility.Visible;
            }
            else
            {
                heroTarget = null;
                Hero.Visibility = Visibility.Collapsed;
            }
            // Nouvelle image : l'affiche verticale éventuelle sera remise en place à son ouverture
            if (HeroImage.Url != previous || heroTarget is LiveChannel)
            {
                HeroPosterBox.Visibility = Visibility.Collapsed;
                HeroImage.Opacity = 1;
            }
        }

        void OnHeroClick(object sender, RoutedEventArgs e)
        {
            switch (heroTarget)
            {
                case ContentRef r:
                    app.Play(r);
                    break;
                case LiveChannel ch:
                    app.Play(ch, app.VisibleChannels(ch.CategoryId));
                    break;
                case Movie m:
                    ShellPage.Current?.OpenMovie(m, moviesGroup);
                    break;
            }
        }

        // ───────────────────────────── Cartes ─────────────────────────────

        CardItem ResumeCard(ContentRef r) => new CardItem
        {
            Kind = CardKind.Resume,
            Payload = r,
            Id = r.Id,
            Title = r.Kind == ContentKind.Episode ? (r.SeriesName ?? r.Name) : r.Name,
            Subtitle = ResumeSubtitle(r),
            Image = r.Image,
            Progress = app.Library.Resume(r.Id)?.Fraction ?? 0,
        };

        string ResumeSubtitle(ContentRef r)
        {
            var p = app.Library.Resume(r.Id);
            // Série terminée jusqu'à cet épisode : « Épisode suivant · S01E04 »
            if (p == null) return app.Library.Data.IsUpNext(r.Id) ? Tr.T("Épisode suivant · ", "Next episode · ") + EpisodeLabel(r) : r.Group;
            var remain = p.Duration > 0 ? Format.Remaining(Math.Max(0, p.Duration - p.Position)) : Format.Resume(p.Position);
            return r.Kind == ContentKind.Episode ? r.Name + " · " + remain : remain;
        }

        static string EpisodeLabel(ContentRef r) =>
            r.Season is int season && r.Episode is int episode
                ? string.Format(CultureInfo.InvariantCulture, "S{0:00}E{1:00}", season, episode)
                : r.Name;

        CardItem ChannelCard(LiveChannel ch, List<LiveChannel> list)
        {
            var card = new CardItem
            {
                Kind = CardKind.Channel,
                Payload = (ch, list),
                Id = ch.Id,
                Title = ch.Name,
                Image = ch.Logo,
                IsLogo = true,
                LiveProgress = true,
                Number = ch.Num > 0 ? ch.Num.ToString() : null,
                Subtitle = app.CategoryName(ch.CategoryId),
            };
            ApplyProgramme(card);
            return card;
        }

        /// <summary>Carte de chaîne affichée : son programme en cours sera mis à jour.</summary>
        void Track(CardItem card)
        {
            if (!(card.Payload is ValueTuple<LiveChannel, List<LiveChannel>> p)) return;
            if (!channelCards.TryGetValue(p.Item1.Id, out var cards)) channelCards[p.Item1.Id] = cards = new List<CardItem>();
            cards.Add(card);
        }

        void ApplyProgramme(CardItem card)
        {
            if (!(card.Payload is ValueTuple<LiveChannel, List<LiveChannel>> p)) return;
            var now = app.NowNext(p.Item1).Now;
            if (now == null) return;
            card.Subtitle = now.Title;
            card.Progress = now.Progress(DateTimeOffset.UtcNow);
        }

        void OnProgrammes(string channelId)
        {
            if (channelCards.TryGetValue(channelId, out var cards))
                foreach (var c in cards) ApplyProgramme(c);
            if (heroTarget is LiveChannel ch && ch.Id == channelId && shown)
                UpdateHero(app.ContinueWatching(), new List<LiveChannel> { ch });
        }

        void OnCardRealized(CardItem card)
        {
            if (card.Payload is ValueTuple<LiveChannel, List<LiveChannel>> p) app.RequestProgrammes(p.Item1);
        }

        CardItem MovieCard(Movie m, string group) => new CardItem
        {
            Kind = CardKind.Movie,
            Payload = (m, group),
            Id = m.Id,
            Title = m.Name,
            Subtitle = MovieSubtitle(m),
            Image = m.Poster,
            Badge = m.Badges.FirstOrDefault(),
            Progress = app.Library.Resume(m.Id)?.Fraction ?? 0,
            Watched = app.Library.IsWatched(m.Id),
        };

        static string MovieSubtitle(Movie m)
        {
            var parts = new List<string>();
            if (m.Year != null) parts.Add(m.Year.Value.ToString());
            if (m.Rating is double r && r > 0) parts.Add(Format.Rating(r));
            return string.Join(" · ", parts);
        }

        CardItem SeriesCard(Series s, string group) => new CardItem
        {
            Kind = CardKind.Series,
            Payload = (s, group),
            Id = s.Id,
            Title = s.Name,
            Subtitle = SeriesSubtitle(s),
            Image = s.Cover,
        };

        static string SeriesSubtitle(Series s)
        {
            var parts = new List<string>();
            if (s.Year != null) parts.Add(s.Year.Value.ToString());
            if (s.Rating is double r && r > 0) parts.Add(Format.Rating(r));
            return string.Join(" · ", parts);
        }

        void OnCardInvoked(CardItem card)
        {
            switch (card.Payload)
            {
                case ContentRef r:
                    app.Play(r);
                    break;
                case ValueTuple<LiveChannel, List<LiveChannel>> ch:
                    app.Play(ch.Item1, ch.Item2);
                    break;
                case ValueTuple<Movie, string> m:
                    ShellPage.Current?.OpenMovie(m.Item1, m.Item2);
                    break;
                case ValueTuple<Series, string> s:
                    ShellPage.Current?.OpenSeries(s.Item1, s.Item2);
                    break;
            }
        }

        /// <summary>Ⓨ : favori, partout (sur une reprise : le film, ou la série de l'épisode).</summary>
        void OnCardFavorite(CardItem card)
        {
            switch (card.Payload)
            {
                case ContentRef r:
                    app.ToggleFavorite(FavoriteOf(r));
                    break;
                case ValueTuple<LiveChannel, List<LiveChannel>> ch:
                    app.ToggleFavorite(ch.Item1.Ref(app.CategoryName(ch.Item1.CategoryId)));
                    break;
                case ValueTuple<Movie, string> m:
                    app.ToggleFavorite(m.Item1.Ref(m.Item2));
                    break;
                case ValueTuple<Series, string> s:
                    app.ToggleFavorite(s.Item1.Ref(s.Item2));
                    break;
            }
        }

        /// <summary>Favori d'une reprise : le film lui-même, ou la série d'un épisode.</summary>
        ContentRef FavoriteOf(ContentRef r)
        {
            if (r.Kind != ContentKind.Episode || r.SeriesId == null) return r.Copy();
            // Même identifiant que la série dans le catalogue (« ser:… » pour Xtream, « m3us:… » pour une playlist)
            var episodes = app.Source?.Kind == SourceKind.Xtream ? null : new List<Episode>();
            var s = new Series(r.SeriesId, r.SeriesName ?? r.Group ?? r.Name, r.Image, null, null, null, null, null, episodes: episodes);
            return s.Ref(null);
        }

        /// <summary>
        /// ☰ : sur une reprise, la retirer de « Continuer à regarder » (un second appui confirme) ; ailleurs,
        /// comme Ⓨ.
        /// </summary>
        void OnCardMenu(CardItem card)
        {
            if (!(card.Payload is ContentRef r))
            {
                OnCardFavorite(card);
                return;
            }
            var now = DateTime.UtcNow;
            if (removeId != r.Id || now > removeUntil)
            {
                removeId = r.Id;
                removeUntil = now.AddSeconds(3);
                app.Toast(Tr.T("Appuie encore sur ☰ pour retirer «\u00A0" + card.Title + "\u00A0» de «\u00A0Continuer à regarder\u00A0»",
                    "Press ☰ again to remove “" + card.Title + "” from “Continue watching”"));
                return;
            }
            removeId = null;
            app.Library.RemoveHistory(r.Id);
            app.Toast(Tr.T("Retiré de «\u00A0Continuer à regarder\u00A0»", "Removed from “Continue watching”"));
        }

        // ───────────────────────────── Films et séries ─────────────────────────────

        async Task LoadRowsAsync()
        {
            var repo = app.Repo;
            var key = app.Source?.CacheKey;
            if (repo == null || key == null || rowsLoadedFor == key) return;
            rowsLoadedFor = key;
            try
            {
                var cats = app.Visible(await repo.VodCategoriesAsync());
                // Catégorie « nouveautés » si le fournisseur en a une, sinon la première
                var pick = cats.FirstOrDefault(c =>
                {
                    var f = TextTools.Fold(c.Name);
                    return f.Contains("nouveau") || f.Contains("new") || f.Contains("recent") || f.Contains("dernier");
                }) ?? cats.FirstOrDefault();
                if (pick != null)
                {
                    var movies = await repo.MoviesAsync(pick.Id);
                    if (!ReferenceEquals(repo, app.Repo)) return;
                    moviesGroup = pick.Name;
                    latestMovies = movies.Where(m => !app.IsHidden(m)).OrderByDescending(m => m.Added ?? DateTimeOffset.MinValue).Take(24).ToList();
                }
            }
            catch (Exception e)
            {
                // Redemandés au prochain affichage de l'accueil, ou dès que les chaînes se chargent
                rowsLoadedFor = null;
                Journal.Write("Accueil, films : " + FluxException.MessageOf(e));
            }
            try
            {
                var cats = app.Visible(await repo.SeriesCategoriesAsync());
                var first = cats.FirstOrDefault();
                if (first != null)
                {
                    var list = await repo.SeriesAsync(first.Id);
                    if (!ReferenceEquals(repo, app.Repo)) return;
                    seriesGroup = first.Name;
                    featuredSeries = list.Where(s => !app.IsHidden(s)).OrderByDescending(s => s.LastModified ?? DateTimeOffset.MinValue).Take(24).ToList();
                }
            }
            catch (Exception e)
            {
                rowsLoadedFor = null;
                Journal.Write("Accueil, séries : " + FluxException.MessageOf(e));
            }
            if (shown) Refresh();
        }
    }
}
