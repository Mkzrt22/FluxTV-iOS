using System;
using System.Collections.Generic;
using System.Linq;
using FluxTV.Core;

namespace FluxTV.Tests
{
    /// <summary>1.6.1 : chaque source garde ses favoris, reprises, « vus » et catégories masquées ; marque « adulte ».</summary>
    public static partial class CoreTests
    {
        static Source Account(string server, string user, string password = "secret") => Source.Xtream(new XtreamAccount(server, user, password));

        static Source Link(string url) => Source.Playlist(url, null);

        static readonly DateTimeOffset Noon = new DateTimeOffset(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);

        /// <summary>Favori, chaîne regardée, film commencé, épisode vu et épisode suivant d'une source.</summary>
        static void FillLibrary(LibraryData lib, string tag, double position)
        {
            var channel = new ContentRef { Id = "live:123", Kind = ContentKind.Live, Name = "Chaîne " + tag };
            var movie = new ContentRef { Id = "vod:7", Kind = ContentKind.Movie, Name = "Film " + tag };
            ContentRef Episode(int n) => new ContentRef
            {
                Id = "ep:" + n, Kind = ContentKind.Episode, Name = "Épisode " + n, SeriesId = "9", SeriesName = "Série " + tag, Season = 1, Episode = n,
            };
            lib.ToggleFavorite(channel);
            lib.AddHistory(Episode(1));
            lib.MarkWatched("ep:1");
            lib.SetUpNext(Episode(2));
            lib.AddHistory(movie);
            lib.SavePosition(movie, position, 6000, Noon);
            lib.AddHistory(channel);
        }

        /// <summary>Tout ce que montre une bibliothèque, en un texte (noms, positions, « vus », dernière chaîne).</summary>
        static string Shown(LibraryData lib) =>
            string.Join(",", lib.Favorites.Select(f => f.Name)) + " | " + string.Join(",", lib.ContinueWatching().Select(c => c.Name + " " + (c.SeriesName ?? "")))
            + " | " + string.Join(",", lib.RecentLive().Select(c => c.Name)) + " | " + lib.Resume("vod:7")?.Position + " | " + string.Join(",", lib.Watched)
            + " | " + lib.LastLiveId;

        /// <summary>Empreinte d'une source, la même dans toutes les apps FluxTV.</summary>
        public static void TestSourceFingerprint()
        {
            // « printf 'hote.tv\nalice' | sha256sum »
            const string account = "9e692753c11d0849172fdec331ff8cab85fb75ff309209218814d39824d20372";
            Assert.Equal(account, Account("http://hote.tv:8080", "alice").Fingerprint, "hôte, saut de ligne, identifiant");
            foreach (var same in new[]
            {
                Account("https://www.HOTE.tv/", "alice", "autre"), Account("hote.tv:80", "alice"),
                Link("http://hote.tv:8080/tv.php?username=alice&password=secret&output=ts"),
            })
                Assert.Equal(account, same.Fingerprint, "ni protocole, ni port, ni « www. », ni mot de passe");
            Assert.True(Account("http://hote.tv", "Alice").Fingerprint != account, "autre identifiant");
            Assert.True(Account("http://autre.tv", "alice").Fingerprint != account, "autre serveur");

            // Playlist sans identifiant : hôte et chemin (« printf 'listes.tv/tv.m3u' | sha256sum »), jamais ses jetons
            const string list = "1873a8eaee278de8114f2e41431c038696080a3a2196d906e125bdce0a4febab";
            Assert.Equal(list, Link("https://www.listes.tv:8443/tv.m3u?token=abc").Fingerprint, "hôte et chemin");
            Assert.Equal(list, Link("http://listes.tv/tv.m3u?token=def#x").Fingerprint, "jeton renouvelé");
            Assert.True(Link("http://listes.tv/films.m3u").Fingerprint != list, "autre playlist du même site");
            Assert.Equal("demo", Source.Demo.Fingerprint, "démonstration");
        }

        /// <summary>Même abonnement à une autre adresse, même fournisseur, ou rien de commun.</summary>
        public static void TestSameSubscription()
        {
            var a = Account("http://hote.tv:8080", "alice");
            void Same(Source other, bool subscription, bool provider, string what)
            {
                Assert.Equal(subscription, a.SameSubscription(other), what + " : même abonnement");
                Assert.Equal(subscription, other?.SameSubscription(a) ?? false, what + " : dans l'autre sens");
                Assert.Equal(provider, a.SameProvider(other), what + " : même fournisseur");
            }
            Same(Account("https://neuf.tv", "alice"), true, true, "nouveau serveur");
            Same(Link("http://neuf.tv/liste.php?username=alice&password=secret"), true, true, "lien de playlist du même compte");
            Same(Account("http://neuf.tv", "alice", "autre"), false, true, "autre mot de passe");
            Same(Account("http://hote.tv", "bob"), false, true, "autre compte du même serveur");
            Same(Account("http://neuf.tv", "bob"), false, false, "autre compte");
            Same(Link("http://neuf.tv/tv.m3u"), false, false, "playlist sans compte");
            Same(Source.Demo, false, false, "démonstration");
            Same(null, false, false, "rien");
            // Sans mot de passe, deux comptes du même nom ne sont pas forcément le même abonnement
            Assert.False(Link("http://a.tv/x.php?username=alice").SameSubscription(Link("http://b.tv/x.php?username=alice")), "sans mot de passe");

            var list = Link("http://listes.tv/chez/moi.m3u?token=1");
            Assert.True(list.SameSubscription(Link("https://miroir.tv/chez/moi.m3u?token=2")), "même chemin, autre site");
            Assert.False(list.SameSubscription(Link("http://listes.tv/autre.m3u")), "autre playlist");
            Assert.True(list.SameProvider(Link("https://www.listes.tv/autre.m3u")), "autre playlist du même site");
            Assert.False(Link("http://a.tv/").SameSubscription(Link("http://b.tv/")), "sans chemin : rien ne les rapproche");
        }

        /// <summary>Changer de source ne mélange rien, et ses affaires reviennent avec elle (app relancée comprise).</summary>
        public static void TestLibraryPerSource()
        {
            string a = Account("http://a.tv", "alice").Fingerprint, b = Account("http://b.tv", "bob").Fingerprint;
            var lib = new LibraryData();
            Assert.True(lib.UseSource(a), "première source");
            Assert.False(lib.UseSource(a), "déjà en place");
            Assert.False(lib.UseSource(null), "aucune source : rien ne bouge");
            FillLibrary(lib, "A", 600);
            var shownA = Shown(lib);

            lib.UseSource(b);
            Assert.Equal(Shown(new LibraryData()), Shown(lib), "autre source : rien de la première");
            Assert.False(lib.IsFavorite("live:123"), "même identifiant, autre chaîne");
            Assert.False(lib.IsWatched("ep:1"), "même identifiant, autre épisode");
            FillLibrary(lib, "B", 900);
            var shownB = Shown(lib);
            Assert.True(shownA != shownB, "deux bibliothèques");

            lib = LibraryData.FromJson(lib.ToJson());
            Assert.Equal(b, lib.SourceId, "source en place relue");
            Assert.Equal(shownB, Shown(lib), "relue du disque");
            lib.UseSource(a);
            Assert.Equal(shownA, Shown(lib), "la première revient telle quelle");
            lib = LibraryData.FromJson(lib.ToJson());
            lib.UseSource(b);
            Assert.Equal(shownB, Shown(lib), "la seconde aussi");

            // Effacer ne concerne que la source en place
            lib.ClearHistory();
            lib.ClearFavorites();
            lib.UseSource(a);
            Assert.Equal(shownA, Shown(lib), "effacement limité à la source en place");
        }

        /// <summary>Mise à jour : ce qu'une version d'avant avait enregistré va à la source en place, la démonstration garde le sien.</summary>
        public static void TestLibraryFromOlderVersion()
        {
            var before = new LibraryData();
            FillLibrary(before, "A", 600);
            before.ToggleFavorite(Demo.Movies[0].Ref("Films"));
            before.AddHistory(Demo.Channels[0].Ref("Direct"));
            before.MarkWatched("demo:x");
            string Old(LibraryData lib) => lib.ToJson().Replace("\"adultMarked\":true,", "");
            var json = Old(before);
            Assert.False(json.Contains("\"source\"") || json.Contains("\"others\""), "fichier comme avant la 1.6.1");
            string a = Account("http://a.tv", "alice").Fingerprint;

            var lib = LibraryData.FromJson(json);
            Assert.Null(lib.SourceId, "pas encore rattachée");
            lib.UseSource(a);
            Assert.Seq(new[] { "Chaîne A" }, lib.Favorites.Select(f => f.Name), "favori rattaché à la source en place");
            Assert.True(lib.Resume("vod:7") != null && lib.IsWatched("ep:1") && lib.ContinueWatching().Count == 2, "reprise, « vu » et épisode suivant aussi");
            Assert.False(lib.AdultMarked, "marques « adulte » à vérifier");
            Assert.Seq(new[] { "ep:1", "ep:2", "vod:7" }, lib.ToMark().Select(r => r.Id).OrderBy(x => x, StringComparer.Ordinal), "contenus à vérifier");
            lib.UseSource(Source.DemoFingerprint);
            Assert.Seq(new[] { Demo.Movies[0].Id }, lib.Favorites.Select(f => f.Id), "favori de la démonstration");
            Assert.True(lib.IsWatched("demo:x") && lib.LastLiveId == Demo.Channels[0].Id && lib.AdultMarked, "le reste de la démonstration");

            // Démonstration en place à la mise à jour : le reste attend la première vraie source, même app relancée
            lib = LibraryData.FromJson(json);
            lib.UseSource(Source.DemoFingerprint);
            Assert.Seq(new[] { Demo.Movies[0].Id }, lib.Favorites.Select(f => f.Id), "démonstration seulement");
            lib = LibraryData.FromJson(lib.ToJson());
            lib.UseSource(a);
            Assert.Seq(new[] { "Chaîne A" }, lib.Favorites.Select(f => f.Name), "retrouvé avec la vraie source");
            Assert.False(lib.AdultMarked, "toujours à vérifier");

            // Une version plus ancienne relit la source en place : mêmes champs à la racine qu'avant
            var now = Json.ParseObject(lib.ToJson());
            Assert.Equal(1, now.Int("version"), "format");
            Assert.True(now.Arr("favorites").Count == 1 && now.Arr("history").Count > 0 && now.Obj("positions").Count == 1 && now.Arr("watched").Count == 1
                        && now.Arr("upNext").Count == 1, "champs d'avant");
        }

        /// <summary>Même abonnement, nouvelle adresse : tout suit, adresses enregistrées comprises.</summary>
        public static void TestLibraryFollowsNewAddress()
        {
            Source old = Account("http://a.tv:8080", "alice"), moved = Account("https://b.tv", "alice"), other = Account("http://c.tv", "bob");
            var lib = new LibraryData();
            lib.UseSource(old.Fingerprint);
            FillLibrary(lib, "A", 600);
            var shown = Shown(lib);
            lib.Relabel(old, moved);
            Assert.Equal(moved.Fingerprint, lib.SourceId, "nouvelle empreinte");
            Assert.False(lib.UseSource(moved.Fingerprint), "déjà en place");
            Assert.Equal(shown, Shown(lib), "tout a suivi");

            // Source retirée puis remise à une autre adresse, une autre ayant servi entre-temps
            lib.UseSource(other.Fingerprint);
            lib.Relabel(moved, old);
            lib.UseSource(old.Fingerprint);
            Assert.Equal(shown, Shown(lib), "suit aussi quand elle n'est plus en place");

            // Nouvelle adresse déjà connue : les deux se rejoignent, la reprise la plus récente gagne
            lib.UseSource(moved.Fingerprint);
            lib.ToggleFavorite(new ContentRef { Id = "live:5", Kind = ContentKind.Live, Name = "Autre" });
            lib.ToggleFavorite(new ContentRef { Id = "live:123", Kind = ContentKind.Live, Name = "Chaîne A" });
            lib.SavePosition(new ContentRef { Id = "vod:7", Kind = ContentKind.Movie }, 1200, 6000, Noon.AddDays(-1));
            lib.UseSource(old.Fingerprint);
            lib.Relabel(old, moved);
            Assert.Seq(new[] { "live:123", "live:5" }, lib.Favorites.Select(f => f.Id), "favoris réunis, sans doublon");
            Assert.Equal(600.0, lib.Resume("vod:7")?.Position, "reprise la plus récente");
            Assert.False(LibraryData.FromJson(lib.ToJson()).ToJson().Contains(old.Fingerprint), "l'ancienne empreinte a disparu");

            // Playlist : les adresses de l'ancien serveur passent au nouveau, les autres ne bougent pas
            Source list = Link("http://a.tv/tv.m3u?token=1"), mirror = Link("https://b.tv:8443/tv.m3u?token=2");
            lib = new LibraryData();
            lib.UseSource(list.Fingerprint);
            var film = new ContentRef { Id = Ids.FromUrl("http://a.tv/films/dune.mp4"), Kind = ContentKind.Movie, Name = "Dune", Url = "http://a.tv/films/dune.mp4", Image = "http://a.tv/dune.jpg" };
            lib.ToggleFavorite(film);
            lib.SavePosition(film, 700, 6000, Noon);
            lib.ToggleFavorite(new ContentRef { Id = "vod:8", Kind = ContentKind.Movie, Name = "Port", Url = "http://a.tv:8080/movie/u/p/8.mkv", Image = "http://images.example/8.jpg" });
            lib.ToggleFavorite(new ContentRef { Id = "vod:9", Kind = ContentKind.Movie, Name = "Ailleurs", Url = "http://cdn.example/movie/u/p/9.mkv" });
            lib.Relabel(list, mirror);
            Assert.Seq(new[] { "https://b.tv:8443/films/dune.mp4", "http://b.tv:8080/movie/u/p/8.mkv", "http://cdn.example/movie/u/p/9.mkv" },
                       lib.Favorites.OrderBy(f => f.Name == "Dune" ? 0 : f.Name == "Port" ? 1 : 2).Select(f => f.Url), "adresses");
            var newId = Ids.FromUrl("https://b.tv:8443/films/dune.mp4");
            Assert.True(lib.IsFavorite(newId) && lib.Resume(newId)?.Position == 700, "identifiant et reprise au nouveau serveur");
            Assert.Seq(new[] { "https://b.tv:8443/dune.jpg", "http://images.example/8.jpg" }, lib.Favorites.Where(f => f.Image != null).OrderBy(f => f.Name).Select(f => f.Image), "images");
        }

        /// <summary>Marque « adulte » et catégorie enregistrées avec le contenu, épisodes compris.</summary>
        public static void TestAdultMarkIsKept()
        {
            var movie = new Movie("vod:1", "1", "Film", null, null, null, "mp4", "12", isAdult: true);
            var series = new Series("3", "Série", null, null, null, null, "20", null, isAdult: true);
            var episode = new Episode("ep:4", "4", "Un", 1, 1, "mkv", null, null, null, null);
            var refs = new[]
            {
                movie.Ref("Action"), series.Ref("Drame"), episode.Ref(series.SeriesId, series.Name, null, series.IsAdult, series.CategoryId),
                new LiveChannel("live:5", "5", "Chaîne", null, "30", null, 1, isAdult: true).Ref("Divers"),
            };
            var lib = new LibraryData();
            foreach (var r in refs)
            {
                lib.ToggleFavorite(r);
                lib.AddHistory(r);
            }
            lib.SetUpNext(refs[2]);
            var back = LibraryData.FromJson(lib.ToJson());
            Assert.Seq(new[] { "12", "20", "20", "30" }, back.Favorites.OrderBy(f => f.CategoryId, StringComparer.Ordinal).Select(f => f.CategoryId), "catégories");
            Assert.True(back.Favorites.Concat(back.History).Concat(back.UpNext.Values).All(r => r.Adult), "marques relues");
            Assert.True(Movie.FromRef(back.Favorites.Single(f => f.Id == "vod:1")).IsAdult, "film refait d'après son favori");
            var again = Series.FromRef(back.Favorites.Single(f => f.Kind == ContentKind.Series));
            Assert.True(again.IsAdult && again.CategoryId == "20", "série refaite d'après son favori");
            Assert.False(new Movie("vod:2", "2", "Film", null, null, null, "mp4", "12").Ref("Action").Adult, "film ordinaire");
            Assert.False(lib.ToJson().Contains("\"adult\":false"), "rien d'écrit pour les autres");
            Assert.True(back.AdultMarked && back.ToMark().Count == 0, "rien à vérifier");
        }

        /// <summary>Catégories masquées retrouvées par leur nom si le nouveau serveur les a renumérotées.</summary>
        public static void TestHiddenCategoriesFollow()
        {
            var hidden = new Dictionary<string, string> { ["live:1"] = "Sports", ["live:2"] = "Films", ["live:3"] = "Disparue", ["live:4"] = "", ["vod:1"] = "Action" };
            var now = new List<Category> { new Category("1", "FR | SPORTS"), new Category("2", "Enfants"), new Category("7", "FILMS"), new Category("8", "UK | FILMS") };
            var next = HiddenCategories.Follow(hidden, ContentKind.Live, now);
            Assert.Seq(new[] { "live:1", "live:3", "live:4", "live:7", "live:8", "vod:1" }, next.Keys.OrderBy(k => k, StringComparer.Ordinal), "clés");
            Assert.Equal("Films", next["live:7"], "nom gardé");
            Assert.Seq(hidden.Keys.OrderBy(k => k, StringComparer.Ordinal), HiddenCategories.Follow(hidden, ContentKind.Live, new List<Category>()).Keys.OrderBy(k => k, StringComparer.Ordinal),
                       "aucune catégorie reçue : rien ne change");
        }
    }
}
