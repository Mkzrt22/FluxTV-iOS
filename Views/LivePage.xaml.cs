using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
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
    /// TV en direct : catégories (Favoris, Récentes, toutes les chaînes, puis celles du fournisseur), chaînes avec le
    /// programme en cours, détails de la chaîne sous le focus. LB/RB : catégorie précédente / suivante. Ⓧ sur une
    /// chaîne : son programme de la journée (direct, replay ↺, à venir). ☰ sur une catégorie du fournisseur : la masquer
    /// (contrôle parental) ; sur une chaîne des favoris : la déplacer (⬆⬇, Ⓐ ou Ⓑ pour finir).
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
        /// <summary>Chaînes affichées ; collection suivie : un favori déplacé change de place sans refaire la liste.</summary>
        ObservableCollection<ChannelItem> channels = new ObservableCollection<ChannelItem>();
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
        /// <summary>Favori en cours de déplacement (☰ dans « Favoris ») ; <see cref="moved"/> : sa place a changé.</summary>
        ChannelItem moving;
        bool moved;
        /// <summary>☰ sur une catégorie : un second appui avant cette heure la masque.</summary>
        string hideId;
        DateTime hideUntil;
        /// <summary>Panneau « Programme » (Ⓧ) ouvert : chaîne montrée, programmes affichés, chargement en cours.</summary>
        bool programmeOpen;
        LiveChannel programmeChannel;
        List<ProgrammeItem> programmeItems;
        CancellationTokenSource programmeCancel;

        public LivePage()
        {
            InitializeComponent();
            NavigationCacheMode = NavigationCacheMode.Required;
            categoryTimer.Tick += (s, e) =>
            {
                categoryTimer.Stop();
                if (pending == null || pending == current) return;
                // ➡ juste avant : le focus est déjà dans la liste remplacée, il va sur la première chaîne de la nouvelle
                var inChannels = Tv.IsInside(FocusManager.GetFocusedElement() as DependencyObject, Channels);
                ShowCategory(pending, null);
                if (inChannels) RefocusChannel(null, 0);
            };
            tick.Tick += (s, e) =>
            {
                foreach (var c in channels) ApplyProgramme(c);
                RequestVisible();
                ShowDetails(detail);
                // Programme ouvert : en cours, passé (replay), à venir remis à l'heure
                var items = programmeItems;
                if (items == null) return;
                var now = DateTimeOffset.UtcNow;
                foreach (var p in items) p.Refresh(now, app.Repo);
                UpdateHints();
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
                EndMove();
                CloseProgramme(false);
            };
            PreviewKeyDown += OnPagePreviewKeyDown;
            PreviewKeyUp += OnPagePreviewKeyUp;
            // Programme ouvert : le focus ne quitte pas le panneau pour le reste de la page (le lecteur, le menu et le pavé
            // du code, hors de la page, ne sont pas concernés)
            GettingFocus += (s, e) =>
            {
                if (programmeOpen && e.NewFocusedElement is DependencyObject target && !Tv.IsInside(target, ProgrammePanel)) e.TryCancel();
            };
            // Aides du bas : elles suivent le focus
            GotFocus += (s, e) => UpdateHints();
        }

        public override void FocusDefault()
        {
            if (programmeOpen)
            {
                FocusProgramme();
            }
            else if (channels.Count > 0)
            {
                var target = detail != null && channels.Contains(detail) ? detail : channels[0];
                _ = Tv.FocusItemAsync(Channels, target);
            }
            else if (categories.Count > 0)
            {
                _ = Tv.FocusItemAsync(Categories, current ?? categories[0]);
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
            // Replay lancé depuis le programme d'une chaîne : retour sur le même programme, panneau toujours ouvert
            if (programmeOpen)
            {
                if (!base.Refocus(saved)) FocusProgramme();
                return true;
            }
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

        /// <summary>Ⓑ : fin du déplacement d'un favori, ou fermeture du programme d'une chaîne.</summary>
        public override bool HandleBack()
        {
            if (moving != null)
            {
                EndMove();
                return true;
            }
            if (programmeOpen)
            {
                CloseProgramme();
                return true;
            }
            return false;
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
                EndMove();
                CloseProgramme(false);
                Categories.ItemsSource = null;
                Channels.ItemsSource = null;
                categories = new List<CategoryItem>();
                channels = new ObservableCollection<ChannelItem>();
                Details.Visibility = Visibility.Collapsed;
                ShowState();
                return;
            }
            // Chaînes arrivées après « Réessayer » : le focus, resté sur ses boutons, passe à la liste
            var onActions = Tv.IsInside(FocusManager.GetFocusedElement() as DependencyObject, StateActions);
            StatePanel.Visibility = Visibility.Collapsed;
            StateRing.IsActive = false;
            if (ReferenceEquals(builtFor, live))
            {
                RefreshSpecial();
                if (onActions) FocusDefault();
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
            // Programme ouvert d'une chaîne disparue (catégorie masquée, nouvelle source) : il se ferme
            if (programmeOpen && (!(app.Channel(programmeChannel?.Id) is LiveChannel shownChannel) || app.IsHidden(shownChannel)))
                CloseProgramme();
            if (index >= 0) RefocusChannel(keepChannel, index);
            else if (categoryFocused && current != null) _ = Tv.FocusItemAsync(Categories, current);
            else if (onActions) FocusDefault();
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
            foreach (var c in app.Visible(app.Live.Categories, ContentKind.Live))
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
                StateActions.Visibility = Visibility.Visible;
            }
            else
            {
                StateRing.Visibility = Visibility.Visible;
                StateRing.IsActive = true;
                StateTitle.Text = Tr.T("Chargement des chaînes…", "Loading channels…");
                StateText.Text = Tr.T("La première fois, cela peut prendre quelques secondes.", "The first time, this can take a few seconds.");
                // « Réessayer » : les boutons restent pendant le chargement, et le focus avec eux (comme sur l'accueil)
                if (!Tv.IsInside(FocusManager.GetFocusedElement() as DependencyObject, StateActions)) StateActions.Visibility = Visibility.Collapsed;
                if (!app.LiveLoading) _ = app.LoadLiveAsync();
            }
        }

        void OnRetry(object sender, RoutedEventArgs e) => _ = app.LoadLiveAsync(true);

        /// <summary>Abonnement expiré, fournisseur changé : une autre source, sans passer par les réglages.</summary>
        void OnChangeSource(object sender, RoutedEventArgs e) => ShellPage.Current?.ShowAddSource();

        List<LiveChannel> ChannelsOf(CategoryItem c)
        {
            if (c.Id == FavoritesId) return app.FavoriteChannels;
            if (c.Id == RecentId) return app.RecentChannels;
            if (c.Id == AllId) return app.VisibleChannels();
            return app.VisibleChannels(c.Id);
        }

        void ShowCategory(CategoryItem c, string focusChannelId)
        {
            // Liste refaite pendant un déplacement (actualisation…) : il se termine là
            EndMove();
            if (current != null) current.IsCurrent = false;
            current = c;
            c.IsCurrent = true;
            channelById.Clear();
            var list = ChannelsOf(c);
            var numberWidth = ChannelItem.NumberWidthOf(list);
            channels = new ObservableCollection<ChannelItem>(list.Select(ch =>
            {
                var item = new ChannelItem(ch) { IsFavorite = app.Library.IsFavorite(ch.Id), NumberWidth = numberWidth };
                ApplyProgramme(item);
                channelById[ch.Id] = item;
                return item;
            }));
            Channels.ItemsSource = channels;
            CountText.Text = c.Name + " · " + Format.Count(channels.Count, "chaîne", "chaînes", "channel", "channels", "canal", "canais");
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
            var k = e.Key;
            var focused = FocusManager.GetFocusedElement() as DependencyObject;
            // Déplacement d'un favori : ⬆⬇ le déplacent, ☰ ou Ⓐ (au relâchement) le terminent, comme Ⓑ (retour du
            // système, voir HandleBack) ; les autres touches sont ignorées
            if (moving != null)
            {
                if (IsBack(k)) return;
                e.Handled = true;
                if (Keys.IsUp(k) || Keys.IsDown(k)) MoveBy(Keys.IsDown(k) ? 1 : -1);
                else if (Keys.IsMenu(k) && !e.KeyStatus.WasKeyDown) EndMove();
                return;
            }
            // Programme ouvert : Ⓧ le referme ; la croix reste dans sa liste (⬅➡, LB/RB, Ⓨ et ☰ n'y font rien) ; tant
            // qu'il charge, seuls Ⓑ et Ⓧ répondent
            if (programmeOpen)
            {
                if (Keys.IsX(k))
                {
                    e.Handled = true;
                    if (!e.KeyStatus.WasKeyDown) CloseProgramme();
                }
                else if (!IsBack(k) && (!Tv.IsInside(focused, ProgrammePanel) || Keys.IsLeft(k) || Keys.IsRight(k)
                         || Keys.IsPreviousPage(k) || Keys.IsNextPage(k) || Keys.IsFavorite(k) || Keys.IsMenu(k)))
                {
                    e.Handled = true;
                }
                return;
            }
            var previous = Keys.IsPreviousPage(k);
            if (!previous && !Keys.IsNextPage(k)) return;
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

        /// <summary>Ⓑ ou Échap : laissés au retour du système (ShellPage → HandleBack).</summary>
        static bool IsBack(VirtualKey k) => k == VirtualKey.GamepadB || k == VirtualKey.Escape;

        /// <summary>
        /// Relâchement de Ⓐ (Entrée, Espace) : termine le déplacement d'un favori sans lancer la chaîne ; ne lance rien
        /// non plus tant que le programme ouvert charge (focus resté sur la chaîne).
        /// </summary>
        void OnPagePreviewKeyUp(object sender, KeyRoutedEventArgs e)
        {
            if (!Keys.IsAccept(e.Key)) return;
            if (moving != null)
            {
                e.Handled = true;
                EndMove();
            }
            else if (programmeOpen && !Tv.IsInside(FocusManager.GetFocusedElement() as DependencyObject, ProgrammePanel))
            {
                e.Handled = true;
            }
        }

        void OnChannelFocus(object sender, RoutedEventArgs e)
        {
            if (Tv.ItemOf(Channels, e.OriginalSource) is ChannelItem item) ShowDetails(item);
        }

        void OnChannelClick(object sender, ItemClickEventArgs e)
        {
            // Déplacement en cours : Ⓐ le termine (au relâchement), sans lancer la chaîne
            if (moving != null || programmeOpen) return;
            if (e.ClickedItem is ChannelItem item) app.Play(item.Channel, channels.Select(c => c.Channel).ToList());
        }

        /// <summary>
        /// Ⓧ : programme de la chaîne ; Ⓨ : favori ; ☰ : comme Ⓨ, sauf dans « Favoris » où il déplace la chaîne.
        /// </summary>
        void OnChannelKeyDown(object sender, KeyRoutedEventArgs e)
        {
            var x = Keys.IsX(e.Key);
            var menu = Keys.IsMenu(e.Key);
            if (!x && !menu && !Keys.IsFavorite(e.Key)) return;
            if (!(Tv.ItemOf(Channels, e.OriginalSource) is ChannelItem item)) return;
            e.Handled = true;
            // Touche maintenue : une seule action, pas une rafale
            if (e.KeyStatus.WasKeyDown) return;
            if (x) OpenProgramme(item);
            else if (menu && current?.Id == FavoritesId) StartMove(item);
            else app.ToggleFavorite(item.Channel.Ref(app.CategoryName(item.Channel.CategoryId)));
        }

        // ───────────────────────────── Contrôle parental : masquer une catégorie ─────────────────────────────

        /// <summary>Catégories du fournisseur seulement (pas Favoris, Récentes ni « Toutes les chaînes »).</summary>
        static bool CanHide(CategoryItem c) => c != null && c.Id != FavoritesId && c.Id != RecentId && c.Id != AllId;

        /// <summary>☰ sur une catégorie du fournisseur : un message demande un second appui, qui la masque.</summary>
        void OnCategoryKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (!Keys.IsMenu(e.Key) || !(Tv.ItemOf(Categories, e.OriginalSource) is CategoryItem c)) return;
            e.Handled = true;
            if (e.KeyStatus.WasKeyDown || !CanHide(c)) return;
            var now = DateTime.UtcNow;
            if (hideId != c.Id || now > hideUntil)
            {
                hideId = c.Id;
                hideUntil = now.AddSeconds(3);
                app.Toast(Tr.T("Appuie encore sur ☰ pour masquer « " + c.Name + " »", "Press ☰ again to hide “" + c.Name + "”", "Pressione ☰ de novo para ocultar “" + c.Name + "”"));
                return;
            }
            hideId = null;
            HideCategory(c);
        }

        /// <summary>
        /// Masque une catégorie, après le code parental s'il existe : elle disparaît partout (Direct, guide, recherche,
        /// favoris) ; les réglages permettent de la réafficher. Le focus va sur la catégorie qui prend sa place.
        /// </summary>
        async void HideCategory(CategoryItem c)
        {
            var name = c.Name;
            if (!await PinPad.AskAsync(Tr.T("Entre ton code pour masquer « " + name + " ».", "Enter your PIN to hide “" + name + "”.", "Digite seu PIN para ocultar “" + name + "”."))) return;
            var index = categories.IndexOf(c);
            // Les écrans sont refaits tout de suite (catégories du Direct comprises)
            if (!app.HideCategory(ContentKind.Live, c.Id, name))
            {
                app.Toast(Tr.T("Impossible de masquer cette catégorie", "Couldn’t hide this category"));
                return;
            }
            app.Toast(Tr.T("« " + name + " » est masquée. Tu peux la réafficher dans les réglages.",
                           "“" + name + "” is hidden. You can show it again in Settings.",
                           "“" + name + "” está oculta. Você pode reexibi-la nas Configurações."));
            if (!shown || categories.Count == 0 || index < 0) return;
            var target = categories[Math.Min(index, categories.Count - 1)];
            categoryTimer.Stop();
            pending = null;
            if (target != current) ShowCategory(target, null);
            _ = Tv.FocusItemAsync(Categories, target);
        }

        // ───────────────────────────── Favoris : déplacer une chaîne ─────────────────────────────

        /// <summary>☰ sur une chaîne des favoris : mode « Déplacer » (⬆⬇ la déplacent, Ⓐ ou Ⓑ terminent).</summary>
        void StartMove(ChannelItem item)
        {
            if (channels.Count < 2 || !channels.Contains(item)) return;
            moving = item;
            moved = false;
            item.IsMoving = true;
            UpdateHints();
        }

        /// <summary>
        /// Un cran plus haut ou plus bas. C'est la voisine qui change de place dans la liste affichée : la ligne déplacée
        /// garde son conteneur et donc le focus. Les autres écrans ne sont prévenus qu'à la fin (voir <see cref="EndMove"/>).
        /// </summary>
        void MoveBy(int delta)
        {
            var item = moving;
            var i = channels.IndexOf(item);
            var j = i + delta;
            if (i < 0 || j < 0 || j >= channels.Count) return;
            if (!app.MoveFavoriteChannel(item.Channel, delta, notify: false)) return;
            moved = true;
            var neighbor = channels[j];
            channels.RemoveAt(j);
            channels.Insert(i, neighbor);
            if (!ReferenceEquals(Tv.FocusedItem(Channels), item)) FocusChannel(item);
            (Channels.ContainerFromItem(item) as UIElement)?.StartBringIntoView();
        }

        /// <summary>Fin du déplacement : la ligne reprend son aspect, l'accueil et le guide prennent le nouvel ordre.</summary>
        void EndMove()
        {
            var item = moving;
            if (item == null) return;
            moving = null;
            item.IsMoving = false;
            UpdateHints();
            if (!moved) return;
            moved = false;
            app.Library.NotifyChanged();
        }

        // ───────────────────────────── Programme d'une chaîne (Ⓧ) ─────────────────────────────

        /// <summary>
        /// Panneau « Programme » : la journée de la chaîne (de minuit à minuit, et au moins 6 h avant et après
        /// maintenant), programmes passés rejouables marqués ↺, programme en cours mis en avant, à venir. Le focus va
        /// sur le programme en cours. Ⓐ : direct ou replay ; Ⓑ ou Ⓧ : fermer.
        /// </summary>
        async void OpenProgramme(ChannelItem item)
        {
            EndMove();
            var ch = item.Channel;
            programmeCancel?.Cancel();
            var cancel = new CancellationTokenSource();
            programmeCancel = cancel;
            programmeChannel = ch;
            programmeItems = null;
            ProgrammeList.ItemsSource = null;
            ProgrammeName.Text = ch.Name;
            ProgrammeInfo.Text = ProgrammeInfoOf(ch);
            ProgrammeState.Visibility = Visibility.Visible;
            ProgrammeRing.Visibility = Visibility.Visible;
            ProgrammeRing.IsActive = true;
            ProgrammeStateText.Text = Tr.T("Chargement du programme…", "Loading schedule…");
            ProgrammePanel.Visibility = Visibility.Visible;
            // Le reste de la page s'efface derrière le programme (plus de texte qui transparaît)
            Details.Opacity = 0;
            Channels.Opacity = 0.35;
            programmeOpen = true;
            ProgrammeList.Focus(FocusState.Keyboard);
            UpdateHints();
            var repo = app.Repo;
            var (from, to) = DayOf(DateTimeOffset.UtcNow);
            var gap = GuideGap.NotListed;
            List<Programme> list;
            try
            {
                list = repo == null ? new List<Programme>() : await repo.GuideAsync(ch, from, to, cancel.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception)
            {
                list = new List<Programme>();
                gap = GuideGap.Unavailable;
            }
            finally
            {
                if (ReferenceEquals(programmeCancel, cancel)) programmeCancel = null;
                cancel.Dispose();
            }
            if (!programmeOpen || !ReferenceEquals(programmeChannel, ch)) return;
            var now = DateTimeOffset.UtcNow;
            var items = list.Select(p => new ProgrammeItem(ch, p, p.Start, p.Stop)).ToList();
            foreach (var p in items) p.Refresh(now, repo);
            programmeItems = items;
            ProgrammeList.ItemsSource = items;
            ProgrammeRing.IsActive = false;
            ProgrammeRing.Visibility = Visibility.Collapsed;
            if (items.Count == 0)
            {
                // Rien dans le guide, serveur qui ne répond pas ou playlist sans guide : ce n'est pas la même chose
                if (repo != null && gap == GuideGap.NotListed) gap = repo.GuideGapOf(ch);
                ProgrammeStateText.Text = GuideText.MissingDetail(gap, repo?.LastGuideError, true);
                return;
            }
            ProgrammeState.Visibility = Visibility.Collapsed;
            FocusProgramme();
        }

        /// <summary>« N° 2 · Cinéma · ↺ Replay 7 jours » (replay : compte Xtream, chaîne avec archive).</summary>
        string ProgrammeInfoOf(LiveChannel ch)
        {
            var parts = new List<string>();
            if (ch.Num > 0) parts.Add(Tr.T("N° ", "Ch. ") + ch.Num);
            var category = app.CategoryName(ch.CategoryId);
            if (!string.IsNullOrEmpty(category)) parts.Add(category);
            if (ch.ArchiveDays > 0 && app.Source?.Kind == SourceKind.Xtream)
                parts.Add("↺ " + Tr.T("Replay ", "Replay ") + Format.Count(ch.ArchiveDays, "jour", "jours", "day", "days", "dia", "dias"));
            return string.Join(" · ", parts);
        }

        /// <summary>Journée affichée : de minuit à minuit (heure locale), et au moins de 6 h avant à 6 h après maintenant.</summary>
        static (DateTimeOffset From, DateTimeOffset To) DayOf(DateTimeOffset now)
        {
            var local = now.ToLocalTime();
            var midnight = new DateTimeOffset(local.Date, local.Offset);
            var from = midnight < now.AddHours(-6) ? midnight : now.AddHours(-6);
            var to = midnight.AddDays(1) > now.AddHours(6) ? midnight.AddDays(1) : now.AddHours(6);
            return (from, to);
        }

        /// <summary>Focus sur le programme en cours (sinon le prochain), avec le précédent visible au-dessus.</summary>
        void FocusProgramme()
        {
            var items = programmeItems;
            if (items == null || items.Count == 0)
            {
                ProgrammeList.Focus(FocusState.Keyboard);
                return;
            }
            var target = items.FirstOrDefault(p => p.IsNow) ?? items.FirstOrDefault(p => p.IsFuture) ?? items[items.Count - 1];
            var index = items.IndexOf(target);
            ProgrammeList.ScrollIntoView(items[Math.Max(0, index - 1)], ScrollIntoViewAlignment.Leading);
            ProgrammeList.UpdateLayout();
            _ = Tv.FocusItemAsync(ProgrammeList, target);
        }

        /// <summary>Programme refermé : le focus revient sur la chaîne (s'il est demandé).</summary>
        void CloseProgramme(bool focus = true)
        {
            if (!programmeOpen) return;
            programmeOpen = false;
            programmeCancel?.Cancel();
            programmeCancel = null;
            var ch = programmeChannel;
            programmeChannel = null;
            if (focus && !(ch != null && channelById.TryGetValue(ch.Id, out var item) && FocusChannel(item))) FocusDefault();
            ProgrammePanel.Visibility = Visibility.Collapsed;
            Details.Opacity = 1;
            Channels.Opacity = 1;
            ProgrammeList.ItemsSource = null;
            programmeItems = null;
            UpdateHints();
        }

        /// <summary>
        /// Ⓐ sur un programme : en cours → le direct (le panneau se ferme) ; passé → son replay s'il existe ; à venir →
        /// l'heure à laquelle il commence.
        /// </summary>
        void OnProgrammeClick(object sender, ItemClickEventArgs e)
        {
            if (!(e.ClickedItem is ProgrammeItem p) || p.Channel == null) return;
            var now = DateTimeOffset.UtcNow;
            p.Refresh(now, app.Repo);
            if (p.IsNow)
            {
                var ch = p.Channel;
                var list = channels.Select(c => c.Channel).ToList();
                CloseProgramme();
                app.Play(ch, list.Any(c => c.Id == ch.Id) ? list : null);
                return;
            }
            if (p.IsPast)
            {
                if (p.CanReplay && app.PlayReplay(p.Channel, p.Programme)) return;
                app.Toast(Tr.T("Pas de replay pour ce programme", "No replay for this programme"));
                return;
            }
            app.Toast(GuideText.StartsAt(p, now));
        }

        /// <summary>Captures automatiques : programme de la chaîne affichée (en démonstration, Ciné libre).</summary>
        public void ShowProgrammeForTest()
        {
            var item = detail != null && channels.Contains(detail) ? detail : channels.FirstOrDefault();
            if (item != null) OpenProgramme(item);
        }

        // ───────────────────────────── Aides manette ─────────────────────────────

        /// <summary>
        /// Aides selon le focus. Chaîne : Ⓐ Regarder, Ⓧ Programme, Ⓨ Favori, ☰ Déplacer (favoris), LB/RB ; catégorie :
        /// Ⓐ Choisir, ☰ Masquer (celles du fournisseur), LB/RB ; programme ouvert : Ⓐ Regarder ou Revoir, Ⓑ Fermer ;
        /// déplacement : ⬆⬇ Déplacer, Ⓐ Ⓑ Valider.
        /// </summary>
        void UpdateHints()
        {
            var focused = FocusManager.GetFocusedElement() as DependencyObject;
            var movingNow = moving != null;
            MoveHints.Visibility = movingNow ? Visibility.Visible : Visibility.Collapsed;
            BackHint.Visibility = movingNow ? Visibility.Collapsed : Visibility.Visible;
            if (movingNow || programmeOpen)
            {
                ProgrammeHint.Visibility = FavoriteHint.Visibility = MenuHint.Visibility = CategoryHint.Visibility = Visibility.Collapsed;
                var p = programmeOpen ? Tv.FocusedItem(ProgrammeList) as ProgrammeItem : null;
                var open = p == null ? null : p.IsNow ? Tr.T("Regarder", "Watch") : p.IsPast && p.CanReplay ? Tr.T("Revoir", "Replay") : null;
                OpenHint.Text = open ?? "";
                OpenHint.Visibility = !movingNow && open != null ? Visibility.Visible : Visibility.Collapsed;
                BackHint.Text = Tr.T("Fermer", "Close");
                return;
            }
            BackHint.Text = "Menu";
            var onChannel = Tv.IsInside(focused, Channels);
            var category = Tv.IsInside(focused, Categories) ? Tv.FocusedItem(Categories) as CategoryItem : null;
            OpenHint.Visibility = Visibility.Visible;
            OpenHint.Text = onChannel ? Tr.T("Regarder", "Watch") : Tr.T("Choisir", "Select");
            ProgrammeHint.Visibility = onChannel ? Visibility.Visible : Visibility.Collapsed;
            FavoriteHint.Visibility = onChannel ? Visibility.Visible : Visibility.Collapsed;
            var canMove = onChannel && current?.Id == FavoritesId && channels.Count > 1;
            MenuHint.Text = canMove ? Tr.T("Déplacer", "Move") : Tr.T("Masquer", "Hide");
            MenuHint.Visibility = canMove || CanHide(category) ? Visibility.Visible : Visibility.Collapsed;
            CategoryHint.Visibility = (onChannel || category != null) && categories.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        }

        void OnChannelRealized(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            // Modèles rendus par phases (x:Phase) : une seule demande de programme par ligne
            if (args.InRecycleQueue || args.Phase != 0) return;
            if (args.Item is ChannelItem item) app.RequestProgrammes(item.Channel);
        }

        // ───────────────────────────── Guide TV ─────────────────────────────

        /// <summary>Lignes à l'écran : programmes redemandés quand ils sont dépassés, ou après une panne du serveur.</summary>
        void RequestVisible()
        {
            if (!(Channels.ItemsPanelRoot is ItemsStackPanel panel) || panel.FirstVisibleIndex < 0) return;
            for (int i = panel.FirstVisibleIndex; i <= panel.LastVisibleIndex && i < channels.Count; i++)
                app.RequestProgrammes(channels[i].Channel);
        }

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
