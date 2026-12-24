using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluxTV.Core;
using FluxTV.Services;
using FluxTV.UI;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Navigation;

namespace FluxTV.Views
{
    /// <summary>
    /// Recherche dans les chaînes, les films et les séries (accents et majuscules ignorés), résultats classés : nom
    /// égal à la recherche, puis qui commence par elle, puis un mot qui commence par elle, puis le reste (les plus
    /// courts d'abord). Champ vide : les dernières recherches, relancées d'un appui.
    /// </summary>
    public sealed partial class SearchPage : TvPage
    {
        const int MaxResults = 60;
        const int MaxRecent = 8;

        readonly AppState app = AppState.Current;
        readonly DispatcherTimer debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        List<(string Key, Movie Item)> movies;
        List<(string Key, Series Item)> series;
        List<(string Key, LiveChannel Item)> channels;
        /// <summary>Noms des catégories (identifiant → nom), enregistrés avec les favoris et les reprises.</summary>
        Dictionary<string, string> movieGroups = new Dictionary<string, string>();
        Dictionary<string, string> seriesGroups = new Dictionary<string, string>();
        List<CategoryItem> recent = new List<CategoryItem>();
        LiveCatalog channelsFor;
        string indexedFor;
        int token;
        bool shown;
        /// <summary>Listes changées pendant que la page était cachée : la recherche est refaite au retour.</summary>
        bool stale;
        /// <summary>Recherche choisie ou validée : le focus passe au premier résultat dès qu'il arrive.</summary>
        bool focusResults;
        /// <summary>Texte mis par l'app dans le champ (recherche déjà lancée : pas de seconde recherche différée).</summary>
        string programmaticText;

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
            app.SourceChanged += OnSourceChanged;
            // Recherche faite avant l'arrivée des chaînes : elles s'y ajoutent dès qu'elles sont là
            app.LiveChanged += () =>
            {
                var query = Clean(Query.Text);
                if (app.Live == null || ReferenceEquals(channelsFor, app.Live) || query.Length < 2 || TextTools.QueryWords(query).Count == 0) return;
                if (shown) Rerun();
                else stale = true;
            };
            GotFocus += OnPageFocus;
            Loaded += (s, e) =>
            {
                shown = true;
                if (stale) Rerun();
                else if (Query.Text.Trim().Length < 2) ShowEmptyState();
            };
            Unloaded += (s, e) => shown = false;
            ShowEmptyState();
        }

        /// <summary>
        /// Nouvelle source : champ vidé (dernières recherches). Même source (listes actualisées ou mises à jour en
        /// arrière-plan, contenus pour adultes masqués ou non) : la recherche reste et ses résultats sont refaits, tout
        /// de suite si la page est affichée, sinon au retour sur la page.
        /// </summary>
        void OnSourceChanged()
        {
            var sameSource = indexedFor != null && indexedFor == app.Source?.CacheKey;
            movies = null;
            series = null;
            channels = null;
            indexedFor = null;
            // Recherche en cours abandonnée : ses résultats viendraient des anciennes listes
            ++token;
            if (!sameSource)
            {
                debounce.Stop();
                programmaticText = "";
                Query.Text = "";
                ShowRows(new List<CardItem>(), new List<CardItem>(), new List<CardItem>());
                ShowEmptyState();
                return;
            }
            if (shown) Rerun();
            else stale = true;
        }

        /// <summary>Résultats refaits pour la recherche en cours, le focus gardé sur le même résultat.</summary>
        void Rerun()
        {
            stale = false;
            debounce.Stop();
            _ = RunAsync(Query.Text);
        }

        /// <summary>
        /// Aides manette du bas selon le focus : Ⓐ écrit dans le champ, relance une dernière recherche (☰ la retire),
        /// ouvre ou lance un résultat ; Ⓨ favori sur un résultat.
        /// </summary>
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
            var onRecent = Tv.IsInside(focused, RecentList) && Tv.ItemOf(RecentList, focused) is CategoryItem;
            if (card != null)
                OpenHint.Text = card.Kind == CardKind.Channel ? Tr.T("Regarder", "Watch") : Tr.T("Ouvrir", "Open");
            else if (onRecent)
                OpenHint.Text = Tr.T("Rechercher", "Search");
            else
                OpenHint.Text = ReferenceEquals(focused, Query) ? Tr.T("Écrire", "Type") : Tr.T("Choisir", "Select");
            FavoriteHint.Visibility = card != null ? Visibility.Visible : Visibility.Collapsed;
            RemoveHint.Visibility = onRecent ? Visibility.Visible : Visibility.Collapsed;
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            if (e.Parameter is string q && q.Length > 0)
            {
                programmaticText = q;
                Query.Text = q;
                debounce.Stop();
                _ = RunAsync(q);
            }
        }

        public override void FocusDefault() => Query.Focus(FocusState.Keyboard);

        void OnQueryFocus(object sender, RoutedEventArgs e) => Scroller.ChangeView(null, 0, null);

        void OnQueryChanged(object sender, TextChangedEventArgs e)
        {
            // Texte mis par l'app (dernière recherche choisie) : la recherche est déjà lancée
            if (programmaticText != null && Query.Text == programmaticText)
            {
                programmaticText = null;
                return;
            }
            programmaticText = null;
            debounce.Stop();
            debounce.Start();
        }

        void OnQueryKeyDown(object sender, KeyRoutedEventArgs e)
        {
            // Entrée (touche « Rechercher » du clavier de la console) : recherche validée, gardée dans les dernières
            if (e.Key == VirtualKey.Enter)
            {
                e.Handled = true;
                var q = Clean(Query.Text);
                if (q.Length < 2) return;
                Remember(q);
                focusResults = true;
                debounce.Stop();
                _ = RunAsync(Query.Text);
                return;
            }
            // Bas depuis le champ : les dernières recherches, ou le premier résultat
            if (Keys.IsDown(e.Key))
            {
                if (RecentPanel.Visibility == Visibility.Visible && Tv.FocusIndex(RecentList, 0))
                {
                    e.Handled = true;
                    return;
                }
                if (FocusFirstResult()) e.Handled = true;
            }
        }

        bool FocusFirstResult()
        {
            foreach (var row in new[] { ChannelsRow, MoviesRow, SeriesRow })
                if (row.Visibility == Visibility.Visible && row.FocusFirst()) return true;
            return false;
        }

        // ───────────────────────────── Dernières recherches ─────────────────────────────

        /// <summary>Champ vide : l'invitation à écrire, et les dernières recherches s'il y en a.</summary>
        void ShowEmptyState()
        {
            SetState(false, Tr.T("Appuie sur Ⓐ pour écrire avec le clavier de la console.", "Press Ⓐ to type with the console keyboard."));
            recent = RecentSearches().Select(q => new CategoryItem { Id = q, Name = q }).ToList();
            RecentList.ItemsSource = recent;
            RecentPanel.Visibility = recent.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        static string Clean(string s) =>
            string.Join(" ", (s ?? "").Split(new[] { ' ', '\t', '\r', '\n', ' ' }, StringSplitOptions.RemoveEmptyEntries));

        List<string> RecentSearches() =>
            (app.Settings.RecentSearches ?? "").Split('\n').Select(Clean).Where(q => q.Length > 0).Take(MaxRecent).ToList();

        /// <summary>
        /// Recherche gardée en tête des dernières recherches, quand un résultat est ouvert ou la recherche validée (pas
        /// à chaque lettre). La même recherche (accents, majuscules et espaces ignorés) n'y est qu'une fois ; 8 au plus.
        /// </summary>
        void Remember(string text)
        {
            var q = Clean(text);
            // Essais automatiques (captures d'écran) : rien n'est enregistré
            if (q.Length < 2 || app.TestMode) return;
            var key = TextTools.Fold(q);
            var list = new List<string> { q };
            list.AddRange(RecentSearches().Where(r => TextTools.Fold(r) != key));
            app.Settings.RecentSearches = string.Join("\n", list.Take(MaxRecent));
        }

        void Forget(string text)
        {
            var key = TextTools.Fold(Clean(text));
            app.Settings.RecentSearches = string.Join("\n", RecentSearches().Where(r => TextTools.Fold(r) != key));
        }

        /// <summary>Ⓐ sur une dernière recherche : elle remplit le champ et se relance ; le focus passe au premier résultat.</summary>
        void OnRecentClick(object sender, ItemClickEventArgs e)
        {
            if (!(e.ClickedItem is CategoryItem item)) return;
            // Le focus quitte la pastille avant qu'elle disparaisse
            Query.Focus(FocusState.Keyboard);
            programmaticText = item.Name;
            Query.Text = item.Name;
            Query.SelectionStart = Query.Text.Length;
            Remember(item.Name);
            focusResults = true;
            debounce.Stop();
            _ = RunAsync(item.Name);
        }

        /// <summary>☰ sur une dernière recherche : elle est retirée (le focus passe à sa voisine, ou au champ).</summary>
        void OnRecentKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (!Keys.IsMenu(e.Key) || !(Tv.ItemOf(RecentList, e.OriginalSource) is CategoryItem item)) return;
            e.Handled = true;
            // Touche maintenue : une seule recherche retirée
            if (e.KeyStatus.WasKeyDown) return;
            var index = recent.IndexOf(item);
            Forget(item.Name);
            ShowEmptyState();
            if (recent.Count > 0) Tv.Later(() => Tv.FocusIndex(RecentList, Math.Min(Math.Max(0, index), recent.Count - 1)));
            else Query.Focus(FocusState.Keyboard);
            app.Toast(Tr.T("Retirée des dernières recherches", "Removed from recent searches"));
        }

        // ───────────────────────────── Recherche ─────────────────────────────

        async Task RunAsync(string text)
        {
            var mine = ++token;
            var query = Clean(text);
            var words = TextTools.QueryWords(query);
            if (words.Count == 0 || query.Length < 2)
            {
                focusResults = false;
                ShowRows(new List<CardItem>(), new List<CardItem>(), new List<CardItem>());
                ShowEmptyState();
                return;
            }
            RecentPanel.Visibility = Visibility.Collapsed;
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
                var index = channels;
                var foundChannels = await Task.Run(() => Rank(index, words, query));
                if (mine != token) return;
                SetRow(ChannelsRow, foundChannels.Items.Select(ChannelCard).ToList(), foundChannels.Total);

                // Un groupe à la fois : des films qui ne se chargent pas n'empêchent pas de trouver les séries
                var foundMovies = await SearchInAsync(() => MovieIndexAsync(repo, mine), words, query);
                if (mine != token) return;
                SetRow(MoviesRow, foundMovies.Items.Select(MovieCard).ToList(), foundMovies.Total);

                var foundSeries = await SearchInAsync(() => SeriesIndexAsync(repo, mine), words, query);
                if (mine != token) return;
                SetRow(SeriesRow, foundSeries.Items.Select(SeriesCard).ToList(), foundSeries.Total);

                var total = foundChannels.Items.Count + foundMovies.Items.Count + foundSeries.Items.Count;
                var missing = MissingText(app.Live == null ? app.LiveError : null, foundMovies.Error, foundSeries.Error);
                SetState(false, missing ?? (total > 0 ? ""
                    : Tr.T("Aucun résultat pour «\u00A0" + query + "\u00A0».", "No results for “" + query + "”.", "Nenhum resultado para “" + query + "”.")));
                // Recherche choisie ou validée : le focus passe du champ au premier résultat (s'il n'est pas allé ailleurs)
                if (focusResults)
                {
                    focusResults = false;
                    if (total > 0 && ReferenceEquals(FocusManager.GetFocusedElement(), Query)) Tv.Later(() => FocusFirstResult());
                }
            }
            catch (OperationCanceledException)
            {
                // Source remplacée ou supprimée pendant la recherche : rien à afficher
            }
            catch (Exception e)
            {
                if (mine == token) SetState(false, FluxException.MessageOf(e));
            }
        }

        /// <summary>
        /// Films à chercher : liste complète chargée une fois, sans les catégories masquées ni les contenus pour adultes si
        /// demandé (catégorie pour adultes, ou contenu marqué comme tel par le fournisseur).
        /// </summary>
        async Task<List<(string Key, Movie Item)>> MovieIndexAsync(Repository repo, int mine)
        {
            if (movies != null) return movies;
            SetState(true, Tr.T("Recherche dans les films…", "Searching movies…"));
            var hide = app.Settings.HideAdult;
            var cats = await repo.VodCategoriesAsync();
            var hidden = HiddenIds(cats, ContentKind.Movie);
            var all = await repo.AllMoviesAsync();
            var made = await Task.Run(() => all.Where(m => !hidden.Contains(m.CategoryId) && !(hide && m.IsAdult)).Select(m => (TextTools.Fold(m.Name), m)).ToList());
            // Autre recherche, ou listes remplacées entre-temps : cette liste ne sert plus
            if (mine != token) throw new OperationCanceledException();
            movieGroups = GroupNames(cats);
            return movies = made;
        }

        /// <summary>Séries à chercher, comme les films.</summary>
        async Task<List<(string Key, Series Item)>> SeriesIndexAsync(Repository repo, int mine)
        {
            if (series != null) return series;
            SetState(true, Tr.T("Recherche dans les séries…", "Searching series…"));
            var hide = app.Settings.HideAdult;
            var cats = await repo.SeriesCategoriesAsync();
            var hidden = HiddenIds(cats, ContentKind.Series);
            var all = await repo.AllSeriesAsync();
            var made = await Task.Run(() => all.Where(s => !hidden.Contains(s.CategoryId) && !(hide && s.IsAdult)).Select(s => (TextTools.Fold(s.Name), s)).ToList());
            if (mine != token) throw new OperationCanceledException();
            seriesGroups = GroupNames(cats);
            return series = made;
        }

        /// <summary>Recherche dans un groupe ; s'il ne se charge pas : aucun résultat, et la cause (il sera redemandé à la recherche suivante).</summary>
        static async Task<(List<T> Items, int Total, string Error)> SearchInAsync<T>(Func<Task<List<(string Key, T Item)>>> index, List<string> words, string query)
        {
            try
            {
                var list = await index();
                var found = await Task.Run(() => Rank(list, words, query));
                return (found.Items, found.Total, null);
            }
            catch (Exception e) when (!(e is OperationCanceledException))
            {
                return (new List<T>(), 0, FluxException.MessageOf(e));
            }
        }

        /// <summary>
        /// Groupes qui n'ont pas pu être cherchés et pourquoi (« Recherche incomplète : il manque les films et les séries. »
        /// puis la cause) ; null si tout a été cherché. Chaque paramètre : la cause de l'échec, ou null.
        /// </summary>
        static string MissingText(string channels, string movies, string series)
        {
            var groups = new List<string>();
            if (channels != null) groups.Add(Tr.T("les chaînes", "channels", "os canais"));
            if (movies != null) groups.Add(Tr.T("les films", "movies", "os filmes"));
            if (series != null) groups.Add(Tr.T("les séries", "series", "as séries"));
            if (groups.Count == 0) return null;
            var last = groups[groups.Count - 1];
            var names = groups.Count == 1 ? last : string.Join(", ", groups.Take(groups.Count - 1)) + Tr.T(" et ", " and ", " e ") + last;
            return Tr.T("Recherche incomplète\u00A0: il manque " + names + ".", "Incomplete search: " + names + " are missing.", "Busca incompleta: faltam " + names + ".")
                + " " + (channels ?? movies ?? series);
        }

        /// <summary>
        /// Résultats classés (voir <see cref="SearchRank"/>) : un tri rapide garde ceux qui contiennent tous les mots,
        /// puis seuls ceux-là sont classés. Au plus 60, et leur nombre avant la coupe.
        /// </summary>
        static (List<T> Items, int Total) Rank<T>(List<(string Key, T Item)> index, List<string> words, string query)
        {
            var top = SearchRank.Top(index.Where(x => TextTools.MatchesFolded(x.Key, words)), x => x.Key, query, MaxResults, out var total);
            return (top.Select(x => x.Item).ToList(), total);
        }

        /// <summary>
        /// Cartes d'une rangée remplacées, avec leur nombre (« 60+ » si la liste est coupée). Si le focus était sur une
        /// de ses cartes et qu'elle a été refaite, il reste sur le même résultat (ou à la même place, ou sur le champ).
        /// </summary>
        void SetRow(CardRow row, List<CardItem> items, int total)
        {
            var focused = row.ContainsFocus ? Tv.FocusedItem(row.ListView) as CardItem : null;
            var index = focused == null ? -1 : row.Items.IndexOf(focused);
            row.SetItems(items);
            // Le compteur de la rangée montre le nombre de cartes : « 60+ » quand il y avait plus de résultats
            if (total > items.Count && items.Count > 0 && row.FindName("CountText") is TextBlock count) count.Text = items.Count + "+";
            if (index < 0 || row.Items.Contains(focused)) return;
            var i = items.FindIndex(c => c.Id == focused.Id);
            if (i < 0) i = Math.Min(index, items.Count - 1);
            Tv.Later(() =>
            {
                if (i < 0 || !Tv.FocusIndex(row.ListView, i)) Query.Focus(FocusState.Keyboard);
            });
        }

        /// <summary>Catégories masquées (contrôle parental ; pour adultes, si demandé).</summary>
        HashSet<string> HiddenIds(List<Category> cats, ContentKind kind)
        {
            var visible = new HashSet<string>(app.Visible(cats, kind).Select(c => c.Id));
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

        CardItem ChannelCard(LiveChannel ch)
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

        /// <summary>Résultat ouvert : la recherche rejoint les dernières recherches.</summary>
        void OnInvoked(CardItem card)
        {
            Remember(Query.Text);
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
