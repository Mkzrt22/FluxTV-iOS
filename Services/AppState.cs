using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluxTV.Core;
using Windows.ApplicationModel.Core;
using Windows.Storage;
using Windows.UI.Core;

namespace FluxTV.Services
{
    /// <summary>Ce que le lecteur doit ouvrir, avec son contexte (zapping, épisode suivant).</summary>
    public sealed class PlayerRequest
    {
        public PlayItem Item;
        /// <summary>Direct : chaînes de la liste en cours, pour zapper.</summary>
        public List<LiveChannel> Channels = new List<LiveChannel>();
        public int ChannelIndex = -1;
        /// <summary>Série : épisodes dans l'ordre, pour enchaîner.</summary>
        public List<Episode> Episodes = new List<Episode>();
        public Series Series;
        public string Cover;
    }

    /// <summary>
    /// État de l'app : source, catalogue du direct, guide TV, bibliothèque, lecture. Tout se passe sur le fil
    /// de l'interface ; les pages s'abonnent aux événements pour se mettre à jour.
    /// </summary>
    public sealed class AppState
    {
        public static AppState Current { get; } = new AppState();

        public SettingsStore Settings { get; } = new SettingsStore();
        public LibraryStore Library { get; } = new LibraryStore();

        public Source Source { get; private set; }
        public Repository Repo { get; private set; }
        public AccountInfo Account { get; private set; }
        /// <summary>Abonnement expiré, suspendu ou identifiants refusés : message à afficher (null si tout va bien).</summary>
        public string AccountProblem { get; private set; }
        public LiveCatalog Live { get; private set; }
        /// <summary>Chargement du direct de la source en place en cours (celui d'une ancienne source ne compte pas).</summary>
        public bool LiveLoading => liveRuns > 0 && ReferenceEquals(liveRepo, Repo);
        public string LiveError { get; private set; }
        /// <summary>Compte intégré à une copie personnelle de l'app (null sinon).</summary>
        public Source Embedded { get; private set; }
        /// <summary>Essais automatiques (captures d'écran) : rien n'est enregistré.</summary>
        public bool TestMode { get; set; }
        /// <summary>
        /// Textes et réglages de la console (« console », Ⓑ, fréquence de la télé) : sur Xbox, et pour les captures
        /// automatiques, prises sur PC mais montrées sur la fiche Xbox du Store. Sinon, ceux du PC.
        /// </summary>
        public bool ConsoleTexts => FluxTV.UI.Device.IsXbox || TestMode;

        /// <summary>Nouvelle source, ou listes actualisées : les pages rechargent leurs contenus.</summary>
        public event Action SourceChanged;
        public event Action LiveChanged;
        public event Action AccountChanged;
        /// <summary>Programmes d'une chaîne reçus (identifiant de la chaîne).</summary>
        public event Action<string> ProgrammesLoaded;
        public event Action<string> ToastRequested;
        public event Action<PlayerRequest> PlayRequested;
        /// <summary>
        /// Listes remplacées en arrière-plan (copie périmée montrée d'abord, retour de veille), déjà en mémoire : la
        /// coque choisit quand les montrer (<see cref="ShowUpdatedListsAsync"/>), sans refaire l'écran sous la manette.
        /// </summary>
        public event Action ListsUpdatedInBackground;

        readonly Dictionary<string, List<Programme>> programmes = new Dictionary<string, List<Programme>>();
        readonly Dictionary<string, DateTimeOffset> programmesAt = new Dictionary<string, DateTimeOffset>();
        readonly HashSet<string> epgPending = new HashSet<string>();
        readonly List<LiveChannel> epgQueue = new List<LiveChannel>();
        int epgRunning;
        Dictionary<string, LiveChannel> channelIndex;
        /// <summary>Noms des catégories pour adultes déjà vues : les favoris et reprises n'ont que ce nom.</summary>
        readonly HashSet<string> adultCategoryNames = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>Anti double appui sur une reprise de l'accueil.</summary>
        string lastPlayId;
        DateTime lastPlayAt;
        /// <summary>Dépôt dont les mises à jour en arrière-plan sont suivies, et le gestionnaire abonné.</summary>
        Repository watchedRepo;
        Action watchedHandler;
        /// <summary>Mise à jour en arrière-plan pas encore montrée : direct à relire, autres listes à refaire.</summary>
        bool liveOutdated, listsOutdated;
        /// <summary>Chargement du direct : dépôt concerné, chargements en cours pour lui, et la tâche à attendre.</summary>
        Repository liveRepo;
        int liveRuns;
        Task liveTask;

        static string CacheBase => ApplicationData.Current.LocalCacheFolder.Path;

        AppState() { }

        // ───────────────────────────── Démarrage, compte ─────────────────────────────

        /// <summary>
        /// Source enregistrée, sinon compte intégré (copie personnelle). La démonstration essayée avant ne
        /// remplace pas le compte intégré. Renvoie false s'il faut choisir une source.
        /// </summary>
        public bool Start()
        {
            Embedded = SourceStore.LoadEmbedded();
            var s = SourceStore.Load();
            if ((s == null || s.Kind == SourceKind.Demo) && Embedded != null) s = Embedded;
            if (s == null) return false;
            Use(s);
            _ = LoadLiveAsync();
            _ = RefreshAccountAsync();
            return true;
        }

        public void UseForTest(Source s)
        {
            TestMode = true;
            Use(s);
            _ = LoadLiveAsync();
        }

        void Use(Source s)
        {
            Source = s;
            Repo = s == null ? null : new Repository(s, CacheBase);
            Watch(Repo);
            Account = null;
            AccountProblem = null;
            Live = null;
            LiveError = null;
            channelIndex = null;
            adultCategoryNames.Clear();
            ResetProgrammes();
            SourceChanged?.Invoke();
        }

        void ResetProgrammes()
        {
            programmes.Clear();
            programmesAt.Clear();
            epgPending.Clear();
            epgQueue.Clear();
        }

        /// <summary>
        /// Vérifie la source puis l'adopte. Lève une erreur lisible si elle ne fonctionne pas : la source en
        /// place reste alors inchangée. <paramref name="accepted"/> est appelé dès qu'elle est acceptée,
        /// juste avant que l'app passe à l'accueil (le téléphone affiche alors « C'est fait »).
        /// <paramref name="cancel"/> (« Annuler », Ⓑ) arrête la vérification : OperationCanceledException, rien ne
        /// change. Une fois la source acceptée, il est trop tard pour annuler.
        /// </summary>
        public async Task ConnectAsync(Source s, Action accepted = null, CancellationToken cancel = default)
        {
            var candidate = new Repository(s, CacheBase);
            AccountInfo info = null;
            if (s.Kind == SourceKind.Xtream)
            {
                info = await candidate.CheckAccountAsync(cancel);
            }
            else
            {
                var l = await candidate.LiveAsync(true, cancel);
                var vod = await candidate.VodCategoriesAsync(cancel: cancel);
                var series = await candidate.SeriesCategoriesAsync(cancel: cancel);
                if (l.Channels.Count == 0 && vod.Count == 0 && series.Count == 0) throw new FluxException(FluxError.EmptyPlaylist);
            }
            cancel.ThrowIfCancellationRequested();
            if (!TestMode) SourceStore.Save(s);
            accepted?.Invoke();
            var old = Repo;
            Source = s;
            Repo = candidate;
            Watch(candidate);
            Account = info;
            AccountProblem = null;
            Live = null;
            LiveError = null;
            channelIndex = null;
            adultCategoryNames.Clear();
            ResetProgrammes();
            SourceChanged?.Invoke();
            AccountChanged?.Invoke();
            // Ancienne source remplacée : son cache est vidé en arrière-plan (sauf s'il sert encore à la nouvelle)
            if (old != null && old.Source.CacheKey != s.CacheKey) _ = Task.Run(() => old.ClearCache());
            await LoadLiveAsync();
        }

        /// <summary>
        /// Langue changée : l'interface est refaite. Les anciens écrans ne reçoivent plus rien, et les listes
        /// sont relues (depuis le cache) pour que les noms fabriqués par l'app (démo, « Autres »…) suivent.
        /// </summary>
        public void Relocalize()
        {
            SourceChanged = null;
            LiveChanged = null;
            AccountChanged = null;
            ProgrammesLoaded = null;
            ToastRequested = null;
            PlayRequested = null;
            ListsUpdatedInBackground = null;
            Library.ClearSubscribers();
            var s = Source;
            if (s == null) return;
            var account = Account;
            var problem = AccountProblem != null;
            Use(s);
            Account = account;
            _ = LoadLiveAsync();
            // Message du problème de compte refait dans la nouvelle langue
            if (problem) _ = RefreshAccountAsync();
        }

        public void SignOut()
        {
            var old = Repo;
            if (old != null) _ = Task.Run(() => old.ClearCache());
            SourceStore.Delete();
            Use(null);
        }

        /// <summary>
        /// Vérifie l'abonnement. Expiré, suspendu ou identifiants refusés : le compte (statut, échéance) est
        /// gardé et <see cref="AccountProblem"/> explique pourquoi les chaînes ne se lisent plus. Renvoie null si
        /// le compte est actif (ou s'il n'y a rien à vérifier), sinon le message à afficher (« Vérifier le compte »).
        /// </summary>
        public async Task<string> RefreshAccountAsync()
        {
            var repo = Repo;
            if (repo == null || Source?.Kind != SourceKind.Xtream) return null;
            try
            {
                var info = await repo.CheckAccountAsync();
                if (!ReferenceEquals(repo, Repo)) return null;
                Account = info;
                AccountProblem = null;
                AccountChanged?.Invoke();
                return null;
            }
            catch (OperationCanceledException)
            {
                // Source remplacée ou supprimée pendant la vérification : rien à dire
                return null;
            }
            catch (Exception e)
            {
                var message = FluxException.MessageOf(e);
                Journal.Write("Vérification du compte : " + message);
                if (!ReferenceEquals(repo, Repo)) return null;
                if (e is FluxException f && (f.Kind == FluxError.AccountInactive || f.Kind == FluxError.AuthRefused))
                {
                    Account = f.Account ?? repo.Account ?? Account;
                    AccountProblem = message;
                    AccountChanged?.Invoke();
                    return message;
                }
                // Serveur injoignable : le dernier état connu du compte reste affiché
                return Tr.T("Compte non vérifié\u00A0: ", "Account not checked: ") + message;
            }
        }

        /// <summary>
        /// Recharge toutes les listes (chaînes, films, séries, guide). Rien n'est effacé d'abord : si le
        /// serveur ne répond pas, les listes en place restent.
        /// </summary>
        public async Task RefreshAllAsync()
        {
            var repo = Repo;
            if (repo == null) return;
            Toast(Tr.T("Actualisation des listes…", "Refreshing lists…"));
            repo.RequestRefresh();
            ResetProgrammes();
            // Tout est relu : une mise à jour en arrière-plan en attente n'a plus à être montrée
            liveOutdated = listsOutdated = false;
            SourceChanged?.Invoke();
            await LoadLiveAsync(true);
            if (!ReferenceEquals(repo, Repo)) return;
            Toast(LiveError == null ? Tr.T("Listes actualisées", "Lists refreshed")
                : Tr.T("Listes non actualisées\u00A0: ", "Lists not refreshed: ") + LiveError);
            _ = RefreshAccountAsync();
        }

        /// <summary>Réglage « contenus pour adultes » changé : les écrans refont leurs listes (rien n'est retéléchargé).</summary>
        public void NotifyFilterChanged() => SourceChanged?.Invoke();

        // ───────────────────────────── Mises à jour en arrière-plan, mémoire ─────────────────────────────

        /// <summary>Suit les mises à jour en arrière-plan du dépôt en place, et plus celles de l'ancien.</summary>
        void Watch(Repository repo)
        {
            if (ReferenceEquals(watchedRepo, repo)) return;
            if (watchedRepo != null && watchedHandler != null) watchedRepo.ListsUpdated -= watchedHandler;
            watchedRepo = repo;
            watchedHandler = null;
            liveOutdated = listsOutdated = false;
            if (repo == null) return;
            Action handler = () => OnRepoListsUpdated(repo);
            watchedHandler = handler;
            repo.ListsUpdated += handler;
        }

        /// <summary>Avis du dépôt, levé sur n'importe quel fil : traité sur celui de l'interface, s'il est toujours en place.</summary>
        void OnRepoListsUpdated(Repository repo)
        {
            try
            {
                var dispatcher = CoreApplication.MainView?.CoreWindow?.Dispatcher;
                if (dispatcher == null) return;
                _ = dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
                {
                    if (!ReferenceEquals(repo, Repo)) return;
                    liveOutdated = listsOutdated = true;
                    ListsUpdatedInBackground?.Invoke();
                });
            }
            catch (Exception) { }
        }

        /// <summary>Mise à jour en arrière-plan reçue mais pas encore montrée par les écrans.</summary>
        public bool UpdatePending => liveOutdated || listsOutdated;

        /// <summary>
        /// Montre les listes mises à jour en arrière-plan (déjà en mémoire : rien n'est retéléchargé). Le direct est
        /// relu, puis, sauf <paramref name="liveOnly"/>, les écrans refont leurs listes (films, séries, recherche).
        /// </summary>
        public async Task ShowUpdatedListsAsync(bool liveOnly)
        {
            var repo = Repo;
            if (repo == null) return;
            if (liveOutdated)
            {
                liveOutdated = false;
                // Direct pas encore là ou en cours de chargement : ce chargement rendra la nouvelle version
                if (Live != null && !LiveLoading)
                {
                    try
                    {
                        var l = await repo.LiveAsync();
                        if (!ReferenceEquals(repo, Repo)) return;
                        if (!ReferenceEquals(l, Live) && !LiveLoading)
                        {
                            Live = l;
                            LiveError = null;
                            channelIndex = null;
                            NoteAdult(l.Categories);
                            LiveChanged?.Invoke();
                        }
                    }
                    catch (OperationCanceledException) { return; }
                    catch (Exception e) { Journal.Write("Chaînes mises à jour : " + FluxException.MessageOf(e)); }
                }
            }
            if (liveOnly || !listsOutdated || !ReferenceEquals(repo, Repo)) return;
            listsOutdated = false;
            SourceChanged?.Invoke();
        }

        /// <summary>App en arrière-plan, hors lecture : les grosses listes du dépôt sont libérées (relues du disque à la demande).</summary>
        public void ReleaseMemory()
        {
            if (TestMode) return;
            Repo?.ReleaseMemory();
        }

        /// <summary>Retour au premier plan : les listes déjà chargées dont la copie est périmée sont mises à jour en arrière-plan.</summary>
        public void RefreshStale()
        {
            var repo = Repo;
            if (repo == null || TestMode) return;
            _ = repo.RefreshStaleAsync();
        }

        // ───────────────────────────── Direct ─────────────────────────────

        /// <summary>
        /// Charge le direct de la source en place. Un chargement déjà en cours pour elle est attendu (une demande forcée
        /// en relance un) ; celui d'une source remplacée entre-temps ne bloque plus celui de la nouvelle.
        /// </summary>
        public Task LoadLiveAsync(bool force = false)
        {
            var repo = Repo;
            if (repo == null) return Task.CompletedTask;
            if (LiveLoading && !force && liveTask != null) return liveTask;
            if (Live != null && !force) return Task.CompletedTask;
            if (!ReferenceEquals(liveRepo, repo))
            {
                liveRepo = repo;
                liveRuns = 0;
            }
            liveRuns++;
            LiveError = null;
            var task = FetchLiveAsync(repo, force);
            liveTask = task;
            LiveChanged?.Invoke();
            return task;
        }

        async Task FetchLiveAsync(Repository repo, bool force)
        {
            try
            {
                var l = await repo.LiveAsync(force);
                if (ReferenceEquals(repo, Repo))
                {
                    Live = l;
                    LiveError = null;
                    channelIndex = null;
                    NoteAdult(l.Categories);
                }
            }
            catch (OperationCanceledException)
            {
                // Source remplacée ou supprimée : ses téléchargements sont arrêtés, rien à signaler
            }
            catch (Exception e)
            {
                if (ReferenceEquals(repo, Repo)) LiveError = FluxException.MessageOf(e);
                Journal.Write("Chaînes : " + FluxException.MessageOf(e));
            }
            if (ReferenceEquals(liveRepo, repo) && liveRuns > 0) liveRuns--;
            LiveChanged?.Invoke();
        }

        /// <summary>Catégories visibles (contenus adultes masqués si demandé).</summary>
        public List<Category> Visible(IEnumerable<Category> categories)
        {
            var list = (categories ?? Enumerable.Empty<Category>()).ToList();
            NoteAdult(list);
            return Settings.HideAdult ? list.Where(c => !c.IsAdult).ToList() : list;
        }

        void NoteAdult(IEnumerable<Category> categories)
        {
            foreach (var c in categories)
                if (c.IsAdult && !string.IsNullOrEmpty(c.Name)) adultCategoryNames.Add(c.Name);
        }

        public List<LiveChannel> VisibleChannels(string categoryId = null)
        {
            var live = Live;
            if (live == null) return new List<LiveChannel>();
            var hide = Settings.HideAdult;
            var hidden = hide
                ? new HashSet<string>(live.Categories.Where(c => c.IsAdult).Select(c => c.Id))
                : new HashSet<string>();
            return live.Channels.Where(c => (categoryId == null || c.CategoryId == categoryId) && !hidden.Contains(c.CategoryId)
                                            && !(hide && c.IsAdult)).ToList();
        }

        // Contenus pour adultes masqués (réglage) : catégorie pour adultes, ou contenu marqué « adulte » par le fournisseur

        public bool IsHidden(LiveChannel c) =>
            c != null && Settings.HideAdult && (c.IsAdult || Live?.Category(c.CategoryId)?.IsAdult == true);

        public bool IsHidden(Movie m) => m != null && Settings.HideAdult && m.IsAdult;

        public bool IsHidden(Series s) => s != null && Settings.HideAdult && s.IsAdult;

        /// <summary>
        /// Favori ou reprise : une chaîne est jugée d'après le catalogue ; un film ou une série d'après le nom
        /// de sa catégorie, seul enregistré avec lui.
        /// </summary>
        public bool IsHidden(ContentRef r)
        {
            if (r == null || !Settings.HideAdult) return false;
            if (r.Kind == ContentKind.Live)
            {
                var ch = Channel(r.Id);
                if (ch != null) return IsHidden(ch);
            }
            // Épisodes : Group est le nom de la série, pas une catégorie
            if (r.Kind == ContentKind.Episode || string.IsNullOrEmpty(r.Group)) return false;
            return TextTools.IsAdult(r.Group) || adultCategoryNames.Contains(r.Group);
        }

        public string CategoryName(string id) => Live?.Category(id)?.Name;

        public LiveChannel Channel(string id)
        {
            var live = Live;
            if (live == null || id == null) return null;
            if (channelIndex == null)
            {
                channelIndex = new Dictionary<string, LiveChannel>();
                foreach (var c in live.Channels)
                    if (!channelIndex.ContainsKey(c.Id)) channelIndex[c.Id] = c;
            }
            return channelIndex.TryGetValue(id, out var ch) ? ch : null;
        }

        /// <summary>Chaînes favorites, dans l'ordre où elles ont été ajoutées.</summary>
        public List<LiveChannel> FavoriteChannels =>
            Library.Data.FavoritesOf(ContentKind.Live).Select(r => Channel(r.Id)).Where(c => c != null && !IsHidden(c)).ToList();

        public List<LiveChannel> RecentChannels =>
            Library.Data.RecentLive().Select(r => Channel(r.Id)).Where(c => c != null && !IsHidden(c)).ToList();

        /// <summary>Favoris (films, séries) visibles.</summary>
        public List<ContentRef> Favorites(ContentKind kind) => Library.Data.FavoritesOf(kind).Where(r => !IsHidden(r)).ToList();

        /// <summary>« Continuer à regarder » : reprises et épisodes suivants visibles.</summary>
        public List<ContentRef> ContinueWatching() => Library.Data.ContinueWatching().Where(r => !IsHidden(r)).ToList();

        // ───────────────────────────── Guide TV ─────────────────────────────

        /// <summary>Programmes d'une chaîne : demandés à l'affichage, trois à la fois, les plus récents d'abord.</summary>
        public void RequestProgrammes(LiveChannel ch)
        {
            if (ch == null || Repo == null || IsFresh(ch.Id) || epgPending.Contains(ch.Id)) return;
            epgPending.Add(ch.Id);
            epgQueue.Add(ch);
            if (epgQueue.Count > 40)
            {
                epgPending.Remove(epgQueue[0].Id);
                epgQueue.RemoveAt(0);
            }
            Pump();
        }

        bool IsFresh(string id)
        {
            if (!programmes.TryGetValue(id, out var list) || !programmesAt.TryGetValue(id, out var at)) return false;
            var now = DateTimeOffset.UtcNow;
            if (now - at > TimeSpan.FromMinutes(20)) return false;
            return list.Count == 0 || list[list.Count - 1].Stop > now;
        }

        void Pump()
        {
            while (epgRunning < 3 && epgQueue.Count > 0)
            {
                var ch = epgQueue[epgQueue.Count - 1];
                epgQueue.RemoveAt(epgQueue.Count - 1);
                epgRunning++;
                _ = FetchProgrammesAsync(ch);
            }
        }

        async Task FetchProgrammesAsync(LiveChannel ch)
        {
            var repo = Repo;
            try
            {
                var list = await repo.ProgrammesAsync(ch);
                if (ReferenceEquals(repo, Repo))
                {
                    programmes[ch.Id] = list;
                    programmesAt[ch.Id] = DateTimeOffset.UtcNow;
                    ProgrammesLoaded?.Invoke(ch.Id);
                }
            }
            catch (Exception) { }
            finally
            {
                epgRunning--;
                epgPending.Remove(ch.Id);
                Pump();
            }
        }

        public List<Programme> ProgrammesOf(string channelId) =>
            channelId != null && programmes.TryGetValue(channelId, out var l) ? l : null;

        public (Programme Now, Programme Next) NowNext(LiveChannel ch) =>
            ch == null ? (null, null) : Programme.NowNext(ProgrammesOf(ch.Id), DateTimeOffset.UtcNow);

        // ───────────────────────────── Lecture ─────────────────────────────

        /// <summary>Format du direct : HLS de préférence (le plus sûr pour le lecteur de la Xbox).</summary>
        public string LiveExtension => Settings.LiveFormat == "auto" ? (Account?.LiveExtension ?? "m3u8") : Settings.LiveFormat;

        string UrlOf(ContentRef r) => Source == null ? null : PlaybackResolver.Url(r, Source, LiveExtension);

        public PlayItem ItemFor(LiveChannel ch)
        {
            var r = ch.Ref(CategoryName(ch.CategoryId));
            var url = UrlOf(r);
            if (url == null) return null;
            var now = NowNext(ch).Now;
            return new PlayItem
            {
                Ref = r, Url = url, Title = ch.Name, Subtitle = now?.Title ?? r.Group, Artwork = ch.Logo, IsLive = true,
                UserAgent = ch.UserAgent,
            };
        }

        public void Play(LiveChannel ch, List<LiveChannel> list)
        {
            var item = ItemFor(ch);
            if (item == null) { Toast(Tr.T("Adresse de lecture introuvable", "Playback address not found")); return; }
            // Historique : le lecteur y ajoute la chaîne après quelques secondes de lecture (pas à chaque zap)
            list = list != null && list.Count > 0 ? list : new List<LiveChannel> { ch };
            PlayRequested?.Invoke(new PlayerRequest
            {
                Item = item, Channels = list, ChannelIndex = list.FindIndex(c => c.Id == ch.Id),
            });
        }

        public void Play(Movie m, string group, bool fromStart = false)
        {
            var r = m.Ref(group);
            var url = UrlOf(r);
            if (url == null) { Toast(Tr.T("Adresse de lecture introuvable", "Playback address not found")); return; }
            var start = fromStart ? null : Library.Resume(r.Id)?.Position;
            Library.AddHistory(r, notify: false);
            PlayRequested?.Invoke(new PlayerRequest
            {
                Item = new PlayItem
                {
                    Ref = r, Url = url, Title = m.Name, Subtitle = m.Year?.ToString() ?? group, Artwork = m.Poster, StartAt = start,
                },
            });
        }

        public void Play(Episode e, Series s, List<Episode> episodes, string cover, bool fromStart = false)
        {
            var r = e.Ref(s.SeriesId, s.Name, cover ?? s.Cover);
            var url = UrlOf(r);
            if (url == null) { Toast(Tr.T("Adresse de lecture introuvable", "Playback address not found")); return; }
            var start = fromStart ? null : Library.Resume(r.Id)?.Position;
            Library.AddHistory(r, notify: false);
            PlayRequested?.Invoke(new PlayerRequest
            {
                Item = new PlayItem
                {
                    Ref = r, Url = url, Title = s.Name, Subtitle = e.Label + " · " + e.Title, Artwork = e.Image ?? cover ?? s.Cover,
                    StartAt = start,
                },
                Episodes = episodes ?? new List<Episode>(),
                Series = s,
                Cover = cover ?? s.Cover,
            });
        }

        /// <summary>
        /// Reprise depuis l'accueil (historique, favoris, épisode suivant). Le lecteur s'ouvre tout de suite ;
        /// un deuxième appui sur la même carte juste après est ignoré.
        /// </summary>
        public async void Play(ContentRef r)
        {
            var now = DateTime.UtcNow;
            if (r.Id == lastPlayId && now - lastPlayAt < TimeSpan.FromSeconds(2)) return;
            lastPlayId = r.Id;
            lastPlayAt = now;
            if (r.Kind == ContentKind.Live)
            {
                var ch = Channel(r.Id);
                if (ch == null) { Toast(Tr.T("Cette chaîne n'est plus disponible", "This channel is no longer available")); return; }
                Play(ch, VisibleChannels(ch.CategoryId));
                return;
            }
            var url = UrlOf(r);
            if (url == null) { Toast(Tr.T("Ce contenu n'est plus disponible", "This content is no longer available")); return; }
            var request = new PlayerRequest
            {
                Item = new PlayItem
                {
                    Ref = r, Url = url, IsLive = false, UserAgent = r.UserAgent, Artwork = r.Image,
                    Title = r.Kind == ContentKind.Episode ? (r.SeriesName ?? r.Name) : r.Name,
                    Subtitle = r.Kind == ContentKind.Episode ? r.Name : r.Group,
                    StartAt = Library.Resume(r.Id)?.Position,
                },
            };
            Library.AddHistory(r, notify: false);
            PlayRequested?.Invoke(request);
            if (r.Kind != ContentKind.Episode) return;
            // Épisodes de la série, pour enchaîner sur le suivant : complétés dans la même demande pendant la
            // lecture (le lecteur les relit à chaque fois)
            var repo = Repo;
            var found = await SeriesOfAsync(r);
            if (found.Series == null || !ReferenceEquals(repo, Repo)) return;
            request.Series = found.Series;
            request.Episodes = found.Episodes ?? new List<Episode>();
            request.Cover = r.Image;
        }

        async Task<(Series Series, List<Episode> Episodes)> SeriesOfAsync(ContentRef r)
        {
            var repo = Repo;
            if (r.SeriesId == null || repo == null) return (null, null);
            try
            {
                Series s;
                if (Source.Kind == SourceKind.Xtream)
                    s = new Series(r.SeriesId, r.SeriesName ?? r.Group, r.Image, null, null, null, null, null);
                else
                    s = (await repo.AllSeriesAsync()).FirstOrDefault(x => x.SeriesId == r.SeriesId);
                if (s == null) return (null, null);
                var d = await repo.SeriesDetailsAsync(s);
                return (s, d.AllEpisodes);
            }
            catch (Exception)
            {
                return (null, null);
            }
        }

        // ───────────────────────────── Messages ─────────────────────────────

        public void Toast(string text) => ToastRequested?.Invoke(text);

        public void ToggleFavorite(ContentRef r)
        {
            var added = Library.ToggleFavorite(r);
            Toast(added ? Tr.T("Ajouté aux favoris", "Added to favorites") : Tr.T("Retiré des favoris", "Removed from favorites"));
        }
    }
}
