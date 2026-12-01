using System;
using System.Collections.Generic;
using System.Linq;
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
    /// TV en direct : catégories (Favoris, Récentes, toutes les chaînes, puis celles du fournisseur), chaînes avec le
    /// programme en cours, détails de la chaîne sous le focus. LB/RB : catégorie précédente / suivante.
    /// </summary>
    public sealed partial class LivePage : TvPage
    {
        const string FavoritesId = "\u0001fav";
        const string RecentId = "\u0001recent";
        const string AllId = "\u0001all";

        readonly AppState app = AppState.Current;
        readonly DispatcherTimer categoryTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(380) };
        readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        List<CategoryItem> categories = new List<CategoryItem>();
        List<ChannelItem> channels = new List<ChannelItem>();
        readonly Dictionary<string, ChannelItem> channelById = new Dictionary<string, ChannelItem>();
        CategoryItem current;
        CategoryItem pending;
        ChannelItem detail;
        LiveCatalog builtFor;
        bool shown;
        /// <summary>Lecture lancée d'ici : le lecteur y tient à jour la chaîne ouverte (zapping, ⧉, numéro).</summary>
        PlayerRequest playRequest;
        /// <summary>Dernière chaîne de l'historique à l'ouverture du lecteur : si elle change, une chaîne a été regardée.</summary>
        ContentRef historyHead;

        public LivePage()
        {
            InitializeComponent();
            NavigationCacheMode = NavigationCacheMode.Required;
            categoryTimer.Tick += (s, e) =>
            {
                categoryTimer.Stop();
                if (pending != null && pending != current) ShowCategory(pending, null);
            };
            tick.Tick += (s, e) =>
            {
                foreach (var c in channels) ApplyProgramme(c);
                ShowDetails(detail);
            };
            app.LiveChanged += () => { if (shown) Build(); };
            app.SourceChanged += () => { builtFor = null; if (shown) Build(); };
            app.ProgrammesLoaded += OnProgrammes;
            app.Library.Changed += OnLibraryChanged;
            app.PlayRequested += OnPlayRequested;
            Loaded += (s, e) =>
            {
                shown = true;
                tick.Start();
                Build();
            };
            Unloaded += (s, e) =>
            {
                shown = false;
                tick.Stop();
            };
            PreviewKeyDown += OnPagePreviewKeyDown;
            // Aides du bas : Ⓐ Regarder et Ⓨ Favori sur une chaîne, Ⓐ Choisir ailleurs (catégories, Réessayer) ;
            // LB/RB dans les listes
            GotFocus += (s, e) =>
            {
                var focused = e.OriginalSource as DependencyObject;
                var onChannel = Tv.IsInside(focused, Channels);
                OpenHint.Text = onChannel ? Tr.T("Regarder", "Watch") : Tr.T("Choisir", "Select");
                FavoriteHint.Visibility = onChannel ? Visibility.Visible : Visibility.Collapsed;
                CategoryHint.Visibility = (onChannel || Tv.IsInside(focused, Categories)) && categories.Count > 1
                    ? Visibility.Visible : Visibility.Collapsed;
            };
        }

        public override void FocusDefault()
        {
            if (channels.Count > 0)
            {
                var target = detail != null && channels.Contains(detail) ? detail : channels[0];
                _ = Tv.FocusItemAsync(Channels, target);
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
                ShellPage.Current?.FocusRail();
            }
        }

        // ───────────────────────────── Retour du lecteur ─────────────────────────────

        void OnPlayRequested(PlayerRequest req)
        {
            // Seulement une chaîne lancée depuis cette page (affichée)
            if (!shown || req?.Item == null || !req.Item.IsLive)
            {
                playRequest = null;
                return;
            }
            playRequest = req;
            historyHead = LiveHistoryHead();
        }

        ContentRef LiveHistoryHead() => app.Library.Data.History.FirstOrDefault(h => h.Kind == ContentKind.Live);

        /// <summary>
        /// Lecteur refermé : focus sur la chaîne regardée en dernier — celle restée une dizaine de secondes à l'écran
        /// (historique), sinon la dernière ouverte (zapping, ⧉, numéro) — si elle est dans la liste affichée ; sinon le
        /// focus revient où il était (la catégorie ne change pas toute seule).
        /// </summary>
        public override bool Refocus((object Element, object Item) saved)
        {
            var id = WatchedChannelId();
            playRequest = null;
            historyHead = null;
            if (id != null && channelById.TryGetValue(id, out var watched) && FocusChannel(watched)) return true;
            if (base.Refocus(saved)) return true;
            // Liste refaite pendant la lecture (favoris, récentes) : la même chaîne si elle y est encore
            return saved.Item is ChannelItem old && channelById.TryGetValue(old.Channel.Id, out var same) && FocusChannel(same);
        }

        string WatchedChannelId()
        {
            var req = playRequest;
            if (req == null) return null;
            var head = LiveHistoryHead();
            if (head != null && !ReferenceEquals(head, historyHead) && app.Library.Data.LastLiveId != null)
                return app.Library.Data.LastLiveId;
            var list = req.Channels;
            if (list != null && req.ChannelIndex >= 0 && req.ChannelIndex < list.Count) return list[req.ChannelIndex].Id;
            return req.Item?.Ref?.Id;
        }

        /// <summary>Focus sur une chaîne de la liste affichée (la liste défile jusqu'à elle).</summary>
        bool FocusChannel(ChannelItem item)
        {
            var index = channels.IndexOf(item);
            if (index < 0) return false;
            if (Tv.FocusIndex(Channels, index)) return true;
            _ = Tv.FocusItemAsync(Channels, item);
            return true;
        }

        // ───────────────────────────── Listes ─────────────────────────────

        void Build()
        {
            var live = app.Live;
            if (live == null)
            {
                builtFor = null;
                Categories.ItemsSource = null;
                Channels.ItemsSource = null;
                categories = new List<CategoryItem>();
                channels = new List<ChannelItem>();
                Details.Visibility = Visibility.Collapsed;
                ShowState();
                return;
            }
            StatePanel.Visibility = Visibility.Collapsed;
            StateRing.IsActive = false;
            if (ReferenceEquals(builtFor, live))
            {
                RefreshSpecial();
                return;
            }
            // Listes remplacées (actualisation, mise à jour en arrière-plan, filtre adultes) : la catégorie affichée et la
            // chaîne sous le focus (ou dans le panneau de détails) restent si elles existent encore
            var focusedChannel = Tv.FocusedItem(Channels) as ChannelItem;
            var index = focusedChannel == null ? -1 : channels.IndexOf(focusedChannel);
            var keepChannel = (focusedChannel ?? detail)?.Channel.Id;
            var categoryFocused = Tv.FocusedItem(Categories) is CategoryItem;
            var keepCategory = current?.Id;
            builtFor = live;
            categories = MakeCategories();
            Categories.ItemsSource = categories;

            var start = keepCategory != null ? categories.FirstOrDefault(c => c.Id == keepCategory) : null;
            var focusId = keepChannel;
            if (start == null)
            {
                // Catégorie de la dernière chaîne regardée, sinon les favoris, sinon la première du fournisseur
                var last = app.Channel(app.Library.Data.LastLiveId);
                start = (last != null ? categories.FirstOrDefault(c => c.Id == last.CategoryId) : null)
                        ?? categories.FirstOrDefault(c => c.Id == FavoritesId)
                        ?? categories.FirstOrDefault(c => c.Id != AllId && c.Id != RecentId)
                        ?? categories.FirstOrDefault();
                focusId = last?.Id;
            }
            current = null;
            if (start != null) ShowCategory(start, focusId);
            if (index >= 0) RefocusChannel(keepChannel, index);
            else if (categoryFocused && current != null) _ = Tv.FocusItemAsync(Categories, current);
        }

        List<CategoryItem> MakeCategories()
        {
            var visible = app.VisibleChannels();
            var counts = new Dictionary<string, int>();
            foreach (var ch in visible) counts[ch.CategoryId] = counts.TryGetValue(ch.CategoryId, out var n) ? n + 1 : 1;
            var list = new List<CategoryItem>();
            var favorites = app.FavoriteChannels.Count;
            if (favorites > 0) list.Add(new CategoryItem { Id = FavoritesId, Name = Tr.T("Favoris", "Favorites"), Count = favorites.ToString() });
            // Dernières chaînes regardées (contenus pour adultes masqués si demandé) : seulement s'il y en a
            var recent = app.RecentChannels.Count;
            if (recent > 0) list.Add(new CategoryItem { Id = RecentId, Name = Tr.T("Récentes", "Recent"), Count = recent.ToString() });
            list.Add(new CategoryItem { Id = AllId, Name = Tr.T("Toutes les chaînes", "All channels"), Count = visible.Count.ToString() });
            foreach (var c in app.Visible(app.Live.Categories))
                if (counts.TryGetValue(c.Id, out var count))
                    list.Add(new CategoryItem { Id = c.Id, Name = c.Name, Count = count.ToString() });
            return list;
        }

        void ShowState()
        {
            StatePanel.Visibility = Visibility.Visible;
            if (app.LiveError != null)
            {
                StateRing.IsActive = false;
                StateRing.Visibility = Visibility.Collapsed;
                StateTitle.Text = Tr.T("Impossible de charger tes chaînes", "Couldn’t load your channels");
                StateText.Text = app.LiveError;
                RetryButton.Visibility = Visibility.Visible;
            }
            else
            {
                StateRing.Visibility = Visibility.Visible;
                StateRing.IsActive = true;
                StateTitle.Text = Tr.T("Chargement des chaînes…", "Loading channels…");
                StateText.Text = Tr.T("La première fois, cela peut prendre quelques secondes.", "The first time, this can take a few seconds.");
                RetryButton.Visibility = Visibility.Collapsed;
                if (!app.LiveLoading) _ = app.LoadLiveAsync();
            }
        }

        void OnRetry(object sender, RoutedEventArgs e) => _ = app.LoadLiveAsync(true);

        List<LiveChannel> ChannelsOf(CategoryItem c)
        {
            if (c.Id == FavoritesId) return app.FavoriteChannels;
            if (c.Id == RecentId) return app.RecentChannels;
            if (c.Id == AllId) return app.VisibleChannels();
            return app.VisibleChannels(c.Id);
        }

        void ShowCategory(CategoryItem c, string focusChannelId)
        {
            if (current != null) current.IsCurrent = false;
            current = c;
            c.IsCurrent = true;
            channelById.Clear();
            channels = ChannelsOf(c).Select(ch =>
            {
                var item = new ChannelItem(ch) { IsFavorite = app.Library.IsFavorite(ch.Id) };
                ApplyProgramme(item);
                channelById[ch.Id] = item;
                return item;
            }).ToList();
            Channels.ItemsSource = channels;
            CountText.Text = c.Name + " · " + Format.Count(channels.Count, "chaîne", "chaînes", "channel", "channels");
            var target = focusChannelId != null && channelById.TryGetValue(focusChannelId, out var f) ? f : channels.FirstOrDefault();
            ShowDetails(target);
            if (target != null) Channels.ScrollIntoView(target);
        }

        /// <summary>
        /// Favoris ou historique modifiés (Ⓨ, lecteur refermé, réglages) : étoiles des chaînes, catégories « Favoris » et
        /// « Récentes » ajoutées, retirées ou recomptées ; si l'une d'elles est affichée, sa liste est refaite et le focus
        /// suit la même chaîne (ou garde sa place si elle n'y est plus).
        /// </summary>
        void RefreshSpecial()
        {
            foreach (var c in channels) c.IsFavorite = app.Library.IsFavorite(c.Channel.Id);
            var focused = Tv.FocusedItem(Channels) as ChannelItem;
            var index = focused == null ? -1 : channels.IndexOf(focused);
            var focusId = focused?.Channel.Id;
            var favorites = app.FavoriteChannels;
            var recent = app.RecentChannels;
            var rebuilt = false;
            if (CountOf(FavoritesId) != Counted(favorites.Count) || CountOf(RecentId) != Counted(recent.Count))
                rebuilt = RebuildCategories(focusId ?? detail?.Channel.Id);
            if (!rebuilt && current != null)
            {
                var list = current.Id == FavoritesId ? favorites : current.Id == RecentId ? recent : null;
                if (list != null && !list.Select(c => c.Id).SequenceEqual(channels.Select(c => c.Channel.Id)))
                {
                    ShowCategory(current, focusId ?? detail?.Channel.Id);
                    rebuilt = true;
                }
            }
            if (rebuilt && index >= 0) RefocusChannel(focusId, index);
        }

        string CountOf(string id) => categories.FirstOrDefault(c => c.Id == id)?.Count;

        static string Counted(int n) => n > 0 ? n.ToString() : null;

        /// <summary>
        /// Catégories refaites : celle affichée reste si elle existe encore (et le focus sur elle s'il y était), sinon la
        /// première est montrée. Renvoie true si la liste des chaînes a été refaite.
        /// </summary>
        bool RebuildCategories(string focusChannelId)
        {
            var keep = current?.Id;
            var hadFocus = Tv.IsInside(FocusManager.GetFocusedElement() as DependencyObject, Categories);
            categories = MakeCategories();
            Categories.ItemsSource = categories;
            current = categories.FirstOrDefault(c => c.Id == keep);
            var rebuilt = false;
            if (current != null) current.IsCurrent = true;
            else if (categories.Count > 0)
            {
                ShowCategory(categories[0], focusChannelId);
                rebuilt = true;
            }
            if (hadFocus && current != null) _ = Tv.FocusItemAsync(Categories, current);
            return rebuilt;
        }

        /// <summary>Après une liste refaite : la même chaîne si elle y est encore, sinon la même place (la catégorie si la liste est vide).</summary>
        void RefocusChannel(string id, int index)
        {
            Tv.Later(() =>
            {
                if (id != null && channelById.TryGetValue(id, out var same) && FocusChannel(same)) return;
                if (channels.Count > 0) Tv.FocusIndex(Channels, Math.Min(index, channels.Count - 1));
                else if (current != null) _ = Tv.FocusItemAsync(Categories, current);
            });
        }

        void OnLibraryChanged()
        {
            if (shown && builtFor != null) RefreshSpecial();
        }

        // ───────────────────────────── Focus, choix ─────────────────────────────

        void OnCategoryFocus(object sender, RoutedEventArgs e)
        {
            if (!(Tv.ItemOf(Categories, e.OriginalSource) is CategoryItem c)) return;
            pending = c;
            categoryTimer.Stop();
            if (c != current) categoryTimer.Start();
        }

        void OnCategoryClick(object sender, ItemClickEventArgs e)
        {
            if (!(e.ClickedItem is CategoryItem c)) return;
            categoryTimer.Stop();
            if (c != current) ShowCategory(c, null);
            if (channels.Count > 0) _ = Tv.FocusItemAsync(Channels, channels[0]);
        }

        /// <summary>
        /// LB/RB (Page préc./suiv. au clavier) : catégorie précédente / suivante, sans boucler. Depuis une chaîne, le focus
        /// reste sur elle si la nouvelle catégorie la contient, sinon il va sur la première ; depuis les catégories, il
        /// suit la catégorie montrée.
        /// </summary>
        void OnPagePreviewKeyDown(object sender, KeyRoutedEventArgs e)
        {
            var previous = Keys.IsPreviousPage(e.Key);
            if (!previous && !Keys.IsNextPage(e.Key)) return;
            var focused = FocusManager.GetFocusedElement() as DependencyObject;
            var inChannels = Tv.IsInside(focused, Channels);
            if (!inChannels && !Tv.IsInside(focused, Categories)) return;
            e.Handled = true;
            // Touche maintenue : une catégorie à la fois (chaque liste est refaite en entier)
            if (e.KeyStatus.WasKeyDown || current == null) return;
            var i = categories.IndexOf(current) + (previous ? -1 : 1);
            if (i < 0 || i >= categories.Count) return;
            var target = categories[i];
            categoryTimer.Stop();
            pending = null;
            var keep = inChannels ? (Tv.FocusedItem(Channels) as ChannelItem)?.Channel.Id : null;
            ShowCategory(target, keep);
            Categories.ScrollIntoView(target);
            if (!inChannels)
            {
                _ = Tv.FocusItemAsync(Categories, target);
                return;
            }
            if (keep != null && channelById.TryGetValue(keep, out var same) && FocusChannel(same)) return;
            if (channels.Count > 0) FocusChannel(channels[0]);
            else _ = Tv.FocusItemAsync(Categories, target);
        }

        void OnChannelFocus(object sender, RoutedEventArgs e)
        {
            if (Tv.ItemOf(Channels, e.OriginalSource) is ChannelItem item) ShowDetails(item);
        }

        void OnChannelClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is ChannelItem item) app.Play(item.Channel, channels.Select(c => c.Channel).ToList());
        }

        void OnChannelKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (!Keys.IsFavorite(e.Key) && !Keys.IsMenu(e.Key)) return;
            if (!(Tv.ItemOf(Channels, e.OriginalSource) is ChannelItem item)) return;
            e.Handled = true;
            // Touche maintenue : une seule action, pas une rafale
            if (e.KeyStatus.WasKeyDown) return;
            app.ToggleFavorite(item.Channel.Ref(app.CategoryName(item.Channel.CategoryId)));
        }

        void OnChannelRealized(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            // Modèles rendus par phases (x:Phase) : une seule demande de programme par ligne
            if (args.InRecycleQueue || args.Phase != 0) return;
            if (args.Item is ChannelItem item) app.RequestProgrammes(item.Channel);
        }

        // ───────────────────────────── Guide TV ─────────────────────────────

        void ApplyProgramme(ChannelItem item)
        {
            var now = app.NowNext(item.Channel).Now;
            item.NowTitle = now?.Title;
            item.Progress = now?.Progress(DateTimeOffset.UtcNow) ?? 0;
        }

        void OnProgrammes(string channelId)
        {
            if (channelById.TryGetValue(channelId, out var item)) ApplyProgramme(item);
            if (detail != null && detail.Channel.Id == channelId) ShowDetails(detail);
        }

        void ShowDetails(ChannelItem item)
        {
            detail = item;
            if (item == null)
            {
                Details.Visibility = Visibility.Collapsed;
                return;
            }
            Details.Visibility = Visibility.Visible;
            var ch = item.Channel;
            app.RequestProgrammes(ch);
            DetailLogo.Url = ch.Logo;
            DetailName.Text = ch.Name;
            var badges = ch.Badges.Count > 0 ? " · " + string.Join(" ", ch.Badges) : "";
            DetailCategory.Text = (ch.Num > 0 ? Tr.T("N° ", "Ch. ") + ch.Num + " · " : "") + (app.CategoryName(ch.CategoryId) ?? "") + badges;
            var (now, next) = app.NowNext(ch);
            if (now != null)
            {
                NowPanel.Visibility = Visibility.Visible;
                NowTitle.Text = now.Title;
                NowTime.Text = Format.Hour(now.Start) + " – " + Format.Hour(now.Stop);
                NowProgress.Value = now.Progress(DateTimeOffset.UtcNow);
                NowDesc.Text = now.Desc ?? "";
                NowDesc.Visibility = string.IsNullOrWhiteSpace(now.Desc) ? Visibility.Collapsed : Visibility.Visible;
            }
            else
            {
                NowPanel.Visibility = Visibility.Collapsed;
            }
            if (next != null)
            {
                NextPanel.Visibility = Visibility.Visible;
                NextTitle.Text = next.Title;
                NextTime.Text = Format.Hour(next.Start) + " – " + Format.Hour(next.Stop);
            }
            else
            {
                NextPanel.Visibility = Visibility.Collapsed;
            }
        }
    }
}
