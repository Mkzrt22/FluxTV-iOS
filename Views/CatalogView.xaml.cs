using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluxTV.Core;
using FluxTV.Services;
using FluxTV.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;

namespace FluxTV.Views
{
    /// <summary>
    /// Catalogue de films ou de séries : catégories à gauche, affiches à droite, tri (mémorisé, commun aux films et aux
    /// séries). Ⓨ : favori (la catégorie « Favoris » suit tout de suite, dans l'ordre d'ajout : pas de tri). ☰ sur une
    /// catégorie : la masquer (contrôle parental ; code parental demandé s'il existe, sinon un second appui confirme).
    /// </summary>
    public sealed partial class CatalogView : UserControl
    {
        const string FavoritesId = "\u0001fav";
        const string AllId = "\u0001all";
        /// <summary>Tris proposés, dans l'ordre de la pastille (valeurs du réglage CatalogSort).</summary>
        static readonly string[] SortKeys = { "provider", "recent", "title", "rating" };
        /// <summary>Sans code parental : temps laissé pour confirmer le masquage d'une catégorie (second ☰), celui du message.</summary>
        static readonly TimeSpan HideConfirmTime = TimeSpan.FromSeconds(4);

        readonly AppState app = AppState.Current;
        readonly DispatcherTimer categoryTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(420) };
        List<CategoryItem> categories = new List<CategoryItem>();
        List<CardItem> cards = new List<CardItem>();
        /// <summary>Affiches de la catégorie dans l'ordre du fournisseur (base de chaque tri).</summary>
        List<CardItem> loadedCards = new List<CardItem>();
        /// <summary>Catégorie montrée ou non (« Tous les films », « Toutes les séries »), voir <see cref="AppState.ShownIn"/>.</summary>
        Func<string, bool> shownCategory = id => true;
        CategoryItem current;
        CategoryItem pending;
        string loadedFor;
        /// <summary>Source dont les listes sont affichées : rechargée, la page garde sa catégorie et son focus.</summary>
        string shownFor;
        string sortKey = SortKeys[0];
        int loadToken;
        bool shown;
        /// <summary>
        /// Focus promis aux affiches, encore en chargement, et l'élément qui l'a d'ici là : s'il l'a perdu entre-temps (on
        /// est allé dans le menu, sur une autre catégorie), les affiches ne le prennent plus.
        /// </summary>
        bool wantFocus;
        object focusFrom;
        /// <summary>Dernière affiche choisie : le focus y revient en revenant sur l'onglet.</summary>
        string lastCardId;
        /// <summary>Catégorie voisine d'une catégorie masquée à l'instant : affichée et focalisée après le rechargement.</summary>
        string afterHideId;
        /// <summary>Sans code parental : catégorie dont le masquage attend un second ☰, jusqu'à ce moment.</summary>
        string confirmHideId;
        DateTime confirmHideUntil;
        /// <summary>Code parental demandé pour masquer une catégorie (pavé ouvert).</summary>
        bool hiding;

        /// <summary>Séries (sinon films).</summary>
        public bool IsSeries { get; set; }

        public CatalogView()
        {
            InitializeComponent();
            ApplySort(app.Settings.CatalogSort);
            categoryTimer.Tick += (s, e) =>
            {
                categoryTimer.Stop();
                if (pending != null && pending != current) _ = ShowCategoryAsync(pending);
            };
            app.SourceChanged += () =>
            {
                loadedFor = null;
                if (shown) _ = LoadAsync();
            };
            app.Library.Changed += OnLibraryChanged;
            PosterGrid.GotFocus += (s, e) =>
            {
                if (Tv.ItemOf(PosterGrid, e.OriginalSource) is CardItem card) lastCardId = card.Id;
            };
            GotFocus += (s, e) =>
            {
                var focused = e.OriginalSource as DependencyObject;
                ShowFocused(Tv.IsInside(focused, PosterGrid) ? Tv.ItemOf(PosterGrid, focused) as CardItem : null,
                            Tv.IsInside(focused, Categories) ? Tv.ItemOf(Categories, focused) as CategoryItem : null);
            };
            Loaded += (s, e) =>
            {
                shown = true;
                TitleText.Text = IsSeries ? Tr.T("Séries", "Series") : Tr.T("Films", "Movies");
                // Tri changé sur l'autre onglet (le réglage est commun aux films et aux séries)
                if (ApplySort(app.Settings.CatalogSort)) Resort();
                if (loadedFor != app.Source?.CacheKey) _ = LoadAsync();
            };
            Unloaded += (s, e) => shown = false;
        }

        /// <summary>
        /// En-tête et aides selon le focus. Sur une affiche : son titre entier (l'affiche le coupe après 2 lignes),
        /// l'année et la note, Ⓐ Ouvrir et Ⓨ Favori. Ailleurs : la catégorie et son nombre ; sur une catégorie du
        /// fournisseur (<paramref name="category"/>), ☰ Masquer.
        /// </summary>
        void ShowFocused(CardItem card, CategoryItem category = null)
        {
            FocusPanel.Visibility = card != null ? Visibility.Visible : Visibility.Collapsed;
            CountText.Visibility = card != null ? Visibility.Collapsed : Visibility.Visible;
            if (card != null)
            {
                FocusTitle.Text = card.Title ?? "";
                FocusDetail.Text = card.Subtitle ?? "";
            }
            OpenHint.Text = card != null ? Tr.T("Ouvrir", "Open") : Tr.T("Choisir", "Select");
            FavoriteHint.Visibility = card != null ? Visibility.Visible : Visibility.Collapsed;
            HideHint.Visibility = card == null && CanHide(category) ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>Catégorie du fournisseur, que l'on peut masquer (pas « Favoris » ni « Tous les films »).</summary>
        static bool CanHide(CategoryItem c) => c != null && c.Id != FavoritesId && c.Id != AllId;

        string Count(int n) => IsSeries
            ? Format.Count(n, "série", "séries", "series", "series", "série", "séries")
            : Format.Count(n, "film", "films", "movie", "movies", "filme", "filmes");

        public void FocusDefault()
        {
            if (cards.Count > 0)
            {
                if (!Tv.IsInside(FocusManager.GetFocusedElement() as DependencyObject, PosterGrid)) FocusCard(lastCardId);
            }
            else if (categories.Count > 0)
            {
                _ = Tv.FocusItemAsync(Categories, current ?? categories[0]);
            }
            else if (RetryButton.Visibility == Visibility.Visible)
            {
                RetryButton.Focus(FocusState.Keyboard);
            }
            else
            {
                FocusWhenReady();
            }
        }

        /// <summary>Le focus passera aux affiches à leur arrivée, s'il n'a pas bougé d'ici là.</summary>
        void FocusWhenReady()
        {
            wantFocus = true;
            focusFrom = FocusManager.GetFocusedElement();
        }

        /// <summary>Chargement fini : true si le focus était promis (<see cref="FocusWhenReady"/>) et n'a pas bougé depuis.</summary>
        bool TakeFocus()
        {
            var promised = wantFocus;
            wantFocus = false;
            var focused = FocusManager.GetFocusedElement();
            return promised && (focused == null || focusFrom == null || ReferenceEquals(focused, focusFrom));
        }

        /// <summary>Affiche choisie en dernier si elle est encore dans la grille, sinon la première.</summary>
        bool FocusCard(string id)
        {
            var i = id == null ? -1 : cards.FindIndex(c => c.Id == id);
            return Tv.FocusIndex(PosterGrid, Math.Max(0, i));
        }

        // ───────────────────────────── Chargement ─────────────────────────────

        /// <summary>
        /// Catégories puis la catégorie de départ. Même source rechargée (listes mises à jour en arrière-plan ou
        /// actualisées, filtre adultes) : rien n'est vidé d'abord, la catégorie affichée et l'affiche sous le focus
        /// restent si elles existent encore.
        /// </summary>
        async Task LoadAsync()
        {
            var repo = app.Repo;
            if (repo == null) return;
            var key = app.Source.CacheKey;
            var reload = shownFor == key && categories.Count > 0;
            // Catégorie masquée à l'instant (☰) : sa voisine prend sa place, à l'écran et sous le focus
            var follow = reload ? afterHideId : null;
            afterHideId = null;
            loadedFor = key;
            if (!reload)
            {
                categories = new List<CategoryItem>();
                cards = new List<CardItem>();
                loadedCards = cards;
                Categories.ItemsSource = null;
                PosterGrid.ItemsSource = null;
                CountText.Text = "";
                ShowLoading(Tr.T("Chargement des catégories…", "Loading categories…"));
            }
            try
            {
                var all = IsSeries ? await repo.SeriesCategoriesAsync() : await repo.VodCategoriesAsync();
                if (!ReferenceEquals(repo, app.Repo)) return;
                shownCategory = app.ShownIn(all, Kind);
                // Genre donné : une catégorie de séries masquée ne cache pas celle des films du même nom (playlist M3U)
                categories = MakeCategories(app.Visible(all, Kind));
                // Ce qui est affiché et sous le focus maintenant, pas au début d'un chargement lent
                var keepCategory = reload ? current?.Id : null;
                var categoryFocused = Tv.FocusedItem(Categories) is CategoryItem;
                Categories.ItemsSource = categories;
                shownFor = key;
                var after = follow != null ? categories.FirstOrDefault(c => c.Id == follow) : null;
                var start = (keepCategory != null ? categories.FirstOrDefault(c => c.Id == keepCategory) : null) ?? after ?? StartCategory();
                if (after != null) _ = Tv.FocusItemAsync(Categories, after);
                else if (categoryFocused) _ = Tv.FocusItemAsync(Categories, start);
                // Même catégorie : l'ancienne grille reste affichée jusqu'à l'arrivée de la nouvelle
                await ShowCategoryAsync(start, lastCardId, quiet: start.Id == keepCategory);
            }
            catch (OperationCanceledException)
            {
                // Source remplacée ou supprimée pendant le chargement : rien à afficher, rechargé au retour
                loadedFor = null;
            }
            catch (Exception e)
            {
                loadedFor = null;
                // Rechargement en échec : ce qui est affiché reste
                if (reload && categories.Count > 0) return;
                ShowMessage(IsSeries ? Tr.T("Impossible de charger les séries", "Couldn’t load series") : Tr.T("Impossible de charger les films", "Couldn’t load movies"),
                    FluxException.MessageOf(e), true);
                if (TakeFocus()) RetryButton.Focus(FocusState.Keyboard);
            }
        }

        /// <summary>Catégorie de nouveautés si le fournisseur en a une, sinon la première (à défaut, les favoris ou « Tous les films »).</summary>
        CategoryItem StartCategory() =>
            categories.FirstOrDefault(c => CanHide(c) && TextTools.IsNewReleases(c.Name)) ?? categories.FirstOrDefault(CanHide) ?? categories[0];

        ContentKind Kind => IsSeries ? ContentKind.Series : ContentKind.Movie;

        List<CategoryItem> MakeCategories(List<Category> visible)
        {
            var list = new List<CategoryItem>();
            var favorites = app.Favorites(Kind).Count;
            if (favorites > 0) list.Add(FavoritesItem(favorites));
            list.Add(new CategoryItem { Id = AllId, Name = IsSeries ? Tr.T("Toutes les séries", "All series") : Tr.T("Tous les films", "All movies") });
            list.AddRange(visible.Select(c => new CategoryItem { Id = c.Id, Name = c.Name }));
            return list;
        }

        static CategoryItem FavoritesItem(int count) =>
            new CategoryItem { Id = FavoritesId, Name = Tr.T("Favoris", "Favorites"), Count = count.ToString() };

        /// <summary>
        /// Affiches d'une catégorie. <paramref name="focusCardId"/> : affiche à reprendre si le focus était dans la grille ;
        /// <paramref name="quiet"/> : la grille en place reste affichée pendant le chargement (même catégorie rechargée).
        /// Le focus ne passe aux affiches que s'il les attendait : parti ailleurs pendant un chargement lent, il y reste.
        /// </summary>
        async Task ShowCategoryAsync(CategoryItem c, string focusCardId = null, bool quiet = false)
        {
            if (current != null) current.IsCurrent = false;
            current = c;
            c.IsCurrent = true;
            UpdateSortButton();
            var token = ++loadToken;
            var repo = app.Repo;
            var keepCard = false;
            if (!quiet)
            {
                if (Tv.IsInside(FocusManager.GetFocusedElement() as DependencyObject, PosterGrid))
                {
                    // Grille vidée sous le focus : la catégorie le garde pendant le chargement (il ne tombe pas dans le menu)
                    Tv.FocusIndex(Categories, categories.IndexOf(c));
                    FocusWhenReady();
                    keepCard = true;
                }
                ShowLoading(Tr.T("Chargement…", "Loading…"));
                PosterGrid.ItemsSource = null;
                cards = new List<CardItem>();
                loadedCards = cards;
            }
            try
            {
                List<CardItem> list;
                // « Tous les films » : la source n'en propose aucun (sinon, une liste vide veut dire que tout est masqué)
                var none = false;
                // Contenus pour adultes masqués aussi un par un (marqués par le fournisseur dans une catégorie ordinaire)
                if (IsSeries)
                {
                    List<Series> series;
                    if (c.Id == FavoritesId)
                        series = app.Favorites(ContentKind.Series).Select(Series.FromRef).ToList();
                    else if (c.Id == AllId)
                    {
                        var all = await repo.AllSeriesAsync();
                        none = all.Count == 0;
                        series = all.Where(s => shownCategory(s.CategoryId) && !app.IsHidden(s)).ToList();
                    }
                    else
                        series = (await repo.SeriesAsync(c.Id)).Where(s => !app.IsHidden(s)).ToList();
                    list = series.Select(s => SeriesCard(s, c)).ToList();
                }
                else
                {
                    List<Movie> movies;
                    if (c.Id == FavoritesId)
                        movies = app.Favorites(ContentKind.Movie).Select(Movie.FromRef).ToList();
                    else if (c.Id == AllId)
                    {
                        var all = await repo.AllMoviesAsync();
                        none = all.Count == 0;
                        movies = all.Where(m => shownCategory(m.CategoryId) && !app.IsHidden(m)).ToList();
                    }
                    else
                        movies = (await repo.MoviesAsync(c.Id)).Where(m => !app.IsHidden(m)).ToList();
                    list = movies.Select(m => MovieCard(m, c)).ToList();
                }
                if (token != loadToken || !ReferenceEquals(repo, app.Repo)) return;
                // Focus promis aux affiches, dans la grille rechargée (sa place est reprise après le remplacement), ou resté sur
                // « Réessayer » (il quitte le bouton avant qu'il disparaisse)
                var inGrid = Tv.IsInside(FocusManager.GetFocusedElement() as DependencyObject, PosterGrid);
                var onRetry = RetryButton.FocusState != FocusState.Unfocused;
                var focusCards = TakeFocus() || inGrid || onRetry;
                keepCard = keepCard || inGrid;
                if (onRetry) Tv.FocusIndex(Categories, categories.IndexOf(c));
                loadedCards = list;
                cards = c.Id == FavoritesId ? list : Sorted(list);
                PosterGrid.ItemsSource = cards;
                if (c.Count == null) c.Count = cards.Count.ToString();
                CountText.Text = c.Name + " · " + Count(cards.Count);
                if (cards.Count == 0) ShowEmpty(c, none);
                else HideState();
                if (focusCards)
                {
                    var id = keepCard ? focusCardId : null;
                    Tv.Later(() =>
                    {
                        if (!FocusCard(id) && cards.Count == 0 && current != null) _ = Tv.FocusItemAsync(Categories, current);
                    });
                }
            }
            catch (OperationCanceledException)
            {
                // Source remplacée ou supprimée pendant le chargement : rien à afficher
            }
            catch (Exception e)
            {
                if (token != loadToken) return;
                ShowMessage(Tr.T("Impossible de charger cette catégorie", "Couldn’t load this category"), FluxException.MessageOf(e), true);
                if (TakeFocus()) RetryButton.Focus(FocusState.Keyboard);
            }
        }

        // ───────────────────────────── Tri ─────────────────────────────

        static string SortName(string key)
        {
            switch (key)
            {
                case "recent": return Tr.T("Ajouts récents", "Recently added");
                case "title": return "A → Z";
                case "rating": return Tr.T("Mieux notés", "Top rated");
                default: return Tr.T("Ordre du fournisseur", "Provider order");
            }
        }

        /// <summary>Tri du réglage (une valeur inconnue revient à l'ordre du fournisseur) ; true s'il a changé.</summary>
        bool ApplySort(string key)
        {
            key = Array.IndexOf(SortKeys, key) >= 0 ? key : SortKeys[0];
            var changed = key != sortKey;
            sortKey = key;
            SortText.Text = SortName(key);
            AutomationProperties.SetName(SortButton, Tr.T("Tri : ", "Sort: ") + SortName(key));
            return changed;
        }

        /// <summary>Pastille de tri inactive dans « Favoris » (toujours dans l'ordre d'ajout).</summary>
        void UpdateSortButton()
        {
            var enabled = current == null || current.Id != FavoritesId;
            if (SortButton.IsEnabled == enabled) return;
            // Le focus ne reste pas sur une pastille qui devient inactive
            if (!enabled && SortButton.FocusState != FocusState.Unfocused && current != null) _ = Tv.FocusItemAsync(Categories, current);
            SortButton.IsEnabled = enabled;
        }

        List<CardItem> Sorted(List<CardItem> list)
        {
            switch (sortKey)
            {
                case "title":
                    // Clés calculées une fois (listes de plusieurs milliers de titres)
                    var keyed = list.Select(x => (Key: TextTools.Fold(x.Title), Item: x)).ToList();
                    keyed.Sort((a, b) => TextTools.CompareFolded(a.Key, b.Key));
                    return keyed.Select(k => k.Item).ToList();
                case "rating":
                    return list.OrderByDescending(x => RatingOf(x)).ToList();
                case "recent":
                    return list.OrderByDescending(x => AddedOf(x)).ToList();
                default:
                    // Ordre du fournisseur : tel que reçu
                    return list.ToList();
            }
        }

        /// <summary>Grille affichée triée à nouveau (même catégorie), le focus sur la même affiche s'il y était.</summary>
        void Resort()
        {
            if (current == null || current.Id == FavoritesId || cards.Count == 0) return;
            var focused = Tv.FocusedItem(PosterGrid) as CardItem;
            cards = Sorted(loadedCards);
            PosterGrid.ItemsSource = cards;
            if (focused != null) Tv.Later(() => FocusCard(focused.Id));
        }

        void OnSort(object sender, RoutedEventArgs e)
        {
            var next = SortKeys[(Array.IndexOf(SortKeys, sortKey) + 1) % SortKeys.Length];
            ApplySort(next);
            app.Settings.CatalogSort = next;
            Resort();
        }

        static double RatingOf(CardItem c) =>
            c.Payload is Movie m ? m.Rating ?? 0 : c.Payload is Series s ? s.Rating ?? 0 : 0;

        static DateTimeOffset AddedOf(CardItem c) =>
            c.Payload is Movie m ? m.Added ?? DateTimeOffset.MinValue
            : c.Payload is Series s ? s.LastModified ?? DateTimeOffset.MinValue : DateTimeOffset.MinValue;

        // ───────────────────────────── Cartes ─────────────────────────────

        CardItem MovieCard(Movie m, CategoryItem c)
        {
            var parts = new List<string>();
            if (m.Year != null) parts.Add(m.Year.Value.ToString());
            if (m.Rating is double r && r > 0) parts.Add(Format.Rating(r));
            return new CardItem
            {
                Kind = CardKind.Movie,
                Payload = m,
                Id = m.Id,
                Title = m.Name,
                Subtitle = string.Join(" · ", parts),
                Image = m.Poster,
                Badge = m.Badges.FirstOrDefault(),
                Progress = app.Library.Resume(m.Id)?.Fraction ?? 0,
                Watched = app.Library.IsWatched(m.Id),
            };
        }

        CardItem SeriesCard(Series s, CategoryItem c)
        {
            var parts = new List<string>();
            if (s.Year != null) parts.Add(s.Year.Value.ToString());
            if (s.Rating is double r && r > 0) parts.Add(Format.Rating(r));
            return new CardItem
            {
                Kind = CardKind.Series,
                Payload = s,
                Id = s.Id,
                Title = s.Name,
                Subtitle = string.Join(" · ", parts),
                Image = s.Cover,
            };
        }

        void OnLibraryChanged()
        {
            if (!IsSeries)
                foreach (var c in cards)
                {
                    c.Progress = app.Library.Resume(c.Id)?.Fraction ?? 0;
                    c.Watched = app.Library.IsWatched(c.Id);
                }
            // Favoris ajoutés ou retirés (ici, sur une fiche, sur l'accueil) : catégorie et grille à jour
            if (categories.Count > 0) RefreshFavoritesCategory();
        }

        // ───────────────────────────── États ─────────────────────────────

        void ShowLoading(string text)
        {
            // Grille vidée : l'en-tête revient à la catégorie (l'affiche qui avait le focus n'est plus là) ; une
            // catégorie qui a le focus garde son aide ☰ Masquer
            ShowFocused(null, Tv.FocusedItem(Categories) as CategoryItem);
            StatePanel.Visibility = Visibility.Visible;
            StateRing.Visibility = Visibility.Visible;
            StateRing.IsActive = true;
            StateTitle.Text = text;
            StateText.Text = "";
            // « Réessayer » : le bouton reste pendant le nouvel essai, et le focus avec lui (comme sur l'accueil)
            if (RetryButton.FocusState == FocusState.Unfocused) RetryButton.Visibility = Visibility.Collapsed;
        }

        /// <summary>Catégorie sans affiche ; <paramref name="none"/> : la source ne propose aucun film (ou aucune série).</summary>
        void ShowEmpty(CategoryItem c, bool none = false)
        {
            if (c.Id == FavoritesId)
                ShowMessage(Tr.T("Aucun favori", "No favorites"), Tr.T("Appuie sur Ⓨ sur une affiche pour l’ajouter ici.", "Press Ⓨ on a poster to add it here."), false);
            else if (none)
                ShowMessage(Tr.T("Aucun contenu", "No content"), IsSeries
                    ? Tr.T("Ta source ne propose pas de séries.", "Your source has no series.")
                    : Tr.T("Ta source ne propose pas de films.", "Your source has no movies."), false);
            else if (c.Id == AllId && app.NothingForCountries() is string countries)
                ShowMessage(Tr.T("Rien ici", "Nothing here"), countries, false);
            else
                ShowMessage(Tr.T("Rien ici", "Nothing here"), Tr.T("Cette catégorie est vide.", "This category is empty."), false);
        }

        void ShowMessage(string title, string text, bool retry)
        {
            StatePanel.Visibility = Visibility.Visible;
            StateRing.IsActive = false;
            StateRing.Visibility = Visibility.Collapsed;
            StateTitle.Text = title;
            StateText.Text = text ?? "";
            RetryButton.Visibility = retry ? Visibility.Visible : Visibility.Collapsed;
        }

        void HideState()
        {
            StatePanel.Visibility = Visibility.Collapsed;
            StateRing.IsActive = false;
        }

        void OnRetry(object sender, RoutedEventArgs e)
        {
            // Nouvel essai déjà en cours (le bouton garde le focus en attendant)
            if (StateRing.IsActive) return;
            if (current != null && categories.Count > 0) _ = ShowCategoryAsync(current);
            else _ = LoadAsync();
        }

        // ───────────────────────────── Manette ─────────────────────────────

        void OnCategoryFocus(object sender, RoutedEventArgs e)
        {
            if (!(Tv.ItemOf(Categories, e.OriginalSource) is CategoryItem c)) return;
            pending = c;
            categoryTimer.Stop();
            if (c == current) return;
            // Autre catégorie : les affiches attendues ne prennent plus le focus
            wantFocus = false;
            categoryTimer.Start();
        }

        /// <summary>☰ sur une catégorie du fournisseur : la masquer.</summary>
        void OnCategoryKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (!Keys.IsMenu(e.Key) || !(Tv.ItemOf(Categories, e.OriginalSource) is CategoryItem c) || !CanHide(c)) return;
            e.Handled = true;
            // Touche maintenue : une seule demande
            if (!e.KeyStatus.WasKeyDown) _ = HideCategoryAsync(c);
        }

        /// <summary>
        /// Masque une catégorie (contrôle parental) après le code parental s'il existe, sinon après un second ☰ dans les
        /// 4 s (pas de catégorie masquée par mégarde). Elle disparaît partout, avec ses films ou ses séries ; sa voisine
        /// prend sa place à l'écran et sous le focus (LoadAsync, relancé par le changement). Réaffichage : réglages.
        /// </summary>
        async Task HideCategoryAsync(CategoryItem c)
        {
            if (hiding) return;
            if (app.Parental.HasPin)
            {
                hiding = true;
                bool allowed;
                try { allowed = await PinPad.AskAsync(Tr.T("Pour masquer «\u00A0" + c.Name + "\u00A0».", "To hide “" + c.Name + "”.", "Para ocultar “" + c.Name + "”.")); }
                finally { hiding = false; }
                if (!allowed) return;
            }
            else if (confirmHideId != c.Id || DateTime.UtcNow > confirmHideUntil)
            {
                confirmHideId = c.Id;
                confirmHideUntil = DateTime.UtcNow + HideConfirmTime;
                app.Toast(Tr.T("Appuie encore sur ☰ pour masquer «\u00A0" + c.Name + "\u00A0»", "Press ☰ again to hide “" + c.Name + "”", "Pressione ☰ de novo para ocultar “" + c.Name + "”"));
                return;
            }
            confirmHideId = null;
            // Liste refaite pendant la demande du code (actualisation) : la catégorie est retrouvée par son identifiant
            var i = categories.FindIndex(x => x.Id == c.Id);
            if (i < 0) return;
            var next = i + 1 < categories.Count ? categories[i + 1] : i > 0 ? categories[i - 1] : null;
            afterHideId = next?.Id;
            if (!app.HideCategory(Kind, c.Id, c.Name))
            {
                afterHideId = null;
                app.Toast(Tr.T("La catégorie n’a pas pu être masquée", "The category couldn’t be hidden"));
                return;
            }
            // Rechargement fait (ou lancé) par le changement : rien d'autre à garder
            afterHideId = null;
            app.Toast(Tr.T("«\u00A0" + c.Name + "\u00A0» masquée · réaffiche-la dans les réglages", "“" + c.Name + "” hidden · unhide it in Settings", "“" + c.Name + "” oculta · reexiba nas Configurações"));
        }

        /// <summary>Ⓐ sur une catégorie : le focus passe à sa première affiche, tout de suite ou dès qu'elle arrive.</summary>
        void OnCategoryClick(object sender, ItemClickEventArgs e)
        {
            if (!(e.ClickedItem is CategoryItem c)) return;
            categoryTimer.Stop();
            if (c == current && cards.Count > 0)
            {
                Tv.FocusIndex(PosterGrid, 0);
                return;
            }
            if (c != current || StateRing.IsActive) FocusWhenReady();
            if (c != current) _ = ShowCategoryAsync(c);
        }

        void OnCardClick(object sender, ItemClickEventArgs e)
        {
            if (!(e.ClickedItem is CardItem card)) return;
            var group = GroupOf(card);
            if (card.Payload is Movie m) ShellPage.Current?.OpenMovie(m, group);
            else if (card.Payload is Series s) ShellPage.Current?.OpenSeries(s, group);
        }

        /// <summary>
        /// Nom de la catégorie d'une affiche, enregistré avec ses favoris et reprises (il sert aussi à masquer
        /// les contenus pour adultes) : celui de la catégorie affichée, sinon celui de sa propre catégorie.
        /// </summary>
        string GroupOf(CardItem card)
        {
            if (current == null) return null;
            if (current.Id == FavoritesId)
                return app.Library.Data.FavoritesOf(Kind).FirstOrDefault(f => f.Id == card.Id)?.Group;
            if (current.Id != AllId) return current.Name;
            var id = card.Payload is Movie m ? m.CategoryId : card.Payload is Series s ? s.CategoryId : null;
            return categories.FirstOrDefault(c => c.Id == id && c.Id != FavoritesId && c.Id != AllId)?.Name;
        }

        void OnGridKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (!Keys.IsFavorite(e.Key) && !Keys.IsMenu(e.Key)) return;
            if (!(Tv.ItemOf(PosterGrid, e.OriginalSource) is CardItem card)) return;
            e.Handled = true;
            // Touche maintenue : une seule action, pas une rafale
            if (e.KeyStatus.WasKeyDown) return;
            var group = GroupOf(card);
            // La catégorie « Favoris » suit d'elle-même (bibliothèque modifiée)
            if (card.Payload is Movie m) app.ToggleFavorite(m.Ref(group));
            else if (card.Payload is Series s) app.ToggleFavorite(s.Ref(group));
        }

        /// <summary>
        /// Catégorie « Favoris » : ajoutée, retirée (sauf si elle est affichée) ou recomptée ; affichée, sa
        /// grille est refaite (affiche retirée, liste vide) et le focus reste à la même place.
        /// </summary>
        void RefreshFavoritesCategory()
        {
            var favorites = app.Favorites(Kind);
            var favItem = categories.FirstOrDefault(c => c.Id == FavoritesId);
            var showing = current != null && current.Id == FavoritesId;
            if (favItem == null && favorites.Count > 0)
            {
                favItem = FavoritesItem(favorites.Count);
                SetCategories(new[] { favItem }.Concat(categories).ToList());
            }
            else if (favItem != null && favorites.Count == 0 && !showing)
            {
                SetCategories(categories.Where(c => c.Id != FavoritesId).ToList());
                favItem = null;
            }
            if (favItem != null) favItem.Count = favorites.Count.ToString();
            if (showing) ShowFavorites(favorites);
        }

        /// <summary>Nouvelle liste de catégories (mêmes éléments) : le focus reste sur la catégorie où il était.</summary>
        void SetCategories(List<CategoryItem> list)
        {
            var focused = Tv.FocusedItem(Categories) as CategoryItem;
            categories = list;
            Categories.ItemsSource = categories;
            if (focused != null && categories.Contains(focused)) _ = Tv.FocusItemAsync(Categories, focused);
        }

        void ShowFavorites(List<ContentRef> favorites)
        {
            var ids = favorites.Select(f => f.Id).ToList();
            if (ids.SequenceEqual(cards.Select(c => c.Id))) return;
            ++loadToken;
            var focused = Tv.FocusedItem(PosterGrid) as CardItem;
            var index = focused == null ? -1 : cards.IndexOf(focused);
            cards = IsSeries
                ? favorites.Select(Series.FromRef).Select(x => SeriesCard(x, current)).ToList()
                : favorites.Select(Movie.FromRef).Select(x => MovieCard(x, current)).ToList();
            loadedCards = cards;
            PosterGrid.ItemsSource = cards;
            CountText.Text = current.Name + " · " + Count(cards.Count);
            if (cards.Count == 0) ShowEmpty(current);
            else HideState();
            if (index < 0) return;
            // Affiche retirée sous le focus : sa voisine le prend, ou la catégorie si la grille est vide
            if (cards.Count > 0) Tv.Later(() => Tv.FocusIndex(PosterGrid, Math.Min(index, cards.Count - 1)));
            else _ = Tv.FocusItemAsync(Categories, current);
        }
    }
}
