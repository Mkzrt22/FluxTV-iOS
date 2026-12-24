using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using FluxTV.Core;
using FluxTV.Services;
using FluxTV.UI;
using Windows.Foundation;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Documents;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Navigation;
using Windows.UI.Xaml.Shapes;

namespace FluxTV.Views
{
    /// <summary>
    /// Guide TV en grille : une ligne par chaîne de la catégorie choisie (liste virtualisée), le temps de gauche à droite
    /// (fenêtre de 2 h avant à 12 h après maintenant, 2 h 30 à l'écran), un bloc par programme, large selon sa durée,
    /// et un trait rouge à l'heure actuelle. Manette : ⬅➡ programme précédent / suivant (un programme qui dépasse le bord
    /// fait d'abord défiler l'heure), ⬆⬇ chaîne d'avant / d'après à la même heure, LT/RT 2 h 30 plus tôt / plus tard,
    /// ⧉ retour à maintenant, LB/RB catégorie précédente / suivante, ☰ liste des catégories ; Ⓐ regarder le direct,
    /// revoir un programme passé (replay, ↺) ou lire la fiche d'un programme, Ⓧ programme en cours depuis le début s'il se
    /// revoit, sinon tous les jours de la chaîne (<see cref="DayGuide"/>), Ⓨ favori. Les programmes ne sont demandés que pour
    /// les lignes à l'écran, une à la fois ; la demande d'une ligne qui quitte l'écran est annulée, celle restée sans réponse
    /// est refaite 2 min plus tard.
    /// </summary>
    public sealed partial class GuidePage : TvPage
    {
        const string FavoritesId = "\u0001fav";
        const string RecentId = "\u0001recent";
        const string AllId = "\u0001all";

        /// <summary>Fenêtre du guide : de 2 h avant maintenant (à la demi-heure) à 12 h après.</summary>
        static readonly TimeSpan Before = TimeSpan.FromHours(2);
        static readonly TimeSpan After = TimeSpan.FromHours(12);
        /// <summary>Fenêtre refaite autour du nouveau « maintenant » quand elle a commencé il y a plus de 4 h.</summary>
        static readonly TimeSpan Stale = TimeSpan.FromHours(4);
        static readonly TimeSpan HalfHour = TimeSpan.FromMinutes(30);
        /// <summary>Défilement de l'heure sur un programme qui dépasse le bord de l'écran (⬅➡).</summary>
        static readonly TimeSpan Step = TimeSpan.FromHours(1);
        /// <summary>Trou du guide plus court : comblé par le programme suivant (pas de case minuscule).</summary>
        static readonly TimeSpan SmallGap = TimeSpan.FromMinutes(5);
        /// <summary>Ligne de la grille : case de 44 + 6 d'écart (GuideRowItemStyle).</summary>
        const double RowHeight = 50;
        /// <summary>Hauteur de la règle des heures.</summary>
        const double RulerHeight = 24;
        /// <summary>Écart entre deux cases d'une ligne.</summary>
        const double CellGap = 4;
        /// <summary>Place d'un numéro de chaîne de 3 chiffres au plus, devant le logo.</summary>
        const double NumberMin = 24;
        /// <summary>Largeur visée d'une minute : 2 h 30 sur les 602 epx de la Xbox (une demi-heure ≈ 120 epx).</summary>
        const double MinuteTarget = 4;

        readonly AppState app = AppState.Current;
        readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        /// <summary>Lignes à l'écran (conteneurs de la liste en service) et leurs cases posées.</summary>
        readonly Dictionary<GuideRow, RowView> shownRows = new Dictionary<GuideRow, RowView>();
        readonly Style cellStyle, titleStyle, timeStyle, rulerStyle;
        List<CategoryItem> categories = new List<CategoryItem>();
        List<GuideRow> rows = new List<GuideRow>();
        CategoryItem current;
        LiveCatalog builtFor;
        bool shown;
        DateTimeOffset windowStart, windowEnd;
        /// <summary>Heure au bord gauche de la grille (toujours à la demi-heure).</summary>
        DateTimeOffset viewStart;
        /// <summary>Heure gardée en passant d'une chaîne à l'autre (⬆⬇), toujours dans la case du focus.</summary>
        DateTimeOffset focusTime;
        int spanMinutes = 150;
        double minuteWidth = MinuteTarget;
        double areaWidth = 600;
        GuideRow focusRow;
        ProgrammeItem focusCell;
        long shownMinute;
        /// <summary>Lignes refaites (catégorie, fenêtre, source) : un programme arrivé pour les anciennes est ignoré.</summary>
        int generation;
        bool loaderRunning;
        GuideRow loadingRow;
        CancellationTokenSource loadingCancel;
        ScrollViewer scroller;
        /// <summary>Liste des catégories (☰) ouverte.</summary>
        bool categoryOpen;

        /// <summary>Ligne à l'écran : Canvas de son modèle et boutons des cases visibles (un par programme).</summary>
        sealed class RowView
        {
            public GuideRow Row;
            public Canvas Canvas;
            public readonly Dictionary<ProgrammeItem, Button> Buttons = new Dictionary<ProgrammeItem, Button>();
        }

        /// <summary>Case affichée : sa ligne, son programme, ses textes (titre ; ● ou ↺ et horaire).</summary>
        sealed class CellView
        {
            public GuideRow Row;
            public ProgrammeItem Item;
            public TextBlock Title;
            public TextBlock Time;
            public Run Mark;
            public Run Hours;
        }

        public GuidePage()
        {
            InitializeComponent();
            NavigationCacheMode = NavigationCacheMode.Required;
            var resources = Application.Current.Resources;
            cellStyle = (Style)resources["GuideCellStyle"];
            titleStyle = (Style)resources["GuideCellTitle"];
            timeStyle = (Style)resources["GuideCellTime"];
            rulerStyle = (Style)resources["FaintText"];
            tick.Tick += (s, e) => OnTick();
            app.LiveChanged += () => { if (shown) Build(); };
            app.SourceChanged += () => { builtFor = null; if (shown) Build(); };
            app.Library.Changed += () => { if (shown && builtFor != null) RefreshSpecial(); };
            Loaded += (s, e) =>
            {
                shown = true;
                Build();
                // Trait « maintenant », états des cases et panneau du haut remis à l'heure tout de suite ; programmes des
                // lignes visibles dont la demande a été arrêtée en quittant la page
                shownMinute = 0;
                OnTick();
                tick.Start();
                LoadSoon();
            };
            Unloaded += (s, e) =>
            {
                shown = false;
                tick.Stop();
                loadingCancel?.Cancel();
                CloseCategories(false);
                Days.Close(false);
            };
            Days.Closed += OnDaysClosed;
            Days.Watch += Watch;
            PreviewKeyDown += OnPagePreviewKeyDown;
            // Catégories ou programme d'une chaîne ouverts : le focus ne les quitte pas pour la grille, derrière
            GettingFocus += (s, e) =>
            {
                var panel = Days.IsOpen ? Days : categoryOpen ? CategoryPanel : (DependencyObject)null;
                if (panel != null && e.NewFocusedElement is DependencyObject target && !Tv.IsInside(target, panel)) e.TryCancel();
            };
            // Aides du bas : elles suivent le focus (case de la grille, bouton « Réessayer »)
            GotFocus += (s, e) => UpdateHints();
        }

        public override void FocusDefault()
        {
            if (Days.IsOpen)
            {
                Days.FocusCurrent();
            }
            else if (categoryOpen)
            {
                _ = Tv.FocusItemAsync(CategoryList, current);
            }
            else if (rows.Count > 0 && Board.Visibility == Visibility.Visible)
            {
                var row = IsListed(focusRow) ? focusRow : rows[0];
                var time = focusTime;
                if (time < viewStart || time >= ViewEnd) time = viewStart;
                FocusCell(row, null, time);
            }
            else if (StateActions.Visibility == Visibility.Visible)
            {
                RetryButton.Focus(FocusState.Keyboard);
            }
            else
            {
                ShellPage.Current?.FocusRail();
            }
        }

        /// <summary>Captures automatiques : focus sur la 2ᵉ chaîne (en démonstration, Ciné libre), au programme en cours.</summary>
        public void ShowForTest()
        {
            if (rows.Count == 0) return;
            var now = DateTimeOffset.UtcNow;
            ScrollTo(Floor30(now) - HalfHour);
            FocusCell(rows[Math.Min(1, rows.Count - 1)], null, now);
        }

        /// <summary>Captures automatiques : liste des catégories (☰) ouverte.</summary>
        public void ShowCategoriesForTest() => OpenCategories();

        // ───────────────────────────── Listes ─────────────────────────────

        void Build()
        {
            CloseCategories();
            var live = app.Live;
            var now = DateTimeOffset.UtcNow;
            // Programme ouvert d'une chaîne disparue (catégorie masquée, nouvelle source) : il se ferme
            if (Days.IsOpen && (!(app.Channel(Days.Channel.Id) is LiveChannel open) || app.IsHidden(open))) Days.Close();
            if (live == null)
            {
                builtFor = null;
                categories = new List<CategoryItem>();
                current = null;
                ClearFocusTarget();
                SetRows(new List<GuideRow>());
                ShowState();
                return;
            }
            var stale = windowStart == default || now - windowStart > Stale;
            if (ReferenceEquals(builtFor, live) && !stale)
            {
                RefreshSpecial();
                return;
            }
            // Listes remplacées (actualisation, filtre, catégorie masquée) ou fenêtre trop ancienne : la catégorie et la
            // chaîne du focus restent si elles existent encore
            // Le focus passe aussi à la grille depuis les boutons « Réessayer » et « Changer de source »
            var hadFocus = Tv.IsInside(FocusManager.GetFocusedElement() as DependencyObject, this);
            builtFor = live;
            if (stale) SetWindow(now);
            categories = MakeCategories();
            var keep = current?.Id;
            var start = (keep != null ? categories.FirstOrDefault(c => c.Id == keep) : null) ?? StartCategory();
            ShowCategory(start, focusRow?.Channel.Id ?? app.Library.Data.LastLiveId);
            if (hadFocus) FocusDefault();
        }

        /// <summary>Fenêtre du guide autour de maintenant ; l'écran montre la demi-heure passée et les 2 h qui suivent.</summary>
        void SetWindow(DateTimeOffset now)
        {
            windowStart = Floor30(now) - Before;
            windowEnd = Ceil30(now) + After;
            viewStart = ClampView(Floor30(now) - HalfHour);
            focusTime = now;
        }

        /// <summary>Mêmes catégories que le Direct : Favoris, Récentes, toutes les chaînes, puis celles du fournisseur.</summary>
        List<CategoryItem> MakeCategories()
        {
            var visible = app.VisibleChannels();
            var counts = new Dictionary<string, int>();
            foreach (var ch in visible) counts[ch.CategoryId] = counts.TryGetValue(ch.CategoryId, out var n) ? n + 1 : 1;
            var list = new List<CategoryItem>();
            if (visible.Count == 0) return list;
            var favorites = app.FavoriteChannels.Count;
            if (favorites > 0) list.Add(new CategoryItem { Id = FavoritesId, Name = Tr.T("Favoris", "Favorites"), Count = favorites.ToString() });
            var recent = app.RecentChannels.Count;
            if (recent > 0) list.Add(new CategoryItem { Id = RecentId, Name = Tr.T("Récentes", "Recent"), Count = recent.ToString() });
            list.Add(new CategoryItem { Id = AllId, Name = Tr.T("Toutes les chaînes", "All channels"), Count = visible.Count.ToString() });
            foreach (var c in app.Visible(app.Live.Categories, ContentKind.Live))
                if (counts.TryGetValue(c.Id, out var count))
                    list.Add(new CategoryItem { Id = c.Id, Name = c.Name, Count = count.ToString() });
            return list;
        }

        /// <summary>Au départ : les favoris, sinon la catégorie de la dernière chaîne regardée, sinon toutes les chaînes.</summary>
        CategoryItem StartCategory()
        {
            var last = app.Channel(app.Library.Data.LastLiveId);
            return categories.FirstOrDefault(c => c.Id == FavoritesId)
                   ?? (last != null && !app.IsHidden(last) ? categories.FirstOrDefault(c => c.Id == last.CategoryId) : null)
                   ?? categories.FirstOrDefault(c => c.Id == AllId)
                   ?? categories.FirstOrDefault();
        }

        List<LiveChannel> ChannelsOf(CategoryItem c)
        {
            if (c.Id == FavoritesId) return app.FavoriteChannels;
            if (c.Id == RecentId) return app.RecentChannels;
            if (c.Id == AllId) return app.VisibleChannels();
            return app.VisibleChannels(c.Id);
        }

        /// <summary>Lignes d'une catégorie ; le focus visera la chaîne demandée si elle y est (sinon la première), à la même heure.</summary>
        void ShowCategory(CategoryItem c, string focusChannelId)
        {
            current = c;
            var list = c == null ? new List<LiveChannel>() : ChannelsOf(c);
            var made = new List<GuideRow>(list.Count);
            var numberWidth = ChannelItem.NumberWidthOf(list, NumberMin);
            for (int i = 0; i < list.Count; i++) made.Add(new GuideRow(list[i], i, numberWidth));
            ClearFocusTarget();
            SetRows(made);
            CountText.Text = c == null ? "" : c.Name + " · " + Format.Count(made.Count, "chaîne", "chaînes", "channel", "channels", "canal", "canais");
            if (made.Count == 0)
            {
                ShowEmpty();
                return;
            }
            ShowBoard();
            var target = (focusChannelId != null ? made.FirstOrDefault(r => r.Channel.Id == focusChannelId) : null) ?? made[0];
            if (focusTime < viewStart || focusTime >= ViewEnd) focusTime = viewStart;
            SetFocusTarget(target, CellAt(target, focusTime));
            Rows.ScrollIntoView(target);
            RenderRuler();
            RenderNow(DateTimeOffset.UtcNow);
            LoadSoon();
        }

        /// <summary>Lignes remplacées : les cases posées sont retirées et la demande en cours annulée.</summary>
        void SetRows(List<GuideRow> list)
        {
            generation++;
            loadingCancel?.Cancel();
            foreach (var view in shownRows.Values)
            {
                view.Row = null;
                view.Canvas?.Children.Clear();
                view.Buttons.Clear();
            }
            shownRows.Clear();
            rows = list;
            Rows.ItemsSource = list;
        }

        /// <summary>
        /// Favoris ou historique modifiés (Ⓨ, lecteur refermé, Direct) : catégories recomptées ; « Favoris » ou
        /// « Récentes » affichée est refaite si ses chaînes ont changé (le focus suit la même chaîne, ou garde sa place).
        /// </summary>
        void RefreshSpecial()
        {
            if (current == null) return;
            CloseCategories();
            var hadFocus = GridHasFocus();
            var keepId = current.Id;
            categories = MakeCategories();
            var same = categories.FirstOrDefault(c => c.Id == keepId);
            if (same == null)
            {
                // Plus aucun favori (ou plus de chaîne récente) : la catégorie de départ
                ShowCategory(StartCategory(), focusRow?.Channel.Id);
                if (hadFocus) FocusDefault();
                return;
            }
            current = same;
            if (keepId != FavoritesId && keepId != RecentId) return;
            var list = ChannelsOf(same);
            if (list.Select(c => c.Id).SequenceEqual(rows.Select(r => r.Channel.Id))) return;
            var index = focusRow?.Index ?? 0;
            var id = focusRow?.Channel.Id;
            if (list.Count > 0 && !list.Any(c => c.Id == id)) id = list[Math.Min(index, list.Count - 1)].Id;
            ShowCategory(same, id);
            if (hadFocus) FocusDefault();
        }

        // ───────────────────────────── États ─────────────────────────────

        void ShowBoard()
        {
            StatePanel.Visibility = Visibility.Collapsed;
            StateRing.IsActive = false;
            StateActions.Visibility = Visibility.Collapsed;
            Board.Visibility = Visibility.Visible;
        }

        void ShowState()
        {
            Board.Visibility = Visibility.Collapsed;
            StatePanel.Visibility = Visibility.Visible;
            CountText.Text = "";
            if (app.LiveError != null)
            {
                StateRing.IsActive = false;
                StateRing.Visibility = Visibility.Collapsed;
                StateTitle.Text = Tr.T("Impossible de charger tes chaînes", "Couldn’t load your channels");
                StateText.Text = app.LiveError;
                StateActions.Visibility = Visibility.Visible;
            }
            else
            {
                StateRing.Visibility = Visibility.Visible;
                StateRing.IsActive = true;
                StateTitle.Text = Tr.T("Chargement des chaînes…", "Loading channels…");
                StateText.Text = Tr.T("Le guide s’affiche dès qu’elles sont là.", "The guide appears as soon as they’re ready.");
                // « Réessayer » : les boutons restent pendant le chargement, et le focus avec eux (comme sur l'accueil)
                if (!Tv.IsInside(FocusManager.GetFocusedElement() as DependencyObject, StateActions)) StateActions.Visibility = Visibility.Collapsed;
                if (!app.LiveLoading) _ = app.LoadLiveAsync();
            }
        }

        /// <summary>Aucune chaîne à montrer : source sans direct, ou tout est masqué (contenus pour adultes, contrôle parental).</summary>
        void ShowEmpty()
        {
            Board.Visibility = Visibility.Collapsed;
            StatePanel.Visibility = Visibility.Visible;
            StateRing.IsActive = false;
            StateRing.Visibility = Visibility.Collapsed;
            StateActions.Visibility = Visibility.Collapsed;
            StateTitle.Text = Tr.T("Aucune chaîne à afficher", "No channels to show");
            StateText.Text = Tr.T("Ta source ne propose pas de chaînes en direct, ou elles sont masquées dans les réglages.",
                                  "Your source has no live channels, or they’re hidden in Settings.");
        }

        void OnRetry(object sender, RoutedEventArgs e) => _ = app.LoadLiveAsync(true);

        /// <summary>Abonnement expiré, fournisseur changé : une autre source, sans passer par les réglages.</summary>
        void OnChangeSource(object sender, RoutedEventArgs e) => ShellPage.Current?.ShowAddSource();

        // ───────────────────────────── Catégories (☰) ─────────────────────────────

        /// <summary>
        /// ☰ : toutes les catégories dans un panneau (LB/RB n'avancent que d'une à la fois), celle affichée sous le focus.
        /// Ⓐ la montre ; Ⓑ ou ☰ referme.
        /// </summary>
        void OpenCategories()
        {
            if (categoryOpen || current == null || categories.Count < 2) return;
            foreach (var c in categories) c.IsCurrent = ReferenceEquals(c, current);
            CategoryList.ItemsSource = categories;
            CategoryPanel.Visibility = Visibility.Visible;
            // La grille s'efface derrière la liste
            Board.Opacity = 0.35;
            categoryOpen = true;
            _ = Tv.FocusItemAsync(CategoryList, current);
            UpdateHints();
        }

        /// <summary>Liste refermée : le focus revient à la grille (s'il est demandé), puis le panneau s'efface.</summary>
        void CloseCategories(bool focus = true)
        {
            if (!categoryOpen) return;
            categoryOpen = false;
            if (focus) FocusDefault();
            Board.Opacity = 1;
            UpdateHints();
            // Grille refaite à l'instant : ses cases prennent le focus un peu plus tard, le panneau attend jusque-là
            if (Tv.IsInside(FocusManager.GetFocusedElement() as DependencyObject, CategoryPanel)) Tv.Later(HideCategories);
            else HideCategories();
        }

        void HideCategories()
        {
            if (categoryOpen) return;
            CategoryPanel.Visibility = Visibility.Collapsed;
            CategoryList.ItemsSource = null;
        }

        /// <summary>Ⓐ : catégorie choisie ; même chaîne si elle y est, même heure.</summary>
        void OnCategoryClick(object sender, ItemClickEventArgs e)
        {
            if (!categoryOpen || !(e.ClickedItem is CategoryItem c)) return;
            if (!ReferenceEquals(c, current)) ShowCategory(c, focusRow?.Channel.Id);
            CloseCategories();
        }

        /// <summary>Lecteur refermé : le programme d'une chaîne, resté ouvert, reprend le focus là où il était.</summary>
        public override bool Refocus((object Element, object Item) saved)
        {
            if (base.Refocus(saved)) return true;
            if (!Days.IsOpen) return false;
            Days.FocusCurrent();
            return true;
        }

        /// <summary>Ⓑ : le programme d'une chaîne ou la liste des catégories se referme d'abord.</summary>
        public override bool HandleBack()
        {
            if (Days.IsOpen)
            {
                Days.Close();
                return true;
            }
            if (!categoryOpen) return false;
            CloseCategories();
            return true;
        }

        // ───────────────────────────── Temps ─────────────────────────────

        DateTimeOffset ViewEnd => viewStart + TimeSpan.FromMinutes(spanMinutes);

        TimeSpan Span => TimeSpan.FromMinutes(spanMinutes);

        /// <summary>Position d'une heure dans la zone des programmes (epx depuis le bord gauche de l'écran).</summary>
        double X(DateTimeOffset t) => (t - viewStart).TotalMinutes * minuteWidth;

        static DateTimeOffset Max(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;

        static DateTimeOffset Min(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;

        /// <summary>Demi-heure de l'horloge locale (« 20:00 », « 20:30 ») juste avant ou à cette heure.</summary>
        static DateTimeOffset Floor30(DateTimeOffset t)
        {
            long offset = t.ToLocalTime().Offset.Ticks;
            long step = HalfHour.Ticks;
            long local = t.UtcTicks + offset;
            long floored = local - ((local % step) + step) % step;
            return new DateTimeOffset(floored - offset, TimeSpan.Zero);
        }

        static DateTimeOffset Ceil30(DateTimeOffset t)
        {
            var f = Floor30(t);
            return f == t ? f : f + HalfHour;
        }

        DateTimeOffset ClampView(DateTimeOffset start)
        {
            var last = windowEnd - Span;
            if (start > last) start = last;
            if (start < windowStart) start = windowStart;
            return start;
        }

        /// <summary>Heure au bord gauche de la grille : la règle, le trait et les cases des lignes à l'écran suivent.</summary>
        void ScrollTo(DateTimeOffset start)
        {
            start = ClampView(start);
            if (start == viewStart) return;
            viewStart = start;
            RenderTime();
        }

        void RenderTime()
        {
            RenderRuler();
            RenderNow(DateTimeOffset.UtcNow);
            foreach (var view in shownRows.Values.ToList()) RenderRow(view);
            // L'heure actuelle entre dans l'écran ou en sort (⧉), même si le focus reste sur la même case
            UpdateHints();
        }

        /// <summary>Largeur de la zone des programmes : 2 h 30 à l'écran sur la Xbox, plus sur un grand écran de PC.</summary>
        void OnRulerSizeChanged(object sender, SizeChangedEventArgs e)
        {
            var width = e.NewSize.Width;
            if (width <= 0) return;
            areaWidth = width;
            spanMinutes = Math.Max(60, (int)(width / MinuteTarget / 30) * 30);
            minuteWidth = width / spanMinutes;
            if (windowStart != default) viewStart = ClampView(viewStart);
            RenderTime();
        }

        void OnNowLayerSizeChanged(object sender, SizeChangedEventArgs e) => RenderNow(DateTimeOffset.UtcNow);

        /// <summary>Règle : un repère et l'heure à chaque demi-heure (les heures pleines plus claires).</summary>
        void RenderRuler()
        {
            Ruler.Children.Clear();
            if (windowStart == default) return;
            var end = ViewEnd;
            var dim = Palette.TextDim;
            var faint = Palette.TextFaint;
            for (var t = Ceil30(viewStart); t < end; t += HalfHour)
            {
                var x = X(t);
                var hour = t.ToLocalTime().Minute == 0;
                var mark = new Rectangle { Width = 1, Height = hour ? 8 : 5, Fill = hour ? dim : faint };
                Canvas.SetLeft(mark, x);
                Canvas.SetTop(mark, RulerHeight - mark.Height);
                var label = new TextBlock { Style = rulerStyle, Text = Format.Hour(t), Foreground = hour ? dim : faint };
                Canvas.SetLeft(label, x + 5);
                Canvas.SetTop(label, 1);
                Ruler.Children.Add(mark);
                Ruler.Children.Add(label);
            }
        }

        /// <summary>Heure actuelle : pastille rouge sur la règle et trait sur la grille (s'ils sont dans l'heure affichée).</summary>
        void RenderNow(DateTimeOffset now)
        {
            var inView = rows.Count > 0 && windowStart != default && now >= viewStart && now < ViewEnd;
            NowLine.Visibility = inView ? Visibility.Visible : Visibility.Collapsed;
            NowPill.Visibility = NowLine.Visibility;
            if (!inView) return;
            var x = X(now);
            NowLine.Margin = new Thickness(Math.Max(0, x - 1), 0, 0, 0);
            // Jusqu'au bas de la dernière ligne (pas de trait dans le vide sous une petite catégorie)
            var height = 4 + rows.Count * RowHeight - 6;
            var layer = NowLayer.ActualHeight;
            NowLine.Height = Math.Min(height, layer > 0 ? layer : 540);
            NowPillText.Text = Format.Hour(now);
            // La largeur mesurée comprend la marge : celle du calcul précédent décalerait la pastille du trait
            NowPill.Margin = new Thickness(0);
            NowPill.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var width = NowPill.DesiredSize.Width;
            var left = Math.Max(0, Math.Min(areaWidth - width, x - width / 2));
            NowPill.Margin = new Thickness(left, 0, 0, 0);
            // Une heure de la règle cachée par la pastille n'est pas dessinée dessous (plus de chiffres superposés)
            foreach (var child in Ruler.Children)
            {
                if (!(child is TextBlock label)) continue;
                label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                var lx = Canvas.GetLeft(label);
                var overlaps = lx < left + width + 4 && lx + label.DesiredSize.Width > left - 4;
                label.Opacity = overlaps ? 0 : 1;
            }
        }

        /// <summary>
        /// Chaque minute : trait « maintenant », état des cases (un programme en cours passe dans le passé…), panneau du
        /// haut et aides ; lignes restées sans réponse redemandées ; fenêtre refaite si elle a commencé il y a plus de 4 h.
        /// </summary>
        void OnTick()
        {
            if (!shown) return;
            var now = DateTimeOffset.UtcNow;
            var minute = now.ToUnixTimeSeconds() / 60;
            if (minute == shownMinute) return;
            shownMinute = minute;
            if (builtFor != null && windowStart != default && now - windowStart > Stale)
            {
                builtFor = null;
                Build();
                return;
            }
            var repo = app.Repo;
            foreach (var view in shownRows.Values)
                foreach (var pair in view.Buttons)
                    if (pair.Key.Refresh(now, repo)) Look(pair.Value);
            RenderNow(now);
            ShowInfo();
            UpdateHints();
            PumpLoads();
        }

        // ───────────────────────────── Lignes et cases ─────────────────────────────

        void OnRowRealized(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            var container = args.ItemContainer;
            if (args.InRecycleQueue)
            {
                Release(container);
                return;
            }
            if (!(args.Item is GuideRow row)) return;
            var view = container.Tag as RowView;
            // Phases suivantes du modèle (logo) : la ligne est déjà en place
            if (view != null && ReferenceEquals(view.Row, row)) return;
            var canvas = view?.Canvas ?? CanvasOf(container);
            if (canvas == null)
            {
                args.RegisterUpdateCallback(OnRowRealized);
                return;
            }
            if (view == null)
            {
                view = new RowView { Canvas = canvas };
                container.Tag = view;
            }
            else if (view.Row != null)
            {
                Release(container);
            }
            view.Row = row;
            shownRows[row] = view;
            RenderRow(view);
            LoadSoon();
        }

        /// <summary>Conteneur recyclé (ligne sortie de l'écran) : ses cases sont retirées, sa demande annulée.</summary>
        void Release(SelectorItem container)
        {
            if (!(container.Tag is RowView view) || view.Row == null) return;
            if (shownRows.TryGetValue(view.Row, out var known) && ReferenceEquals(known, view)) shownRows.Remove(view.Row);
            if (ReferenceEquals(view.Row, loadingRow)) loadingCancel?.Cancel();
            view.Row = null;
            view.Canvas.Children.Clear();
            view.Buttons.Clear();
        }

        static Canvas CanvasOf(SelectorItem container)
        {
            if (container.ContentTemplateRoot is Panel root)
                foreach (var child in root.Children)
                    if (child is Canvas c) return c;
            return Find<Canvas>(container);
        }

        static T Find<T>(DependencyObject root) where T : DependencyObject
        {
            if (root == null) return null;
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is T found) return found;
                var deeper = Find<T>(child);
                if (deeper != null) return deeper;
            }
            return null;
        }

        /// <summary>Cases d'une ligne : ses programmes, ou la case « Chargement du programme… » tant qu'ils ne sont pas là.</summary>
        List<ProgrammeItem> CellsOf(GuideRow row) =>
            row.Cells ?? (row.Pending ??= new List<ProgrammeItem> { new ProgrammeItem(row.Channel, null, windowStart, windowEnd, true) });

        /// <summary>Case d'une ligne à cette heure (la première ou la dernière si l'heure est hors de la fenêtre).</summary>
        ProgrammeItem CellAt(GuideRow row, DateTimeOffset t)
        {
            if (row == null) return null;
            var cells = CellsOf(row);
            foreach (var c in cells)
                if (c.Start <= t && t < c.Stop) return c;
            if (cells.Count == 0) return null;
            return t < cells[0].Start ? cells[0] : cells[cells.Count - 1];
        }

        /// <summary>
        /// Cases d'une ligne sur toute la fenêtre, sans trou : les programmes (bornés à la fenêtre), et « Programme non
        /// communiqué » là où le guide ne dit rien (un trou de moins de 5 min est comblé par le programme suivant).
        /// Sans aucun programme, <paramref name="gap"/> dit pourquoi.
        /// </summary>
        List<ProgrammeItem> MakeCells(LiveChannel channel, List<Programme> list, GuideGap gap)
        {
            var cells = new List<ProgrammeItem>();
            var t = windowStart;
            foreach (var p in list)
            {
                if (t >= windowEnd) break;
                var start = p.Start < t ? t : p.Start;
                var stop = p.Stop > windowEnd ? windowEnd : p.Stop;
                if (stop <= start) continue;
                if (start - t < SmallGap) start = t;
                else cells.Add(new ProgrammeItem(channel, null, t, start));
                cells.Add(new ProgrammeItem(channel, p, start, stop));
                t = stop;
            }
            if (t < windowEnd)
            {
                if (windowEnd - t < SmallGap && cells.Count > 0)
                {
                    var last = cells[cells.Count - 1];
                    cells[cells.Count - 1] = new ProgrammeItem(channel, last.Programme, last.Start, windowEnd);
                }
                else
                {
                    cells.Add(new ProgrammeItem(channel, null, t, windowEnd, gap: gap));
                }
            }
            var now = DateTimeOffset.UtcNow;
            var repo = app.Repo;
            foreach (var c in cells) c.Refresh(now, repo);
            return cells;
        }

        /// <summary>
        /// Cases d'une ligne pour l'heure affichée : créées, déplacées, retirées. Si la case du focus disparaît (ligne
        /// chargée, heure qui défile), le focus passe d'abord sur la case à la même heure.
        /// </summary>
        void RenderRow(RowView view)
        {
            var row = view.Row;
            if (row == null || view.Canvas == null || windowStart == default) return;
            var end = ViewEnd;
            var now = DateTimeOffset.UtcNow;
            var repo = app.Repo;
            Button focused = null;
            foreach (var b in view.Buttons.Values)
                if (b.FocusState != FocusState.Unfocused) { focused = b; break; }
            var visible = new List<ProgrammeItem>();
            foreach (var cell in CellsOf(row))
                if (cell.Stop > viewStart && cell.Start < end) visible.Add(cell);
            foreach (var cell in visible)
            {
                if (!view.Buttons.TryGetValue(cell, out var b))
                {
                    cell.Refresh(now, repo);
                    b = MakeButton(row, cell);
                    view.Buttons[cell] = b;
                    view.Canvas.Children.Add(b);
                }
                Place(b);
            }
            if (focused != null && !visible.Contains(((CellView)focused.Tag).Item))
            {
                var target = CellAt(row, focusTime);
                if (target != null && view.Buttons.TryGetValue(target, out var next)) next.Focus(FocusState.Keyboard);
            }
            if (view.Buttons.Count > visible.Count)
                foreach (var gone in view.Buttons.Keys.Where(k => !visible.Contains(k)).ToList())
                {
                    view.Canvas.Children.Remove(view.Buttons[gone]);
                    view.Buttons.Remove(gone);
                }
        }

        Button MakeButton(GuideRow row, ProgrammeItem cell)
        {
            var mark = new Run();
            var hours = new Run();
            var time = new TextBlock { Style = timeStyle };
            time.Inlines.Add(mark);
            time.Inlines.Add(hours);
            var title = new TextBlock { Style = titleStyle };
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(title);
            text.Children.Add(time);
            var b = new Button { Style = cellStyle, Content = text };
            b.Tag = new CellView { Row = row, Item = cell, Title = title, Time = time, Mark = mark, Hours = hours };
            b.Click += OnCellClick;
            b.GotFocus += OnCellFocus;
            // ⬆⬇ : une ligne reste visible au-dessus et au-dessous de la case du focus
            TvScroll.SetMargins(b, new Thickness(0, RowHeight, 0, RowHeight));
            Look(b);
            return b;
        }

        /// <summary>
        /// Aspect d'une case selon l'état du programme : passé plus sombre (titre gris, ↺ d'accent s'il se revoit), en
        /// cours teinté d'indigo (● rouge), à venir ; créneau sans programme ou en chargement presque transparent.
        /// </summary>
        static void Look(Button b)
        {
            var v = (CellView)b.Tag;
            var c = v.Item;
            b.Background = !c.HasProgramme ? Palette.GuideEmpty : c.IsNow ? Palette.GuideNow : c.IsPast ? Palette.GuidePast : Palette.GuideFuture;
            v.Title.Text = c.Title;
            v.Title.Foreground = !c.HasProgramme || (c.IsPast && !c.CanReplay) ? Palette.TextFaint : c.IsPast ? Palette.TextDim : Palette.Text;
            v.Mark.Text = !c.HasProgramme ? "" : c.IsNow ? "● " : c.IsPast && c.CanReplay ? "↺ " : c.HasReminder ? "\uEA8F " : "";
            v.Mark.Foreground = c.IsNow ? Palette.OnAir : c.HasReminder ? Palette.Gold : Palette.AccentBright;
            // Cloche d'un rappel : police des icônes
            if (c.HasReminder) v.Mark.FontFamily = (FontFamily)Application.Current.Resources["FontIcons"];
            else v.Mark.ClearValue(TextElement.FontFamilyProperty);
            AutomationProperties.SetName(b, c.ToString());
        }

        /// <summary>Place et largeur d'une case pour l'heure affichée ; une case étroite garde son titre, puis plus rien.</summary>
        void Place(Button b)
        {
            var v = (CellView)b.Tag;
            var c = v.Item;
            var from = Max(c.Start, viewStart);
            var to = Min(c.Stop, ViewEnd);
            var left = X(from);
            var width = Math.Max(3, X(to) - left - CellGap);
            Canvas.SetLeft(b, left);
            b.Width = width;
            v.Title.Visibility = width >= 30 ? Visibility.Visible : Visibility.Collapsed;
            v.Time.Visibility = c.HasProgramme && width >= 58 ? Visibility.Visible : Visibility.Collapsed;
            // Horaire complet s'il tient (« 20:00 – 21:30 » ; plus long en anglais sur 12 h), sinon l'heure de début
            var full = width >= (Tr.English && !Tr.Clock24 ? 150 : 108);
            v.Hours.Text = c.HasProgramme ? (full ? c.Range : Format.Hour(c.Programme.Start)) : "";
        }

        // ───────────────────────────── Programmes à la demande ─────────────────────────────

        void LoadSoon() => Tv.Later(() =>
        {
            HookScroller();
            PumpLoads();
        });

        /// <summary>
        /// Programmes des lignes à l'écran, une à la fois : la ligne du focus d'abord, puis de haut en bas. Une demande
        /// dont la ligne sort de l'écran est annulée (la suivante part aussitôt) ; sans réponse du serveur, la ligne le dit
        /// et sera redemandée dans 2 min.
        /// </summary>
        async void PumpLoads()
        {
            if (loaderRunning || !shown) return;
            loaderRunning = true;
            try
            {
                while (shown)
                {
                    var repo = app.Repo;
                    var row = NextToLoad();
                    if (repo == null || row == null) break;
                    var gen = generation;
                    var from = windowStart;
                    var to = windowEnd;
                    var cancel = new CancellationTokenSource();
                    loadingRow = row;
                    loadingCancel = cancel;
                    List<Programme> list = null;
                    var failed = false;
                    try
                    {
                        list = await repo.GuideAsync(row.Channel, from, to, cancel.Token);
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception)
                    {
                        list = new List<Programme>();
                        failed = true;
                    }
                    finally
                    {
                        if (ReferenceEquals(loadingCancel, cancel))
                        {
                            loadingRow = null;
                            loadingCancel = null;
                        }
                        cancel.Dispose();
                    }
                    if (list == null || gen != generation || from != windowStart || !ReferenceEquals(repo, app.Repo)) continue;
                    var gap = list.Count > 0 ? GuideGap.NotListed : failed ? GuideGap.Unavailable : repo.GuideGapOf(row.Channel);
                    failed = gap == GuideGap.Unavailable;
                    row.RetryAt = failed ? DateTimeOffset.UtcNow + Repository.GuideRetry : (DateTimeOffset?)null;
                    // Toujours pas de réponse : la ligne le dit déjà, rien ne bouge sous le focus
                    if (failed && row.Cells != null) continue;
                    row.Cells = MakeCells(row.Channel, list, gap);
                    OnRowLoaded(row);
                }
            }
            finally
            {
                loaderRunning = false;
            }
        }

        GuideRow NextToLoad()
        {
            if (rows.Count == 0) return null;
            var (first, last) = VisibleRange();
            var now = DateTimeOffset.UtcNow;
            if (IsListed(focusRow) && NeedsLoad(focusRow, now) && focusRow.Index >= first && focusRow.Index <= last) return focusRow;
            for (int i = Math.Max(0, first); i <= last && i < rows.Count; i++)
                if (NeedsLoad(rows[i], now)) return rows[i];
            return null;
        }

        /// <summary>Programmes jamais arrivés, ou serveur resté sans réponse il y a plus de 2 min.</summary>
        static bool NeedsLoad(GuideRow row, DateTimeOffset now) => row.Cells == null || row.RetryAt <= now;

        /// <summary>Lignes visibles (même en partie) d'après la liste ; (0, -1) avant sa première mise en page.</summary>
        (int First, int Last) VisibleRange()
        {
            if (Rows.ItemsPanelRoot is ItemsStackPanel panel && panel.FirstVisibleIndex >= 0)
                return (panel.FirstVisibleIndex, panel.LastVisibleIndex);
            return (0, -1);
        }

        bool IsVisible(GuideRow row)
        {
            var (first, last) = VisibleRange();
            return row != null && row.Index >= first && row.Index <= last;
        }

        bool IsListed(GuideRow row) => row != null && row.Index < rows.Count && ReferenceEquals(rows[row.Index], row);

        /// <summary>Programmes arrivés : la ligne remplace sa case de chargement ; le focus, s'il y était, reste à la même heure.</summary>
        void OnRowLoaded(GuideRow row)
        {
            if (shownRows.TryGetValue(row, out var view)) RenderRow(view);
            if (!ReferenceEquals(row, focusRow)) return;
            var cell = CellAt(row, focusTime);
            if (!ReferenceEquals(cell, focusCell))
            {
                focusCell = cell;
                ShowInfo();
                UpdateHints();
            }
        }

        /// <summary>Défilement de la grille suivi dès que la liste a son modèle (elle est cachée tant que les chaînes chargent).</summary>
        void HookScroller()
        {
            if (scroller != null) return;
            scroller = Find<ScrollViewer>(Rows);
            if (scroller == null) return;
            scroller.ViewChanged += (s, e) =>
            {
                // Ligne en chargement sortie de l'écran : sa demande s'arrête, celles des lignes visibles passent devant
                var row = loadingRow;
                if (row != null && !IsVisible(row)) loadingCancel?.Cancel();
                if (!e.IsIntermediate) LoadSoon();
            };
        }

        // ───────────────────────────── Focus et manette ─────────────────────────────

        bool GridHasFocus() => Tv.IsInside(FocusManager.GetFocusedElement() as DependencyObject, Rows);

        void ClearFocusTarget()
        {
            if (focusRow != null) focusRow.IsCurrent = false;
            focusRow = null;
            focusCell = null;
        }

        /// <summary>Case visée par le focus : ligne mise en évidence, panneau du haut, programmes de la ligne demandés.</summary>
        void SetFocusTarget(GuideRow row, ProgrammeItem cell)
        {
            if (!ReferenceEquals(focusRow, row))
            {
                if (focusRow != null) focusRow.IsCurrent = false;
                focusRow = row;
                if (row != null) row.IsCurrent = true;
            }
            focusCell = cell;
            ShowInfo();
            if (row != null && row.Cells == null) LoadSoon();
        }

        /// <summary>
        /// Focus sur une case (la case de la ligne à cette heure si <paramref name="cell"/> est null). Une ligne pas encore
        /// à l'écran y est d'abord amenée.
        /// </summary>
        bool FocusCell(GuideRow row, ProgrammeItem cell, DateTimeOffset time)
        {
            if (row == null) return false;
            focusTime = time;
            cell = cell ?? CellAt(row, time);
            SetFocusTarget(row, cell);
            if (TryFocusButton(row, cell)) return true;
            Rows.ScrollIntoView(row);
            Rows.UpdateLayout();
            if (TryFocusButton(row, cell)) return true;
            Tv.Later(() =>
            {
                if (ReferenceEquals(focusRow, row)) TryFocusButton(row, CellAt(row, focusTime));
            });
            return false;
        }

        bool TryFocusButton(GuideRow row, ProgrammeItem cell)
        {
            if (row == null || cell == null || !shownRows.TryGetValue(row, out var view)) return false;
            if (!view.Buttons.TryGetValue(cell, out var b))
            {
                RenderRow(view);
                if (!view.Buttons.TryGetValue(cell, out b)) return false;
            }
            return b.Focus(FocusState.Keyboard);
        }

        void OnCellFocus(object sender, RoutedEventArgs e)
        {
            if (!((sender as Button)?.Tag is CellView v)) return;
            var c = v.Item;
            // Focus venu d'ailleurs que de la croix (retour du lecteur, souris, Narrateur) : l'heure gardée suit la case
            if (!(c.Start <= focusTime && focusTime < c.Stop)) focusTime = Max(c.Start, viewStart);
            SetFocusTarget(v.Row, c);
        }

        /// <summary>
        /// Croix dans la grille (gérée ici : rien ne sort de la grille par la croix, sauf ⬅ au tout début vers le menu),
        /// LB/RB, LT/RT, ⧉, ☰, Ⓧ et Ⓨ.
        /// </summary>
        void OnPagePreviewKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (Days.IsOpen)
            {
                Days.HandleKey(e);
                return;
            }
            var k = e.Key;
            var repeat = e.KeyStatus.WasKeyDown;
            if (categoryOpen)
            {
                // Liste des catégories : ☰ la referme, la croix n'en sort pas (LT/RT y avancent d'une page)
                if (Keys.IsMenu(k))
                {
                    e.Handled = true;
                    if (!repeat) CloseCategories();
                }
                else if (Keys.IsLeft(k) || Keys.IsRight(k))
                {
                    e.Handled = true;
                }
                else if (Keys.IsUp(k) || Keys.IsDown(k))
                {
                    var i = categories.IndexOf(Tv.FocusedItem(CategoryList) as CategoryItem);
                    e.Handled = i < 0 || i == (Keys.IsDown(k) ? categories.Count - 1 : 0);
                }
                return;
            }
            if (!GridHasFocus()) return;
            if (Keys.IsLeft(k) || Keys.IsRight(k))
            {
                e.Handled = true;
                MoveTime(Keys.IsRight(k) ? 1 : -1);
            }
            else if (Keys.IsUp(k) || Keys.IsDown(k))
            {
                e.Handled = true;
                MoveRow(Keys.IsDown(k) ? 1 : -1);
            }
            else if (Keys.IsPreviousPage(k) || Keys.IsNextPage(k))
            {
                e.Handled = true;
                // Touche maintenue : une catégorie à la fois (chaque grille est refaite en entier)
                if (!repeat) SwitchCategory(Keys.IsNextPage(k) ? 1 : -1);
            }
            else if (Keys.IsLeftTrigger(k) || Keys.IsRightTrigger(k))
            {
                e.Handled = true;
                if (!repeat) PageTime(Keys.IsRightTrigger(k) ? 1 : -1);
            }
            else if (Keys.IsView(k))
            {
                e.Handled = true;
                if (!repeat) JumpToNow();
            }
            else if (Keys.IsMenu(k))
            {
                e.Handled = true;
                if (!repeat) OpenCategories();
            }
            else if (Keys.IsX(k))
            {
                e.Handled = true;
                if (!repeat && !StartOver()) OpenDays();
            }
            else if (Keys.IsFavorite(k))
            {
                e.Handled = true;
                if (!repeat) ToggleFavorite();
            }
        }

        /// <summary>
        /// ⬅➡ : programme précédent / suivant de la ligne. Un programme qui dépasse le bord fait d'abord défiler l'heure
        /// (1 h) ; un programme trop peu visible est amené à l'écran. ⬅ sur le premier programme de la fenêtre : le menu.
        /// </summary>
        void MoveTime(int dir)
        {
            var row = focusRow;
            var cell = focusCell;
            if (row == null) return;
            var cells = CellsOf(row);
            var i = cell == null ? -1 : cells.IndexOf(cell);
            if (i < 0)
            {
                FocusCell(row, null, focusTime);
                return;
            }
            if (dir > 0)
            {
                if (cell.Stop > ViewEnd)
                {
                    focusTime = Max(cell.Start, ClampView(viewStart + Step));
                    ScrollTo(viewStart + Step);
                    FocusCell(row, cell, Max(cell.Start, viewStart));
                    return;
                }
                if (i + 1 >= cells.Count) return;
                var next = cells[i + 1];
                if (!ShowsEnough(next)) ScrollTo(Floor30(next.Start) - HalfHour);
                FocusCell(row, next, Max(next.Start, viewStart));
            }
            else
            {
                if (cell.Start < viewStart)
                {
                    focusTime = Max(cell.Start, ClampView(viewStart - Step));
                    ScrollTo(viewStart - Step);
                    FocusCell(row, cell, Max(cell.Start, viewStart));
                    return;
                }
                if (i == 0)
                {
                    ShellPage.Current?.FocusRail();
                    return;
                }
                var previous = cells[i - 1];
                if (!ShowsEnough(previous)) ScrollTo(Ceil30(previous.Stop) + HalfHour - Span);
                FocusCell(row, previous, Max(previous.Start, viewStart));
            }
        }

        /// <summary>Case assez visible pour la lire : au moins 30 min (ou tout le programme s'il est plus court) à l'écran.</summary>
        bool ShowsEnough(ProgrammeItem c)
        {
            var visible = (Min(c.Stop, ViewEnd) - Max(c.Start, viewStart)).TotalMinutes;
            return visible >= Math.Min(30, (c.Stop - c.Start).TotalMinutes) - 0.5;
        }

        /// <summary>⬆⬇ : chaîne d'avant / d'après, à la même heure (la grille ne défile pas dans le temps).</summary>
        void MoveRow(int dir)
        {
            var row = focusRow;
            if (!IsListed(row)) return;
            var i = row.Index + dir;
            if (i < 0 || i >= rows.Count) return;
            FocusCell(rows[i], null, focusTime);
        }

        /// <summary>LT/RT : toute la largeur de l'écran plus tôt / plus tard (2 h 30 sur la Xbox), sur la même chaîne.</summary>
        void PageTime(int dir)
        {
            var row = focusRow;
            if (row == null) return;
            var shift = TimeSpan.FromMinutes(spanMinutes * dir);
            var start = ClampView(viewStart + shift);
            var time = focusTime + shift;
            var stop = start + Span - TimeSpan.FromMinutes(1);
            if (time < start) time = start;
            if (time > stop) time = stop;
            focusTime = time;
            ScrollTo(start);
            FocusCell(row, null, time);
        }

        /// <summary>⧉ : retour à l'heure actuelle, sur la même chaîne.</summary>
        void JumpToNow()
        {
            var row = focusRow;
            if (row == null) return;
            var now = DateTimeOffset.UtcNow;
            focusTime = now;
            ScrollTo(Floor30(now) - HalfHour);
            FocusCell(row, null, now);
        }

        /// <summary>LB/RB : catégorie précédente / suivante, sans boucler ; même chaîne si elle y est, même heure.</summary>
        void SwitchCategory(int delta)
        {
            if (current == null) return;
            var i = categories.IndexOf(current) + delta;
            if (i < 0 || i >= categories.Count) return;
            ShowCategory(categories[i], focusRow?.Channel.Id);
            FocusDefault();
        }

        /// <summary>
        /// Ⓐ : programme en cours (ou ligne encore en chargement) → le direct, avec les chaînes de la catégorie pour
        /// zapper ; programme passé → son replay s'il existe ; sinon, et à venir → sa fiche.
        /// </summary>
        void OnCellClick(object sender, RoutedEventArgs e)
        {
            if (!((sender as Button)?.Tag is CellView v)) return;
            // Souris, à côté de la liste des catégories : elle se referme, sans lancer la chaîne
            if (categoryOpen)
            {
                CloseCategories();
                return;
            }
            var c = v.Item;
            var ch = v.Row.Channel;
            var now = DateTimeOffset.UtcNow;
            if (c.Refresh(now, app.Repo)) Look((Button)sender);
            if (c.IsLoading || c.IsNow) Watch(ch);
            else if (c.IsPast && c.CanReplay && app.PlayReplay(ch, c.Programme)) return;
            else if (c.HasProgramme) ProgrammeSheet.Show(c, Watch, RefreshCells);
            else app.Toast(c.IsPast ? Tr.T("Rien à revoir sur ce créneau", "Nothing to replay in this slot")
                                    : Tr.T("Pas encore de programme pour ce créneau", "No programme listed for this slot yet"));
        }

        /// <summary>Fiche refermée : un rappel a pu être posé ou annulé.</summary>
        void RefreshCells()
        {
            shownMinute = 0;
            OnTick();
        }

        void Watch(LiveChannel ch) => app.Play(ch, rows.Select(r => r.Channel).ToList());

        /// <summary>
        /// Ⓧ sur le programme en cours d'une chaîne avec replay : il reprend depuis son début. Faux sur une autre case (Ⓧ y ouvre
        /// alors le programme de la chaîne).
        /// </summary>
        bool StartOver()
        {
            var c = focusCell;
            var ch = focusRow?.Channel;
            if (c == null || ch == null || !c.HasProgramme) return false;
            c.Refresh(DateTimeOffset.UtcNow, app.Repo);
            if (!c.IsNow || !c.CanReplay) return false;
            if (!app.PlayReplay(ch, c.Programme))
                app.Toast(Tr.T("Impossible de reprendre ce programme au début", "Couldn’t play this programme from the start"));
            return true;
        }

        // ───────────────────────────── Programme d'une chaîne, jour par jour (Ⓧ) ─────────────────────────────

        /// <summary>Tous les jours de la chaîne de la ligne, ouverts à l'heure de la case ; la grille s'efface derrière.</summary>
        void OpenDays()
        {
            var ch = focusRow?.Channel;
            if (ch == null) return;
            Board.Opacity = 0.35;
            HintBar.Visibility = Visibility.Collapsed;
            Days.Open(ch, focusCell != null && focusCell.IsNow ? DateTimeOffset.UtcNow : focusTime);
        }

        void OnDaysClosed(bool focus)
        {
            Board.Opacity = 1;
            RefreshCells();
            HintBar.Visibility = Visibility.Visible;
            if (focus) FocusDefault();
            UpdateHints();
        }

        /// <summary>Ⓨ : chaîne de la ligne ajoutée aux favoris ou retirée.</summary>
        void ToggleFavorite()
        {
            var ch = focusRow?.Channel;
            if (ch != null) app.ToggleFavorite(ch.Ref(app.CategoryName(ch.CategoryId)));
        }

        // ───────────────────────────── Panneau du haut et aides ─────────────────────────────

        /// <summary>Programme sous le focus : état, titre, chaîne, jour, horaire, durée ou temps restant, résumé.</summary>
        void ShowInfo()
        {
            var row = focusRow;
            var c = focusCell;
            if (row == null || c == null)
            {
                InfoState.Text = InfoTitle.Text = InfoTime.Text = InfoDesc.Text = RulerDay.Text = "";
                InfoProgress.Visibility = Visibility.Collapsed;
                return;
            }
            var now = DateTimeOffset.UtcNow;
            c.Refresh(now, app.Repo);
            InfoState.Text = c.StateText.ToUpper(Tr.Culture);
            InfoState.Foreground = c.IsLoading || (c.IsPast && !c.CanReplay) ? Palette.TextFaint : c.IsNow ? Palette.OnAir : Palette.AccentBright;
            InfoTitle.Text = c.Title;
            InfoTitle.Foreground = c.HasProgramme ? Palette.Text : Palette.TextDim;
            var parts = new List<string> { row.Channel.Name };
            if (c.HasProgramme)
            {
                var p = c.Programme;
                var day = GuideText.Day(p.Start, now);
                if (day.Length > 0) parts.Add(day);
                parts.Add(c.Range);
                parts.Add(c.IsNow ? Format.Remaining((p.Stop - now).TotalSeconds) : Format.Duration((p.Stop - p.Start).TotalSeconds));
            }
            InfoTime.Text = string.Join(" · ", parts);
            InfoProgress.Visibility = c.HasProgramme && c.IsNow ? Visibility.Visible : Visibility.Collapsed;
            InfoProgress.Value = c.Progress;
            InfoDesc.Text = c.HasProgramme ? c.Desc
                : c.IsLoading ? ""
                : GuideText.MissingDetail(c.Gap, app.Repo?.LastGuideError, false);
            RulerDay.Text = GuideText.DayOrToday(focusTime, now);
        }

        /// <summary>
        /// Aides selon la case du focus : Ⓐ Regarder (en cours), Revoir (passé avec replay) ou Détails, Ⓧ Depuis le début (en
        /// cours, avec replay) ou Programme (tous les jours), Ⓨ Favori, LB/RB et ☰ s'il y a plusieurs catégories, LT/RT, ⧉ si
        /// l'heure actuelle n'est pas à l'écran (à la place de Ⓨ, faute de largeur) ; Ⓐ Choisir ailleurs (« Réessayer ») et dans
        /// la liste des catégories, que Ⓑ referme.
        /// </summary>
        void UpdateHints()
        {
            var inGrid = !categoryOpen && GridHasFocus();
            var c = focusCell;
            var watch = inGrid && c != null && (c.IsLoading || c.IsNow);
            var replay = inGrid && c != null && !watch && c.IsPast && c.CanReplay;
            OpenHint.Text = replay ? Tr.T("Revoir", "Replay") : watch ? Tr.T("Regarder", "Watch")
                : inGrid ? Tr.T("Détails", "Details") : Tr.T("Choisir", "Select");
            OpenHint.Visibility = !inGrid || watch || replay || (c != null && c.HasProgramme) ? Visibility.Visible : Visibility.Collapsed;
            ProgrammeHint.Visibility = inGrid && focusRow != null ? Visibility.Visible : Visibility.Collapsed;
            ProgrammeHint.Text = c != null && c.HasProgramme && c.IsNow && c.CanReplay
                ? Tr.T("Depuis le début", "From the start") : Tr.T("Programme", "Schedule");
            var away = NowLine.Visibility == Visibility.Collapsed;
            FavoriteHint.Visibility = inGrid && focusRow != null && !away ? Visibility.Visible : Visibility.Collapsed;
            CategoryHint.Visibility = inGrid && categories.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            TimeHint.Visibility = inGrid ? Visibility.Visible : Visibility.Collapsed;
            NowHint.Visibility = inGrid && away ? Visibility.Visible : Visibility.Collapsed;
            BackHint.Text = categoryOpen ? Tr.T("Fermer", "Close") : "Menu";
        }
    }
}
