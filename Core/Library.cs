using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace FluxTV.Core
{
    /// <summary>Position de lecture d'un film ou d'un épisode.</summary>
    public sealed class PlaybackPosition
    {
        public double Position;
        public double Duration;
        public DateTimeOffset Updated;

        public double Fraction => Duration > 0 ? Math.Min(1, Math.Max(0, Position / Duration)) : 0;
    }

    /// <summary>
    /// Données personnelles : favoris, historique, reprises, contenus vus, épisodes suivants. Fonctions
    /// pures (testées sans appareil) ; l'enregistrement sur disque est fait par LibraryFile.
    ///
    /// Chaque source garde les siennes : « live:123 » n'est pas la même chaîne chez deux fournisseurs. Les champs de cette
    /// classe sont ceux de la source en place (<see cref="SourceId"/>) ; ceux des autres sont gardés à part et reviennent
    /// avec elles (<see cref="UseSource"/>).
    /// </summary>
    public sealed partial class LibraryData
    {
        /// <summary>Films et épisodes gardés dans l'historique.</summary>
        public const int HistoryMax = 60;
        /// <summary>Chaînes gardées dans l'historique, à part : le zapping ne chasse plus les films et les épisodes.</summary>
        public const int LiveHistoryMax = 20;
        public const int WatchedMax = 5000;
        /// <summary>Reprises gardées (contenus commencés, jamais terminés) : les plus récentes.</summary>
        public const int PositionsMax = 500;
        /// <summary>« Épisodes suivants » gardés (au-delà, ceux des séries sorties de l'historique partent).</summary>
        public const int UpNextMax = 100;
        /// <summary>En dessous, on ne propose pas de reprise (début du film).</summary>
        public const double ResumeMinSeconds = 15;
        /// <summary>Au-delà de 95 %, le contenu est considéré comme vu (générique de fin).</summary>
        public const double FinishedRatio = 0.95;
        /// <summary>Vu aussi s'il ne reste que le générique : au plus 180 s, et au plus 8 % de la durée.</summary>
        public const double FinishedTailSeconds = 180;
        public const double FinishedTailRatio = 0.08;
        /// <summary>Version du format de library.json (absente avant la 1.5).</summary>
        public const int FormatVersion = 1;

        public List<ContentRef> Favorites = new List<ContentRef>();
        /// <summary>Plus récent en premier.</summary>
        public List<ContentRef> History = new List<ContentRef>();
        public Dictionary<string, PlaybackPosition> Positions = new Dictionary<string, PlaybackPosition>();
        public List<string> Watched = new List<string>();
        /// <summary>
        /// Épisode à regarder ensuite, par série (clé : SeriesId) : proposé dans « Continuer à regarder » à la
        /// place de l'épisode terminé (avant, la série disparaissait de la rangée dès l'épisode fini).
        /// </summary>
        public Dictionary<string, ContentRef> UpNext = new Dictionary<string, ContentRef>(StringComparer.Ordinal);
        public string LastLiveId;
        /// <summary>« Mes pays et catégories » : ce que montrent les listes de cette source, et dans quel ordre.</summary>
        public CatalogChoices Choices = CatalogChoices.Default;

        /// <summary>
        /// Source à qui sont ces données (<see cref="Source.Fingerprint"/>) ; null : enregistrées avant la 1.6.1, pas encore
        /// rattachées à une source.
        /// </summary>
        public string SourceId { get; private set; }
        /// <summary>
        /// Tous les contenus enregistrés portent leur marque « adulte » (<see cref="ContentRef.Adult"/>). Faux pour des données
        /// d'avant la 1.6.1, jusqu'à ce que l'app les ait vérifiées une fois.
        /// </summary>
        public bool AdultMarked = true;
        /// <summary>Données des autres sources, par empreinte (<see cref="Unattached"/> : pas encore rattachées).</summary>
        readonly Dictionary<string, LibraryData> others = new Dictionary<string, LibraryData>(StringComparer.Ordinal);

        /// <summary>
        /// Données d'avant la 1.6.1 mises de côté pendant que la démonstration est en place : elles attendent la première
        /// vraie source.
        /// </summary>
        const string Unattached = "";

        // Index des favoris et des « vus » : réponses immédiates même avec des milliers de cartes à l'écran.
        // Reconstruits si la liste a été remplacée ou modifiée ailleurs.
        HashSet<string> favoriteIds, watchedIds;
        object favoriteSource, watchedSource;
        int favoriteCount, watchedCount;

        HashSet<string> FavoriteIds
        {
            get
            {
                if (favoriteIds == null || !ReferenceEquals(favoriteSource, Favorites) || favoriteCount != Favorites.Count)
                {
                    favoriteIds = new HashSet<string>(Favorites.Where(f => f?.Id != null).Select(f => f.Id), StringComparer.Ordinal);
                    favoriteSource = Favorites;
                    favoriteCount = Favorites.Count;
                }
                return favoriteIds;
            }
        }

        HashSet<string> WatchedIds
        {
            get
            {
                if (watchedIds == null || !ReferenceEquals(watchedSource, Watched) || watchedCount != Watched.Count)
                {
                    watchedIds = new HashSet<string>(Watched.Where(w => w != null), StringComparer.Ordinal);
                    watchedSource = Watched;
                    watchedCount = Watched.Count;
                }
                return watchedIds;
            }
        }

        // ───────────────────────────── Une bibliothèque par source ─────────────────────────────

        /// <summary>
        /// Met en place les données de cette source ; celles de la précédente sont gardées à part. Des données sans source
        /// (d'avant la 1.6.1) sont rattachées à la première vraie source utilisée ; ce qui vient de la démonstration, lui,
        /// revient à la démonstration. Renvoie false si rien n'a changé.
        /// </summary>
        public bool UseSource(string id)
        {
            if (string.IsNullOrEmpty(id) || id == SourceId) return false;
            Keep(SourceId ?? Unattached, Detach());
            SourceId = id;
            Merge(Release(id));
            var old = Release(Unattached);
            if (old == null) return true;
            var demo = old.TakeDemo();
            if (id == Source.DemoFingerprint)
            {
                Merge(demo);
                Keep(Unattached, old);
            }
            else
            {
                Merge(old);
                Keep(Source.DemoFingerprint, demo);
            }
            return true;
        }

        /// <summary>
        /// Même abonnement à une nouvelle adresse (<see cref="Source.SameSubscription"/>) : ses données changent d'empreinte et
        /// rejoignent celles que cette adresse aurait déjà ; les adresses de l'ancien serveur enregistrées avec elles
        /// (playlists, images) passent au nouveau.
        /// </summary>
        public void Relabel(Source from, Source to)
        {
            if (from == null || to == null) return;
            string old = from.Fingerprint, now = to.Fingerprint;
            if (SourceId == old)
            {
                Readdress(from.Address, to.Address);
                if (old == now) return;
                SourceId = now;
                Merge(Release(now));
                return;
            }
            var moved = Release(old);
            if (moved == null) return;
            moved.Readdress(from.Address, to.Address);
            if (SourceId == now) Merge(moved);
            else Keep(now, moved);
        }

        /// <summary>Adresses enregistrées de l'ancien serveur refaites sur le nouveau ; les identifiants qui en viennent suivent.</summary>
        void Readdress(string from, string to)
        {
            if (!Uri.TryCreate(from, UriKind.Absolute, out var old) || !Uri.TryCreate(to, UriKind.Absolute, out var now)
                || (old.Scheme == now.Scheme && old.Authority == now.Authority)) return;
            foreach (var r in Refs())
            {
                r.Url = Readdressed(r.Url, old, now);
                r.Image = Readdressed(r.Image, old, now);
            }
            MigrateUrlIds();
        }

        /// <summary>Tous les contenus enregistrés : favoris, historique, épisodes suivants, chaînes des rappels.</summary>
        IEnumerable<ContentRef> Refs() => Favorites.Concat(History).Concat(UpNext.Values).Concat(Reminders.Select(r => r.Channel));

        /// <summary>Même adresse sur le nouveau serveur ; inchangée si elle n'est pas de l'ancien.</summary>
        static string Readdressed(string url, Uri from, Uri to)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || !string.Equals(u.Host, from.Host, StringComparison.OrdinalIgnoreCase)) return url;
            var end = url.IndexOfAny(new[] { '/', '?', '#' }, url.IndexOf("://", StringComparison.Ordinal) + 3);
            // Vidéos servies sur un autre port que la playlist : ce port est gardé
            var server = u.Port == from.Port ? to.Scheme + "://" + to.Authority
                : u.Scheme + "://" + to.Host + (u.IsDefaultPort ? "" : ":" + u.Port.ToString(CultureInfo.InvariantCulture));
            return server + (end < 0 ? "" : url.Substring(end));
        }

        /// <summary>
        /// Films, séries et épisodes enregistrés avant la 1.6.1, sans catégorie ni marque « adulte » : l'app les cherche une
        /// fois dans les listes (voir <see cref="AdultMarked"/>). Les chaînes sont jugées d'après la liste du direct.
        /// </summary>
        public List<ContentRef> ToMark() =>
            AdultMarked
                ? new List<ContentRef>()
                : Favorites.Concat(History).Concat(UpNext.Values)
                           .Where(r => r.CategoryId == null && !r.Adult && (r.Kind == ContentKind.Movie || r.Kind == ContentKind.Series || r.Kind == ContentKind.Episode))
                           .ToList();

        /// <summary>Garde à part les données d'une source qui n'est pas en place.</summary>
        void Keep(string id, LibraryData data)
        {
            if (data.IsEmpty) return;
            if (others.TryGetValue(id, out var known)) known.Merge(data);
            else others[id] = data;
        }

        /// <summary>
        /// Reprend les données gardées à part pour une source (null : aucune), avec ce qu'une sauvegarde a apporté pour elle : le
        /// fichier ne note que le début de son empreinte.
        /// </summary>
        LibraryData Release(string id)
        {
            if (others.TryGetValue(id, out var data)) others.Remove(id);
            var mark = Backup.Mark(id);
            if (!others.TryGetValue(mark, out var restored)) return data;
            others.Remove(mark);
            if (data == null) return restored;
            data.Merge(restored);
            return data;
        }

        bool IsEmpty => Favorites.Count == 0 && History.Count == 0 && Positions.Count == 0 && Watched.Count == 0 && UpNext.Count == 0 && LastLiveId == null
                        && Reminders.Count == 0 && Choices.IsEmpty;

        /// <summary>Sort les données en place dans une autre bibliothèque ; celle-ci est vide ensuite.</summary>
        LibraryData Detach()
        {
            var d = new LibraryData
            {
                Favorites = Favorites, History = History, Positions = Positions, Watched = Watched, UpNext = UpNext, LastLiveId = LastLiveId,
                Reminders = Reminders, Choices = Choices, AdultMarked = AdultMarked,
            };
            var empty = new LibraryData();
            Favorites = empty.Favorites;
            History = empty.History;
            Positions = empty.Positions;
            Watched = empty.Watched;
            UpNext = empty.UpNext;
            Reminders = empty.Reminders;
            Choices = empty.Choices;
            LastLiveId = null;
            AdultMarked = true;
            return d;
        }

        /// <summary>
        /// Ajoute d'autres données à la suite. En double : celles d'ici restent, sauf pour une reprise (la plus récente).
        /// </summary>
        void Merge(LibraryData more)
        {
            if (more == null || more.IsEmpty) return;
            Favorites = Unique(Favorites.Concat(more.Favorites).ToList());
            // Un seul épisode par série dans l'historique, comme dans AddHistory
            var series = new HashSet<string>(History.Where(h => h.Kind == ContentKind.Episode && h.SeriesId != null).Select(h => h.SeriesId), StringComparer.Ordinal);
            History = Unique(History.Concat(more.History.Where(h => h.Kind != ContentKind.Episode || h.SeriesId == null || !series.Contains(h.SeriesId))).ToList());
            TrimHistory();
            // Terminé ici depuis : ni l'ancienne reprise, ni l'« épisode suivant » d'une série suivie ici ne reviennent
            foreach (var kv in more.Positions)
                if (Positions.TryGetValue(kv.Key, out var p) ? kv.Value.Updated > p.Updated : !IsWatched(kv.Key)) Positions[kv.Key] = kv.Value;
            foreach (var kv in more.UpNext)
                if (!UpNext.ContainsKey(kv.Key) && !series.Contains(kv.Key) && !IsWatched(kv.Value.Id)) UpNext[kv.Key] = kv.Value;
            // Les plus anciens d'abord : ils partent les premiers au-delà du maximum
            Watched = more.Watched.Concat(Watched).Distinct(StringComparer.Ordinal).ToList();
            if (Watched.Count > WatchedMax) Watched.RemoveRange(0, Watched.Count - WatchedMax);
            LastLiveId = LastLiveId ?? more.LastLiveId;
            foreach (var r in more.Reminders) AddReminder(r, DateTimeOffset.UtcNow);
            Choices = Choices.MergedWith(more.Choices);
            AdultMarked &= more.AdultMarked;
        }

        /// <summary>Retire d'ici ce qui vient de la démonstration (ses identifiants sont reconnaissables) et le rend.</summary>
        LibraryData TakeDemo()
        {
            var demo = new LibraryData();
            List<ContentRef> Take(List<ContentRef> list)
            {
                var taken = list.Where(r => Demo.IsDemoId(r.Id)).ToList();
                list.RemoveAll(taken.Contains);
                return taken;
            }
            demo.Favorites = Take(Favorites);
            demo.History = Take(History);
            foreach (var kv in Positions.Where(kv => Demo.IsDemoId(kv.Key)).ToList())
            {
                demo.Positions[kv.Key] = kv.Value;
                Positions.Remove(kv.Key);
            }
            demo.Watched = Watched.Where(Demo.IsDemoId).ToList();
            Watched = Watched.Where(w => !Demo.IsDemoId(w)).ToList();
            foreach (var kv in UpNext.Where(kv => Demo.IsDemoId(kv.Value.Id)).ToList())
            {
                demo.UpNext[kv.Key] = kv.Value;
                UpNext.Remove(kv.Key);
            }
            demo.Reminders = Reminders.Where(r => Demo.IsDemoId(r.Channel.Id)).ToList();
            Reminders.RemoveAll(demo.Reminders.Contains);
            if (!Demo.IsDemoId(LastLiveId)) return demo;
            demo.LastLiveId = LastLiveId;
            LastLiveId = null;
            return demo;
        }

        // ───────────────────────────── Favoris ─────────────────────────────

        public bool IsFavorite(string id) => id != null && FavoriteIds.Contains(id);

        /// <summary>Ajoute ou retire ; renvoie true si le contenu est maintenant en favori. Un replay n'en est jamais un.</summary>
        public bool ToggleFavorite(ContentRef r)
        {
            if (r != null && Ids.IsReplay(r.Id)) return false;
            var ids = FavoriteIds;
            if (ids.Contains(r.Id))
            {
                Favorites.RemoveAll(f => f.Id == r.Id);
                ids.Remove(r.Id);
                favoriteCount = Favorites.Count;
                return false;
            }
            Favorites.Add(r);
            ids.Add(r.Id);
            favoriteCount = Favorites.Count;
            return true;
        }

        public List<ContentRef> FavoritesOf(ContentKind kind) => Favorites.Where(f => f.Kind == kind).ToList();

        /// <summary>
        /// Déplace un favori de <paramref name="delta"/> places (négatif : vers le début) parmi les favoris du MÊME
        /// genre ; ceux des autres genres gardent leurs places. Avec <paramref name="among"/>, seuls comptent les
        /// favoris qu'il accepte (les chaînes affichées : une chaîne masquée ou disparue n'absorbe pas un
        /// déplacement, elle garde sa place). Le déplacement s'arrête au bout de la liste ; renvoie false si rien n'a
        /// bougé (déjà au bout, favori inconnu, delta nul). L'ordre est celui qui est enregistré (<see cref="ToJson"/>).
        /// </summary>
        public bool MoveFavorite(string id, int delta, Func<ContentRef, bool> among = null)
        {
            if (id == null || delta == 0) return false;
            int at = Favorites.FindIndex(f => f?.Id == id);
            if (at < 0) return false;
            var kind = Favorites[at].Kind;
            // Places occupées par les favoris concernés, dans l'ordre : ils y sont permutés, les autres ne bougent pas
            var slots = new List<int>();
            for (int i = 0; i < Favorites.Count; i++)
            {
                var f = Favorites[i];
                if (f != null && f.Kind == kind && (i == at || among == null || among(f))) slots.Add(i);
            }
            int from = slots.IndexOf(at);
            int to = (int)Math.Max(0, Math.Min(slots.Count - 1, (long)from + delta));
            if (to == from) return false;
            var moved = Favorites[at];
            if (to > from)
                for (int k = from; k < to; k++) Favorites[slots[k]] = Favorites[slots[k + 1]];
            else
                for (int k = from; k > to; k--) Favorites[slots[k]] = Favorites[slots[k - 1]];
            Favorites[slots[to]] = moved;
            return true;
        }

        // ───────────────────────────── Historique ─────────────────────────────

        /// <summary>Ajoute en tête de l'historique. Un replay (« replay:… », <see cref="PlayItem.IsReplay"/>) n'y va jamais.</summary>
        public void AddHistory(ContentRef r)
        {
            if (r?.Id == null || Ids.IsReplay(r.Id)) return;
            History.RemoveAll(h => h.Id == r.Id);
            // Séries : un seul épisode par série dans l'historique (le plus récent)
            if (r.Kind == ContentKind.Episode && r.SeriesId != null)
            {
                History.RemoveAll(h => h.Kind == ContentKind.Episode && h.SeriesId == r.SeriesId);
                // Un autre épisode de la série est lancé : l'« épisode suivant » proposé n'a plus lieu d'être
                if (UpNext.TryGetValue(r.SeriesId, out var next) && next.Id != r.Id) UpNext.Remove(r.SeriesId);
            }
            History.Insert(0, r);
            TrimHistory();
            if (r.Kind == ContentKind.Live) LastLiveId = r.Id;
        }

        /// <summary>Au plus <see cref="LiveHistoryMax"/> chaînes et <see cref="HistoryMax"/> autres contenus, les plus récents.</summary>
        void TrimHistory()
        {
            int live = 0, other = 0;
            for (int i = 0; i < History.Count; i++)
            {
                bool keep = History[i].Kind == ContentKind.Live ? ++live <= LiveHistoryMax : ++other <= HistoryMax;
                if (keep) continue;
                History.RemoveAt(i);
                i--;
            }
        }

        /// <summary>Retire un contenu de l'historique et sa reprise ; si c'est un « épisode suivant », l'entrée de sa série part aussi.</summary>
        public void RemoveHistory(string id)
        {
            if (id == null) return;
            var series = new HashSet<string>(History.Where(h => h.Id == id && h.Kind == ContentKind.Episode && h.SeriesId != null)
                                                    .Select(h => h.SeriesId), StringComparer.Ordinal);
            foreach (var kv in UpNext)
                if (kv.Value.Id == id) series.Add(kv.Key);
            foreach (var s in series) UpNext.Remove(s);
            History.RemoveAll(h => h.Id == id);
            Positions.Remove(id);
        }

        public List<ContentRef> RecentLive(int limit = 12) => History.Where(h => h.Kind == ContentKind.Live).Take(limit).ToList();

        // ───────────────────────────── Épisodes suivants ─────────────────────────────

        /// <summary>
        /// Épisode à proposer ensuite pour sa série (fin d'un épisode, ou épisode lancé sans reprise : la
        /// série reste dans « Continuer à regarder » même si on le quitte tout de suite).
        /// </summary>
        public void SetUpNext(ContentRef nextEpisode)
        {
            if (nextEpisode?.Id == null || nextEpisode.Kind != ContentKind.Episode || string.IsNullOrEmpty(nextEpisode.SeriesId)) return;
            UpNext[nextEpisode.SeriesId] = nextEpisode;
            if (UpNext.Count <= UpNextMax) return;
            // Séries sorties de l'historique : leur carte ne s'affiche plus nulle part
            var shown = new HashSet<string>(History.Where(h => h.SeriesId != null).Select(h => h.SeriesId), StringComparer.Ordinal);
            foreach (var k in UpNext.Keys.Where(k => !shown.Contains(k)).ToList()) UpNext.Remove(k);
        }

        /// <summary>Ce contenu est proposé comme « épisode suivant » d'une série.</summary>
        public bool IsUpNext(string id) => id != null && UpNext.Values.Any(n => n.Id == id);

        void RemoveUpNextEpisode(string id)
        {
            foreach (var k in UpNext.Where(kv => kv.Value.Id == id).Select(kv => kv.Key).ToList()) UpNext.Remove(k);
        }

        // ───────────────────────────── Reprises ─────────────────────────────

        /// <summary>
        /// Contenu terminé : 95 % vus, ou plus que le générique (au plus 180 s, et au plus 8 % de la durée) :
        /// passer à l'épisode suivant pendant le générique ne laisse plus une reprise à 93 %.
        /// </summary>
        public static bool IsFinished(double position, double duration) =>
            duration > 0 && position >= 0
            && (position / duration >= FinishedRatio || duration - position <= Math.Min(FinishedTailSeconds, FinishedTailRatio * duration));

        /// <summary>
        /// Enregistre la position. Contenu terminé (voir <see cref="IsFinished"/>) : il passe en « vu » et la
        /// reprise est effacée. Renvoie true si le contenu vient d'être terminé.
        /// </summary>
        public bool SavePosition(ContentRef r, double position, double duration, DateTimeOffset now)
        {
            if (r?.Id == null || r.Kind == ContentKind.Live || double.IsNaN(position) || double.IsInfinity(position)
                || double.IsNaN(duration) || double.IsInfinity(duration))
                return false;
            if (IsFinished(position, duration))
            {
                Positions.Remove(r.Id);
                MarkWatched(r.Id);
                return true;
            }
            if (position >= ResumeMinSeconds)
            {
                Positions[r.Id] = new PlaybackPosition { Position = position, Duration = Math.Max(0, duration), Updated = now };
                // Au fil des années, les reprises abandonnées s'accumuleraient sans fin
                if (Positions.Count > PositionsMax)
                    foreach (var old in Positions.OrderBy(p => p.Value.Updated).Take(Positions.Count - PositionsMax + 50).Select(p => p.Key).ToList())
                        Positions.Remove(old);
            }
            return false;
        }

        /// <summary>Position de reprise (null si rien à reprendre).</summary>
        public PlaybackPosition Resume(string id) =>
            id != null && Positions.TryGetValue(id, out var p) && p.Position >= ResumeMinSeconds ? p : null;

        /// <summary>
        /// « Continuer à regarder », du plus récent au plus ancien : films et épisodes commencés, et pour une
        /// série dont l'épisode est fini (ou lancé sans reprise), son « épisode suivant », sans position.
        /// Une seule carte par série (l'historique ne garde qu'un épisode par série) ; une vraie reprise passe
        /// avant l'épisode suivant.
        /// </summary>
        public List<ContentRef> ContinueWatching(int limit = 20)
        {
            var output = new List<ContentRef>();
            foreach (var h in History)
            {
                if (output.Count >= limit) break;
                if (h.Kind == ContentKind.Live) continue;
                if (Resume(h.Id) != null) output.Add(h);
                else if (h.Kind == ContentKind.Episode && h.SeriesId != null && UpNext.TryGetValue(h.SeriesId, out var next))
                    output.Add(next);
            }
            return output;
        }

        // ───────────────────────────── Vus ─────────────────────────────

        public bool IsWatched(string id) => id != null && WatchedIds.Contains(id);

        public void MarkWatched(string id)
        {
            if (id == null) return;
            Positions.Remove(id);
            // Épisode proposé comme « suivant » maintenant vu : la proposition tombe
            RemoveUpNextEpisode(id);
            var ids = WatchedIds;
            if (ids.Contains(id)) return;
            Watched.Add(id);
            ids.Add(id);
            watchedCount = Watched.Count;
            if (Watched.Count > WatchedMax)
            {
                Watched.RemoveRange(0, Watched.Count - WatchedMax);
                watchedIds = null;
            }
        }

        // ───────────────────────────── Effacement (réglages) ─────────────────────────────

        /// <summary>Oublie l'historique, les reprises et les épisodes suivants (les favoris et les « vus » restent).</summary>
        public void ClearHistory()
        {
            History.Clear();
            Positions.Clear();
            UpNext.Clear();
            LastLiveId = null;
        }

        /// <summary>Oublie les contenus marqués comme vus.</summary>
        public void ClearWatched() => Watched.Clear();

        /// <summary>Oublie tous les favoris (chaînes, films, séries).</summary>
        public void ClearFavorites() => Favorites.Clear();

        public void MarkUnwatched(string id)
        {
            if (id == null) return;
            var ids = WatchedIds;
            Watched.RemoveAll(w => w == id);
            ids.Remove(id);
            watchedCount = Watched.Count;
        }

        /// <summary>
        /// Prochain épisode à regarder, les saisons 1, 2… avant les épisodes spéciaux (saison 0) : l'épisode
        /// commencé le plus récemment, s'il ne précède pas le dernier épisode vu (une vieille reprise ne passe
        /// plus avant un épisode terminé après elle) ; sinon le premier épisode non vu après le dernier vu.
        /// </summary>
        public (Episode Episode, PlaybackPosition Resume)? NextEpisode(IList<Episode> episodes)
        {
            if (episodes == null || episodes.Count == 0) return null;
            var list = episodes.Where(e => e.Season > 0).Concat(episodes.Where(e => e.Season <= 0)).ToList();
            int regular = list.Count(e => e.Season > 0);
            // Dernier épisode vu des saisons normales : les épisodes spéciaux ne font pas avancer la série
            int lastWatched = -1;
            for (int i = 0; i < regular; i++)
                if (IsWatched(list[i].Id)) lastWatched = i;
            Episode startedEp = null;
            PlaybackPosition started = null;
            for (int i = Math.Max(0, lastWatched); i < list.Count; i++)
            {
                var p = Resume(list[i].Id);
                if (p != null && (started == null || p.Updated > started.Updated)) { startedEp = list[i]; started = p; }
            }
            if (startedEp != null) return (startedEp, started);
            for (int i = lastWatched + 1; i < list.Count; i++)
                if (!IsWatched(list[i].Id)) return (list[i], (PlaybackPosition)null);
            return null;
        }

        // ───────────────────────────── JSON ─────────────────────────────

        /// <summary>
        /// Les données de la source en place à la racine, comme avant la 1.6.1 (une version plus ancienne relit donc le
        /// fichier) ; celles des autres sources à la suite, dans « others ».
        /// </summary>
        public string ToJson()
        {
            var sb = new StringBuilder();
            sb.Append("{\"version\":").Append(FormatVersion.ToString(CultureInfo.InvariantCulture)).Append(',');
            AppendContent(sb, SourceId);
            if (others.Count > 0)
            {
                sb.Append(",\"others\":[");
                var first = true;
                foreach (var kv in others)
                {
                    sb.Append(first ? "{" : ",{");
                    first = false;
                    kv.Value.AppendContent(sb, kv.Key);
                    sb.Append('}');
                }
                sb.Append(']');
            }
            return sb.Append('}').ToString();
        }

        void AppendContent(StringBuilder sb, string source)
        {
            if (source != null) sb.Append("\"source\":").Append(Json.Quote(source)).Append(',');
            if (AdultMarked) sb.Append("\"adultMarked\":true,");
            sb.Append("\"favorites\":[").Append(string.Join(",", Favorites.Select(RefJson))).Append("],");
            sb.Append("\"history\":[").Append(string.Join(",", History.Select(RefJson))).Append("],");
            sb.Append("\"positions\":{").Append(string.Join(",", Positions.Select(kv =>
                Json.Quote(kv.Key) + ":{\"position\":" + Json.Number(kv.Value.Position) + ",\"duration\":" + Json.Number(kv.Value.Duration)
                + ",\"updated\":" + kv.Value.Updated.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture) + "}"))).Append("},");
            sb.Append("\"watched\":[").Append(string.Join(",", Watched.Select(Json.Quote))).Append("],");
            sb.Append("\"upNext\":[").Append(string.Join(",", UpNext.Values.Select(RefJson))).Append("],");
            sb.Append("\"lastLiveId\":").Append(Json.Quote(LastLiveId));
            if (!Choices.IsEmpty) sb.Append(",\"choices\":").Append(Choices.ToJson());
            if (Reminders.Count > 0) sb.Append(",\"reminders\":[").Append(string.Join(",", Reminders.Select(r => r.ToJson(RefJson)))).Append(']');
        }

        /// <summary>Bibliothèque lue d'un JSON ; vide s'il est illisible (voir <see cref="TryFromJson"/>).</summary>
        public static LibraryData FromJson(string json) => TryFromJson(json) ?? new LibraryData();

        /// <summary>
        /// Bibliothèque lue d'un JSON (format de la 1.4 accepté), ou null s'il est illisible : un fichier
        /// abîmé ne doit pas passer pour une bibliothèque vide, qui l'écraserait ensuite.
        /// </summary>
        public static LibraryData TryFromJson(string json)
        {
            var o = Json.ParseObject(json);
            if (o == null) return null;
            var lib = ContentFrom(o);
            lib.SourceId = o.Str("source");
            foreach (var other in (o.Arr("others") ?? new List<object>()).OfType<Dictionary<string, object>>())
            {
                var id = other.Str("source") ?? Unattached;
                if (id == lib.SourceId) lib.Merge(ContentFrom(other));
                else lib.Keep(id, ContentFrom(other));
            }
            return lib;
        }

        /// <summary>Données d'une source, telles qu'écrites par <see cref="AppendContent"/>.</summary>
        static LibraryData ContentFrom(Dictionary<string, object> o)
        {
            var lib = new LibraryData { AdultMarked = o.Flag("adultMarked") };
            lib.Favorites = (o.Arr("favorites") ?? new List<object>()).OfType<Dictionary<string, object>>().Select(RefFrom).Where(r => r != null).ToList();
            lib.History = (o.Arr("history") ?? new List<object>()).OfType<Dictionary<string, object>>().Select(RefFrom).Where(r => r != null).ToList();
            var pos = o.Obj("positions");
            if (pos != null)
                foreach (var kv in pos)
                    if (kv.Value is Dictionary<string, object> p)
                        lib.Positions[kv.Key] = new PlaybackPosition
                        {
                            Position = p.Dbl("position") ?? 0,
                            Duration = p.Dbl("duration") ?? 0,
                            Updated = p.UnixDate("updated") ?? DateTimeOffset.FromUnixTimeSeconds(0),
                        };
            lib.Watched = (o.Arr("watched") ?? new List<object>()).OfType<string>().ToList();
            foreach (var r in (o.Arr("upNext") ?? new List<object>()).OfType<Dictionary<string, object>>().Select(RefFrom))
                if (r?.SeriesId != null && r.Kind == ContentKind.Episode) lib.UpNext[r.SeriesId] = r;
            lib.LastLiveId = o.Str("lastLiveId");
            lib.Reminders = (o.Arr("reminders") ?? new List<object>()).OfType<Dictionary<string, object>>().Select(r => Reminder.From(r, RefFrom)).Where(r => r != null).ToList();
            lib.Choices = CatalogChoices.From(o.Obj("choices"));
            lib.MigrateUrlIds();
            return lib;
        }

        /// <summary>
        /// Identifiants de playlist « u:… » calculés avant la 1.5 avec les jetons de l'adresse : recalculés
        /// sans eux (voir <see cref="Ids.FromUrl"/>), d'après l'adresse enregistrée avec le favori ou
        /// l'historique. Deux adresses différentes qui donneraient le même identifiant ne sont pas touchées.
        /// </summary>
        void MigrateUrlIds()
        {
            var refs = Refs().ToList();
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            var urlOf = new Dictionary<string, string>(StringComparer.Ordinal);
            var conflicts = new HashSet<string>(StringComparer.Ordinal);
            foreach (var r in refs)
            {
                if (r.Url == null || !r.Id.StartsWith("u:", StringComparison.Ordinal)) continue;
                var id = Ids.FromUrl(r.Url);
                if (id == r.Id) continue;
                if (urlOf.TryGetValue(id, out var other) && other != r.Url) conflicts.Add(id);
                urlOf[id] = r.Url;
                map[r.Id] = id;
            }
            foreach (var k in map.Where(kv => conflicts.Contains(kv.Value)).Select(kv => kv.Key).ToList()) map.Remove(k);
            if (map.Count == 0) return;

            string M(string id) => id != null && map.TryGetValue(id, out var n) ? n : id;
            foreach (var r in refs) r.Id = M(r.Id);
            Favorites = Unique(Favorites);
            History = Unique(History);
            var positions = new Dictionary<string, PlaybackPosition>();
            foreach (var kv in Positions)
            {
                var k = M(kv.Key);
                if (!positions.TryGetValue(k, out var p) || kv.Value.Updated > p.Updated) positions[k] = kv.Value;
            }
            Positions = positions;
            Watched = Watched.Select(M).Distinct(StringComparer.Ordinal).ToList();
            LastLiveId = M(LastLiveId);
        }

        static List<ContentRef> Unique(List<ContentRef> list)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            return list.Where(r => seen.Add(r.Id)).ToList();
        }

        internal static readonly string[] KindNames = { "live", "movie", "episode", "series", "other" };

        static string RefJson(ContentRef r)
        {
            var parts = new List<string>
            {
                "\"id\":" + Json.Quote(r.Id),
                "\"kind\":" + Json.Quote(KindNames[(int)r.Kind]),
                "\"name\":" + Json.Quote(r.Name),
            };
            void Add(string key, string value) { if (value != null) parts.Add(Json.Quote(key) + ":" + Json.Quote(value)); }
            void AddInt(string key, int? value) { if (value != null) parts.Add(Json.Quote(key) + ":" + value.Value.ToString(CultureInfo.InvariantCulture)); }
            Add("image", r.Image);
            Add("group", r.Group);
            Add("ext", r.Ext);
            Add("seriesId", r.SeriesId);
            Add("seriesName", r.SeriesName);
            AddInt("season", r.Season);
            AddInt("episode", r.Episode);
            Add("url", r.Url);
            Add("userAgent", r.UserAgent);
            Add("tvgId", r.TvgId);
            AddInt("num", r.Num);
            Add("categoryId", r.CategoryId);
            if (r.Adult) parts.Add("\"adult\":true");
            return "{" + string.Join(",", parts) + "}";
        }

        static ContentRef RefFrom(Dictionary<string, object> o)
        {
            var id = o.Str("id");
            if (id == null) return null;
            int kind = Array.IndexOf(KindNames, o.Str("kind") ?? "other");
            return new ContentRef
            {
                Id = id,
                Kind = kind < 0 ? ContentKind.Other : (ContentKind)kind,
                Name = o.Str("name") ?? "",
                Image = o.Str("image"),
                Group = o.Str("group"),
                Ext = o.Str("ext"),
                SeriesId = o.Str("seriesId"),
                SeriesName = o.Str("seriesName"),
                Season = o.Int("season"),
                Episode = o.Int("episode"),
                Url = o.Str("url"),
                UserAgent = o.Str("userAgent"),
                TvgId = o.Str("tvgId"),
                Num = o.Int("num"),
                CategoryId = o.Str("categoryId"),
                Adult = o.Flag("adult"),
            };
        }
    }

    /// <summary>
    /// Enregistrement de LibraryData dans un fichier JSON. Une coupure (app tuée, courant coupé) pendant
    /// l'écriture ne fait plus perdre favoris, reprises et « vus » : voir <see cref="SafeFile"/>, et la
    /// lecture qui se rabat sur la copie en cours d'écriture puis sur la précédente.
    /// </summary>
    public sealed class LibraryFile
    {
        readonly string path;

        public LibraryFile(string path)
        {
            this.path = path;
        }

        /// <summary>
        /// Le fichier, sinon sa copie en cours d'écriture (« .tmp »), sinon la précédente (« .bak »). Un
        /// fichier illisible est mis de côté (« .corrupt ») au lieu d'être écrasé par une bibliothèque vide.
        /// </summary>
        public LibraryData Load()
        {
            bool damaged = false;
            foreach (var candidate in new[] { path, path + ".tmp", path + ".bak" })
            {
                string text;
                try
                {
                    if (!File.Exists(candidate)) continue;
                    text = File.ReadAllText(candidate, Encoding.UTF8);
                }
                // Fichier occupé ou inaccessible : pas forcément abîmé, il n'est pas mis de côté
                catch (IOException) { continue; }
                catch (UnauthorizedAccessException) { continue; }
                var lib = LibraryData.TryFromJson(text);
                if (lib != null)
                {
                    if (damaged) SetAside();
                    return lib;
                }
                if (candidate == path) damaged = true;
            }
            if (damaged) SetAside();
            return new LibraryData();
        }

        void SetAside()
        {
            try
            {
                var aside = path + ".corrupt";
                if (File.Exists(aside)) File.Delete(aside);
                File.Move(path, aside);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public void Save(LibraryData lib) => SaveText(lib.ToJson());

        /// <summary>Enregistre un JSON déjà préparé (écriture hors du fil de l'interface). L'ancien fichier devient « .bak ».</summary>
        public void SaveText(string json) => SafeFile.Write(path, new UTF8Encoding(false).GetBytes(json ?? ""), path + ".bak");
    }

    /// <summary>
    /// Écritures qui survivent à une coupure : le contenu est écrit à côté (« .tmp »), vidé jusqu'au disque,
    /// puis remplace l'ancien fichier d'un coup. Jamais de fichier à moitié écrit à la place du bon.
    /// </summary>
    static class SafeFile
    {
        public static void Write(string path, byte[] data, string backup = null)
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var tmp = path + ".tmp";
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                fs.Write(data, 0, data.Length);
                fs.Flush(true);
            }
            Replace(tmp, path, backup);
        }

        /// <summary>Met <paramref name="source"/> à la place de <paramref name="path"/> (l'ancien devient <paramref name="backup"/>, si demandé).</summary>
        public static void Replace(string source, string path, string backup = null)
        {
            if (!File.Exists(path))
            {
                File.Move(source, path);
                return;
            }
            try
            {
                File.Replace(source, path, backup, true);
                return;
            }
            catch (Exception)
            {
                // Remplacement refusé par le système (ou indisponible) : repli ci-dessous
            }
            // Repli : l'ancien est d'abord copié. Si tout s'arrête entre deux, la lecture retrouve la
            // nouvelle version dans « .tmp », ou l'ancienne dans la copie.
            if (File.Exists(path))
            {
                if (backup != null) File.Copy(path, backup, true);
                File.Delete(path);
            }
            File.Move(source, path);
        }
    }
}
