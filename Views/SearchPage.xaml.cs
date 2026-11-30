using System;
using System.Collections.Generic;
using System.Linq;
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
    /// <summary>Recherche dans les chaînes, les films et les séries (accents et majuscules ignorés).</summary>
    public sealed partial class SearchPage : TvPage
    {
        const int MaxResults = 60;

        readonly AppState app = AppState.Current;
        readonly DispatcherTimer debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        List<(string Key, Movie Item)> movies;
        List<(string Key, Series Item)> series;
        List<(string Key, LiveChannel Item)> channels;
        /// <summary>Noms des catégories (identifiant → nom), enregistrés avec les favoris et les reprises.</summary>
        Dictionary<string, string> movieGroups = new Dictionary<string, string>();
        Dictionary<string, string> seriesGroups = new Dictionary<string, string>();
        LiveCatalog channelsFor;
        string indexedFor;
        int token;

        public SearchPage()
        {
            InitializeComponent();
            NavigationCacheMode = NavigationCacheMode.Required;
            debounce.Tick += (s, e) =>
            {
                debounce.Stop();
                _ = RunAsync(Query.Text);
            };
            foreach (var row in new[] { ChannelsRow, MoviesRow, SeriesRow })
            {
                row.Invoked += OnInvoked;
                row.FavoriteRequested += OnFavorite;
                row.Realized += c =>
                {
                    if (c.Payload is LiveChannel ch) app.RequestProgrammes(ch);
                };
            }
            // Nouvelle source, listes actualisées ou contenus pour adultes masqués ou non : index refaits
            app.SourceChanged += () =>
            {
                movies = null;
                series = null;
                channels = null;
                indexedFor = null;
                Query.Text = "";
                ShowRows(new List<CardItem>(), new List<CardItem>(), new List<CardItem>());
            };
            GotFocus += OnPageFocus;
        }

        /// <summary>Aides manette du bas selon le focus : Ⓐ écrit dans le champ, ouvre ou lance un résultat ; Ⓨ favori sur un résultat.</summary>
        void OnPageFocus(object sender, RoutedEventArgs e)
        {
            var focused = e.OriginalSource as DependencyObject;
            CardItem card = null;
            foreach (var row in new[] { ChannelsRow, MoviesRow, SeriesRow })
                if (Tv.IsInside(focused, row))
                {
                    card = Tv.ItemOf(row.ListView, focused) as CardItem;
                    break;
                }
            if (card != null)
                OpenHint.Text = card.Kind == CardKind.Channel ? Tr.T("Regarder", "Watch") : Tr.T("Ouvrir", "Open");
            else
                OpenHint.Text = ReferenceEquals(focused, Query) ? Tr.T("Écrire", "Type") : Tr.T("Choisir", "Select");
            FavoriteHint.Visibility = card != null ? Visibility.Visible : Visibility.Collapsed;
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            if (e.Parameter is string q && q.Length > 0)
            {
                Query.Text = q;
                debounce.Stop();
                _ = RunAsync(q);
            }
        }

        public override void FocusDefault() => Query.Focus(FocusState.Keyboard);

        void OnQueryFocus(object sender, RoutedEventArgs e) => Scroller.ChangeView(null, 0, null);

        void OnQueryChanged(object sender, TextChangedEventArgs e)
        {
            debounce.Stop();
            debounce.Start();
        }

        void OnQueryKeyDown(object sender, KeyRoutedEventArgs e)
        {
            // Bas depuis le champ : premier résultat
            if (Keys.IsDown(e.Key))
            {
                foreach (var row in new[] { ChannelsRow, MoviesRow, SeriesRow })
                    if (row.Visibility == Visibility.Visible && row.FocusFirst())
                    {
                        e.Handled = true;
                        return;
                    }
            }
        }

        // ───────────────────────────── Recherche ─────────────────────────────

        async Task RunAsync(string text)
        {
            var mine = ++token;
            var words = TextTools.QueryWords(text ?? "");
            if (words.Count == 0 || (text ?? "").Trim().Length < 2)
            {
                ShowRows(new List<CardItem>(), new List<CardItem>(), new List<CardItem>());
                SetState(false, Tr.T("Appuie sur Ⓐ pour écrire avec le clavier de la console.", "Press Ⓐ to type with the console keyboard."));
                return;
            }
            var repo = app.Repo;
            if (repo == null) return;
            try
            {
                if (indexedFor != app.Source.CacheKey)
                {
                    movies = null;
                    series = null;
                    channels = null;
                    indexedFor = app.Source.CacheKey;
                }
                // Chaînes : déjà chargées
                if (channels == null || !ReferenceEquals(channelsFor, app.Live))
                {
                    var visible = app.VisibleChannels();
                    channelsFor = app.Live;
                    channels = await Task.Run(() => visible.Select(c => (TextTools.Fold(c.Name), c)).ToList());
                }
                var foundChannels = await Task.Run(() => channels.Where(c => TextTools.MatchesFolded(c.Key, words)).Take(MaxResults).Select(c => c.Item).ToList());
                if (mine != token) return;
                ChannelsRow.SetItems(foundChannels.Select(c => ChannelCard(c, foundChannels)).ToList());

                // Films et séries : listes complètes chargées une fois (contenus pour adultes masqués si demandé :
                // catégorie pour adultes, ou contenu marqué comme tel par le fournisseur)
                var hide = app.Settings.HideAdult;
                if (movies == null)
                {
                    SetState(true, Tr.T("Recherche dans les films…", "Searching movies…"));
                    var cats = await repo.VodCategoriesAsync();
                    var hidden = HiddenIds(cats);
                    var all = await repo.AllMoviesAsync();
                    movieGroups = GroupNames(cats);
                    movies = await Task.Run(() => all.Where(m => !hidden.Contains(m.CategoryId) && !(hide && m.IsAdult)).Select(m => (TextTools.Fold(m.Name), m)).ToList());
                }
                var foundMovies = await Task.Run(() => movies.Where(m => TextTools.MatchesFolded(m.Key, words)).Take(MaxResults).Select(m => m.Item).ToList());
                if (mine != token) return;
                MoviesRow.SetItems(foundMovies.Select(MovieCard).ToList());

                if (series == null)
                {
                    SetState(true, Tr.T("Recherche dans les séries…", "Searching series…"));
                    var cats = await repo.SeriesCategoriesAsync();
                    var hidden = HiddenIds(cats);
                    var all = await repo.AllSeriesAsync();
                    seriesGroups = GroupNames(cats);
                    series = await Task.Run(() => all.Where(s => !hidden.Contains(s.CategoryId) && !(hide && s.IsAdult)).Select(s => (TextTools.Fold(s.Name), s)).ToList());
                }
                var foundSeries = await Task.Run(() => series.Where(s => TextTools.MatchesFolded(s.Key, words)).Take(MaxResults).Select(s => s.Item).ToList());
                if (mine != token) return;
                SeriesRow.SetItems(foundSeries.Select(SeriesCard).ToList());

                var total = foundChannels.Count + foundMovies.Count + foundSeries.Count;
                SetState(false, total == 0 ? Tr.T("Aucun résultat pour «\u00A0" + text.Trim() + "\u00A0».", "No results for “" + text.Trim() + "”.") : "");
            }
            catch (Exception e)
            {
                if (mine == token) SetState(false, FluxException.MessageOf(e));
            }
        }

        /// <summary>Catégories masquées (pour adultes, si demandé).</summary>
        HashSet<string> HiddenIds(List<Category> cats)
        {
            var visible = new HashSet<string>(app.Visible(cats).Select(c => c.Id));
            return new HashSet<string>(cats.Where(c => !visible.Contains(c.Id)).Select(c => c.Id));
        }

        static Dictionary<string, string> GroupNames(List<Category> cats)
        {
            var d = new Dictionary<string, string>();
            foreach (var c in cats)
                if (c.Id != null && !d.ContainsKey(c.Id)) d[c.Id] = c.Name;
            return d;
        }

        static string GroupOf(Dictionary<string, string> groups, string categoryId) =>
            categoryId != null && groups.TryGetValue(categoryId, out var name) ? name : null;

        void ShowRows(List<CardItem> ch, List<CardItem> mv, List<CardItem> sr)
        {
            ChannelsRow.SetItems(ch);
            MoviesRow.SetItems(mv);
            SeriesRow.SetItems(sr);
        }

        void SetState(bool busy, string text)
        {
            StateRing.IsActive = busy;
            StateRing.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            StateText.Text = text ?? "";
            StatePanel.Visibility = busy || !string.IsNullOrEmpty(text) ? Visibility.Visible : Visibility.Collapsed;
        }

        // ───────────────────────────── Cartes ─────────────────────────────

        CardItem ChannelCard(LiveChannel ch, List<LiveChannel> list)
        {
            var now = app.NowNext(ch).Now;
            return new CardItem
            {
                Kind = CardKind.Channel,
                Payload = ch,
                Id = ch.Id,
                Title = ch.Name,
                Subtitle = now?.Title ?? app.CategoryName(ch.CategoryId),
                Image = ch.Logo,
                IsLogo = true,
                LiveProgress = true,
                Number = ch.Num > 0 ? ch.Num.ToString() : null,
                Progress = now?.Progress(DateTimeOffset.UtcNow) ?? 0,
            };
        }

        CardItem MovieCard(Movie m) => new CardItem
        {
            Kind = CardKind.Movie,
            Payload = m,
            Id = m.Id,
            Title = m.Name,
            Subtitle = m.Year?.ToString() ?? "",
            Image = m.Poster,
            Badge = m.Badges.FirstOrDefault(),
            Progress = app.Library.Resume(m.Id)?.Fraction ?? 0,
            Watched = app.Library.IsWatched(m.Id),
        };

        CardItem SeriesCard(Series s) => new CardItem
        {
            Kind = CardKind.Series,
            Payload = s,
            Id = s.Id,
            Title = s.Name,
            Subtitle = s.Year?.ToString() ?? "",
            Image = s.Cover,
        };

        void OnInvoked(CardItem card)
        {
            switch (card.Payload)
            {
                case LiveChannel ch:
                    var list = ChannelsRow.Items.Select(c => c.Payload).OfType<LiveChannel>().ToList();
                    app.Play(ch, list);
                    break;
                case Movie m:
                    ShellPage.Current?.OpenMovie(m, GroupOf(movieGroups, m.CategoryId));
                    break;
                case Series s:
                    ShellPage.Current?.OpenSeries(s, GroupOf(seriesGroups, s.CategoryId));
                    break;
            }
        }

        void OnFavorite(CardItem card)
        {
            switch (card.Payload)
            {
                case LiveChannel ch:
                    app.ToggleFavorite(ch.Ref(app.CategoryName(ch.CategoryId)));
                    break;
                case Movie m:
                    app.ToggleFavorite(m.Ref(GroupOf(movieGroups, m.CategoryId)));
                    break;
                case Series s:
                    app.ToggleFavorite(s.Ref(GroupOf(seriesGroups, s.CategoryId)));
                    break;
            }
        }
    }
}
