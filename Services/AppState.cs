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

    /// <summary>Catégorie masquée par le contrôle parental (liste des réglages).</summary>
    public sealed class HiddenCategory
    {
        /// <summary>Identifiant enregistré (<see cref="HiddenCategories.Key"/>).</summary>
        public string Key { get; set; }
        public ContentKind Kind { get; set; }
        public string Name { get; set; }

        /// <summary>Là où elle était : « TV en direct », « Films » ou « Séries ».</summary>
        public string Place =>
            Kind == ContentKind.Live ? Tr.T("TV en direct", "Live TV")
            : Kind == ContentKind.Movie ? Tr.T("Films", "Movies")
            : Kind == ContentKind.Series ? Tr.T("Séries", "Series") : "";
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
        /// <summary>Code parental (empreinte et attente après trop d'erreurs).</summary>
        public ParentalStore Parental { get; }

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
        /// <summary>À l'arrivée d'une source : ce que deviennent favoris, reprises et catégories masquées (null : rien à dire).</summary>
        public string SourceNotice { get; private set; }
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
        /// <summary>Programmes d'une chaîne : à redemander à partir de ce moment (<see cref="Repository.ProgrammesUntil"/>).</summary>
        readonly Dictionary<string, DateTimeOffset> programmesUntil = new Dictionary<string, DateTimeOffset>();
        readonly HashSet<string> epgPending = new HashSet<string>();
        readonly List<LiveChannel> epgQueue = new List<LiveChannel>();
        int epgRunning;
        Dictionary<string, LiveChannel> channelIndex;
        /// <summary>
        /// Catégories pour adultes déjà vues : leurs identifiants (<see cref="HiddenCategories.Key"/>), et leurs noms, seuls
        /// enregistrés avec les favoris et reprises d'avant la 1.6.1.
        /// </summary>
        readonly HashSet<string> adultCategoryKeys = new HashSet<string>(StringComparer.Ordinal);
        readonly HashSet<string> adultCategoryNames = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>
        /// Dernière vraie source utilisée (la démonstration ne compte pas), même supprimée depuis : le même abonnement remis à
        /// une autre adresse retrouve ses favoris et ses reprises. Jamais enregistrée ici.
        /// </summary>
        Source lastSource;
        /// <summary>Vérification des contenus enregistrés avant la 1.6.1 en cours (<see cref="MarkSavedAsync"/>).</summary>
        bool marking;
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
        /// <summary>Catégories masquées de la source en place (contrôle parental), lues à la première demande.</summary>
        HiddenSet hidden;
        /// <summary>
        /// Catégories de films et de séries déjà vues (objets et identifiants) : une liste reçue sans son genre
        /// (accueil, recherche) est reconnue, pour n'en masquer que les bonnes catégories.
        /// </summary>
        HashSet<Category> vodCategories, seriesCategories;
        HashSet<string> vodIds, seriesIds;
        /// <summary>Direct montré, et ce qui l'a donné (voir <see cref="Shown"/>).</summary>
        ShownLive shown;
        (LiveCatalog Live, bool HideAdult, HiddenSet Hidden, CatalogChoices Choices) shownFor;

        static string CacheBase => ApplicationData.Current.LocalCacheFolder.Path;

        AppState()
        {
            Parental = new ParentalStore(Settings);
        }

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
            SourceNotice = null;
            if (s != null) TakeData(s);
            Repo = s == null ? null : new Repository(s, CacheBase);
            Watch(Repo);
            Account = null;
            AccountProblem = null;
            Live = null;
            LiveError = null;
            channelIndex = null;
            ForgetCategories();
            ResetProgrammes();
            SourceChanged?.Invoke();
        }

        /// <summary>
        /// Favoris, reprises, historique et « vus » de la source qui arrive : ceux de la précédente sont gardés à part et
        /// reviendront avec elle. Même abonnement à une nouvelle adresse : tout suit, catégories masquées comprises. Même
        /// fournisseur seulement (autre mot de passe, nouveau lien) : ce que le parent avait masqué le reste.
        /// </summary>
        void TakeData(Source s)
        {
            var before = lastSource;
            if (s.Kind != SourceKind.Demo) lastSource = s;
            var followed = false;
            var hiddenKept = false;
            if (before != null && !ReferenceEquals(before, s) && before.SameProvider(s))
            {
                followed = before.SameSubscription(s);
                if (followed) Library.Relabel(before, s);
                // Même empreinte (« http » devenu « https », autre port) : les catégories masquées sont déjà les bonnes
                if (before.Fingerprint != s.Fingerprint) hiddenKept = CarryHidden(before, s, followed);
                else followed = false;
            }
            // Au premier lancement de la 1.6.1, les données d'avant sont rattachées à cette source : rien à dire
            var leaves = before != null && Library.HasData && Library.Data.SourceId != Source.DemoFingerprint;
            leaves &= Library.UseSource(s.Fingerprint);
            SourceNotice = followed
                ? (hiddenKept
                    ? Tr.T("Nouvelle adresse en place\u00A0: tes favoris, tes reprises et tes catégories masquées sont gardés.",
                           "New address in use: your favorites, your progress and your hidden categories are kept.")
                    : Tr.T("Nouvelle adresse en place\u00A0: tes favoris et tes reprises sont gardés.",
                           "New address in use: your favorites and your progress are kept."))
                : hiddenKept ? Tr.T("Nouvelle source en place. Les catégories masquées le restent.", "New source in use. Hidden categories stay hidden.")
                : leaves ? Tr.T("Nouvelle source en place. Les favoris et les reprises de l’ancienne reviendront avec elle.",
                                 "New source in use. Favorites and progress from the old one will come back with it.")
                : null;
        }

        void ResetProgrammes()
        {
            programmes.Clear();
            programmesUntil.Clear();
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
            TakeData(s);
            Repo = candidate;
            Watch(candidate);
            Account = info;
            AccountProblem = null;
            Live = null;
            LiveError = null;
            channelIndex = null;
            ForgetCategories();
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
            Toast(RefreshResult(repo.LiveRefreshError));
            _ = RefreshAccountAsync();
        }

        /// <summary>
        /// Fin d'une actualisation : réussie, ratée, ou anciennes listes gardées faute de réponse utile
        /// (<paramref name="kept"/>) ; « Listes actualisées » n'est dit que si c'est vrai.
        /// </summary>
        string RefreshResult(FluxException kept)
        {
            if (LiveError != null) return Tr.T("Listes non actualisées\u00A0: ", "Lists not refreshed: ") + LiveError;
            if (kept == null) return Tr.T("Listes actualisées", "Lists refreshed");
            if (kept.Unreachable) return Tr.T("Serveur injoignable\u00A0: anciennes listes gardées", "Server unreachable: old lists kept");
            return Tr.T("Anciennes listes gardées\u00A0: ", "Old lists kept: ") + FluxException.MessageOf(kept);
        }

        /// <summary>
        /// Contenus pour adultes, « Mes pays et catégories » ou catégories masquées changés : les écrans refont leurs listes
        /// (rien n'est retéléchargé).
        /// </summary>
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
                            NoteAdult(l.Categories, ContentKind.Live);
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
                    NoteAdult(l.Categories, ContentKind.Live);
                    FollowHidden(l.Categories, ContentKind.Live);
                    // Films et séries des catégories masquées relevés une fois le direct là (sans le retarder)
                    _ = IndexHiddenAsync();
                    _ = MarkSavedAsync();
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

        /// <summary>« Mes pays et catégories » de la source en place.</summary>
        public CatalogChoices Choices => Library.Data.Choices;

        /// <summary>
        /// Direct montré, commun à toutes les listes (voir <see cref="ShownLive"/>) ; refait seulement si les chaînes, un filtre
        /// ou un choix ont changé. Null tant que les chaînes ne sont pas là.
        /// </summary>
        ShownLive Shown
        {
            get
            {
                var live = Live;
                if (live == null) return shown = null;
                var set = Hidden;
                var now = (Live: live, Settings.HideAdult, Hidden: set, Choices);
                if (shown == null || !ReferenceEquals(shownFor.Live, live) || shownFor.HideAdult != now.HideAdult
                    || !ReferenceEquals(shownFor.Hidden, set) || !ReferenceEquals(shownFor.Choices, now.Choices))
                {
                    NoteAdult(live.Categories, ContentKind.Live);
                    shown = new ShownLive(live, now.HideAdult, id => IsCategoryHidden(set, ContentKind.Live, id), now.Choices);
                    shownFor = now;
                }
                return shown;
            }
        }

        /// <summary>
        /// Pays trouvés dans tout ce qui n'est pas masqué, du plus fourni au moins fourni (« Mes pays et catégories »). Une liste
        /// qui ne se charge pas n'empêche pas de choisir parmi les autres.
        /// </summary>
        public async Task<List<Countries.Count>> CountriesAsync()
        {
            var repo = Repo;
            if (Live == null) await LoadLiveAsync();
            var movies = await CategoriesOrNone(() => repo.VodCategoriesAsync());
            var series = await CategoriesOrNone(() => repo.SeriesCategoriesAsync());
            var live = Live ?? new LiveCatalog();
            var set = Hidden;
            var hide = Settings.HideAdult;
            IEnumerable<Category> NotHidden(List<Category> list, ContentKind kind) =>
                list.Where(c => !(hide && c.IsAdult) && !IsCategoryHidden(set, kind, c.Id));
            return await Task.Run(() => Countries.Detect(
                new ShownLive(live, hide, id => IsCategoryHidden(set, ContentKind.Live, id), CatalogChoices.Default),
                NotHidden(movies, ContentKind.Movie), NotHidden(series, ContentKind.Series)));
        }

        static async Task<List<Category>> CategoriesOrNone(Func<Task<List<Category>>> load)
        {
            try { return await load(); }
            catch (Exception e)
            {
                Journal.Write("Pays : catégories non chargées, " + FluxException.MessageOf(e));
                return new List<Category>();
            }
        }

        /// <summary>
        /// Catégories montrées d'un genre, dans l'ordre choisi ; celles du direct ont au moins une chaîne. Une panne remonte
        /// (<see cref="FluxException"/>).
        /// </summary>
        public async Task<List<Category>> ShownCategoriesAsync(ContentKind kind)
        {
            var repo = Repo;
            if (kind == ContentKind.Movie) return Visible(await repo.VodCategoriesAsync(), kind);
            if (kind == ContentKind.Series) return Visible(await repo.SeriesCategoriesAsync(), kind);
            if (Live == null) await LoadLiveAsync();
            return Shown is ShownLive live ? live.Categories.Where(c => live.Of(c.Id).Count > 0).ToList() : new List<Category>();
        }

        /// <summary>Direct sans aucune chaîne à montrer : pourquoi.</summary>
        public string NoChannelsText() =>
            NothingForCountries() ?? Tr.T("Ta source ne propose pas de chaînes en direct, ou elles sont masquées dans les réglages.",
                                          "Your source has no live channels, or they’re hidden in Settings.");

        /// <summary>Liste vide à cause des pays gardés : ce qu'il en est, et où en changer ; null si tous les pays sont gardés.</summary>
        public string NothingForCountries()
        {
            if (Choices.Countries.Count == 0) return null;
            var kept = Countries.Summary(Choices.Countries);
            return Tr.T("Rien pour les pays que tu as gardés\u00A0: " + kept + ". Tu peux en changer dans les réglages, «\u00A0Mes pays et catégories\u00A0».",
                        "Nothing for the countries you kept: " + kept + ". You can change them in Settings, “My countries and categories”.",
                        "Nada para os países que você manteve: " + kept + ". Você pode mudar isso nas Configurações, em “Meus países e categorias”.");
        }

        /// <summary>
        /// Catégories visibles : sans celles pour adultes (si demandé) ni celles masquées par le contrôle parental, dans les pays
        /// gardés et dans l'ordre choisi. Leur genre est reconnu d'après les listes déjà vues (direct, films, séries) ; des
        /// catégories de films ou de séries inconnues perdent celles masquées dans l'un ou l'autre de ces genres.
        /// </summary>
        public List<Category> Visible(IEnumerable<Category> categories) => VisibleOf(categories, null);

        /// <summary>Catégories visibles d'un genre connu : <see cref="ContentKind.Live"/>, Movie ou Series.</summary>
        public List<Category> Visible(IEnumerable<Category> categories, ContentKind kind) => VisibleOf(categories, kind);

        List<Category> VisibleOf(IEnumerable<Category> categories, ContentKind? kind)
        {
            if (kind == ContentKind.Live && ReferenceEquals(categories, Live?.Categories)) return Shown?.Categories ?? new List<Category>();
            var list = (categories ?? Enumerable.Empty<Category>()).Where(c => c != null).ToList();
            NoteAdult(list, kind ?? KindOf(list));
            if (kind is ContentKind given) NoteKind(list, given);
            var hideAdult = Settings.HideAdult;
            var set = Hidden;
            var choices = Choices;
            if (!hideAdult && set.Keys.Count == 0 && choices.IsEmpty) return list;
            var known = kind ?? KindOf(list);
            // Films et séries : le pays est celui de leur catégorie
            list = list.Where(c => !(hideAdult && c.IsAdult) && !IsCategoryHidden(set, known, c.Id) && choices.Keeps(Countries.Of(c))).ToList();
            return known is ContentKind of ? choices.Sorted(list, of) : list;
        }

        /// <summary>Catégorie (identifiant) montrée ou non, pour trier une liste qui les mélange : « Tous les films », recherche.</summary>
        public Func<string, bool> ShownIn(List<Category> all, ContentKind kind)
        {
            var visible = new HashSet<string>(Visible(all, kind).Select(c => c.Id ?? ""), StringComparer.Ordinal);
            var known = new HashSet<string>(all.Select(c => c.Id ?? ""), StringComparer.Ordinal);
            // Catégorie absente de la liste : son pays n'est pas connu
            var others = Choices.Keeps(Countries.None);
            return id => visible.Contains(id ?? "") || (others && !known.Contains(id ?? ""));
        }

        void NoteAdult(IEnumerable<Category> categories, ContentKind? kind)
        {
            foreach (var c in categories.Where(c => c.IsAdult))
            {
                if (kind is ContentKind k) adultCategoryKeys.Add(HiddenCategories.Key(k, c.Id));
                if (!string.IsNullOrEmpty(c.Name)) adultCategoryNames.Add(c.Name);
            }
        }

        /// <summary>Chaînes montrées, toutes ou d'une catégorie (liste partagée par les écrans : à ne pas modifier).</summary>
        public List<LiveChannel> VisibleChannels(string categoryId = null) =>
            !(Shown is ShownLive live) ? new List<LiveChannel>() : categoryId == null ? live.Channels : live.Of(categoryId);

        /// <summary>
        /// Chaînes entre lesquelles zapper depuis celle-ci : sa catégorie. Chaîne d'un pays qui n'est pas gardé (favori, chaîne
        /// récente, rappel) : sa catégorie entière, sans ce qui est masqué.
        /// </summary>
        public List<LiveChannel> ZapList(LiveChannel ch)
        {
            var list = VisibleChannels(ch.CategoryId);
            if (Live == null || list.Any(c => c.Id == ch.Id)) return list;
            return Live.Channels.Where(c => c.CategoryId == ch.CategoryId && !IsHidden(c)).ToList();
        }

        // Contenus masqués : pour adultes (réglage ; catégorie pour adultes, ou contenu marqué « adulte » par le
        // fournisseur), ou rangés dans une catégorie masquée par le contrôle parental

        public bool IsHidden(LiveChannel c)
        {
            if (c == null) return false;
            var live = Live;
            var category = live?.Category(c.CategoryId);
            if (Settings.HideAdult && (c.IsAdult || category?.IsAdult == true)) return true;
            var set = Hidden;
            if (set.Keys.Count == 0) return false;
            // Chaîne d'une catégorie inconnue : rangée dans « Autres » (identifiant vide)
            return set.Keys.Contains(HiddenCategories.Key(ContentKind.Live, category == null && live != null ? "" : c.CategoryId));
        }

        public bool IsHidden(Movie m) =>
            m != null && ((Settings.HideAdult && m.IsAdult) || IsCategoryHidden(Hidden, ContentKind.Movie, m.CategoryId));

        public bool IsHidden(Series s) =>
            s != null && ((Settings.HideAdult && s.IsAdult) || IsCategoryHidden(Hidden, ContentKind.Series, s.CategoryId));

        /// <summary>
        /// Favori ou reprise : une chaîne est jugée d'après le catalogue ; un film, une série ou un épisode d'après ce qui est
        /// enregistré avec lui (marque « adulte », catégorie) et ce que contiennent les catégories masquées.
        /// </summary>
        public bool IsHidden(ContentRef r)
        {
            if (r == null) return false;
            if (r.Kind == ContentKind.Live)
            {
                var ch = Channel(r.Id);
                if (ch != null) return IsHidden(ch);
            }
            return (Settings.HideAdult && IsAdult(r)) || InHiddenCategory(r);
        }

        /// <summary>Contenu pour adultes : marqué par le fournisseur, ou rangé dans une catégorie pour adultes.</summary>
        bool IsAdult(ContentRef r)
        {
            if (r.Adult) return true;
            if (r.Kind == ContentKind.Live && Channel(r.Id) is LiveChannel ch) return ch.IsAdult || Live.Category(ch.CategoryId)?.IsAdult == true;
            // Playlist : l'identifiant d'une catégorie est son nom
            if (r.CategoryId != null && (adultCategoryKeys.Contains(HiddenCategories.Key(r.Kind, r.CategoryId)) || TextTools.IsAdult(r.CategoryId)))
                return true;
            // Épisodes : Group est le nom de la série, pas une catégorie
            if (r.Kind == ContentKind.Episode || string.IsNullOrEmpty(r.Group)) return false;
            return TextTools.IsAdult(r.Group) || (r.CategoryId == null && adultCategoryNames.Contains(r.Group));
        }

        /// <summary>
        /// Contenu tel qu'il est enregistré (favori, reprise, historique) : la marque « adulte » de sa catégorie est notée avec
        /// lui, pour qu'il reste masqué même quand les listes ne sont pas là.
        /// </summary>
        ContentRef Marked(ContentRef r)
        {
            if (r != null && IsAdult(r)) r.Adult = true;
            return r;
        }

        /// <summary>Épisode à lire ou à enregistrer, avec la catégorie et la marque « adulte » de sa série.</summary>
        public ContentRef RefOf(Episode e, Series s, string cover) => Marked(e.Ref(s.SeriesId, s.Name, cover ?? s.Cover, s.IsAdult, s.CategoryId));

        /// <summary>
        /// Une seule fois après la mise à jour : les films, séries et épisodes enregistrés avant la 1.6.1 reçoivent la catégorie
        /// et la marque « adulte » que portent les nouveaux. Ils sont cherchés dans la catégorie du même nom ; un épisode, dont
        /// seule la série est connue, dans les catégories pour adultes. Serveur injoignable : nouvel essai au prochain lancement.
        /// </summary>
        async Task MarkSavedAsync()
        {
            var repo = Repo;
            if (repo == null || Library.Data.AdultMarked || marking) return;
            var saved = Library.Data.ToMark();
            marking = true;
            try
            {
                var movies = saved.Where(r => r.Kind == ContentKind.Movie).ToList();
                if (movies.Count > 0)
                    foreach (var c in await repo.VodCategoriesAsync())
                    {
                        var here = movies.Where(r => r.Group == c.Name).ToLookup(r => r.Id);
                        if (here.Count == 0) continue;
                        foreach (var m in await repo.MoviesAsync(c.Id))
                            foreach (var r in here[m.Id])
                            {
                                r.CategoryId = c.Id;
                                r.Adult = m.IsAdult || c.IsAdult;
                            }
                    }
                var series = saved.Where(r => r.Kind != ContentKind.Movie).ToList();
                if (series.Count > 0)
                    foreach (var c in await repo.SeriesCategoriesAsync())
                    {
                        if (!c.IsAdult && !series.Any(r => r.Kind == ContentKind.Series && r.Group == c.Name)) continue;
                        var here = (await repo.SeriesAsync(c.Id)).Where(s => s.SeriesId != null).ToLookup(s => s.SeriesId);
                        foreach (var r in series)
                            foreach (var s in here[r.SeriesId ?? ""].Take(1))
                            {
                                r.CategoryId = c.Id;
                                r.Adult = s.IsAdult || c.IsAdult;
                            }
                    }
                if (ReferenceEquals(repo, Repo)) Library.AdultMarksDone();
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                Journal.Write("Marques « adulte » à vérifier plus tard : " + FluxException.MessageOf(e));
            }
            finally { marking = false; }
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

        /// <summary>Chaînes favorites, dans l'ordre choisi (celui de leur ajout, puis des déplacements).</summary>
        public List<LiveChannel> FavoriteChannels =>
            Library.Data.FavoritesOf(ContentKind.Live).Select(r => Channel(r.Id)).Where(c => c != null && !IsHidden(c)).ToList();

        /// <summary>
        /// Déplace une chaîne favorite de <paramref name="delta"/> places parmi celles qui sont affichées (une chaîne
        /// masquée ou disparue garde sa place et n'absorbe pas l'appui) ; false en bout de liste.
        /// <paramref name="notify"/> à false : les écrans ne sont prévenus qu'à la fin du déplacement.
        /// </summary>
        public bool MoveFavoriteChannel(LiveChannel ch, int delta, bool notify = true) =>
            ch != null && Library.MoveFavorite(ch.Id, delta, r => Channel(r.Id) is LiveChannel c && !IsHidden(c), notify);

        public List<LiveChannel> RecentChannels =>
            Library.Data.RecentLive().Select(r => Channel(r.Id)).Where(c => c != null && !IsHidden(c)).ToList();

        /// <summary>Favoris (films, séries) visibles.</summary>
        public List<ContentRef> Favorites(ContentKind kind) => Library.Data.FavoritesOf(kind).Where(r => !IsHidden(r)).ToList();

        /// <summary>« Continuer à regarder » : reprises et épisodes suivants visibles.</summary>
        public List<ContentRef> ContinueWatching() => Library.Data.ContinueWatching().Where(r => !IsHidden(r)).ToList();

        // ───────────────────────────── Contrôle parental : catégories masquées ─────────────────────────────
        // Par source (son empreinte) : la catégorie du même nom d'un autre fournisseur n'est pas concernée.

        /// <summary>Entre l'identifiant d'une catégorie masquée et son nom, dans le texte enregistré.</summary>
        const char NameSeparator = '\u001F';

        /// <summary>Catégories masquées d'une source, leurs noms, et les films et séries relevés dans chacune.</summary>
        sealed class HiddenSet
        {
            public readonly Source Source;
            public readonly HashSet<string> Keys;
            public readonly Dictionary<string, string> Names = new Dictionary<string, string>(StringComparer.Ordinal);
            /// <summary>Contenu d'une catégorie masquée de films ou de séries (clé), une fois relevé.</summary>
            public readonly Dictionary<string, HiddenContent> Content = new Dictionary<string, HiddenContent>(StringComparer.Ordinal);
            public bool Indexing;
            /// <summary>Reprises d'une autre adresse du fournisseur : genres pas encore comparés à ses nouvelles listes (<see cref="FollowHidden"/>).</summary>
            public readonly HashSet<ContentKind> ToFollow = new HashSet<ContentKind>();

            public HiddenSet(Source source)
            {
                Source = source;
                Keys = new HashSet<string>(StringComparer.Ordinal);
            }

            /// <summary>Ajoute des catégories enregistrées : leurs identifiants, puis leurs noms.</summary>
            public void Add((string Ids, string Names) saved)
            {
                Keys.UnionWith(HiddenCategories.Parse(saved.Ids));
                foreach (var line in HiddenCategories.Parse(saved.Names))
                {
                    var at = line.IndexOf(NameSeparator);
                    if (at > 0 && Keys.Contains(line.Substring(0, at))) Names[line.Substring(0, at)] = line.Substring(at + 1);
                }
            }
        }

        sealed class HiddenContent
        {
            /// <summary>Identifiants des films (« vod:… ») ou des séries (« ser:… », « m3us:… »).</summary>
            public readonly HashSet<string> Ids = new HashSet<string>(StringComparer.Ordinal);
            /// <summary>Séries : leur identifiant de série, celui que portent leurs épisodes.</summary>
            public readonly HashSet<string> SeriesIds = new HashSet<string>(StringComparer.Ordinal);
        }

        /// <summary>Débuts des identifiants enregistrés, par genre (« live: », « vod: », « series: »).</summary>
        static class KeyPrefix
        {
            public static readonly string Live = HiddenCategories.Key(ContentKind.Live, "");
            public static readonly string Movie = HiddenCategories.Key(ContentKind.Movie, "");
            public static readonly string Series = HiddenCategories.Key(ContentKind.Series, "");
        }

        static ContentKind? KindOfKey(string key) =>
            key == null ? (ContentKind?)null
            : key.StartsWith(KeyPrefix.Live, StringComparison.Ordinal) ? ContentKind.Live
            : key.StartsWith(KeyPrefix.Movie, StringComparison.Ordinal) ? ContentKind.Movie
            : key.StartsWith(KeyPrefix.Series, StringComparison.Ordinal) ? ContentKind.Series
            : (ContentKind?)null;

        static string IdOfKey(string key)
        {
            foreach (var prefix in new[] { KeyPrefix.Live, KeyPrefix.Movie, KeyPrefix.Series })
                if (key.StartsWith(prefix, StringComparison.Ordinal)) return key.Substring(prefix.Length);
            return key;
        }

        static string CleanName(string name) =>
            (name ?? "").Replace('\r', ' ').Replace('\n', ' ').Replace(NameSeparator, ' ').Trim();

        /// <summary>Catégories masquées de la source en place (relues à la première demande pour chaque source).</summary>
        HiddenSet Hidden
        {
            get
            {
                var s = Source;
                if (hidden == null || !ReferenceEquals(hidden.Source, s)) hidden = LoadHidden(s);
                return hidden;
            }
        }

        HiddenSet LoadHidden(Source s)
        {
            var set = new HiddenSet(s);
            if (s == null) return set;
            set.Add(Settings.HiddenCategoriesOf(s.Fingerprint));
            // Avant la 1.6.1, elles étaient rangées sous la clé du cache, qui change avec l'adresse : reprises, puis effacées
            if (s.CacheKey == s.Fingerprint) return set;
            var old = Settings.HiddenCategoriesOf(s.CacheKey);
            if (string.IsNullOrEmpty(old.Ids)) return set;
            set.Add(old);
            if (!TestMode && SaveHidden(set)) Settings.SetHiddenCategories(s.CacheKey, null, null);
            return set;
        }

        /// <summary>
        /// Catégories masquées reprises à une autre adresse du même fournisseur (<paramref name="move"/> : même abonnement,
        /// l'ancienne adresse ne sert plus). False s'il n'y en avait pas.
        /// </summary>
        bool CarryHidden(Source from, Source to, bool move)
        {
            var old = LoadHidden(from);
            if (old.Keys.Count == 0) return false;
            var set = LoadHidden(to);
            set.Keys.UnionWith(old.Keys);
            foreach (var n in old.Names) set.Names[n.Key] = n.Value;
            set.ToFollow.UnionWith(new[] { ContentKind.Live, ContentKind.Movie, ContentKind.Series });
            hidden = set;
            if (SaveHidden(set) && move && !TestMode) Settings.SetHiddenCategories(from.Fingerprint, null, null);
            return true;
        }

        /// <summary>
        /// Listes reçues d'une nouvelle adresse du fournisseur : les catégories masquées reprises de l'ancienne sont retrouvées
        /// par leur nom si elles y ont un autre identifiant (<see cref="HiddenCategories.Follow"/>).
        /// </summary>
        void FollowHidden(List<Category> categories, ContentKind kind)
        {
            var set = Hidden;
            if (categories.Count == 0 || !set.ToFollow.Remove(kind)) return;
            var next = HiddenCategories.Follow(set.Keys.ToDictionary(k => k, k => set.Names.TryGetValue(k, out var n) ? n : ""), kind, categories);
            if (set.Keys.SetEquals(next.Keys)) return;
            set.Keys.Clear();
            set.Names.Clear();
            foreach (var h in next)
            {
                set.Keys.Add(h.Key);
                set.Names[h.Key] = h.Value;
            }
            SaveHidden(set);
        }

        /// <summary>Enregistre les catégories masquées (rien en essai automatique) ; false si le réglage a été refusé.</summary>
        bool SaveHidden(HiddenSet set)
        {
            // Le direct montré est à refaire
            shown = null;
            if (set.Source == null) return false;
            if (TestMode) return true;
            var names = set.Keys.Select(k => k + NameSeparator + CleanName(set.Names.TryGetValue(k, out var n) ? n : ""));
            return Settings.SetHiddenCategories(set.Source.Fingerprint, HiddenCategories.Format(set.Keys), HiddenCategories.Format(names));
        }

        /// <summary>Genre inconnu (null) : masquée si elle l'est comme catégorie de films ou comme catégorie de séries.</summary>
        static bool IsCategoryHidden(HiddenSet set, ContentKind? kind, string id)
        {
            if (set.Keys.Count == 0) return false;
            if (kind is ContentKind k) return set.Keys.Contains(HiddenCategories.Key(k, id));
            return set.Keys.Contains(HiddenCategories.Key(ContentKind.Movie, id)) || set.Keys.Contains(HiddenCategories.Key(ContentKind.Series, id));
        }

        /// <summary>Catégorie masquée par le contrôle parental (source en place).</summary>
        public bool IsCategoryHidden(ContentKind kind, string categoryId) => IsCategoryHidden(Hidden, kind, categoryId);

        public int HiddenCategoryCount => Hidden.Keys.Count;

        /// <summary>Catégories masquées de la source en place, pour les réglages : direct, films puis séries, par nom.</summary>
        public List<HiddenCategory> HiddenCategoryList()
        {
            var set = Hidden;
            return set.Keys.Select(k => new HiddenCategory { Key = k, Kind = KindOfKey(k) ?? ContentKind.Other, Name = NameOfHidden(set, k) })
                           .OrderBy(c => c.Kind == ContentKind.Live ? 0 : c.Kind == ContentKind.Movie ? 1 : c.Kind == ContentKind.Series ? 2 : 3)
                           .ThenBy(c => TextTools.Fold(c.Name), StringComparer.Ordinal)
                           .ToList();
        }

        string NameOfHidden(HiddenSet set, string key)
        {
            if (set.Names.TryGetValue(key, out var name) && name.Length > 0) return name;
            var id = IdOfKey(key);
            if (KindOfKey(key) == ContentKind.Live && CategoryName(id) is string live && live.Length > 0) return live;
            return id.Length == 0 ? Tr.T("Autres", "Other") : id;
        }

        /// <summary>
        /// Masque une catégorie de la source en place : elle disparaît partout (listes, guide, recherche), avec ses
        /// chaînes, films et séries, favoris et reprises compris. False si le réglage n'a pas pu être enregistré.
        /// </summary>
        public bool HideCategory(ContentKind kind, string categoryId, string name)
        {
            var set = Hidden;
            if (set.Source == null) return false;
            if (kind == ContentKind.Episode) kind = ContentKind.Series;
            var key = HiddenCategories.Key(kind, categoryId);
            if (set.Keys.Contains(key)) return true;
            set.Keys.Add(key);
            set.Names[key] = CleanName(name);
            if (!SaveHidden(set))
            {
                set.Keys.Remove(key);
                set.Names.Remove(key);
                return false;
            }
            // Écrans refaits à partir des listes déjà chargées, comme pour le réglage des contenus pour adultes
            NotifyFilterChanged();
            if (kind != ContentKind.Live) _ = IndexHiddenAsync();
            return true;
        }

        /// <summary>Réaffiche une catégorie masquée (réglages) ; false si le réglage n'a pas pu être enregistré.</summary>
        public bool ShowCategory(string key)
        {
            var set = Hidden;
            if (key == null || !set.Keys.Remove(key)) return false;
            set.Names.TryGetValue(key, out var name);
            set.Names.Remove(key);
            set.Content.Remove(key);
            if (!SaveHidden(set))
            {
                set.Keys.Add(key);
                set.Names[key] = name ?? "";
                _ = IndexHiddenAsync();
                return false;
            }
            NotifyFilterChanged();
            return true;
        }

        /// <summary>
        /// Favori ou reprise rangé dans une catégorie masquée : d'après la catégorie enregistrée avec lui, ou les films et séries
        /// relevés dans les catégories masquées (<see cref="IndexHiddenAsync"/>) ; tant qu'une catégorie ne l'est pas, d'après
        /// son nom. Un épisode est jugé d'après sa série.
        /// </summary>
        bool InHiddenCategory(ContentRef r)
        {
            var set = Hidden;
            if (set.Keys.Count == 0) return false;
            var kind = r.Kind == ContentKind.Episode ? ContentKind.Series : r.Kind;
            if (r.CategoryId != null && set.Keys.Contains(HiddenCategories.Key(kind, r.CategoryId))) return true;
            foreach (var key in set.Keys)
            {
                if (KindOfKey(key) != kind) continue;
                if (set.Content.TryGetValue(key, out var content))
                {
                    if (r.Kind == ContentKind.Episode ? r.SeriesId != null && content.SeriesIds.Contains(r.SeriesId) : content.Ids.Contains(r.Id))
                        return true;
                }
                else if (r.Kind != ContentKind.Episode && !string.IsNullOrEmpty(r.Group) && set.Names.TryGetValue(key, out var name) && name == r.Group)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Relève les films et séries des catégories masquées (listes le plus souvent déjà en cache) : les favoris et
        /// reprises qui en viennent sont ensuite reconnus à coup sûr, même sous un nom de catégorie partagé par une
        /// autre. Les écrans sont prévenus (bibliothèque) dès que quelque chose a été relevé.
        /// </summary>
        async Task IndexHiddenAsync()
        {
            var repo = Repo;
            var set = Hidden;
            if (repo == null || set.Source == null || set.Indexing) return;
            set.Indexing = true;
            var found = false;
            var tried = new HashSet<string>(StringComparer.Ordinal);
            try
            {
                while (ReferenceEquals(repo, Repo) && ReferenceEquals(set, hidden))
                {
                    // Une catégorie masquée pendant le relevé est prise au tour suivant
                    var key = set.Keys.FirstOrDefault(k => KindOfKey(k) is ContentKind of && of != ContentKind.Live
                                                           && !set.Content.ContainsKey(k) && !tried.Contains(k));
                    if (key == null) break;
                    tried.Add(key);
                    var movies = KindOfKey(key) == ContentKind.Movie;
                    var id = IdOfKey(key);
                    var content = new HiddenContent();
                    try
                    {
                        if (movies)
                        {
                            if (vodCategories == null) NoteKind(await repo.VodCategoriesAsync(), ContentKind.Movie);
                            foreach (var m in await repo.MoviesAsync(id)) content.Ids.Add(m.Id);
                        }
                        else
                        {
                            if (seriesCategories == null) NoteKind(await repo.SeriesCategoriesAsync(), ContentKind.Series);
                            foreach (var s in await repo.SeriesAsync(id))
                            {
                                content.Ids.Add(s.Id);
                                if (s.SeriesId != null) content.SeriesIds.Add(s.SeriesId);
                            }
                        }
                    }
                    catch (OperationCanceledException) { return; }
                    catch (Exception e)
                    {
                        // Jugée d'après son nom en attendant
                        Journal.Write("Catégorie masquée non relevée : " + FluxException.MessageOf(e));
                        continue;
                    }
                    // Autre source entre-temps, ou catégorie réaffichée : rien à garder
                    if (!ReferenceEquals(repo, Repo) || !ReferenceEquals(set, hidden)) return;
                    if (!set.Keys.Contains(key)) continue;
                    set.Content[key] = content;
                    found = true;
                }
            }
            finally { set.Indexing = false; }
            if (found && ReferenceEquals(set, hidden)) Library.NotifyChanged();
        }

        /// <summary>Genre d'une liste de catégories reçue sans lui (direct, films ou séries déjà vus) ; null si on ne sait pas.</summary>
        ContentKind? KindOf(List<Category> list)
        {
            var first = list.Count > 0 ? list[0] : null;
            if (first == null) return null;
            if (Live?.Categories.Contains(first) == true) return ContentKind.Live;
            if (vodCategories?.Contains(first) == true) return ContentKind.Movie;
            if (seriesCategories?.Contains(first) == true) return ContentKind.Series;
            // Liste relue depuis (autres objets) : d'après les identifiants, s'ils ne sont que d'un des deux genres
            var vod = vodIds?.Contains(first.Id) == true;
            var series = seriesIds?.Contains(first.Id) == true;
            if (vod != series) return vod ? ContentKind.Movie : ContentKind.Series;
            return null;
        }

        void NoteKind(List<Category> list, ContentKind kind)
        {
            if (list == null || (kind != ContentKind.Movie && kind != ContentKind.Series)) return;
            FollowHidden(list, kind);
            var refs = new HashSet<Category>(list.Where(c => c != null));
            var ids = new HashSet<string>(refs.Select(c => c.Id ?? ""), StringComparer.Ordinal);
            if (kind == ContentKind.Movie)
            {
                vodCategories = refs;
                vodIds = ids;
            }
            else
            {
                seriesCategories = refs;
                seriesIds = ids;
            }
        }

        void ForgetCategories()
        {
            adultCategoryKeys.Clear();
            adultCategoryNames.Clear();
            vodCategories = seriesCategories = null;
            vodIds = seriesIds = null;
            shown = null;
            shownFor = default;
        }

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

        bool IsFresh(string id) =>
            programmes.ContainsKey(id) && programmesUntil.TryGetValue(id, out var until) && DateTimeOffset.UtcNow < until;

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
                    programmesUntil[ch.Id] = Repository.ProgrammesUntil(list, repo.ProgrammesFailed(ch), DateTimeOffset.UtcNow);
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

        /// <summary>Pourquoi le programme en cours d'une chaîne n'est pas connu : panne du serveur, playlist sans guide, ou rien dans le guide.</summary>
        public GuideGap ProgrammeGap(LiveChannel ch) =>
            ch == null || Repo == null ? GuideGap.NotListed
            : Repo.ProgrammesFailed(ch) ? GuideGap.Unavailable
            : Repo.NoGuide ? GuideGap.NoGuide : GuideGap.NotListed;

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
            var r = Marked(ch.Ref(CategoryName(ch.CategoryId)));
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
            var r = Marked(m.Ref(group));
            var url = UrlOf(r);
            if (url == null) { Toast(Tr.T("Adresse de lecture introuvable", "Playback address not found")); return; }
            var start = fromStart ? null : Library.Resume(r.Id)?.Position;
            Library.AddHistory(r, notify: false);
            PlayRequested?.Invoke(new PlayerRequest
            {
                Item = new PlayItem
                {
                    Ref = r, Url = url, Title = m.Name, Subtitle = m.Year?.ToString() ?? group, Artwork = m.Poster, StartAt = start,
                    UserAgent = PlaybackResolver.UserAgent(r, Source),
                },
            });
        }

        public void Play(Episode e, Series s, List<Episode> episodes, string cover, bool fromStart = false)
        {
            var r = RefOf(e, s, cover);
            var url = UrlOf(r);
            if (url == null) { Toast(Tr.T("Adresse de lecture introuvable", "Playback address not found")); return; }
            var start = fromStart ? null : Library.Resume(r.Id)?.Position;
            Library.AddHistory(r, notify: false);
            PlayRequested?.Invoke(new PlayerRequest
            {
                Item = new PlayItem
                {
                    Ref = r, Url = url, Title = s.Name, Subtitle = e.Label + " · " + e.Title, Artwork = e.Image ?? cover ?? s.Cover,
                    StartAt = start, UserAgent = PlaybackResolver.UserAgent(r, Source),
                },
                Episodes = episodes ?? new List<Episode>(),
                Series = s,
                Cover = cover ?? s.Cover,
            });
        }

        /// <summary>
        /// Replay d'un programme (Xtream, chaîne avec archive) : il se lit comme un film et n'entre jamais dans
        /// l'historique ni dans les reprises. False si ce programme ne peut pas être rejoué (voir Repository.CanReplay).
        /// </summary>
        public bool PlayReplay(LiveChannel ch, Programme p)
        {
            var repo = Repo;
            if (repo == null || ch == null || p == null || !repo.CanReplay(ch, p)) return false;
            var item = repo.ReplayItem(ch, p);
            if (item == null) return false;
            PlayRequested?.Invoke(new PlayerRequest { Item = item });
            return true;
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
                if (ch == null) { Toast(Tr.T("Cette chaîne n’est plus disponible", "This channel is no longer available")); return; }
                Play(ch, ZapList(ch));
                return;
            }
            var url = UrlOf(r);
            if (url == null) { Toast(Tr.T("Ce contenu n’est plus disponible", "This content is no longer available")); return; }
            var request = new PlayerRequest
            {
                Item = new PlayItem
                {
                    Ref = r, Url = url, IsLive = false, UserAgent = PlaybackResolver.UserAgent(r, Source), Artwork = r.Image,
                    Title = r.Kind == ContentKind.Episode ? (r.SeriesName ?? r.Name) : r.Name,
                    Subtitle = r.Kind == ContentKind.Episode ? r.Name : r.Group,
                    StartAt = Library.Resume(r.Id)?.Position,
                },
            };
            Library.AddHistory(Marked(r), notify: false);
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
                    s = new Series(r.SeriesId, r.SeriesName ?? r.Group, r.Image, null, null, null, r.CategoryId, null, isAdult: r.Adult);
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

        // ───────────────────────────── Sauvegarde ─────────────────────────────

        /// <summary>Fichier de sauvegarde (voir <see cref="Backup"/>).</summary>
        public string MakeBackup() =>
            Backup.Make(Library.Data, Live?.Categories, Settings.PreferredAudioLanguage, Settings.PreferredSubtitleLanguage, DateTimeOffset.UtcNow);

        /// <summary>
        /// Ajoute une sauvegarde à ce qui est déjà là : nombre d'éléments lus, null si le fichier n'en est pas une. Les langues
        /// choisies ici restent.
        /// </summary>
        public async Task<int?> RestoreBackupAsync(byte[] file)
        {
            var source = Library.Data.SourceId;
            var live = Live?.Categories;
            var found = await Task.Run(() => Backup.Read(file, source, live));
            // Source changée pendant la lecture : le fichier est relu pour la nouvelle
            if (Library.Data.SourceId != source) return await RestoreBackupAsync(file);
            if (found == null) return null;
            var choices = Library.Data.Choices;
            Library.Restore(found);
            if (found.AudioLanguage != null && Settings.PreferredAudioLanguage.Length == 0) Settings.PreferredAudioLanguage = found.AudioLanguage;
            if (found.SubtitleLanguage != null && Settings.PreferredSubtitleLanguage.Length == 0) Settings.PreferredSubtitleLanguage = found.SubtitleLanguage;
            if (!ReferenceEquals(choices, Library.Data.Choices)) NotifyFilterChanged();
            _ = MarkSavedAsync();
            return found.Count;
        }

        // ───────────────────────────── Rappels ─────────────────────────────

        /// <summary>« Me prévenir » ou « Annuler le rappel » d'un programme à venir, avec un message.</summary>
        public void ToggleReminder(LiveChannel ch, Programme p)
        {
            if (ch == null || p == null) return;
            if (Library.RemoveReminder(ch.Id, p.Start))
            {
                Toast(Tr.T("Rappel annulé", "Reminder cancelled"));
                return;
            }
            if (p.Start <= DateTimeOffset.UtcNow)
            {
                Toast(Tr.T("Ce programme a déjà commencé", "This programme has already started"));
                return;
            }
            var title = string.IsNullOrWhiteSpace(p.Title) ? ch.Name : p.Title.Trim();
            if (!Library.AddReminder(new Reminder(Marked(ch.Ref(CategoryName(ch.CategoryId))), title, p.Start, p.Stop)))
            {
                var max = LibraryData.RemindersMax;
                Toast(Tr.T("Tu as déjà " + max + " rappels. Annules-en un d’abord.", "You already have " + max + " reminders. Cancel one first.",
                           "Você já tem " + max + " lembretes. Cancele um primeiro."));
                return;
            }
            Toast(Notices.Available
                ? Tr.T("On te prévient avant «\u00A0" + title + "\u00A0»", "We’ll let you know before “" + title + "”", "Avisaremos antes de “" + title + "”")
                : Tr.T("On te prévient avant «\u00A0" + title + "\u00A0», si FluxTV est ouvert", "We’ll let you know before “" + title + "”, if FluxTV is open",
                       "Avisaremos antes de “" + title + "”, se o FluxTV estiver aberto"));
        }

        /// <summary>
        /// Rappel à montrer maintenant (il est alors oublié), ou null. Ce qui est masqué n'est jamais annoncé ;
        /// <paramref name="onScreen"/> : chaîne déjà regardée, rien à en dire.
        /// </summary>
        public Reminder TakeDueReminder(string onScreen)
        {
            foreach (var r in Library.Data.DueReminders(DateTimeOffset.UtcNow))
            {
                var ch = Channel(r.Channel.Id);
                if (ch == null || IsHidden(ch)) continue;
                Library.RemoveReminder(ch.Id, r.Start);
                if (ch.Id != onScreen) return r;
            }
            return null;
        }

        /// <summary>App en arrière-plan : les rappels passent aux notifications de Windows (PC).</summary>
        public void HandRemindersOver()
        {
            if (!TestMode) Notices.Schedule(Library.Data.Reminders.Where(r => Channel(r.Channel.Id) is LiveChannel ch && !IsHidden(ch)));
        }

        // ───────────────────────────── Messages ─────────────────────────────

        public void Toast(string text) => ToastRequested?.Invoke(text);

        public void ToggleFavorite(ContentRef r)
        {
            var added = Library.ToggleFavorite(Marked(r));
            Toast(added ? Tr.T("Ajouté aux favoris", "Added to favorites") : Tr.T("Retiré des favoris", "Removed from favorites"));
        }
    }
}
