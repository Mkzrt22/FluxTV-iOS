using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FluxTV.Core;

namespace FluxTV.Tests
{
    /// <summary>Petit lanceur de tests sans dépendance : chaque méthode « Test… » est exécutée.</summary>
    static class Program
    {
        static int Main()
        {
            int ok = 0, failed = 0;
            foreach (var m in typeof(CoreTests).GetMethods(BindingFlags.Public | BindingFlags.Static).Where(m => m.Name.StartsWith("Test")))
            {
                try
                {
                    var result = m.Invoke(null, null);
                    if (result is Task t) t.GetAwaiter().GetResult();
                    ok++;
                    Console.WriteLine("✔ " + m.Name);
                }
                catch (Exception e)
                {
                    failed++;
                    var inner = e is TargetInvocationException tie ? tie.InnerException : e;
                    Console.WriteLine("✘ " + m.Name + " : " + inner?.Message);
                }
            }
            Console.WriteLine($"{ok + failed} tests, {failed} échec(s)");
            return failed == 0 ? 0 : 1;
        }
    }

    static class Assert
    {
        public static void Equal<T>(T expected, T actual, string what = null)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new Exception($"{what ?? "valeur"} : attendu « {expected} », obtenu « {actual} »");
        }

        public static void Seq<T>(IEnumerable<T> expected, IEnumerable<T> actual, string what = null)
        {
            var e = expected.ToList();
            var a = actual?.ToList() ?? new List<T>();
            if (!e.SequenceEqual(a))
                throw new Exception($"{what ?? "liste"} : attendu [{string.Join(", ", e)}], obtenu [{string.Join(", ", a)}]");
        }

        public static void True(bool v, string what) { if (!v) throw new Exception(what + " : attendu vrai"); }
        public static void False(bool v, string what) { if (v) throw new Exception(what + " : attendu faux"); }
        public static void Null(object v, string what) { if (v != null) throw new Exception(what + " : attendu null, obtenu « " + v + " »"); }

        public static void Throws(Action a, string what)
        {
            try { a(); }
            catch (Exception) { return; }
            throw new Exception(what + " : une erreur était attendue");
        }
    }

    public static partial class CoreTests
    {
        static string Fixture(string name) =>
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name), Encoding.UTF8);

        static byte[] FixtureBytes(string name) =>
            File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

        // ───────────────────────────── Noms ─────────────────────────────

        public static void TestChannelNames()
        {
            Assert.Equal("TF1", TextTools.CleanChannel("FR| TF1 FHD").Name);
            Assert.Seq(new[] { "FHD" }, TextTools.CleanChannel("FR| TF1 FHD").Badges);
            Assert.Equal("France 2", TextTools.CleanChannel("FR: France 2 HD").Name);
            Assert.Equal("CANAL+ SPORT", TextTools.CleanChannel("|FR| CANAL+ SPORT 4K").Name);
            Assert.Seq(new[] { "4K" }, TextTools.CleanChannel("|FR| CANAL+ SPORT 4K").Badges);
            Assert.Equal("M6", TextTools.CleanChannel("[FR] M6 ᴴᴰ").Name);
            Assert.Seq(new[] { "HD" }, TextTools.CleanChannel("[FR] M6 ᴴᴰ").Badges);
            Assert.Equal("Arte", TextTools.CleanChannel("FR - Arte").Name);
            Assert.Equal("TF1", TextTools.CleanChannel("TF1").Name);
            Assert.Equal("RMC: Story", TextTools.CleanChannel("RMC: Story").Name, "un nom avec « : » reste entier");
            Assert.Equal("HD1", TextTools.CleanChannel("HD1").Name);
            Assert.Equal("TV5 Monde", TextTools.CleanChannel("TV5 Monde").Name);
            Assert.Equal("BFM TV", TextTools.CleanChannel("FR ▎BFM TV HEVC").Name);
            Assert.Seq(new[] { "HEVC" }, TextTools.CleanChannel("FR ▎BFM TV HEVC").Badges);
            Assert.Equal("FHD", TextTools.CleanChannel("FHD").Name, "jamais de nom vide");
        }

        public static void TestTitles()
        {
            var dune = TextTools.CleanTitle("FR - Dune (2021) [MULTI]");
            Assert.Equal("Dune", dune.Name);
            Assert.Equal(2021, dune.Year);
            Assert.Seq(new[] { "MULTI" }, dune.Badges);
            Assert.Equal("Oppenheimer", TextTools.CleanTitle("Oppenheimer 4K").Name);
            Assert.Seq(new[] { "4K" }, TextTools.CleanTitle("Oppenheimer 4K").Badges);
            Assert.Equal("Blade Runner 2049", TextTools.CleanTitle("Blade Runner 2049").Name);
            Assert.Null(TextTools.CleanTitle("Blade Runner 2049").Year, "année");
            Assert.Equal("1917", TextTools.CleanTitle("1917 (2019)").Name);
            Assert.Equal(2019, TextTools.CleanTitle("1917 (2019)").Year);
            Assert.Equal("Le Parrain", TextTools.CleanTitle("Le Parrain - 1972").Name);
            Assert.Equal(1972, TextTools.CleanTitle("Le Parrain - 1972").Year);
            Assert.Seq(new[] { "VOSTFR" }, TextTools.CleanTitle("Amélie (VOSTFR)").Badges);
            Assert.Equal("Mission: Impossible", TextTools.CleanTitle("Mission: Impossible").Name);
        }

        public static void TestCategories()
        {
            Assert.Equal("Sports", TextTools.CleanCategory("FR | SPORTS"));
            Assert.Equal("Généralistes", TextTools.CleanCategory("FR| GÉNÉRALISTES"));
            Assert.Equal("Cinéma et Séries", TextTools.CleanCategory("|FR| CINÉMA ET SÉRIES"));
            Assert.Equal("RMC Sport", TextTools.CleanCategory("RMC SPORT"));
            Assert.Equal("Les Films", TextTools.CleanCategory("LES FILMS"));
            Assert.Equal("Documentaires", TextTools.CleanCategory("Documentaires"));
            Assert.Equal("TNT", TextTools.CleanCategory("TNT"));
            Assert.Equal("Action", TextTools.CleanCategory("VOD - ACTION"));
        }

        /// <summary>Listes brésiliennes : préfixes BR / BRASIL / PT-BR, rubriques CANAIS / FILMES, dublado / legendado / dual.</summary>
        public static void TestBrazilianNames()
        {
            void Channel(string raw, string name, params string[] badges)
            {
                var c = TextTools.CleanChannel(raw);
                Assert.Equal(name, c.Name, raw);
                Assert.Seq(badges, c.Badges, raw);
            }
            Channel("BR: GLOBO SP FHD", "GLOBO SP", "FHD");
            Channel("BR| GLOBO FHD", "GLOBO", "FHD");
            Channel("BRASIL | SBT HD", "SBT", "HD");
            Channel("BRA - RECORD TV", "RECORD TV");
            Channel("BRAZIL: BAND", "BAND");
            Channel("[BR] ESPN 2 FHD", "ESPN 2", "FHD");
            Channel("|BR| GLOBO", "GLOBO");
            Channel("PT-BR | SPORTV", "SPORTV");
            Channel("[PT-BR] SPORTV 2", "SPORTV 2");
            Channel("⭐ BR: GLOBO RJ ᶠᴴᴰ", "GLOBO RJ", "FHD");
            Channel("BR: TELECINE ACTION FHD [LEG]", "TELECINE ACTION", "FHD", "LEG");
            Channel("BR: TNT DUBLADO", "TNT", "DUB");
            Channel("BR: TV BRASIL", "TV BRASIL");
            Channel("BR: CANAL BRASIL HD", "CANAL BRASIL", "HD");
            Channel("CANAL BRASIL", "CANAL BRASIL");

            void Title(string raw, string name, int? year, params string[] badges)
            {
                var t = TextTools.CleanTitle(raw);
                Assert.Equal(name, t.Name, raw);
                Assert.Equal(year, t.Year, raw + " (année)");
                Assert.Seq(badges, t.Badges, raw);
            }
            Title("Duna: Parte Dois (2024) [DUB]", "Duna: Parte Dois", 2024, "DUB");
            Title("Oppenheimer (2023) - Legendado", "Oppenheimer", 2023, "LEG");
            Title("BR | Velozes e Furiosos 10 4K Dual Áudio", "Velozes e Furiosos 10", null, "4K", "DUAL");
            Title("Divertida Mente 2 (Dual Áudio)", "Divertida Mente 2", null, "DUAL");
            Title("A Freira 2 - Legendado - 2023", "A Freira 2", 2023, "LEG");
            Title("Tropa de Elite (2007)", "Tropa de Elite", 2007);
            Title("Brazil (1985)", "Brazil", 1985);

            Assert.Equal("Ação", TextTools.CleanCategory("FILMES | AÇÃO"));
            Assert.Equal("Comédia", TextTools.CleanCategory("FILMES: COMÉDIA"));
            Assert.Equal("Esportes", TextTools.CleanCategory("CANAIS | ESPORTES"));
            Assert.Equal("Canais Abertos", TextTools.CleanCategory("BR | CANAIS ABERTOS"));
            Assert.Equal("Ficção Científica", TextTools.CleanCategory("|BR| FILMES | FICÇÃO CIENTÍFICA"));
            Assert.Equal("Globo", TextTools.CleanCategory("⭐ CANAIS | GLOBO"));
            Assert.Equal("Netflix", TextTools.CleanCategory("Séries | Netflix"));
            Assert.Equal("Doramas", TextTools.CleanCategory("SÉRIES | DORAMAS"));
            Assert.Equal("Canais do Brasil", TextTools.CleanCategory("CANAIS DO BRASIL"));
            Assert.Equal("Filmes e Séries", TextTools.CleanCategory("FILMES E SÉRIES"));
            Assert.Equal("Notícias 24H", TextTools.CleanCategory("BRASIL | NOTÍCIAS 24H"));
            Assert.Equal("Filmes", TextTools.CleanCategory("FILMES"));
            Assert.Equal("AS Monaco TV", TextTools.CleanCategory("AS MONACO TV"), "un sigle court reste en capitales");

            Assert.True(TextTools.IsAdult("CANAIS | ADULTOS"), "CANAIS | ADULTOS");
            Assert.True(TextTools.IsAdult("ADULTOS +18"), "ADULTOS +18");
            Assert.True(TextTools.IsAdult("FILMES +18"), "FILMES +18");
            Assert.False(TextTools.IsAdult("Sexta-Feira 13"), "Sexta-Feira 13 (vendredi 13)");
            Assert.False(TextTools.IsAdult("CANAIS | ESPORTES"), "CANAIS | ESPORTES");
        }

        public static void TestAdultAndSearch()
        {
            Assert.True(TextTools.IsAdult("XXX ADULTES"), "XXX ADULTES");
            Assert.True(TextTools.IsAdult("Adult 18+"), "Adult 18+");
            Assert.False(TextTools.IsAdult("Sports"), "Sports");
            Assert.False(TextTools.IsAdult("Essex TV"), "Essex TV");
            Assert.Equal("les miserables", TextTools.Fold("Les Misérables"));
            Assert.True(TextTools.Matches("Les Misérables", TextTools.QueryWords("misera les")), "recherche");
            Assert.False(TextTools.Matches("Les Misérables", TextTools.QueryWords("dune")), "recherche négative");
            Assert.True(TextTools.FrenchCompare("Eau", "Été") < 0, "Eau < Été");
            Assert.True(TextTools.FrenchCompare("Été", "Fargo") < 0, "Été < Fargo");
            Assert.True(TextTools.FrenchCompare("Épisode 2", "Épisode 10") < 0, "Épisode 2 < Épisode 10");
        }

        // ───────────────────────────── Xtream ─────────────────────────────

        public static void TestServerNormalization()
        {
            Assert.Equal("http://srv.example:8080", XtreamAccount.NormalizeServer("srv.example:8080"));
            Assert.Equal("http://srv.example:8080", XtreamAccount.NormalizeServer("http://srv.example:8080/"));
            Assert.Equal("https://srv.example", XtreamAccount.NormalizeServer("https://srv.example/player_api.php?username=a"));
            Assert.Equal("http://srv.example:80/iptv", XtreamAccount.NormalizeServer(" http://srv.example:80/iptv/get.php "));
        }

        public static void TestPlaylistLinkBecomesAccount()
        {
            var a = XtreamAccount.FromPlaylistUrl("http://srv.example:8080/get.php?username=kev&password=s3cr%2Bt&type=m3u_plus&output=ts");
            Assert.True(a != null, "compte reconnu");
            Assert.Equal("http://srv.example:8080", a.Server);
            Assert.Equal("kev", a.Username);
            Assert.Equal("s3cr+t", a.Password);
            Assert.Null(XtreamAccount.FromPlaylistUrl("http://cdn.example/list.m3u"), "playlist ordinaire");
        }

        public static void TestUrls()
        {
            var a = new XtreamAccount("http://srv.example:8080", "kev in", "p+w/d");
            Assert.Equal("http://srv.example:8080/live/kev%20in/p%2Bw%2Fd/101.ts", a.LiveUrl("101", "ts"));
            Assert.Equal("http://srv.example:8080/movie/kev%20in/p%2Bw%2Fd/5001.mkv", a.MovieUrl("5001", "mkv"));
            Assert.Equal("http://srv.example:8080/series/kev%20in/p%2Bw%2Fd/801.mkv", a.EpisodeUrl("801", ""));
            var api = a.ApiUrl("get_vod_streams", ("category_id", "20"));
            Assert.True(api.StartsWith("http://srv.example:8080/player_api.php?username=kev%20in&password=p%2Bw%2Fd&action=get_vod_streams"), api);
            Assert.True(api.EndsWith("&category_id=20"), api);
            var ts = a.TimeshiftUrl("101", DateTimeOffset.FromUnixTimeSeconds(1760000000), 60, TimeSpan.FromHours(2));
            Assert.Equal("http://srv.example:8080/timeshift/kev%20in/p%2Bw%2Fd/60/2025-10-09:10-53/101.ts", ts);
        }

        public static void TestAccount()
        {
            var info = XtreamParse.Account(Fixture("account.json"));
            Assert.True(info.IsActive, "compte actif");
            Assert.Equal(1, info.MaxConnections);
            Assert.Equal("Europe/Paris", info.ServerTimeZone);
            Assert.Equal("m3u8", info.LiveExtension, "HLS autorisé : préféré sur Xbox");
            Assert.Equal(10, info.DaysLeft(DateTimeOffset.FromUnixTimeSeconds(1893456000 - 86400 * 10)));
            Assert.Throws(() => XtreamParse.Account("[]"), "réponse inattendue");
        }

        public static void TestCategoriesAndLive()
        {
            var cats = XtreamParse.Categories(Fixture("live_categories.json"));
            Assert.Seq(new[] { "10", "11", "12" }, cats.Select(c => c.Id));
            Assert.Seq(new[] { "Généralistes", "Sports", "XXX Adultes" }, cats.Select(c => c.Name));
            Assert.Seq(new[] { false, false, true }, cats.Select(c => c.IsAdult));

            var live = XtreamParse.LiveStreams(Fixture("live_streams.json"));
            Assert.Seq(new[] { "live:101", "live:102", "live:103", "live:104" }, live.Select(c => c.Id));
            Assert.Equal("TF1", live[0].Name);
            Assert.Seq(new[] { "FHD" }, live[0].Badges);
            Assert.Equal(7, live[0].ArchiveDays);
            Assert.Equal("TF1.fr", live[0].TvgId);
            Assert.Equal(2, live[1].Num);
            Assert.Equal("France 2", live[1].Name);
            Assert.Null(live[1].Logo, "logo vide");
            Assert.Null(live[1].TvgId, "tvg-id vide");
            Assert.Equal("10", live[1].CategoryId);
            Assert.Equal("CANAL+ SPORT", live[2].Name);
            Assert.Equal("BeIN SPORTS 1", live[3].Name);
        }

        public static void TestMovies()
        {
            var m = XtreamParse.VodStreams(Fixture("vod_streams.json"));
            Assert.Equal(3, m.Count);
            Assert.Equal("Dune", m[0].Name);
            Assert.Equal(2021, m[0].Year);
            Assert.Equal("mkv", m[0].Ext);
            Assert.Equal(7.9, m[0].Rating);
            Assert.Equal(2023, m[1].Year);
            Assert.Null(m[1].Poster, "affiche vide");
            Assert.Equal("mp4", m[1].Ext);
            Assert.Equal(8.3, m[1].Rating);
            Assert.Null(m[2].Rating, "note");
            Assert.Equal("mp4", m[2].Ext);
            Assert.Equal("Blade Runner 2049", m[2].Name);
        }

        public static void TestSeriesInfoObject()
        {
            var d = XtreamParse.SeriesInfo(Fixture("series_info_object.json"));
            Assert.Seq(new[] { 1, 2 }, d.SeasonNumbers);
            Assert.Seq(new[] { "Le Phare", "Marée basse" }, d.Seasons[1].Select(e => e.Title));
            Assert.Seq(new[] { 1, 2 }, d.Seasons[1].Select(e => e.Number));
            Assert.Equal("Retour", d.Seasons[2][0].Title);
            Assert.Equal(2700, d.Seasons[2][0].DurationSecs);
            Assert.Equal(2650, d.Seasons[1].Last().DurationSecs);
            Assert.Equal("http://img.example/b1.jpg", d.Backdrop);
            Assert.Equal(2023, d.Year);
            Assert.Equal(8.2, d.Rating);
            Assert.Seq(new[] { "ep:801", "ep:802", "ep:902" }, d.AllEpisodes.Select(e => e.Id));
        }

        public static void TestSeriesInfoArray()
        {
            var d = XtreamParse.SeriesInfo(Fixture("series_info_array.json"));
            Assert.Seq(new[] { 1, 2 }, d.SeasonNumbers);
            Assert.Equal(1, d.Seasons[2][0].Number);
            Assert.Equal("http://img.example/x.jpg", d.Backdrop);
        }

        public static void TestShortEpg()
        {
            var list = XtreamParse.EpgListings(Fixture("short_epg.json"));
            Assert.Seq(new[] { "Le Journal de 20 h", "Film" }, list.Select(p => p.Title));
            Assert.Equal("L'actualité", list[0].Desc);
            Assert.True(list[0].HasArchive, "replay");
            var nn = Programme.NowNext(list, DateTimeOffset.FromUnixTimeSeconds(1760001000));
            Assert.Equal("Le Journal de 20 h", nn.Now?.Title);
            Assert.Equal("Film", nn.Next?.Title);
            Assert.True(Math.Abs(list[0].Progress(DateTimeOffset.FromUnixTimeSeconds(1760001800)) - 0.5) < 0.001, "avancement");
            var before = Programme.NowNext(list, DateTimeOffset.FromUnixTimeSeconds(1759990000));
            Assert.Null(before.Now, "rien en cours");
            Assert.Equal("Le Journal de 20 h", before.Next?.Title);
        }

        public static void TestHelpers()
        {
            Assert.Equal(6730, XtreamParse.ParseDuration("01:52:10"));
            Assert.Equal(6720, XtreamParse.ParseDuration("112 min"));
            Assert.Equal(6730, XtreamParse.ParseDuration("6730"));
            Assert.Equal("dQw4w9WgXcQ", XtreamParse.YoutubeId("https://www.youtube.com/watch?v=dQw4w9WgXcQ"));
            Assert.Equal("dQw4w9WgXcQ", XtreamParse.YoutubeId("dQw4w9WgXcQ"));
            Assert.Equal("Les Disparus", XtreamParse.CleanEpisodeTitle("Brumes - S01E03 - Les Disparus"));
        }

        // ───────────────────────────── JSON ─────────────────────────────

        public static void TestJson()
        {
            var o = Json.ParseObject("{\"a\":\"x\\u00e9\\n\",\"b\":12,\"c\":1.5,\"d\":null,\"e\":true,\"f\":[1,\"2\"],\"g\":{\"h\":\"\"},\"i\":\"null\"}");
            Assert.Equal("xé", o.Str("a"));
            Assert.Equal(12, o.Int("b"));
            Assert.Equal("12", o.Str("b"));
            Assert.Equal(1.5, o.Dbl("c"));
            Assert.Null(o.Str("d"), "null");
            Assert.True(o.Flag("e"), "true");
            Assert.Equal(2, o.Arr("f").Count);
            Assert.Null(o.Obj("g").Str("h"), "texte vide");
            Assert.Null(o.Str("i"), "\"null\"");
            Assert.Null(Json.Parse("{\"a\":"), "JSON tronqué");
            var count = 0;
            Json.EachObject("[{\"x\":1},{\"x\":2},3,{\"x\":4}]", _ => count++);
            Assert.Equal(3, count);
            Assert.Equal("\"a\\\"b\\\\c\\n\"", Json.Quote("a\"b\\c\n"));
        }

        // ───────────────────────────── M3U ─────────────────────────────

        public static void TestM3UParse()
        {
            var (entries, epg) = M3U.Parse(Fixture("playlist.m3u"));
            Assert.Equal("http://epg.example/guide.xml.gz,http://other.example/e.xml", epg, "toutes les adresses de guide");
            Assert.Equal(8, entries.Count);
            Assert.Equal("Canal+ Sport, HD", entries[1].Name);
            Assert.Equal("MonLecteur/1.0", entries[1].UserAgent);
            Assert.Equal("Autres", entries[7].Group);
        }

        public static void TestM3UCatalog()
        {
            var cat = M3U.Catalog(Fixture("playlist.m3u"));
            Assert.Seq(new[] { "live:101", "live:202", cat.Live.Last().Id }, cat.Live.Select(c => c.Id));
            Assert.Equal("TF1", cat.Live[0].Name);
            Assert.Seq(new[] { "HD" }, cat.Live[0].Badges);
            Assert.Seq(new[] { "Généralistes", "Sport", "Autres" }, cat.LiveCategories.Select(c => c.Name));
            Assert.Equal("vod:5001", cat.Movies[0].Id);
            Assert.Equal(2, cat.Movies.Count);
            Assert.Equal("mp4", cat.Movies[1].Ext);
            Assert.Equal(2, cat.Series.Count);
            var brumes = cat.Series[0];
            Assert.Equal("Brumes", brumes.Name);
            var d = M3U.Details(brumes);
            Assert.Seq(new[] { 1, 2 }, d.AllEpisodes.Select(e => e.Number));
            Assert.Equal("Marée basse", d.AllEpisodes.Last().Title);
            Assert.Equal("Autre Série", cat.Series[1].Name);
        }

        public static void TestAttributes()
        {
            var a = M3U.Attributes("#EXTINF:-1 tvg-id=\"a=b\" tvg-logo=\"http://x/y.png\" group-title=\"\",Nom");
            Assert.Equal("a=b", a["tvg-id"]);
            Assert.Equal("http://x/y.png", a["tvg-logo"]);
            Assert.Equal("", a["group-title"]);
        }

        public static void TestIds()
        {
            Assert.Equal("live:123", Ids.FromUrl("http://h:8080/live/u/p/123.ts"));
            Assert.Equal("vod:456", Ids.FromUrl("http://h:8080/movie/u/p/456.mkv?x=1"));
            Assert.Equal("ep:789", Ids.FromUrl("http://h:8080/series/u/p/789.mp4"));
            Assert.Equal("live:321", Ids.FromUrl("http://h:8080/u/p/321"));
            Assert.True(Ids.FromUrl("http://cdn/x/y.m3u8").StartsWith("u:"), "empreinte");
            Assert.Equal(Ids.FromUrl("http://cdn/x/y.m3u8"), Ids.FromUrl("http://cdn/x/y.m3u8"));
            Assert.Equal("456", Ids.NumericPart("vod:456"));
            Assert.Null(Ids.NumericPart("u:abc"), "pas numérique");
        }

        // ───────────────────────────── Guide XMLTV ─────────────────────────────

        public static void TestXmlTv()
        {
            var now = XmlTv.Date("20261022183000 +0200").Value;
            var map = XmlTv.Parse(FixtureBytes("guide.xml"), new HashSet<string> { "TF1.fr" }, now);
            Assert.Seq(new[] { "tf1.fr" }, map.Keys.OrderBy(k => k));
            Assert.Seq(new[] { "Le 18 h", "Jeu & Quiz" }, map["tf1.fr"].Select(p => p.Title));
            Assert.Equal("Infos.", map["tf1.fr"][0].Desc);
            Assert.Equal(XmlTv.Date("20261022160000 +0000"), XmlTv.Date("20261022180000 +0200"));
            Assert.Equal(XmlTv.Date("20261022160000 +0000"), XmlTv.Date("20261022160000"));
            Assert.Null(XmlTv.Date("2026"), "date incomplète");
        }

        // ───────────────────────────── Bibliothèque ─────────────────────────────

        static readonly ContentRef MovieRef = new ContentRef { Id = "vod:1", Kind = ContentKind.Movie, Name = "Dune" };
        static readonly ContentRef LiveRef = new ContentRef { Id = "live:1", Kind = ContentKind.Live, Name = "TF1" };
        /// <summary>Réglages : effacer l'historique garde les favoris ; effacer les favoris et les « vus ».</summary>
        public static void TestClearLibrary()
        {
            var lib = new LibraryData();
            var film = new ContentRef { Id = "vod:1", Kind = ContentKind.Movie, Name = "Dune" };
            var chaine = new ContentRef { Id = "live:2", Kind = ContentKind.Live, Name = "TF1" };
            lib.ToggleFavorite(film);
            lib.AddHistory(chaine);
            lib.AddHistory(film);
            lib.SavePosition(film, 600, 6000, DateTimeOffset.UtcNow);
            lib.MarkWatched("vod:9");
            lib.ClearHistory();
            Assert.Equal(0, lib.History.Count, "historique vide");
            Assert.Null(lib.Resume("vod:1"), "reprise oubliée");
            Assert.Null(lib.LastLiveId, "dernière chaîne oubliée");
            Assert.True(lib.IsFavorite("vod:1"), "favori gardé");
            Assert.True(lib.IsWatched("vod:9"), "vu gardé");
            lib.ClearWatched();
            lib.ClearFavorites();
            Assert.False(lib.IsFavorite("vod:1"), "favori oublié");
            Assert.False(lib.IsWatched("vod:9"), "vu oublié");
            Assert.True(LibraryData.FromJson(lib.ToJson()).Favorites.Count == 0, "relu vide");
        }


        public static void TestFavorites()
        {
            var lib = new LibraryData();
            Assert.True(lib.ToggleFavorite(MovieRef), "ajouté");
            Assert.True(lib.IsFavorite("vod:1"), "favori");
            lib.ToggleFavorite(LiveRef);
            Assert.False(lib.ToggleFavorite(MovieRef), "retiré");
            Assert.Equal(1, lib.FavoritesOf(ContentKind.Live).Count);
        }

        public static void TestResumeAndWatched()
        {
            var lib = new LibraryData();
            var now = DateTimeOffset.UtcNow;
            lib.AddHistory(MovieRef);
            Assert.False(lib.SavePosition(MovieRef, 10, 6000, now), "pas fini");
            Assert.Null(lib.Resume("vod:1"), "pas de reprise avant 15 s");
            lib.SavePosition(MovieRef, 1200, 6000, now);
            Assert.Equal(1200.0, lib.Resume("vod:1")?.Position);
            Assert.Seq(new[] { "vod:1" }, lib.ContinueWatching().Select(r => r.Id));
            Assert.True(lib.SavePosition(MovieRef, 5800, 6000, now), "fini");
            Assert.True(lib.IsWatched("vod:1"), "vu");
            Assert.Null(lib.Resume("vod:1"), "reprise effacée");
            Assert.Equal(0, lib.ContinueWatching().Count);
            Assert.False(lib.SavePosition(LiveRef, 500, 0, now), "pas de reprise du direct");
        }

        public static void TestHistoryKeepsOneEpisodePerSeries()
        {
            var lib = new LibraryData();
            lib.AddHistory(new ContentRef { Id = "ep:1", Kind = ContentKind.Episode, Name = "S01E01", SeriesId = "9" });
            lib.AddHistory(LiveRef);
            lib.AddHistory(new ContentRef { Id = "ep:2", Kind = ContentKind.Episode, Name = "S01E02", SeriesId = "9" });
            Assert.Seq(new[] { "ep:2", "live:1" }, lib.History.Select(h => h.Id));
            Assert.Equal("live:1", lib.LastLiveId);
            Assert.Seq(new[] { "live:1" }, lib.RecentLive().Select(h => h.Id));
        }

        public static void TestNextEpisode()
        {
            var eps = Enumerable.Range(1, 3).Select(i => new Episode("ep:" + i, "" + i, "E" + i, 1, i, "mkv", null, null, null, null)).ToList();
            var lib = new LibraryData();
            Assert.Equal("ep:1", lib.NextEpisode(eps)?.Episode.Id);
            lib.MarkWatched("ep:1");
            Assert.Equal("ep:2", lib.NextEpisode(eps)?.Episode.Id);
            lib.SavePosition(new ContentRef { Id = "ep:3", Kind = ContentKind.Episode, Name = "E3" }, 300, 2400, DateTimeOffset.UtcNow);
            Assert.Equal("ep:3", lib.NextEpisode(eps)?.Episode.Id);
            Assert.Equal(300.0, lib.NextEpisode(eps)?.Resume?.Position);
        }

        public static void TestLibraryFileRoundTrip()
        {
            var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
            var file = new LibraryFile(Path.Combine(dir, "library.json"));
            var lib = new LibraryData();
            lib.ToggleFavorite(MovieRef);
            lib.AddHistory(new ContentRef { Id = "ep:7", Kind = ContentKind.Episode, Name = "S01E07 · « Titre »", SeriesId = "9", Season = 1, Episode = 7 });
            lib.SavePosition(MovieRef, 600, 6000, DateTimeOffset.FromUnixTimeSeconds(1760000000));
            lib.MarkWatched("ep:1");
            file.Save(lib);
            var back = file.Load();
            Assert.Equal(lib.ToJson(), back.ToJson(), "relu à l'identique");
            Assert.Equal(7, back.History[0].Episode);
            Assert.Equal(ContentKind.Episode, back.History[0].Kind);
            Directory.Delete(dir, true);
        }

        // ───────────────────────────── Sources, lecture, démo ─────────────────────────────

        public static void TestPlaybackUrlsAndSources()
        {
            var source = Source.Xtream(new XtreamAccount("http://h:8080", "u", "p"));
            var ep = new ContentRef { Id = "ep:801", Kind = ContentKind.Episode, Name = "x", Ext = "mp4" };
            Assert.Equal("http://h:8080/series/u/p/801.mp4", PlaybackResolver.Url(ep, source));
            var live = new ContentRef { Id = "live:101", Kind = ContentKind.Live, Name = "TF1" };
            Assert.Equal("http://h:8080/live/u/p/101.m3u8", PlaybackResolver.Url(live, source));
            Assert.Equal("http://h:8080/live/u/p/101.ts", PlaybackResolver.Url(live, source, "ts"));
            var m3u = new ContentRef { Id = "u:1", Kind = ContentKind.Live, Name = "x", Url = "http://cdn/x.m3u8" };
            Assert.Equal("http://cdn/x.m3u8", PlaybackResolver.Url(m3u, Source.Demo));
            Assert.True(Source.Demo.CacheKey != source.CacheKey, "caches séparés");
            Assert.False(source.CacheKey.Contains("u"), "aucun identifiant dans le nom du cache");
            Assert.True(Source.FromJson(source.ToJson()).Equals(source), "source relue");
            Assert.True(Source.FromJson(Source.Playlist("http://x/l.m3u", "").ToJson()).Equals(Source.Playlist("http://x/l.m3u", null)), "playlist relue");
            Assert.True(ReferenceEquals(Source.FromJson("{\"kind\":\"demo\"}"), Source.Demo), "démo relue");
        }

        public static void TestFavoriteSeriesKeepsItsId()
        {
            var xtream = new Series("42", "FR - Dark", null, null, null, null, "1", null);
            Assert.Equal("ser:42", xtream.Id);
            var restored = Series.FromRef(xtream.Ref("Séries"));
            Assert.Equal("ser:42", restored.Id);
            Assert.Equal("42", restored.SeriesId);
            Assert.Equal("Dark", restored.Name);
            var demo = Demo.SeriesList[0];
            Assert.Equal(demo.Id, Series.FromRef(demo.Ref(null)).Id);
        }

        public static async Task TestRepositoryDemo()
        {
            var repo = new Repository(Source.Demo, Path.GetTempPath());
            var live = await repo.LiveAsync();
            Assert.Equal(Demo.Channels.Count, live.Channels.Count, "chaînes de la démo");
            Assert.True(live.Channels.TrueForAll(c => !c.Url.Contains("apple.com")), "démo sans flux Apple");
            var cats = await repo.VodCategoriesAsync();
            var movies = await repo.MoviesAsync(cats[0].Id);
            Assert.Equal(8, movies.Count, "« Films récents » de la démo");
            var info = await repo.MovieInfoAsync(movies[0]);
            Assert.True(info?.Plot != null, "résumé");
            var series = await repo.AllSeriesAsync();
            var d = await repo.SeriesDetailsAsync(series[0]);
            Assert.Equal(8, d.AllEpisodes.Count, "épisodes de « Open Movies »");
            var p = await repo.ProgrammesAsync(live.Channels[0]);
            Assert.True(Programme.NowNext(p, DateTimeOffset.UtcNow).Now != null, "programme en cours");
        }

        // ───────────────────────────── Robustesse (1.3.1) ─────────────────────────────

        static byte[] Gzipped(byte[] data)
        {
            using (var output = new MemoryStream())
            {
                using (var zip = new System.IO.Compression.GZipStream(output, System.IO.Compression.CompressionMode.Compress))
                    zip.Write(data, 0, data.Length);
                return output.ToArray();
            }
        }

        static string TempDir()
        {
            var dir = Path.Combine(Path.GetTempPath(), "fluxtv-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        public static void TestM3UKodiOptionsAndBom()
        {
            var (url, ua) = M3U.SplitUrlOptions("http://cdn.example/a.m3u8|User-Agent=VLC%2F3.0&Referer=http://x/");
            Assert.Equal("http://cdn.example/a.m3u8", url);
            Assert.Equal("VLC/3.0", ua);
            Assert.Equal("http://cdn.example/a.m3u8", M3U.SplitUrlOptions("http://cdn.example/a.m3u8|Referer=http://x/").Url);
            Assert.Null(M3U.SplitUrlOptions("http://cdn.example/a.m3u8|Referer=http://x/").UserAgent, "pas d'agent demandé");
            // Une barre qui n'annonce pas d'options reste dans l'adresse
            Assert.Equal("http://cdn.example/a|b.m3u8", M3U.SplitUrlOptions("http://cdn.example/a|b.m3u8").Url);
            Assert.Equal("rtmp://x/y|z=1", M3U.SplitUrlOptions("rtmp://x/y|z=1").Url);

            var text = "\uFEFF#EXTM3U x-tvg-url=\"http://epg.example/g.xml\"\r\n" +
                       "#EXTINF:-1 tvg-id=\"A\",Une\r\nhttp://cdn.example/1.m3u8|User-Agent=Kodi+Lecteur\r\n" +
                       "#EXTINF:-1,Deux\n#EXTVLCOPT:http-user-agent=VLC\nhttp://cdn.example/2.m3u8|User-Agent=Autre\n";
            var (entries, epg) = M3U.Parse(text);
            Assert.Equal("http://epg.example/g.xml", epg, "guide annoncé malgré le BOM");
            Assert.Seq(new[] { "http://cdn.example/1.m3u8", "http://cdn.example/2.m3u8" }, entries.Select(e => e.Url));
            // #EXTVLCOPT garde la priorité sur l'option collée à l'adresse
            Assert.Seq(new[] { "Kodi Lecteur", "VLC" }, entries.Select(e => e.UserAgent));
            // Même résultat quand la playlist est lue en flux
            using (var reader = new StringReader(text))
                Assert.Equal(2, M3U.Catalog(reader).Live.Count);
        }

        public static void TestPlaylistFileGzipAndBom()
        {
            var dir = TempDir();
            try
            {
                var text = "#EXTM3U\n#EXTINF:-1 group-title=\"Été\",Chaîne Une\nhttp://cdn.example/1.m3u8\n";
                var withBom = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes(text)).ToArray();
                var plain = Path.Combine(dir, "a.m3u");
                var packed = Path.Combine(dir, "b.m3u");
                File.WriteAllBytes(plain, withBom);
                File.WriteAllBytes(packed, Gzipped(withBom));
                foreach (var file in new[] { plain, packed })
                    using (var reader = Gzip.OpenText(file))
                    {
                        var cat = M3U.Catalog(reader);
                        Assert.Equal("Chaîne Une", cat.Live.Single().Name);
                        Assert.Equal("Été", cat.LiveCategories.Single().Name);
                    }
            }
            finally { Directory.Delete(dir, true); }
        }

        public static void TestXmlTvIdsIgnoreCaseAndStreams()
        {
            var now = XmlTv.Date("20261022183000 +0200").Value;
            // « tf1.FR » dans la playlist, « TF1.fr » dans le guide : la même chaîne
            var wanted = new HashSet<string> { " tf1.FR " };
            var map = XmlTv.Parse(FixtureBytes("guide.xml"), wanted, now);
            Assert.Seq(new[] { "tf1.fr" }, map.Keys);
            Assert.Equal(2, map[XmlTv.Key("TF1.fr")].Count);
            Assert.Equal(2, XmlTv.Parse(Gzipped(FixtureBytes("guide.xml")), wanted, now)["tf1.fr"].Count);

            var dir = TempDir();
            try
            {
                var gz = Path.Combine(dir, "guide.xml.gz");
                File.WriteAllBytes(gz, Gzipped(FixtureBytes("guide.xml")));
                Assert.Equal(2, XmlTv.ParseFile(gz, wanted, now)["tf1.fr"].Count);
                var plain = Path.Combine(dir, "guide.xml");
                File.WriteAllBytes(plain, FixtureBytes("guide.xml"));
                Assert.Equal(2, XmlTv.ParseFile(plain, wanted, now)["tf1.fr"].Count);
                // Fichier coupé en route ou absent : pas d'erreur, ce qui a été lu est gardé
                var all = File.ReadAllBytes(gz);
                var cut = Path.Combine(dir, "coupe.xml.gz");
                File.WriteAllBytes(cut, all.Take(all.Length / 2).ToArray());
                XmlTv.ParseFile(cut, wanted, now);
                Assert.Equal(0, XmlTv.ParseFile(Path.Combine(dir, "absent.xml"), wanted, now).Count);
            }
            finally { Directory.Delete(dir, true); }
        }

        public static void TestJsonFalseMeansNothing()
        {
            var o = Json.ParseObject("{\"a\":false,\"b\":true,\"n\":0,\"t\":\"x\"}");
            Assert.Null(o.Str("a"), "false");
            Assert.Equal("1", o.Str("b"));
            Assert.Equal("0", o.Str("n"));
            Assert.False(o.Flag("a"), "drapeau faux");
            Assert.True(o.Flag("b"), "drapeau vrai");
            // Panels qui envoient « false » à la place d'un logo ou d'un identifiant de guide
            var live = XtreamParse.LiveStreams("[{\"stream_id\":5,\"name\":\"Une\",\"stream_icon\":false,\"epg_channel_id\":false,\"tv_archive\":false,\"num\":false}]");
            Assert.Equal("Une", live.Single().Name);
            Assert.Null(live[0].Logo, "logo");
            Assert.Null(live[0].TvgId, "identifiant du guide");
            Assert.Equal(0, live[0].ArchiveDays);
            Assert.Equal(0, live[0].Num);
        }

        public static void TestResumePositionsAreCapped()
        {
            var lib = new LibraryData();
            var t0 = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
            int total = LibraryData.PositionsMax + 120;
            for (int i = 0; i < total; i++)
                lib.SavePosition(new ContentRef { Id = "vod:" + i, Kind = ContentKind.Movie, Name = "Film " + i }, 120, 0, t0.AddMinutes(i));
            Assert.True(lib.Positions.Count <= LibraryData.PositionsMax, "plafond respecté");
            Assert.True(lib.Positions.Count >= LibraryData.PositionsMax - 60, "pas de purge excessive");
            Assert.True(lib.Resume("vod:" + (total - 1)) != null, "la plus récente reste");
            Assert.Null(lib.Resume("vod:0"), "la plus ancienne part");
        }

        /// <summary>
        /// Playlist et guide servis par un petit serveur local : téléchargement vers le disque, lecture en
        /// flux, et surtout une page d'erreur qui ne remplace jamais une playlist qui marche.
        /// </summary>
        public static async Task TestPlaylistAndGuideOverHttp()
        {
            int port;
            {
                var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
                probe.Start();
                port = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port;
                probe.Stop();
            }
            var prefix = "http://127.0.0.1:" + port + "/";
            var listener = new System.Net.HttpListener();
            listener.Prefixes.Add(prefix);
            try { listener.Start(); }
            catch (System.Net.HttpListenerException e)
            {
                Console.WriteLine("  (serveur local indisponible ici, essai ignoré : " + e.Message + ")");
                return;
            }
            var now = DateTimeOffset.UtcNow;
            string Stamp(DateTimeOffset d) => d.ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture) + " +0000";
            var guide = Encoding.UTF8.GetBytes(
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?><tv>" +
                "<programme start=\"" + Stamp(now.AddMinutes(-30)) + "\" stop=\"" + Stamp(now.AddMinutes(30)) + "\" channel=\"TF1.fr\"><title>En cours</title></programme>" +
                "</tv>");
            string playlistBody = "\uFEFF#EXTM3U\n#EXTINF:-1 tvg-id=\"TF1.FR\",TF1\n" + prefix + "live/1.m3u8|User-Agent=Essai\n";
            int playlistStatus = 200;
            var serving = Task.Run(async () =>
            {
                while (true)
                {
                    System.Net.HttpListenerContext ctx;
                    try { ctx = await listener.GetContextAsync(); }
                    catch (Exception) { return; }
                    try
                    {
                        byte[] body;
                        if (ctx.Request.Url.AbsolutePath == "/guide.xml.gz") body = Gzipped(guide);
                        else
                        {
                            ctx.Response.StatusCode = playlistStatus;
                            body = Encoding.UTF8.GetBytes(playlistBody);
                        }
                        ctx.Response.ContentLength64 = body.Length;
                        await ctx.Response.OutputStream.WriteAsync(body, 0, body.Length);
                        ctx.Response.Close();
                    }
                    catch (Exception) { }
                }
            });
            var dir = TempDir();
            try
            {
                var source = Source.Playlist(prefix + "liste.m3u", prefix + "guide.xml.gz");
                var live = await new Repository(source, dir).LiveAsync();
                Assert.Equal(prefix + "live/1.m3u8", live.Channels.Single().Url);
                Assert.Equal("Essai", live.Channels[0].UserAgent);

                // Guide : « TF1.FR » dans la playlist, « TF1.fr » dans le guide compressé
                var repo = new Repository(source, dir);
                var channel = (await repo.LiveAsync()).Channels[0];
                var programmes = await repo.ProgrammesAsync(channel);
                Assert.Equal("En cours", programmes.Single().Title);

                // Le guide a plus de 6 h et le serveur répond n'importe quoi : celui qui marche reste
                var guideFile = Directory.GetFiles(dir, "epg.xml", SearchOption.AllDirectories).Single();
                File.SetLastWriteTimeUtc(guideFile, DateTime.UtcNow.AddHours(-7));
                guide = Encoding.UTF8.GetBytes("<html><body>Maintenance</body></html>");
                var later = new Repository(source, dir);
                Assert.Equal("En cours", (await later.ProgrammesAsync((await later.LiveAsync()).Channels[0])).Single().Title);
                Assert.True(DateTime.UtcNow - File.GetLastWriteTimeUtc(guideFile) > TimeSpan.FromHours(5), "nouvel essai du guide bientôt");
                Assert.Equal(0, Directory.GetFiles(dir, "epg.new*", SearchOption.AllDirectories).Length);

                // Le serveur répond par une page d'erreur : la playlist qui marche reste, maintenant…
                playlistBody = "<html><body>Maintenance</body></html>";
                Assert.Equal(1, (await new Repository(source, dir).LiveAsync(true)).Channels.Count);
                // … et au lancement suivant (avant, la page d'erreur restait 12 h dans le cache)
                Assert.Equal(1, (await new Repository(source, dir).LiveAsync()).Channels.Count);
                // Serveur en panne : idem
                playlistStatus = 503;
                Assert.Equal(1, (await new Repository(source, dir).LiveAsync(true)).Channels.Count);

                // Aucune playlist connue et une page d'erreur : message clair, rien en cache
                playlistStatus = 200;
                var other = Source.Playlist(prefix + "autre.m3u", null);
                for (int i = 0; i < 2; i++)
                {
                    try
                    {
                        await new Repository(other, dir).LiveAsync();
                        throw new Exception("une erreur était attendue");
                    }
                    catch (FluxException e) { Assert.Equal(FluxError.EmptyPlaylist, e.Kind); }
                }
                // Le serveur se rétablit : la playlist arrive aussitôt
                playlistBody = "#EXTM3U\n#EXTINF:-1,Une\n" + prefix + "live/9.m3u8\n";
                Assert.Equal(1, (await new Repository(other, dir).LiveAsync()).Channels.Count);
            }
            finally
            {
                listener.Stop();
                listener.Close();
                try { await serving; } catch (Exception) { }
                try { Directory.Delete(dir, true); } catch (IOException) { }
            }
        }

        public static void TestFormat()
        {
            Assert.Equal("1 h 58", Format.Duration(7080));
            Assert.Equal("42 min", Format.Duration(2520));
            Assert.Equal("Reprendre", Format.Resume(20));
            Assert.Equal("Reprendre à 4 min", Format.Resume(250));
            Assert.Equal("1:02:03", Format.Clock(3723));
            Assert.Equal("12:34", Format.Clock(754));
            Assert.Equal("★ 7,5", Format.Rating(7.5));
        }

        /// <summary>App en anglais : formats, messages et démonstration suivent la langue choisie.</summary>
        public static void TestRatePolicy()
        {
            var u = new RateUsage();
            var monday = new DateTime(2026, 11, 2, 20, 0, 0);
            // Premier jour : deux heures d'un coup ne suffisent pas, il faut revenir d'autres jours
            RatePolicy.Add(u, 7200, monday);
            RatePolicy.Add(u, 600, monday.AddHours(2));
            Assert.Equal(1, u.Days, "un seul jour compté");
            Assert.False(RatePolicy.ShouldAsk(u, 3600, false), "dès le premier jour");
            RatePolicy.Add(u, 900, monday.AddDays(1));
            Assert.False(RatePolicy.ShouldAsk(u, 3600, false), "deux jours seulement");
            RatePolicy.Add(u, 900, monday.AddDays(3));
            Assert.Equal(3, u.Days, "trois jours différents");
            Assert.True(RatePolicy.ShouldAsk(u, 900, false), "usage suffisant, lecture de 15 min");
            // Pas après une lecture courte ou ratée
            Assert.False(RatePolicy.ShouldAsk(u, 120, false), "lecture de 2 min");
            Assert.False(RatePolicy.ShouldAsk(u, 900, true), "lecture finie sur une erreur");
            // Une seule fois
            u.Asked = true;
            Assert.False(RatePolicy.ShouldAsk(u, 3600, false), "déjà proposé");
            // Pas assez d'heures, même sur plusieurs jours
            var light = new RateUsage();
            for (var i = 0; i < 5; i++) RatePolicy.Add(light, 600, monday.AddDays(i));
            Assert.Equal(5, light.Days, "cinq jours");
            Assert.False(RatePolicy.ShouldAsk(light, 600, false), "50 min en tout");
            // Valeurs absurdes ignorées
            var before = light.Seconds;
            RatePolicy.Add(light, double.NaN, monday);
            RatePolicy.Add(light, -30, monday);
            RatePolicy.Add(light, double.PositiveInfinity, monday);
            Assert.Equal(before, light.Seconds, "NaN, négatif, infini");
            Assert.False(RatePolicy.ShouldAsk(null, 3600, false), "sans compteur");
        }

        public static void TestEnglish()
        {
            Tr.English = true;
            try
            {
                Assert.Equal("1h 58", Format.Duration(7080));
                Assert.Equal("Resume", Format.Resume(20));
                Assert.Equal("Resume at 4 min", Format.Resume(250));
                Assert.Equal("★ 7.5", Format.Rating(7.5));
                Assert.Equal("Thursday, October 2, 2025", Format.Day(new DateTimeOffset(2025, 10, 2, 12, 0, 0, TimeSpan.Zero)));
                Assert.Equal("Live test pattern", Demo.Channels[0].Name);
                Assert.True(Demo.Channels[0].Logo.EndsWith("DemoLive1En.png"), "vignette « LIVE »");
                Assert.Equal("Test signals", Demo.LiveCategory.Name);
                Assert.True(Demo.Movies[0].Poster.EndsWith("DemoPosterTosEn.png"), "affiche « SCIENCE FICTION »");
                Assert.True(Demo.SeriesList[0].Cover.EndsWith("DemoPosterOpenEn.png"), "affiche « DEMO SERIES »");
                Assert.Equal("No internet connection.", new FluxException(FluxError.Offline).Message);
                Assert.Equal("Other", M3U.Parse("#EXTM3U\n#EXTINF:-1,Chaîne\nhttp://h/1.ts\n").Entries[0].Group);
                Assert.Equal("42 min left", Format.Remaining(2520));
                Assert.Equal("1 channel", Format.Count(1, "chaîne", "chaînes", "channel", "channels", "canal", "canais"));
                Assert.Equal("0 channels", Format.Count(0, "chaîne", "chaînes", "channel", "channels", "canal", "canais"));
                var evening = new DateTimeOffset(new DateTime(2025, 10, 2, 20, 5, 0, DateTimeKind.Local));
                Assert.Equal("20:05", Format.Hour(evening));
                Tr.Clock24 = false;
                Assert.Equal("8:05 PM", Format.Hour(evening));
            }
            finally
            {
                Tr.English = false;
                Tr.Clock24 = true;
            }
            Assert.Equal("Mire en direct", Demo.Channels[0].Name);
            Assert.Equal("Reste 42 min", Format.Remaining(2520));
            Assert.Equal("0 chaîne", Format.Count(0, "chaîne", "chaînes", "channel", "channels", "canal", "canais"));
            Assert.Equal("2 chaînes", Format.Count(2, "chaîne", "chaînes", "channel", "channels", "canal", "canais"));
            Tr.Clock24 = false;
            Assert.Equal("20:05", Format.Hour(new DateTimeOffset(new DateTime(2025, 10, 2, 20, 5, 0, DateTimeKind.Local))));
            Tr.Clock24 = true;
            Assert.Equal("Jeudi 2 octobre 2025", Format.Day(new DateTimeOffset(2025, 10, 2, 12, 0, 0, TimeSpan.Zero)));
        }

        // ───────────────────────────── Téléphone : QR code ─────────────────────────────

        /// <summary>Bits de format de la norme (ISO/IEC 18004, annexe C), par niveau L, M, Q, H et par masque.</summary>
        static readonly int[,] FormatTable =
        {
            { 0x77C4, 0x72F3, 0x7DAA, 0x789D, 0x662F, 0x6318, 0x6C41, 0x6976 },
            { 0x5412, 0x5125, 0x5E7C, 0x5B4B, 0x45F9, 0x40CE, 0x4F97, 0x4AA0 },
            { 0x355F, 0x3068, 0x3F31, 0x3A06, 0x24B4, 0x2183, 0x2EDA, 0x2BED },
            { 0x1689, 0x13BE, 0x1CE7, 0x19D0, 0x0762, 0x0255, 0x0D0C, 0x083B },
        };

        public static void TestQrCode()
        {
            // Adresse type affichée par la console : version 3 (29 × 29 modules), facile à lire de loin
            var q = QrCode.Encode("http://192.168.100.200:8765/K7P2QX");
            Assert.Equal(3, q.Version, "version");
            Assert.Equal(29, q.Size, "taille");
            Assert.Equal(QrCode.Correction.M, q.Level, "niveau de correction");

            // Trois repères de coin, entourés d'une bande claire
            foreach (var (fx, fy) in new[] { (0, 0), (q.Size - 7, 0), (0, q.Size - 7) })
                for (int dy = 0; dy < 7; dy++)
                    for (int dx = 0; dx < 7; dx++)
                        Assert.Equal(Math.Max(Math.Abs(dx - 3), Math.Abs(dy - 3)) != 2, q[fx + dx, fy + dy], $"repère ({fx + dx}, {fy + dy})");
            for (int i = 0; i < 8; i++)
            {
                Assert.False(q[7, i] || q[i, 7], "bande claire en haut à gauche");
                Assert.False(q[q.Size - 8, i] || q[q.Size - 1 - i, 7], "bande claire en haut à droite");
                Assert.False(q[7, q.Size - 1 - i] || q[i, q.Size - 8], "bande claire en bas à gauche");
            }
            // Lignes de synchronisation et module sombre fixe
            for (int i = 8; i < q.Size - 8; i++)
            {
                Assert.Equal(i % 2 == 0, q[i, 6], "ligne de synchronisation");
                Assert.Equal(i % 2 == 0, q[6, i], "colonne de synchronisation");
            }
            Assert.True(q[8, q.Size - 8], "module sombre fixe");

            // Bits de format (deux copies) = table de la norme, pour chaque niveau
            foreach (QrCode.Correction level in Enum.GetValues(typeof(QrCode.Correction)))
            {
                var c = QrCode.Encode("FluxTV " + level, level);
                int first = 0, second = 0;
                for (int i = 0; i <= 5; i++) if (c[8, i]) first |= 1 << i;
                if (c[8, 7]) first |= 1 << 6;
                if (c[8, 8]) first |= 1 << 7;
                if (c[7, 8]) first |= 1 << 8;
                for (int i = 9; i < 15; i++) if (c[14 - i, 8]) first |= 1 << i;
                for (int i = 0; i < 8; i++) if (c[c.Size - 1 - i, 8]) second |= 1 << i;
                for (int i = 8; i < 15; i++) if (c[8, c.Size - 15 + i]) second |= 1 << i;
                Assert.Equal(FormatTable[(int)level, c.Mask], first, "bits de format " + level);
                Assert.Equal(first, second, "deuxième copie des bits de format " + level);
            }

            // À partir de la version 7 : bloc de version (norme, annexe D : 0x07C94 pour la version 7)
            var big = QrCode.Encode(new string('a', 110));
            Assert.Equal(7, big.Version, "version 7");
            int v1 = 0, v2 = 0;
            for (int i = 0; i < 18; i++)
            {
                if (big[big.Size - 11 + i % 3, i / 3]) v1 |= 1 << i;
                if (big[i / 3, big.Size - 11 + i % 3]) v2 |= 1 << i;
            }
            Assert.Equal(0x07C94, v1, "bloc de version en haut à droite");
            Assert.Equal(0x07C94, v2, "bloc de version en bas à gauche");

            // Capacités exactes en octets (niveau M) : 14 en version 1, 26 en version 2
            Assert.Equal(1, QrCode.Encode(new string('x', 14)).Version, "14 octets");
            Assert.Equal(2, QrCode.Encode(new string('x', 15)).Version, "15 octets");
            Assert.Equal(2, QrCode.Encode(new string('x', 26)).Version, "26 octets");
            Assert.Equal(3, QrCode.Encode(new string('x', 27)).Version, "27 octets");
            Assert.Equal(40, QrCode.Encode(new string('x', 1273), QrCode.Correction.H).Version, "maximum en H");
            Assert.Throws(() => QrCode.Encode(new string('x', 1274), QrCode.Correction.H), "texte trop long");
        }

        // ───────────────────────────── Téléphone : page locale ─────────────────────────────

        static byte[] Bytes(string s) => Encoding.UTF8.GetBytes(s);

        public static void TestPhoneHttp()
        {
            var raw = Bytes("POST /ABCDEF?x=1 HTTP/1.1\r\nHost: 192.168.1.5:8765\r\ncontent-length: 11\r\n\r\ntype=m3u&a=");
            var head = MiniHttp.TryParseHead(raw, raw.Length);
            Assert.Equal("POST", head.Method, "méthode");
            Assert.Equal("/ABCDEF", head.Path, "chemin");
            Assert.Equal("x=1", head.Query, "paramètres");
            Assert.Equal(11, head.ContentLength, "longueur du corps");
            Assert.Equal("192.168.1.5:8765", head.Headers["Host"], "en-têtes sans casse");
            Assert.Equal(raw.Length - 11, head.HeadLength, "début du corps");
            Assert.Null(MiniHttp.TryParseHead(raw, 20), "en-tête incomplet");

            // Requêtes invalides ou trop grosses
            Assert.Throws(() => MiniHttp.TryParseHead(Bytes("BONJOUR\r\n\r\n"), 11), "ligne de requête");
            Assert.Throws(() => MiniHttp.TryParseHead(Bytes("GET x HTTP/1.1\r\n\r\n"), 18), "chemin sans « / »");
            var huge = Bytes("POST / HTTP/1.1\r\nContent-Length: 999999\r\n\r\n");
            Assert.Throws(() => MiniHttp.TryParseHead(huge, huge.Length), "corps trop long");
            var negative = Bytes("POST / HTTP/1.1\r\nContent-Length: -1\r\n\r\n");
            Assert.Throws(() => MiniHttp.TryParseHead(negative, negative.Length), "longueur négative");
            var endless = Bytes(new string('a', MiniHttp.MaxHead));
            Assert.Throws(() => MiniHttp.TryParseHead(endless, endless.Length), "en-tête sans fin");

            // Formulaire : « + », caractères accentués, « % » mal formé, champ en double
            var form = MiniHttp.ParseForm("server=http%3A%2F%2Fh%3A8080&user=jean+luc&pass=%C3%A9t%C3%A9%21&x=%ZZ&user=autre&vide");
            Assert.Equal("http://h:8080", form["server"], "adresse décodée");
            Assert.Equal("jean luc", form["user"], "premier champ gardé");
            Assert.Equal("été!", form["pass"], "UTF-8");
            Assert.Equal("%ZZ", form["x"], "« % » mal formé");
            Assert.Equal("", form["vide"], "champ sans valeur");

            // Réponse : jamais en cache ni dans un cadre, longueur en octets
            var text = Encoding.UTF8.GetString(MiniHttp.Response(200, "text/html; charset=utf-8", "é"));
            Assert.True(text.StartsWith("HTTP/1.1 200 OK\r\n"), "ligne d'état");
            Assert.True(text.Contains("\r\nContent-Length: 2\r\n"), "longueur en octets");
            Assert.True(text.Contains("\r\nCache-Control: no-store\r\n") && text.Contains("\r\nX-Frame-Options: DENY\r\n"), "ni cache ni cadre");
            Assert.True(text.Contains("\r\nConnection: close\r\n") && text.EndsWith("\r\n\r\né"), "corps");

            // Adresses du réseau local et codes
            foreach (var ip in new[] { "192.168.1.20", "10.0.0.7", "172.16.0.1", "172.31.255.254" })
                Assert.True(PhoneLink.IsPrivateIPv4(ip), ip);
            foreach (var ip in new[] { "172.32.0.1", "8.8.8.8", "169.254.3.4", "127.0.0.1", "192.168.1", "192.168.1.256", "a.b.c.d", "", null })
                Assert.False(PhoneLink.IsPrivateIPv4(ip), ip ?? "null");
            var codes = Enumerable.Range(0, 50).Select(_ => PhoneLink.NewCode()).ToList();
            Assert.True(codes.All(c => c.Length == 6 && c.All(ch => "ABCDEFGHJKLMNPQRSTUVWXYZ23456789".IndexOf(ch) >= 0)), "codes lisibles (sans 0, O, 1 ni I)");
            Assert.True(codes.Distinct().Count() > 45, "codes tirés au hasard");
            Assert.Equal("http://192.168.1.20:8765/K7P2QX", new PhoneLink("K7P2QX").Url("192.168.1.20", 8765), "adresse du QR code");
        }

        static PhoneLink.Result Ask(PhoneLink link, string method, string path, string body = "")
        {
            var raw = Bytes(method + " " + path + " HTTP/1.1\r\nHost: test\r\nContent-Length: " + Encoding.UTF8.GetByteCount(body) + "\r\n\r\n" + body);
            return link.Handle(MiniHttp.TryParseHead(raw, raw.Length), body);
        }

        static PhoneLink.Result AskFrom(PhoneLink link, string remote, string method, string path, string body = "")
        {
            var raw = Bytes(method + " " + path + " HTTP/1.1\r\nHost: test\r\nContent-Length: " + Encoding.UTF8.GetByteCount(body) + "\r\n\r\n" + body);
            return link.Handle(MiniHttp.TryParseHead(raw, raw.Length), body, remote);
        }

        static int StatusOf(PhoneLink.Result r) => int.Parse(Encoding.ASCII.GetString(r.Response, 9, 3));

        static string BodyOf(PhoneLink.Result r)
        {
            var s = Encoding.UTF8.GetString(r.Response);
            return s.Substring(s.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4);
        }

        public static void TestPhoneLinkForm()
        {
            var link = new PhoneLink("K7P2QX");

            // Accueil, formulaire (code aussi en minuscules), rien reçu sur une simple visite
            Assert.Equal(200, StatusOf(Ask(link, "GET", "/")), "accueil");
            Assert.Equal(404, StatusOf(Ask(link, "GET", "/ZZZZZZ")), "autre code");
            Assert.False(link.Visited, "page pas encore ouverte par le téléphone");
            var page = Ask(link, "GET", "/K7P2QX");
            Assert.Equal(200, StatusOf(page), "formulaire");
            Assert.True(BodyOf(page).Contains("action=\"/K7P2QX\""), "formulaire envoyé à la bonne adresse");
            Assert.True(BodyOf(page).Contains("lang=\"fr\"") && BodyOf(page).Contains("Envoyer à la télé"), "page en français");
            Assert.False(BodyOf(page).Contains("http-equiv") || BodyOf(page).Contains("src=\"http"), "aucune ressource externe");
            Assert.Null(page.Source, "simple visite");
            Assert.True(link.Visited, "page ouverte par le téléphone");
            Assert.Equal(200, StatusOf(Ask(link, "GET", "/k7p2qx/")), "code en minuscules");
            Assert.Equal(PhoneLinkState.Waiting, link.State, "en attente");

            // Champs manquants : message, valeurs gardées et échappées, mot de passe jamais renvoyé
            var missing = Ask(link, "POST", "/K7P2QX", "type=xtream&server=%22%3E%3Cscript%3Ealert(1)%3C%2Fscript%3E&user=&pass=secret42");
            Assert.Null(missing.Source, "compte incomplet");
            var html = BodyOf(missing);
            Assert.True(html.Contains("class=\"err\"") && html.Contains("Remplis le serveur"), "message d'erreur");
            Assert.True(html.Contains("&quot;&gt;&lt;script&gt;") && !html.Contains("<script>alert"), "valeur échappée");
            Assert.False(html.Contains("secret42"), "mot de passe jamais renvoyé");
            Assert.Equal(PhoneLinkState.Waiting, link.State, "toujours en attente");

            // Compte Xtream : la source part vers la console, une seule fois
            var sent = Ask(link, "POST", "/K7P2QX", "type=xtream&server=mon-serveur.example%3A8080&user=moi&pass=s%C3%A9cret+%26+co");
            Assert.Equal(200, StatusOf(sent), "envoi");
            Assert.Equal(SourceKind.Xtream, sent.Source.Kind, "source Xtream");
            Assert.Equal("http://mon-serveur.example:8080", sent.Source.Account.Server, "serveur");
            Assert.Equal("moi", sent.Source.Account.Username, "identifiant");
            Assert.Equal("sécret & co", sent.Source.Account.Password, "mot de passe");
            Assert.True(BodyOf(sent).Contains("/K7P2QX/etat"), "page d'attente qui suit la connexion");
            Assert.Equal(PhoneLinkState.Connecting, link.State, "connexion en cours");
            Assert.Null(Ask(link, "POST", "/K7P2QX", "type=xtream&server=a&user=b&pass=c").Source, "pas de deuxième envoi pendant la connexion");
            Assert.True(BodyOf(Ask(link, "GET", "/K7P2QX/etat")).Contains("\"etat\":\"connexion\""), "état : connexion");
            Assert.True(BodyOf(Ask(link, "GET", "/K7P2QX")).Contains("/K7P2QX/etat"), "page d'attente si on revient au lien");

            // Erreur rapportée au téléphone (texte échappé pour le JSON et la page)
            link.Report(PhoneLinkState.Failed, "Identifiants refusés <b>\"x\"</b>");
            Assert.Equal("{\"etat\":\"erreur\",\"message\":\"Identifiants refusés \\u003cb\\u003e\\\"x\\\"\\u003c/b\\u003e\"}",
                         BodyOf(Ask(link, "GET", "/K7P2QX/etat")), "état : erreur");
            // « Corriger » : le formulaire revient rempli (sauf le mot de passe), avec l'erreur en haut
            var fix = BodyOf(Ask(link, "GET", "/K7P2QX"));
            Assert.True(fix.Contains("class=\"err\">Identifiants refusés &lt;b&gt;&quot;x&quot;&lt;/b&gt;</div>"), "erreur en haut du formulaire");
            Assert.True(fix.Contains("value=\"http://mon-serveur.example:8080\"") || fix.Contains("value=\"mon-serveur.example:8080\""), "serveur déjà rempli");
            Assert.True(fix.Contains("value=\"moi\""), "identifiant déjà rempli");
            Assert.False(fix.Contains("sécret"), "mot de passe jamais renvoyé");

            // Le téléphone corrige : lien Xtream complet collé dans « Serveur »
            var pasted = Ask(link, "POST", "/K7P2QX", "type=xtream&user=&pass=&server=" +
                             Uri.EscapeDataString("http://h.example:80/get.php?username=u1&password=p1&type=m3u_plus"));
            Assert.Equal("http://h.example:80", pasted.Source.Account.Server, "serveur du lien");
            Assert.Equal("u1", pasted.Source.Account.Username, "identifiant du lien");
            Assert.Equal("p1", pasted.Source.Account.Password, "mot de passe du lien");

            // Playlist M3U (adresse sans « http:// », guide TV), et lien Xtream collé côté playlist
            link.Report(PhoneLinkState.Failed, "x");
            var m3u = Ask(link, "POST", "/K7P2QX", "type=m3u&url=listes.example%2Ftv.m3u&epg=+http%3A%2F%2Fg.example%2Fguide.xml+");
            Assert.Equal(SourceKind.Playlist, m3u.Source.Kind, "source playlist");
            Assert.Equal("http://listes.example/tv.m3u", m3u.Source.PlaylistUrl, "adresse complétée");
            Assert.Equal("http://g.example/guide.xml", m3u.Source.EpgUrl, "guide TV");
            link.Report(PhoneLinkState.Failed, "x");
            var viaM3u = Ask(link, "POST", "/K7P2QX", "type=m3u&url=" +
                             Uri.EscapeDataString("http://h.example:8080/get.php?username=u2&password=p2&type=m3u_plus&output=ts"));
            Assert.Equal(SourceKind.Xtream, viaM3u.Source.Kind, "playlist Xtream → compte Xtream");
            Assert.Equal("u2", viaM3u.Source.Account.Username, "identifiant de la playlist");
            link.Report(PhoneLinkState.Failed, "x");
            var empty = Ask(link, "POST", "/K7P2QX", "type=m3u&url=+&epg=");
            Assert.Null(empty.Source, "adresse vide");
            Assert.True(BodyOf(empty).Contains("class=\"err\"") && BodyOf(empty).Contains("id=\"t-m\" checked"), "erreur sur l'onglet playlist");

            // Réussite : plus aucun envoi accepté
            link.Report(PhoneLinkState.Connected);
            Assert.True(BodyOf(Ask(link, "GET", "/K7P2QX/etat")).Contains("\"etat\":\"ok\""), "état : ok");
            Assert.True(BodyOf(Ask(link, "GET", "/K7P2QX")).Contains("est fait"), "page « c'est fait »");
            Assert.Null(Ask(link, "POST", "/K7P2QX", "type=xtream&server=a&user=b&pass=c").Source, "rien après la réussite");

            // Mauvais code : 404. L'appareil qui insiste n'est plus servi (même avec le bon code) ; la page
            // ne se ferme pour tout le monde qu'après beaucoup d'essais venus de partout
            var other = new PhoneLink("AAAAAA");
            Assert.Equal(404, StatusOf(Ask(other, "GET", "/AAAAAB")), "mauvais code");
            Assert.Equal(404, StatusOf(Ask(other, "GET", "/AAAAAA/autre")), "page inconnue");
            Assert.Equal(404, StatusOf(Ask(other, "GET", "/AAAAAA/etat/x")), "chemin trop long");
            Assert.Equal(404, StatusOf(Ask(other, "GET", "/favicon.ico")), "icône");
            Assert.Equal(405, StatusOf(Ask(other, "PUT", "/AAAAAA")), "méthode refusée");
            Assert.False(other.Closed, "quelques erreurs");
            for (int i = 0; i < PhoneLink.MaxBadRequests; i++) AskFrom(other, "192.168.1.66", "GET", "/X" + i);
            Assert.True(other.IsBlocked("192.168.1.66"), "appareil bloqué après trop d'essais");
            Assert.Equal(404, StatusOf(AskFrom(other, "192.168.1.66", "GET", "/AAAAAA")), "plus rien pour lui, même avec le bon code");
            Assert.False(other.Closed, "un seul appareil ne ferme plus la page");
            Assert.Equal(200, StatusOf(AskFrom(other, "192.168.1.20", "GET", "/AAAAAA")), "le vrai téléphone est toujours servi");
            for (int i = 0; i < 4 * PhoneLink.MaxBadRequestsTotal; i++) AskFrom(other, "192.168.1.66", "GET", "/Z" + i);
            Assert.False(other.Closed, "l'appareil bloqué qui insiste ne ferme pas la page");
            for (int i = 0; i < PhoneLink.MaxBadRequestsTotal; i++) AskFrom(other, "10.0.0." + (i % 200), "GET", "/Y" + i);
            Assert.True(other.Closed, "fermée après trop d'essais en tout");
            Assert.Equal(404, StatusOf(AskFrom(other, "192.168.1.20", "GET", "/AAAAAA")), "plus rien, même avec le bon code");

            // Pages en anglais quand l'app est en anglais
            Tr.English = true;
            try
            {
                var en = BodyOf(Ask(new PhoneLink("K7P2QX"), "GET", "/K7P2QX"));
                Assert.True(en.Contains("lang=\"en\"") && en.Contains("Send to the TV") && en.Contains("Xtream account"), "page en anglais");
            }
            finally { Tr.English = false; }
        }

        /// <summary>Connexion qui n'envoie jamais rien et ignore l'annulation (comme certains flux réseau).</summary>
        sealed class MuteStream : Stream
        {
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => 0; set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, System.Threading.CancellationToken token) =>
                new TaskCompletionSource<int>().Task;
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }

        /// <summary>Le vrai trajet : un « téléphone » (HttpClient) parle à la page servie sur une connexion TCP.</summary>
        public static async Task TestPhoneLinkOverNetwork()
        {
            // Client muet abandonné au bout du délai, requête invalide refusée proprement
            var started = DateTime.UtcNow;
            Assert.Null(await new PhoneLink().ServeAsync(new MuteStream(), Stream.Null, TimeSpan.FromMilliseconds(300)), "client muet");
            Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(3), "abandonné au bout du délai");
            var refused = new MemoryStream();
            Assert.Null(await new PhoneLink().ServeAsync(new MemoryStream(Bytes("BONJOUR\r\n\r\n")), refused, TimeSpan.FromSeconds(2)), "requête invalide");
            Assert.True(Encoding.ASCII.GetString(refused.ToArray()).StartsWith("HTTP/1.1 400 "), "réponse 400");
            // Essai en HTTPS (début d'une poignée de main TLS) : coupé tout de suite, sans réponse
            var tls = new MemoryStream();
            started = DateTime.UtcNow;
            Assert.Null(await new PhoneLink().ServeAsync(new MemoryStream(new byte[] { 0x16, 0x03, 0x01, 0x02, 0x00, 0x01 }), tls, TimeSpan.FromSeconds(5)), "essai HTTPS");
            Assert.Equal(0L, tls.Length, "rien répondu à un essai HTTPS");
            Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(1), "coupé sans attendre");
            var cut = new MemoryStream();
            Assert.Null(await new PhoneLink().ServeAsync(new MemoryStream(Bytes("GET / HT")), cut, TimeSpan.FromSeconds(2)), "connexion coupée");
            Assert.Equal(0L, cut.Length, "rien répondu à une connexion coupée");

            var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            listener.Start();
            int port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
            var link = new PhoneLink("K7P2QX");
            var received = new System.Collections.Concurrent.BlockingCollection<Source>();
            var serving = Task.Run(async () =>
            {
                while (true)
                {
                    System.Net.Sockets.TcpClient client;
                    try { client = await listener.AcceptTcpClientAsync(); }
                    catch (Exception) { return; }
                    _ = Task.Run(async () =>
                    {
                        using (client)
                        {
                            var stream = client.GetStream();
                            var source = await link.ServeAsync(stream, stream, TimeSpan.FromSeconds(5));
                            if (source != null) received.Add(source);
                        }
                    });
                }
            });
            try
            {
                var url = link.Url("127.0.0.1", port);
                using (var http = new System.Net.Http.HttpClient(new System.Net.Http.HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(10) })
                {
                    Assert.True((await http.GetStringAsync(url)).Contains("name=\"server\""), "formulaire reçu par le téléphone");
                    var post = await http.PostAsync(url, new System.Net.Http.FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["type"] = "xtream", ["server"] = "http://serveur.example:8080", ["user"] = "moi", ["pass"] = "mot de passe & co ✓",
                    }));
                    Assert.Equal(System.Net.HttpStatusCode.OK, post.StatusCode, "envoi");
                    Assert.True((await post.Content.ReadAsStringAsync()).Contains("/K7P2QX/etat"), "page d'attente");
                    Assert.True(received.TryTake(out var source, 5000), "source reçue par la console");
                    Assert.Equal("mot de passe & co ✓", source.Account.Password, "mot de passe intact");
                    link.Report(PhoneLinkState.Failed, "Serveur injoignable");
                    Assert.True((await http.GetStringAsync(url + "/etat")).Contains("Serveur injoignable"), "le téléphone voit l'erreur");
                    var wrong = await http.GetAsync(link.Url("127.0.0.1", port).Replace("K7P2QX", "ABCDEF"));
                    Assert.Equal(System.Net.HttpStatusCode.NotFound, wrong.StatusCode, "mauvais code");
                    Assert.True(wrong.Headers.CacheControl?.NoStore == true, "jamais en cache");
                }

                // Corps arrivé en deux fois (réseau lent)
                using (var phone = new System.Net.Sockets.TcpClient())
                {
                    await phone.ConnectAsync(System.Net.IPAddress.Loopback, port);
                    var stream = phone.GetStream();
                    var body = Bytes("type=m3u&url=http%3A%2F%2Flistes.example%2Ftv.m3u");
                    var head = Bytes("POST /K7P2QX HTTP/1.1\r\nHost: 127.0.0.1:" + port + "\r\nContent-Type: application/x-www-form-urlencoded\r\nContent-Length: " + body.Length + "\r\n\r\n");
                    await stream.WriteAsync(head, 0, head.Length);
                    await Task.Delay(150);
                    await stream.WriteAsync(body, 0, body.Length);
                    var reply = await new StreamReader(stream, Encoding.UTF8).ReadToEndAsync();
                    Assert.True(reply.StartsWith("HTTP/1.1 200 OK"), "réponse au corps en deux fois");
                    Assert.True(received.TryTake(out var playlist, 5000), "playlist reçue");
                    Assert.Equal("http://listes.example/tv.m3u", playlist.PlaylistUrl, "adresse de la playlist");
                }
            }
            finally
            {
                listener.Stop();
                await Task.WhenAny(serving, Task.Delay(2000));
            }
        }

        // ───────────────────────────── Lot 1 : fiabilité ─────────────────────────────

        static MemoryStream Input(string s) => new MemoryStream(Encoding.UTF8.GetBytes(s));

        static string Stamp(DateTimeOffset d) =>
            d.ToUniversalTime().ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture) + " +0000";

        static string GuideXml(DateTimeOffset now, string channel, string title) =>
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?><tv><programme start=\"" + Stamp(now.AddMinutes(-30)) + "\" stop=\"" + Stamp(now.AddMinutes(30)) +
            "\" channel=\"" + channel + "\"><title>" + title + "</title></programme></tv>";

        /// <summary>1.11 : un élément mal formé est sauté ; une liste coupée ou une page HTML est signalée.</summary>
        public static void TestJsonListItemByItem()
        {
            var films = XtreamParse.VodStreams(Input("[{\"stream_id\":1,\"name\":\"Un\"},{\"stream_id\":2,\"rating\":NaN},{\"stream_id\":3,\"name\":\"Trois\",\"x\":[1,{\"a\":\"}\"}]}]"), out var scan);
            Assert.Seq(new[] { "vod:1", "vod:3" }, films.Select(f => f.Id), "élément cassé sauté, les suivants gardés");
            Assert.True(scan.Complete, "liste complète");
            Assert.Equal(1, scan.Skipped, "élément sauté");
            Assert.Equal(2, XtreamParse.VodStreams("[{\"stream_id\":1,},{\"stream_id\":2},{\"stream_id\":3}]").Count, "virgule en trop dans un objet");
            // Liste coupée en route : ce qui a été lu est rendu, mais elle n'est pas complète
            var cut = XtreamParse.VodStreams(Input("[{\"stream_id\":1},{\"stream_id\":2},{\"stream_id\":3,\"na"), out var cutScan);
            Assert.Equal(2, cut.Count, "liste coupée");
            Assert.False(cutScan.Complete, "liste coupée signalée");
            Assert.False(Json.EachObject("[{\"a\":1},{\"a\":", _ => { }), "EachObject : liste incomplète");
            Assert.True(Json.EachObject("[{\"a\":1}]", _ => { }), "EachObject : liste complète");
            // Page d'erreur HTML reçue avec le code 200
            XtreamParse.LiveStreams(Input("<html><body>Maintenance</body></html>"), out var html);
            Assert.False(html.IsJson, "page HTML");
            // « null » : liste vide valable ; objet dont les valeurs sont les éléments
            XtreamParse.Categories(Input("null"), out var nul);
            Assert.True(nul.IsJson && nul.Complete, "null");
            var obj = XtreamParse.Categories(Input("﻿{\"1\":{\"category_id\":\"1\",\"category_name\":\"A\"},\"2\":{\"category_id\":\"2\",\"category_name\":\"B\"}}"), out var objScan);
            Assert.Seq(new[] { "1", "2" }, obj.Select(c => c.Id), "objet d'objets");
            Assert.True(objScan.Complete, "objet refermé");
            // Élément en Latin-1 (panel mal réglé)
            var latin = Encoding.ASCII.GetBytes("[{\"stream_id\":5,\"name\":\"T").Concat(new byte[] { 0xE9 }).Concat(Encoding.ASCII.GetBytes("l\\u00e9\"}]")).ToArray();
            Assert.Equal("Télé", XtreamParse.VodStreams(new MemoryStream(latin), out _).Single().Name, "Latin-1");
        }

        /// <summary>Flux qui fabrique une liste de films au fil de la lecture (jamais en entier en mémoire).</summary>
        sealed class FilmsStream : Stream
        {
            readonly int count;
            int next;
            bool closed;
            byte[] pending = Encoding.ASCII.GetBytes("[");
            int offset;
            public long Delivered;

            public FilmsStream(int count) { this.count = count; }

            public override int Read(byte[] buffer, int off, int len)
            {
                if (offset >= pending.Length)
                {
                    if (next < count)
                    {
                        pending = Encoding.UTF8.GetBytes((next > 0 ? "," : "") + "{\"stream_id\":" + next + ",\"name\":\"FR - Film n°" + next +
                            " (2020)\",\"stream_icon\":\"http://img.example/" + next + ".jpg\",\"rating\":\"7.1\",\"added\":\"1700000000\",\"category_id\":\"" +
                            (next % 40) + "\",\"container_extension\":\"mkv\"}");
                        next++;
                    }
                    else if (!closed)
                    {
                        pending = Encoding.ASCII.GetBytes("]");
                        closed = true;
                    }
                    else return 0;
                    offset = 0;
                }
                int n = Math.Min(len, pending.Length - offset);
                Buffer.BlockCopy(pending, offset, buffer, off, n);
                offset += n;
                Delivered += n;
                return n;
            }

            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override long Seek(long o, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int o, int c) => throw new NotSupportedException();
        }

        /// <summary>1.10 : grandes listes lues élément par élément ; guide limité à la fenêtre utile, résumés raccourcis.</summary>
        public static void TestLargeListsStayLight()
        {
            // 200 000 films : le premier est lu sans attendre la fin de la réponse (rien n'est gardé en entier)
            var input = new FilmsStream(200000);
            long firstAt = -1;
            int seen = 0;
            var scan = Json.EachObject(input, o =>
            {
                if (firstAt < 0) firstAt = input.Delivered;
                seen++;
            });
            Assert.Equal(200000, seen, "200 000 films");
            Assert.True(scan.Complete, "liste complète");
            Assert.True(firstAt >= 0 && firstAt < 4096, "premier film lu tout de suite (" + firstAt + " octets reçus)");
            // Textes répétés partagés (extension, catégorie)
            var movies = XtreamParse.VodStreams(new FilmsStream(2000), out _);
            Assert.Equal(2000, movies.Count, "films");
            Assert.True(ReferenceEquals(movies[0].Ext, movies[1].Ext) && ReferenceEquals(movies[0].CategoryId, movies[40].CategoryId), "textes partagés");

            // Guide de 7 jours sur 20 chaînes, résumés de 1 000 caractères
            var now = new DateTimeOffset(2026, 10, 22, 12, 0, 0, TimeSpan.Zero);
            var desc = string.Join(" ", Enumerable.Repeat("résumé", 140));
            var xml = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?><tv>");
            for (int c = 0; c < 20; c++)
                for (int h = -72; h < 96; h++)
                    xml.Append("<programme start=\"" + Stamp(now.AddHours(h)) + "\" stop=\"" + Stamp(now.AddHours(h + 1)) + "\" channel=\"ch" + c +
                               "\"><title>Programme " + ((h + 100) % 5) + "</title><desc>" + desc + "</desc></programme>");
            xml.Append("</tv>");
            var map = XmlTv.Parse(Encoding.UTF8.GetBytes(xml.ToString()), new HashSet<string>(Enumerable.Range(0, 20).Select(i => "ch" + i)), now);
            var (from, to) = XmlTv.Window(now);
            // Lot 4 : le guide en grille va de −2 h à +12 h, pendant toute la vie (6 h) du guide lu
            Assert.True(from <= now.AddHours(-2) && to >= now.AddHours(18), "au moins −2 h / +18 h");
            Assert.True(to - from <= TimeSpan.FromHours(43), "fenêtre bornée : " + (to - from));
            var local = now.ToLocalTime();
            Assert.True(from <= new DateTimeOffset(local.Date, local.Offset), "toute la journée en cours");
            Assert.Equal(20, map.Count, "chaînes");
            int most = (int)Math.Ceiling((to - from).TotalHours) + 2;
            Assert.True(map.Values.All(l => l.Count <= most), "fenêtre utile seulement (" + map.Values.Max(l => l.Count) + " programmes)");
            Assert.True(map.Values.SelectMany(l => l).All(p => p.Desc.Length <= XmlTv.DescriptionMax && p.Desc.EndsWith("…")), "résumés raccourcis");
            Assert.True(ReferenceEquals(map["ch0"][0].Title, map["ch1"][0].Title), "titres répétés partagés");
        }

        /// <summary>1.7 : programmes sans « stop », guide en windows-1252, playlist en Latin-1.</summary>
        public static void TestGuideWithoutStopAndLatin1()
        {
            var now = new DateTimeOffset(2026, 10, 22, 16, 30, 0, TimeSpan.Zero);
            var xml = "<?xml version=\"1.0\" encoding=\"windows-1252\"?><tv>" +
                      "<programme start=\"20261022160000 +0000\" channel=\"TF1.fr\"><title>Journal télévisé</title><desc>" + new string('é', 400) + "</desc></programme>" +
                      "<programme start=\"20261022170000 +0000\" channel=\"TF1.fr\"><title>Météo</title></programme>" +
                      "<programme start=\"20261022171000 +0000\" channel=\"TF1.fr\"><title>Série</title></programme></tv>";
            var wanted = new HashSet<string> { "TF1.fr" };
            var list = XmlTv.Parse(TextEncoding.Windows1252.GetBytes(xml), wanted, now)["tf1.fr"];
            Assert.Seq(new[] { "Journal télévisé", "Météo", "Série" }, list.Select(p => p.Title), "guide windows-1252 sans « stop »");
            Assert.Equal(XmlTv.Date("20261022170000 +0000"), list[0].Stop, "fin = début du suivant");
            Assert.Equal(XmlTv.Date("20261022181000 +0000"), list[2].Stop, "dernier : une heure");
            Assert.Equal("Journal télévisé", Programme.NowNext(list, now).Now?.Title, "programme en cours");
            Assert.Equal(XmlTv.DescriptionMax, list[0].Desc.Length, "résumé raccourci");
            // Annoncé en UTF-8 mais écrit en Latin-1 : relu quand même ; en gzip aussi
            var lying = TextEncoding.Windows1252.GetBytes(xml.Replace("windows-1252", "UTF-8"));
            Assert.Equal("Météo", XmlTv.Parse(lying, wanted, now)["tf1.fr"][1].Title, "UTF-8 annoncé, Latin-1 réel");
            Assert.Equal("Série", XmlTv.Parse(Gzipped(lying), wanted, now)["tf1.fr"][2].Title, "gzip");
            // Vrai UTF-8 : inchangé
            Assert.Equal("Météo", XmlTv.Parse(Encoding.UTF8.GetBytes(xml.Replace("windows-1252", "UTF-8")), wanted, now)["tf1.fr"][1].Title, "UTF-8");

            // Playlist en Latin-1, et réponses du serveur en Latin-1
            var dir = TempDir();
            try
            {
                var file = Path.Combine(dir, "latin1.m3u");
                File.WriteAllBytes(file, TextEncoding.Windows1252.GetBytes("#EXTM3U\n#EXTINF:-1 group-title=\"Télé\",Télé Château\nhttp://cdn.example/1.m3u8\n"));
                using (var reader = Gzip.OpenText(file))
                {
                    var cat = M3U.Catalog(reader);
                    Assert.Equal("Télé Château", cat.Live.Single().Name, "nom");
                    Assert.Equal("Télé", cat.LiveCategories.Single().Name, "groupe");
                }
            }
            finally { Directory.Delete(dir, true); }
            Assert.Equal("Télé", HttpLoader.Decode(TextEncoding.Windows1252.GetBytes("Télé")), "réponse en Latin-1");
            Assert.Equal("Télé", HttpLoader.Decode(Encoding.UTF8.GetBytes("Télé")), "réponse en UTF-8");
            Assert.True(TextEncoding.IsUtf8(new byte[] { 0x41, 0xC3 }, 0, 2, false), "caractère coupé en fin d'échantillon");
            Assert.False(TextEncoding.IsUtf8(new byte[] { 0x41, 0xC3 }, 0, 2, true), "caractère coupé en fin de fichier");
        }

        /// <summary>1.1 : fichier tronqué, « .tmp » seul, fichier illisible mis de côté ; ancien format relu.</summary>
        public static void TestLibraryFileSurvivesCrash()
        {
            var dir = TempDir();
            try
            {
                var path = Path.Combine(dir, "library.json");
                var file = new LibraryFile(path);
                var one = new LibraryData();
                one.ToggleFavorite(MovieRef);
                file.Save(one);
                var two = new LibraryData();
                two.ToggleFavorite(MovieRef);
                two.ToggleFavorite(LiveRef);
                file.Save(two);
                Assert.True(File.Exists(path + ".bak"), "copie précédente gardée");
                Assert.False(File.Exists(path + ".tmp"), "pas de fichier temporaire après l'écriture");
                Assert.Equal(2, file.Load().Favorites.Count, "relu");

                // Fichier tronqué (app tuée, courant coupé) : la copie précédente sert, l'abîmé est mis de côté
                var full = File.ReadAllText(path);
                File.WriteAllText(path, full.Substring(0, full.Length / 2));
                var back = file.Load();
                Assert.Equal(1, back.Favorites.Count, "copie précédente");
                Assert.True(File.Exists(path + ".corrupt"), "fichier abîmé gardé de côté");
                Assert.Equal(full.Substring(0, full.Length / 2), File.ReadAllText(path + ".corrupt"), "jamais écrasé");

                // Seul le « .tmp » existe (coupure entre l'écriture et le remplacement) : il est relu
                File.Delete(path + ".bak");
                File.WriteAllText(path + ".tmp", two.ToJson());
                Assert.False(File.Exists(path), "plus de fichier principal");
                Assert.Equal(2, file.Load().Favorites.Count, "« .tmp » relu");
                // Fichier vide et rien d'autre : bibliothèque vide, mais le fichier n'est pas perdu
                File.Delete(path + ".tmp");
                File.WriteAllText(path, "");
                Assert.Equal(0, file.Load().Favorites.Count, "vide");
                Assert.True(File.Exists(path + ".corrupt"), "mis de côté");
                // Nouvelle écriture après tout ça : normale
                file.Save(two);
                Assert.Equal(2, file.Load().Favorites.Count, "réécrit");
            }
            finally { Directory.Delete(dir, true); }

            // Format de la 1.4 (sans « version » ni « upNext ») relu ; JSON tronqué : illisible, pas « vide »
            var old = "{\"favorites\":[{\"id\":\"vod:1\",\"kind\":\"movie\",\"name\":\"Dune\"}],\"history\":[{\"id\":\"live:1\",\"kind\":\"live\",\"name\":\"TF1\"}]," +
                      "\"positions\":{\"vod:1\":{\"position\":600,\"duration\":6000,\"updated\":1760000000}},\"watched\":[\"ep:1\"],\"lastLiveId\":\"live:1\"}";
            var lib = LibraryData.FromJson(old);
            Assert.True(lib.IsFavorite("vod:1") && lib.IsWatched("ep:1") && lib.Resume("vod:1") != null && lib.LastLiveId == "live:1", "ancien format relu");
            Assert.True(lib.ToJson().StartsWith("{\"version\":1,"), "version écrite");
            Assert.Null(LibraryData.TryFromJson("{\"favorites\":[{\"id\":"), "JSON tronqué");
            Assert.Equal(0, LibraryData.FromJson("{\"favorites\":[{\"id\":").Favorites.Count, "FromJson reste tolérant");
        }

        /// <summary>1.5 : 60 zaps ne vident plus « Continuer à regarder » (plafonds séparés).</summary>
        public static void TestZappingKeepsContinueWatching()
        {
            var lib = new LibraryData();
            lib.AddHistory(MovieRef);
            lib.SavePosition(MovieRef, 1200, 6000, DateTimeOffset.UtcNow);
            for (int i = 0; i < 60; i++) lib.AddHistory(new ContentRef { Id = "live:" + i, Kind = ContentKind.Live, Name = "Chaîne " + i });
            Assert.Seq(new[] { "vod:1" }, lib.ContinueWatching().Select(r => r.Id), "le film reste à reprendre après 60 zaps");
            Assert.Equal(LibraryData.LiveHistoryMax, lib.History.Count(h => h.Kind == ContentKind.Live), "20 chaînes au plus");
            Assert.Equal("live:59", lib.RecentLive()[0].Id, "dernière chaîne en tête");
            for (int i = 0; i < 70; i++) lib.AddHistory(new ContentRef { Id = "vod:" + (100 + i), Kind = ContentKind.Movie, Name = "Film " + i });
            Assert.Equal(LibraryData.HistoryMax, lib.History.Count(h => h.Kind != ContentKind.Live), "60 contenus au plus");
            Assert.Equal(LibraryData.LiveHistoryMax, lib.History.Count(h => h.Kind == ContentKind.Live), "les chaînes restent");
            // Favoris et « vus » : index tenus à jour
            Assert.False(lib.IsFavorite("vod:1"), "pas favori");
            lib.ToggleFavorite(MovieRef);
            Assert.True(lib.IsFavorite("vod:1"), "favori");
            lib.Favorites.Clear();
            Assert.False(lib.IsFavorite("vod:1"), "liste vidée ailleurs");
            lib.MarkWatched("ep:9");
            Assert.True(lib.IsWatched("ep:9"), "vu");
            lib.MarkUnwatched("ep:9");
            Assert.False(lib.IsWatched("ep:9"), "plus vu");
        }

        static Episode Ep(int season, int number) =>
            new Episode("ep:" + season + "0" + number, season + "0" + number, "E" + number, season, number, "mkv", null, null, null, null);

        /// <summary>1.23 : saison 0 à la fin, vieille reprise ignorée, générique compté comme vu.</summary>
        public static void TestNextEpisodeOrderAndCredits()
        {
            var d = new SeriesDetails();
            d.Seasons[0] = new List<Episode> { Ep(0, 1) };
            d.Seasons[1] = new List<Episode> { Ep(1, 1), Ep(1, 2) };
            d.Seasons[2] = new List<Episode> { Ep(2, 1) };
            Assert.Seq(new[] { 1, 2, 0 }, d.SeasonNumbers, "spéciaux à la fin");
            Assert.Seq(new[] { "S01E01", "S01E02", "S02E01", "S00E01" }, d.AllEpisodes.Select(e => e.Label), "ordre de lecture");
            var lib = new LibraryData();
            Assert.Equal("S01E01", lib.NextEpisode(d.AllEpisodes)?.Episode.Label, "série neuve : S01E01, pas S00E01");
            Assert.Equal("S01E01", lib.NextEpisode(d.Seasons.Values.SelectMany(e => e).ToList())?.Episode.Label, "même dans l'ordre brut des saisons");
            // E1 arrêté à 92,6 %, puis E2 fini : la suite est proposée, pas « Reprendre S01E01 »
            var t0 = DateTimeOffset.UtcNow;
            var e1 = d.Seasons[1][0].Ref("9", "Série", null);
            var e2 = d.Seasons[1][1].Ref("9", "Série", null);
            Assert.False(lib.SavePosition(e1, 2500, 2700, t0), "92,6 % : pas fini");
            Assert.True(lib.SavePosition(e2, 2690, 2700, t0.AddMinutes(50)), "E2 fini");
            Assert.Equal("S02E01", lib.NextEpisode(d.AllEpisodes)?.Episode.Label, "vieille reprise ignorée");
            Assert.Null(lib.NextEpisode(d.AllEpisodes)?.Resume, "sans reprise");
            // Générique : vu s'il reste au plus min(180 s, 8 %)
            var s2 = d.Seasons[2][0].Ref("9", "Série", null);
            Assert.False(lib.SavePosition(s2, 2400, 2700, t0.AddMinutes(60)), "5 min avant la fin : pas fini");
            Assert.True(lib.SavePosition(s2, 2530, 2700, t0.AddMinutes(100)), "93,7 % d'un épisode de 45 min : vu");
            Assert.True(LibraryData.IsFinished(1250, 1320), "épisode de 22 min : 70 s avant la fin");
            Assert.False(LibraryData.IsFinished(1200, 1320), "2 min avant la fin d'un épisode de 22 min");
            Assert.True(LibraryData.IsFinished(6850, 7200), "film : 95 %");
            Assert.False(LibraryData.IsFinished(100, 0), "durée inconnue");
            Assert.Equal("S00E01", lib.NextEpisode(d.AllEpisodes)?.Episode.Label, "puis les spéciaux");
            lib.MarkWatched(d.Seasons[0][0].Id);
            lib.MarkWatched(e1.Id);
            Assert.Null(lib.NextEpisode(d.AllEpisodes), "tout vu");
            // Un épisode spécial vu seul ne fait pas sauter la saison 1
            var fresh = new LibraryData();
            fresh.MarkWatched(d.Seasons[0][0].Id);
            Assert.Equal("S01E01", fresh.NextEpisode(d.AllEpisodes)?.Episode.Label, "spécial vu d'abord");
        }

        /// <summary>1.24 : « épisode suivant » dans « Continuer à regarder », comme l'appelle le lecteur.</summary>
        public static void TestUpNextInContinueWatching()
        {
            var lib = new LibraryData();
            var t0 = DateTimeOffset.UtcNow;
            ContentRef E(int n) => new ContentRef { Id = "ep:" + n, Kind = ContentKind.Episode, Name = "S01E0" + n, SeriesId = "9", SeriesName = "Série", Season = 1, Episode = n };
            var e1 = E(1);
            var e2 = E(2);
            // Épisode lancé sans reprise (le lecteur appelle AddHistory puis SetUpNext du même épisode), quitté avant 15 s
            lib.AddHistory(e1);
            lib.SetUpNext(e1);
            Assert.Seq(new[] { "ep:1" }, lib.ContinueWatching().Select(r => r.Id), "série gardée, même quittée tout de suite");
            Assert.True(lib.IsUpNext("ep:1"), "proposé");
            // Position enregistrée : la vraie reprise passe avant, une seule carte pour la série
            lib.SavePosition(e1, 600, 2700, t0);
            Assert.Seq(new[] { "ep:1" }, lib.ContinueWatching().Select(r => r.Id), "une carte");
            Assert.Equal(600.0, lib.Resume(lib.ContinueWatching()[0].Id)?.Position, "avec sa position");
            // Fin de E1 (SavePosition renvoie vrai) puis SetUpNext(E2) : E2 à la place de E1, sans position
            lib.AddHistory(MovieRef);
            lib.SavePosition(MovieRef, 1200, 6000, t0);
            Assert.True(lib.SavePosition(e1, 2650, 2700, t0.AddMinutes(45)), "E1 fini");
            lib.SetUpNext(e2);
            Assert.Seq(new[] { "vod:1", "ep:2" }, lib.ContinueWatching().Select(r => r.Id), "épisode suivant à la place de l'épisode fini");
            Assert.Null(lib.Resume("ep:2"), "sans position");
            Assert.True(lib.IsUpNext("ep:2") && !lib.IsUpNext("ep:1"), "E2 proposé, plus E1");
            // Enregistré avec la bibliothèque
            var back = LibraryData.FromJson(lib.ToJson());
            Assert.Seq(new[] { "vod:1", "ep:2" }, back.ContinueWatching().Select(r => r.Id), "relu");
            Assert.Equal(lib.ToJson(), back.ToJson(), "relu à l'identique");
            // Un autre épisode de la série est relancé : l'entrée « suivant » disparaît
            lib.AddHistory(e1);
            Assert.False(lib.IsUpNext("ep:2"), "relance d'un autre épisode");
            Assert.Seq(new[] { "vod:1" }, lib.ContinueWatching().Select(r => r.Id), "E1 déjà vu : plus de carte pour la série");
            // Retrait depuis l'accueil : RemoveHistory retire aussi l'entrée « suivant » de la série
            lib.SetUpNext(e2);
            Assert.Seq(new[] { "ep:2", "vod:1" }, lib.ContinueWatching().Select(r => r.Id).OrderBy(x => x), "carte revenue");
            lib.RemoveHistory("ep:2");
            Assert.False(lib.IsUpNext("ep:2"), "retiré");
            Assert.Seq(new[] { "vod:1" }, lib.ContinueWatching().Select(r => r.Id), "plus de carte pour la série");
            // Épisode proposé puis marqué vu : la proposition tombe
            lib.AddHistory(e2);
            lib.SetUpNext(e2);
            lib.MarkWatched("ep:2");
            Assert.False(lib.IsUpNext("ep:2"), "vu");
            // Rien d'autre qu'un épisode de série n'est accepté
            lib.SetUpNext(MovieRef);
            Assert.False(lib.IsUpNext("vod:1"), "film refusé");
        }

        /// <summary>1.8 : identifiants sans jeton, migration de la bibliothèque, adresse actuelle avant l'enregistrée.</summary>
        public static void TestStableIdsAndCurrentUrls()
        {
            var a = Ids.FromUrl("http://cdn.example/hls/canal.m3u8?token=abc&x=1");
            Assert.Equal(a, Ids.FromUrl("http://cdn.example/hls/canal.m3u8?token=def&x=1"), "jeton ignoré");
            Assert.True(a != Ids.FromUrl("http://cdn.example/hls/autre.m3u8?token=abc&x=1"), "autre flux");
            Assert.True(a != Ids.FromUrl("http://cdn.example/hls/canal.m3u8?token=abc&x=2"), "autre paramètre gardé");
            Assert.Equal(Ids.LegacyFromUrl("http://cdn.example/x/y.m3u8?id=4"), Ids.FromUrl("http://cdn.example/x/y.m3u8?id=4"), "sans jeton : identifiant d'avant");
            Assert.Equal(Ids.FromUrl("http://cdn.example/a.m3u8"), Ids.FromUrl("http://moi:secret@cdn.example/a.m3u8"), "identifiants dans l'adresse");
            Assert.Equal("http://cdn.example/a.m3u8?b=2", Ids.StableUrl("http://cdn.example/a.m3u8?Token=1&b=2&expires=3"), "adresse stable");

            // Deux rafraîchissements, deux jetons : mêmes identifiants
            string Playlist(string token) => "#EXTM3U\n#EXTINF:-1,Une\nhttp://cdn.example/hls/une.m3u8?token=" + token +
                                             "\n#EXTINF:-1,Dune\nhttp://cdn.example/films/dune.mp4?token=" + token + "\n";
            var c1 = M3U.Catalog(Playlist("abc"));
            var c2 = M3U.Catalog(Playlist("def"));
            Assert.Seq(c1.Live.Select(c => c.Id), c2.Live.Select(c => c.Id), "chaînes");
            Assert.Seq(c1.Movies.Select(c => c.Id), c2.Movies.Select(c => c.Id), "films");
            // Jeton qui désigne le flux (même chemin pour toutes les chaînes) : jamais confondues
            var same = M3U.Catalog("#EXTM3U\n#EXTINF:-1,A\nhttp://cdn.example/play?token=1\n#EXTINF:-1,B\nhttp://cdn.example/play?token=2\n");
            Assert.Equal(2, same.Live.Select(c => c.Id).Distinct().Count(), "deux chaînes distinctes");
            Assert.Equal(Ids.LegacyFromUrl("http://cdn.example/play?token=1"), same.Live[0].Id, "identifiant d'avant gardé");

            // Bibliothèque de la 1.4 : identifiant avec jeton recalculé (favori, reprise)
            var oldUrl = "http://cdn.example/films/dune.mp4?token=abc";
            var oldId = Ids.LegacyFromUrl(oldUrl);
            var json = "{\"favorites\":[{\"id\":\"" + oldId + "\",\"kind\":\"movie\",\"name\":\"Dune\",\"url\":\"" + oldUrl + "\"}],\"history\":[]," +
                       "\"positions\":{\"" + oldId + "\":{\"position\":600,\"duration\":6000,\"updated\":1760000000}},\"watched\":[\"" + oldId + "x\"],\"lastLiveId\":null}";
            var lib = LibraryData.FromJson(json);
            var newId = c2.Movies.Single().Id;
            Assert.True(lib.IsFavorite(newId), "favori retrouvé");
            Assert.Equal(600.0, lib.Resume(newId)?.Position, "reprise retrouvée");

            // Lecture : l'adresse actuelle de la playlist (jeton à jour) avant celle enregistrée
            var source = Source.Playlist("http://listes.example/tv.m3u", null);
            PlaybackResolver.Remember(source, c2);
            Assert.Equal("http://cdn.example/films/dune.mp4?token=def", PlaybackResolver.Url(lib.Favorites[0], source), "jeton à jour");
            // Deux fournisseurs, même identifiant : l'autre serveur n'est pas joué à la place
            var foreign = new ContentRef { Id = newId, Kind = ContentKind.Movie, Name = "Dune", Url = "http://autre.example/films/dune.mp4" };
            Assert.Equal("http://autre.example/films/dune.mp4", PlaybackResolver.Url(foreign, source), "autre serveur");
            // Compte Xtream : ancienne adresse du même serveur (ancien mot de passe) refaite avec le compte courant
            var xtream = Source.Xtream(new XtreamAccount("http://srv.example:8080", "u", "nouveau"));
            var saved = new ContentRef { Id = "vod:5001", Kind = ContentKind.Movie, Name = "Dune", Ext = "mkv", Url = "http://srv.example:8080/movie/u/ancien/5001.mkv" };
            Assert.Equal("http://srv.example:8080/movie/u/nouveau/5001.mkv", PlaybackResolver.Url(saved, xtream), "mot de passe à jour");
            var elsewhere = new ContentRef { Id = "vod:5001", Kind = ContentKind.Movie, Name = "Dune", Url = "http://autre.example/movie/a/b/5001.mkv" };
            Assert.Equal("http://autre.example/movie/a/b/5001.mkv", PlaybackResolver.Url(elsewhere, xtream), "deux fournisseurs : pas mélangés");
            PlaybackResolver.Forget(source);
            Assert.Equal(oldUrl, PlaybackResolver.Url(lib.Favorites[0], source), "playlist oubliée : adresse enregistrée");
        }

        /// <summary>1.18 : abonnement expiré, banni, désactivé : messages traduits, compte joint à l'erreur.</summary>
        public static void TestAccountMessages()
        {
            var info = new AccountInfo { Authenticated = true, Status = "Expired", Expiry = new DateTimeOffset(2026, 11, 3, 12, 0, 0, TimeSpan.Zero) };
            var e = new FluxException(FluxError.AccountInactive, info.Status, account: info);
            Assert.Equal("Ton abonnement a expiré le 3 novembre 2026.", FluxException.MessageOf(e), "expiré");
            Assert.True(ReferenceEquals(info, e.Account), "compte joint à l'erreur");
            Assert.Equal("Ton abonnement a expiré.", FluxException.MessageOf(new FluxException(FluxError.AccountInactive, "Expired")), "sans date");
            Assert.Equal("Ton compte a été banni par le fournisseur.", FluxException.MessageOf(new FluxException(FluxError.AccountInactive, "Banned")), "banni");
            Assert.Equal("Ton compte a été désactivé par le fournisseur.", FluxException.MessageOf(new FluxException(FluxError.AccountInactive, "Disabled")), "désactivé");
            Assert.True(FluxException.MessageOf(new FluxException(FluxError.AccountInactive, "Pending")).Contains("Pending"), "autre état");
            Assert.False(FluxException.MessageOf(e).Contains("Expired"), "plus d'état brut en anglais");
            Tr.English = true;
            try
            {
                Assert.Equal("Your subscription expired on November 3, 2026.", FluxException.MessageOf(e), "en anglais, même créée en français");
                Assert.Equal("Your account has been banned by the provider.", new FluxException(FluxError.AccountInactive, "Banned").Message, "banni");
            }
            finally { Tr.English = false; }
        }

        /// <summary>1.19 : champ « is_adult » de Xtream (1, "1", true).</summary>
        public static void TestIsAdultFlag()
        {
            var live = XtreamParse.LiveStreams("[{\"stream_id\":1,\"name\":\"A\",\"is_adult\":1},{\"stream_id\":2,\"name\":\"B\",\"is_adult\":\"0\"}," +
                                               "{\"stream_id\":3,\"name\":\"C\"},{\"stream_id\":4,\"name\":\"D\",\"is_adult\":true},{\"stream_id\":5,\"name\":\"E\",\"is_adult\":\"1\"}]");
            Assert.Seq(new[] { true, false, false, true, true }, live.Select(c => c.IsAdult), "chaînes");
            Assert.True(XtreamParse.VodStreams("[{\"stream_id\":1,\"is_adult\":\"1\"}]")[0].IsAdult, "film");
            Assert.False(XtreamParse.VodStreams("[{\"stream_id\":1}]")[0].IsAdult, "film ordinaire");
            Assert.True(XtreamParse.SeriesList("[{\"series_id\":1,\"name\":\"S\",\"is_adult\":1}]")[0].IsAdult, "série");
            Assert.False(M3U.Catalog("#EXTM3U\n#EXTINF:-1,X\nhttp://h/1.ts\n").Live[0].IsAdult, "playlist : faux");
            Assert.True(new Movie("vod:1", "1", "X", null, null, null, "mp4", "", isAdult: true).IsAdult, "paramètre facultatif");
        }

        /// <summary>1.21, 1.22 : page du téléphone sans validation du navigateur ; adresse du guide complétée.</summary>
        public static void TestPhoneFormAcceptsBareAddresses()
        {
            var link = new PhoneLink("K7P2QX");
            var page = BodyOf(Ask(link, "GET", "/K7P2QX"));
            Assert.True(page.Contains(" novalidate>"), "pas de validation du navigateur");
            Assert.False(page.Contains("type=\"url\""), "champs texte (« 192.168.1.10:8080 » accepté)");
            Assert.True(page.Contains("name=\"server\" inputmode=\"url\""), "clavier d'adresse");
            var sent = Ask(link, "POST", "/K7P2QX", "type=m3u&url=192.168.1.10%3A8080%2Ftv.m3u&epg=guide.example%2Fepg.xml");
            Assert.Equal("http://192.168.1.10:8080/tv.m3u", sent.Source.PlaylistUrl, "playlist complétée");
            Assert.Equal("http://guide.example/epg.xml", sent.Source.EpgUrl, "guide complété");
            Assert.Equal("http://guide.example/epg.xml", Source.Playlist("http://x/l.m3u", " guide.example/epg.xml ").EpgUrl, "Source.Playlist");
            Assert.Equal("https://g.example/e.xml", Source.Playlist("http://x/l.m3u", "https://g.example/e.xml").EpgUrl, "adresse complète inchangée");
            Assert.Null(Source.Playlist("http://x/l.m3u", "  ").EpgUrl, "pas de guide");
            // Mot de passe envoyé du téléphone : espaces internes gardées, celles des extrémités retirées (comme sur iPhone)
            link.Report(PhoneLinkState.Failed, "x");
            var spaced = Ask(link, "POST", "/K7P2QX", "type=xtream&server=h.example&user=moi&pass=+mot+de+passe+");
            Assert.Equal("mot de passe", spaced.Source.Account.Password, "espaces des extrémités retirées");
        }

        /// <summary>1.36 : au plus 8 connexions à la fois.</summary>
        public static async Task TestPhoneLinkLimitsConnections()
        {
            var link = new PhoneLink("K7P2QX");
            var mute = Enumerable.Range(0, PhoneLink.MaxConnections)
                                 .Select(_ => link.ServeAsync(new MuteStream(), Stream.Null, TimeSpan.FromSeconds(1))).ToList();
            var output = new MemoryStream();
            var started = DateTime.UtcNow;
            Assert.Null(await link.ServeAsync(new MemoryStream(Bytes("GET /K7P2QX HTTP/1.1\r\nHost: x\r\n\r\n")), output, TimeSpan.FromSeconds(5)), "connexion de trop");
            Assert.Equal(0L, output.Length, "coupée sans réponse");
            Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(1), "aussitôt");
            await Task.WhenAll(mute);
            var again = new MemoryStream();
            await link.ServeAsync(new MemoryStream(Bytes("GET /K7P2QX HTTP/1.1\r\nHost: x\r\n\r\n")), again, TimeSpan.FromSeconds(5), "192.168.1.20");
            Assert.True(Encoding.ASCII.GetString(again.ToArray()).StartsWith("HTTP/1.1 200 "), "servie de nouveau");
        }

        /// <summary>Point 22 : base64 en clair, durées, recherche avec œ/æ/ß, mot de passe, erreurs réseau par code.</summary>
        public static void TestTextAndNetworkDetails()
        {
            Assert.Equal("News", XtreamParse.Base64("News"), "titre en clair");
            Assert.Equal("Info", XtreamParse.Base64("Info"), "titre en clair");
            Assert.Equal("Le Journal", XtreamParse.Base64("Le Journal"), "titre en clair avec espace");
            Assert.Equal("Journal de 20 h", XtreamParse.Base64(Convert.ToBase64String(Encoding.UTF8.GetBytes("Journal de 20 h"))), "base64");
            Assert.Equal("Météo", XtreamParse.Base64(Convert.ToBase64String(Encoding.UTF8.GetBytes("Météo")).TrimEnd('=')), "base64 sans « = »");
            Assert.Equal("", XtreamParse.Base64(null), "rien");

            Assert.Equal(6720, XtreamParse.ParseDuration("01:52"), "01:52 = 1 h 52");
            Assert.Equal(2730, XtreamParse.ParseDuration("45:30"), "45:30 = 45 min 30 s");
            Assert.Equal(300, XtreamParse.ParseDuration("300"), "300 = 5 min, pas 5 h");
            Assert.Equal(5700, XtreamParse.ParseDuration("95"), "95 = 95 min");
            Assert.Equal(6720, XtreamParse.ParseDuration("1h52"), "1h52");
            Assert.Equal(6720, XtreamParse.ParseDuration("1 h 52 min"), "1 h 52 min");
            Assert.Equal(7200, XtreamParse.ParseDuration("2h"), "2h");
            Assert.Null(XtreamParse.ParseDuration("aa:bb"), "illisible");
            Assert.Null(XtreamParse.ParseDuration(" "), "vide");

            Assert.True(TextTools.Matches("Le Cœur des hommes", TextTools.QueryWords("coeur")), "œ");
            Assert.True(TextTools.Matches("Ægypte", TextTools.QueryWords("aegypte")), "æ");
            Assert.True(TextTools.Matches("Die Straße", TextTools.QueryWords("strasse")), "ß");
            Assert.Equal("oeuvre", TextTools.Fold("Œuvre"), "Fold");
            // Les identifiants des séries de playlist ne changent pas pour autant
            var show = M3U.Catalog("#EXTM3U\n#EXTINF:-1 group-title=\"Séries\",Sœurs S01 E01\nhttp://h/s/1.mkv\n").Series.Single();
            Assert.Equal("m3us:" + Hash.Fnv1a64Hex("Séries\u001F" + "sœurs"), show.Id, "identifiant de série inchangé");

            Assert.Equal("mot de passe", new XtreamAccount("h", "u", " mot de passe ").Password, "espaces des extrémités retirées, internes gardées");
            Assert.Equal("abc", new XtreamAccount("h", "u", "abc\r\n").Password, "retour à la ligne retiré");
            Assert.Equal("a b", Source.FromJson(Source.Xtream(new XtreamAccount("h", "u", "a b")).ToJson()).Account.Password, "relu tel quel");

            var dns = new System.Net.Http.HttpRequestException("Erreur", new Exception("Le nom du serveur n’a pas pu être résolu") { HResult = unchecked((int)0x80072EE7) });
            Assert.Equal("Connexion impossible\u00A0: serveur introuvable.", HttpLoader.Map(dns, true).Message, "nom introuvable, reconnu par son code");
            var refused = new System.Net.Http.HttpRequestException("Erreur", new System.Net.Sockets.SocketException((int)System.Net.Sockets.SocketError.ConnectionRefused));
            Assert.Equal("Connexion impossible\u00A0: le serveur refuse la connexion.", HttpLoader.Map(refused, true).Message, "connexion refusée");
            Assert.Equal(FluxError.Timeout, HttpLoader.Map(new Exception("x") { HResult = unchecked((int)0x80072EE2) }, true).Kind, "délai dépassé");
            Assert.True(HttpLoader.Map(new Exception("x", new System.Security.Authentication.AuthenticationException("y")), true).Message.Contains("http://"), "TLS");
            Assert.Equal(FluxError.Offline, HttpLoader.Map(dns, false).Kind, "hors ligne");
            Assert.Equal("Pas de connexion internet.", FluxException.MessageOf(new FluxException(FluxError.Offline)), "message hors ligne");
        }

        /// <summary>1.6 : délai d'inactivité, et non plus délai total.</summary>
        public static async Task TestSlowButSteadyDownload()
        {
            var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            listener.Start();
            int port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
            int pauseMs = 150;
            var serving = Task.Run(async () =>
            {
                while (true)
                {
                    System.Net.Sockets.TcpClient client;
                    try { client = await listener.AcceptTcpClientAsync(); }
                    catch (Exception) { return; }
                    _ = Task.Run(async () =>
                    {
                        using (client)
                        {
                            try
                            {
                                var stream = client.GetStream();
                                var request = new byte[4096];
                                await stream.ReadAsync(request, 0, request.Length);
                                var head = Bytes("HTTP/1.1 200 OK\r\nContent-Length: 12000\r\nConnection: close\r\n\r\n");
                                await stream.WriteAsync(head, 0, head.Length);
                                var chunk = Bytes(new string('x', 1000));
                                for (int i = 0; i < 12; i++)
                                {
                                    await Task.Delay(pauseMs);
                                    await stream.WriteAsync(chunk, 0, chunk.Length);
                                    await stream.FlushAsync();
                                }
                            }
                            catch (Exception) { }
                        }
                    });
                }
            });
            var dir = TempDir();
            try
            {
                var url = "http://127.0.0.1:" + port + "/lent";
                // 12 blocs espacés de 150 ms (1,8 s en tout) avec un délai d'une seconde : le transfert avance, il n'est plus coupé
                Assert.Equal(12000, (await HttpLoader.BytesAsync(url, TimeSpan.FromSeconds(1))).Length, "lent mais continu");
                var file = Path.Combine(dir, "lent.bin");
                await HttpLoader.DownloadAsync(url, file, TimeSpan.FromSeconds(1));
                Assert.Equal(12000L, new FileInfo(file).Length, "vers un fichier aussi");
                // Serveur muet plus longtemps que le délai : coupé
                pauseMs = 1500;
                try
                {
                    await HttpLoader.BytesAsync(url, TimeSpan.FromSeconds(1));
                    throw new Exception("un délai dépassé était attendu");
                }
                catch (FluxException e) { Assert.Equal(FluxError.Timeout, e.Kind, "silence trop long"); }
                Assert.Equal(0, Directory.GetFiles(dir, "*.part").Length, "pas de fichier partiel");
            }
            finally
            {
                listener.Stop();
                await Task.WhenAny(serving, Task.Delay(2000));
                Directory.Delete(dir, true);
            }
        }

        /// <summary>
        /// 1.2, 1.9, 1.11, 1.18 avec un vrai serveur Xtream local : page d'erreur et JSON coupé sans effet sur
        /// la liste, élément cassé sauté, « Actualiser », un seul téléchargement pour deux demandes, fiche de
        /// série vide jamais gardée, compte expiré.
        /// </summary>
        public static async Task TestXtreamErrorPagesKeepLists()
        {
            string account = "{\"user_info\":{\"auth\":1,\"status\":\"Active\"}}";
            string cats = "[{\"category_id\":\"1\",\"category_name\":\"Générales\"}]";
            string streams = "[{\"stream_id\":1,\"name\":\"Une\",\"category_id\":\"1\"},{\"stream_id\":2,\"name\":\"Deux\",\"category_id\":\"1\"}]";
            string series = "{\"episodes\":{\"1\":[{\"id\":\"801\",\"title\":\"Un\"}]}}";
            int liveCalls = 0, vodCalls = 0;
            using (var server = LocalServer.Start(async ctx =>
            {
                switch (ctx.Request.QueryString["action"])
                {
                    case null: await LocalServer.Send(ctx, account); break;
                    case "get_live_categories": await LocalServer.Send(ctx, cats); break;
                    case "get_live_streams": Interlocked.Increment(ref liveCalls); await LocalServer.Send(ctx, streams); break;
                    case "get_series_info": await LocalServer.Send(ctx, series); break;
                    case "get_vod_streams":
                        Interlocked.Increment(ref vodCalls);
                        await Task.Delay(300);
                        await LocalServer.Send(ctx, "[{\"stream_id\":7,\"name\":\"Film\"}]");
                        break;
                    default: await LocalServer.Send(ctx, "[]"); break;
                }
            }))
            {
                if (server == null) return;
                var dir = TempDir();
                try
                {
                    var source = Source.Xtream(new XtreamAccount(server.Prefix, "u", "p"));
                    async Task<int> Count(Repository r, bool force = false) => (await r.LiveAsync(force)).Channels.Count;
                    Assert.Equal(2, await Count(new Repository(source, dir)), "liste initiale");
                    var file = Directory.GetFiles(dir, "live_streams.json", SearchOption.AllDirectories).Single();

                    // Page d'erreur HTML (code 200) : la liste qui marche reste, maintenant et au lancement suivant
                    streams = "<html><body>Maintenance</body></html>";
                    Assert.Equal(2, await Count(new Repository(source, dir), true), "page d'erreur");
                    Assert.Equal(2, await Count(new Repository(source, dir)), "au lancement suivant");
                    Assert.True(File.ReadAllText(file).StartsWith("["), "cache intact");
                    Assert.True(DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > TimeSpan.FromHours(11), "nouvel essai dans une demi-heure");
                    // JSON coupé : idem
                    streams = "[{\"stream_id\":1,\"name\":\"Une\"},{\"stream_id\":2,";
                    Assert.Equal(2, await Count(new Repository(source, dir), true), "JSON coupé");
                    // Élément cassé au milieu : sauté, les autres gardés (liste complète : elle remplace l'ancienne)
                    streams = "[{\"stream_id\":1,\"name\":\"Une\"},{\"stream_id\":2,\"name\":NaN},{\"stream_id\":3,\"name\":\"Trois\"}]";
                    var live = await new Repository(source, dir).LiveAsync(true);
                    Assert.Seq(new[] { "live:1", "live:3" }, live.Channels.Select(c => c.Id), "élément cassé sauté");
                    // Cache tronqué sur le disque (app tuée pendant une écriture) : jugé incomplet, retéléchargé
                    File.WriteAllText(file, "[{\"stream_id\":1,\"name\":\"Une\"},{\"stream_");
                    int before = liveCalls;
                    Assert.Equal(2, await Count(new Repository(source, dir)), "cache tronqué retéléchargé");
                    Assert.Equal(before + 1, liveCalls, "un téléchargement");

                    // « Actualiser » : retéléchargé même si le cache est frais, sans rien effacer d'abord
                    var repo = new Repository(source, dir);
                    Assert.Equal(2, await Count(repo), "chargé");
                    before = liveCalls;
                    Assert.Equal(2, await Count(repo), "en mémoire");
                    Assert.Equal(before, liveCalls, "pas retéléchargé");
                    repo.RequestRefresh();
                    streams = "[{\"stream_id\":1,\"name\":\"Une\"},{\"stream_id\":2,\"name\":\"Deux\"},{\"stream_id\":4,\"name\":\"Quatre\"}]";
                    Assert.Equal(3, await Count(repo), "actualisé");
                    Assert.Equal(before + 1, liveCalls, "retéléchargé une fois");
                    Assert.Equal(3, await Count(repo), "puis en mémoire");
                    repo.RequestRefresh();
                    streams = "<html>Panne</html>";
                    Assert.Equal(3, await Count(repo), "serveur en panne : la liste reste");

                    // Deux demandes en même temps (recherche tapée vite) : un seul téléchargement
                    var first = repo.AllMoviesAsync();
                    var second = repo.AllMoviesAsync();
                    await Task.WhenAll(first, second);
                    Assert.Equal(1, vodCalls, "un seul téléchargement");
                    Assert.True(ReferenceEquals(first.Result, second.Result), "même liste");

                    // Fiche de série : une réponse sans épisode n'est jamais gardée ; l'ancienne sert
                    var show = new Series("42", "Série", null, null, null, null, "1", null);
                    Assert.Equal(1, (await repo.SeriesDetailsAsync(show)).AllEpisodes.Count, "fiche");
                    repo.RequestRefresh();
                    series = "{\"episodes\":[]}";
                    Assert.Equal(1, (await repo.SeriesDetailsAsync(show)).AllEpisodes.Count, "fiche vide reçue : l'ancienne sert");
                    var otherDir = TempDir();
                    try
                    {
                        var other = new Repository(Source.Xtream(new XtreamAccount(server.Prefix, "v", "p")), otherDir);
                        Assert.Equal(0, (await other.SeriesDetailsAsync(show)).AllEpisodes.Count, "fiche vide");
                        Assert.Equal(0, Directory.GetFiles(otherDir, "seriesinfo_*", SearchOption.AllDirectories).Length, "jamais gardée");
                        // Aucune liste connue et une page d'erreur : message clair
                        try
                        {
                            await other.LiveAsync();
                            throw new Exception("une erreur était attendue");
                        }
                        catch (FluxException e) { Assert.Equal(FluxError.UnexpectedResponse, e.Kind, "page d'erreur sans liste connue"); }
                    }
                    finally { Directory.Delete(otherDir, true); }

                    // Compte expiré : erreur avec le compte, message traduit, Account gardé
                    account = "{\"user_info\":{\"auth\":1,\"status\":\"Expired\",\"exp_date\":\"1793707200\"}}";
                    var checking = new Repository(source, dir);
                    try
                    {
                        await checking.CheckAccountAsync();
                        throw new Exception("compte expiré attendu");
                    }
                    catch (FluxException e)
                    {
                        Assert.Equal(FluxError.AccountInactive, e.Kind, "compte inactif");
                        Assert.Equal("Ton abonnement a expiré le 3 novembre 2026.", FluxException.MessageOf(e), "message");
                        Assert.True(e.Account != null && checking.Account != null, "compte gardé");
                    }
                    // Panel qui refuse la connexion d'un compte expiré (auth = 0) : expliqué quand même
                    account = "{\"user_info\":{\"auth\":0,\"status\":\"Expired\"}}";
                    try { await checking.CheckAccountAsync(); throw new Exception("erreur attendue"); }
                    catch (FluxException e) { Assert.Equal(FluxError.AccountInactive, e.Kind, "refusé car expiré"); }
                    account = "{\"user_info\":{\"auth\":0}}";
                    try { await checking.CheckAccountAsync(); throw new Exception("erreur attendue"); }
                    catch (FluxException e) { Assert.Equal(FluxError.AuthRefused, e.Kind, "identifiants refusés"); }
                    Assert.Null(checking.LastGuideError, "pas de guide XMLTV pour un compte Xtream");
                }
                finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
            }
        }

        /// <summary>1.4, 1.22 : le guide revient après « Actualiser » ou un échec, et sa dernière erreur est connue.</summary>
        public static async Task TestGuideReloadsAndReportsErrors()
        {
            var now = DateTimeOffset.UtcNow;
            string guide = GuideXml(now, "TF1.fr", "En cours");
            int guideStatus = 200, playlistCalls = 0;
            using (var server = LocalServer.Start(async ctx =>
            {
                var path = ctx.Request.Url.AbsolutePath;
                if (path == "/liste.m3u")
                {
                    Interlocked.Increment(ref playlistCalls);
                    await LocalServer.Send(ctx, "#EXTM3U\n#EXTINF:-1 tvg-id=\"TF1.fr\",TF1\nhttp://cdn.example/1.m3u8\n");
                }
                else if (path == "/guide.xml") await LocalServer.Send(ctx, guide, guideStatus);
                else await LocalServer.Send(ctx, "", 404);
            }))
            {
                if (server == null) return;
                var dirs = new List<string>();
                string Dir() { var d = TempDir(); dirs.Add(d); return d; }
                async Task<string> TitleOf(Repository r)
                {
                    var ch = (await r.LiveAsync()).Channels[0];
                    return (await r.ProgrammesAsync(ch)).SingleOrDefault()?.Title;
                }
                try
                {
                    // Adresse du guide sans « http:// » : complétée, le guide marche
                    var source = Source.Playlist(server.Prefix + "liste.m3u", server.Prefix.Substring("http://".Length) + "guide.xml");
                    var repo = new Repository(source, Dir());
                    Assert.Equal("En cours", await TitleOf(repo), "guide chargé");
                    Assert.Null(repo.LastGuideError, "pas d'erreur");

                    // « Actualiser » : le guide est retéléchargé (avant, il disparaissait jusqu'au redémarrage)
                    guide = GuideXml(now, "TF1.fr", "Nouveau");
                    repo.RequestRefresh();
                    Assert.Equal("Nouveau", await TitleOf(repo), "guide après « Actualiser »");
                    // Cache effacé (déconnexion) puis nouvelle demande : le guide revient aussi
                    repo.ClearCache();
                    Assert.Equal("Nouveau", await TitleOf(repo), "guide après ClearCache");

                    // Serveur du guide en panne à l'actualisation : l'ancien guide reste, l'erreur est connue
                    guideStatus = 503;
                    repo.RequestRefresh();
                    Assert.Equal("Nouveau", await TitleOf(repo), "ancien guide gardé");
                    Assert.True(repo.LastGuideError?.Contains("503") == true, "erreur du guide : " + repo.LastGuideError);

                    // Premier chargement raté, sans copie : rien de figé, nouvel essai une demi-heure plus tard
                    var first = new Repository(source, Dir());
                    Assert.Null(await TitleOf(first), "pas de guide");
                    Assert.True(first.LastGuideError != null, "erreur signalée");
                    guideStatus = 200;
                    typeof(Repository).GetField("xmltvNext", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(first, default(DateTimeOffset));
                    string title = null;
                    for (int i = 0; i < 100 && title == null; i++)
                    {
                        title = await TitleOf(first);
                        if (title == null) await Task.Delay(50);
                    }
                    Assert.Equal("Nouveau", title, "guide revenu au nouvel essai");
                    Assert.Null(first.LastGuideError, "erreur effacée");

                    // Guide sans aucun programme pour les chaînes de la playlist
                    guide = GuideXml(now, "Autre.fr", "Ailleurs");
                    var empty = new Repository(source, Dir());
                    Assert.Null(await TitleOf(empty), "rien pour TF1");
                    Assert.True(empty.LastGuideError?.Contains("aucun programme") == true, "erreur : " + empty.LastGuideError);
                    // Adresse du guide invalide
                    var bad = new Repository(Source.Playlist(server.Prefix + "liste.m3u", "ftp://guide.example/epg.xml"), Dir());
                    Assert.Null(await TitleOf(bad), "pas de guide");
                    Assert.True(bad.LastGuideError?.Contains("adresse du guide") == true, "erreur : " + bad.LastGuideError);

                    // Chargement forcé (« Actualiser ») pendant qu'une page charge : un seul téléchargement
                    var busy = new Repository(source, Dir());
                    int before = playlistCalls;
                    var page = busy.VodCategoriesAsync();
                    var forced = busy.LiveAsync(true);
                    await Task.WhenAll(page, forced);
                    Assert.Equal(before + 1, playlistCalls, "un seul téléchargement de la playlist");
                    Assert.Equal(1, forced.Result.Channels.Count, "chaînes");
                }
                finally
                {
                    foreach (var d in dirs)
                        try { Directory.Delete(d, true); } catch (IOException) { }
                }
            }
        }

        // ───────────────────────────── Lot 3 : confort ─────────────────────────────

        /// <summary>Copies du cache vieillies de 13 h (périmées).</summary>
        static void Age(string dir, params string[] names)
        {
            foreach (var name in names)
                foreach (var f in Directory.GetFiles(dir, name, SearchOption.AllDirectories))
                    File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddHours(-13));
        }

        /// <summary>Fichiers partiels laissés dans le cache (téléchargement arrêté).</summary>
        static string[] Leftovers(string dir) =>
            Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Where(f => f.EndsWith(".new") || f.EndsWith(".part")).ToArray();

        static async Task Within(Task task, int ms, string what)
        {
            if (await Task.WhenAny(task, Task.Delay(ms)) != task) throw new Exception(what + " : rien au bout de " + ms + " ms");
        }

        static string Streams(params string[] names) =>
            "[" + string.Join(",", names.Select((n, i) => "{\"stream_id\":" + (i + 1) + ",\"name\":\"" + n + "\",\"category_id\":\"1\"}")) + "]";

        /// <summary>
        /// 3.13 (Xtream) : copie périmée rendue tout de suite et remplacée en arrière-plan, un seul téléchargement pour
        /// plusieurs demandes, avis seulement si la liste change, échec sans effet ni nouvel essai en boucle.
        /// </summary>
        public static async Task TestStaleListsShownAtOnce()
        {
            string cats = "[{\"category_id\":\"1\",\"category_name\":\"Générales\"}]";
            string streams = Streams("Une", "Deux");
            int delay = 0, status = 200, streamCalls = 0;
            using (var server = LocalServer.Start(async ctx =>
            {
                switch (ctx.Request.QueryString["action"])
                {
                    case "get_live_categories": await LocalServer.Send(ctx, cats); break;
                    case "get_live_streams":
                        Interlocked.Increment(ref streamCalls);
                        await Task.Delay(delay);
                        await LocalServer.Send(ctx, streams, status);
                        break;
                    default: await LocalServer.Send(ctx, "[]"); break;
                }
            }))
            {
                if (server == null) return;
                var dir = TempDir();
                try
                {
                    var source = Source.Xtream(new XtreamAccount(server.Prefix, "u", "p"));
                    // Première ouverture, aucune copie : on attend le téléchargement ; rien de périmé, pas d'avis
                    var first = new Repository(source, dir);
                    int firstUpdates = 0;
                    first.ListsUpdated += () => Interlocked.Increment(ref firstUpdates);
                    Assert.Equal(2, (await first.LiveAsync()).Channels.Count, "première ouverture");
                    await first.RefreshStaleAsync();
                    Assert.Equal(0, firstUpdates, "copie fraîche : pas d'avis");
                    Assert.Equal(1, streamCalls, "un téléchargement");

                    // Copie de plus de 12 h, serveur lent et nouvelle liste : l'ancienne est rendue tout de suite
                    Age(dir, "live_categories.json", "live_streams.json");
                    streams = Streams("Une", "Deux", "Trois");
                    delay = 1500;
                    var repo = new Repository(source, dir);
                    var updated = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    int updates = 0;
                    repo.ListsUpdated += () =>
                    {
                        Interlocked.Increment(ref updates);
                        updated.TrySetResult(true);
                    };
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    var old = await repo.LiveAsync();
                    Assert.True(clock.ElapsedMilliseconds < 1000, "rendue sans attendre le serveur (" + clock.ElapsedMilliseconds + " ms)");
                    Assert.Equal(2, old.Channels.Count, "ancienne copie");
                    // Autre demande et retour de veille pendant la mise à jour : toujours un seul téléchargement
                    Assert.True(ReferenceEquals(old, await repo.LiveAsync()), "même liste en attendant");
                    var resume = repo.RefreshStaleAsync();
                    await Within(updated.Task, 15000, "avis de mise à jour");
                    await resume;
                    var fresh = await repo.LiveAsync();
                    Assert.Equal(3, fresh.Channels.Count, "nouvelle liste déjà en mémoire");
                    Assert.Equal(2, streamCalls, "un seul téléchargement pour la mise à jour");
                    Assert.Equal(1, updates, "un seul avis");
                    Assert.Equal(0, Leftovers(dir).Length, "pas de fichier partiel");
                    var file = Directory.GetFiles(dir, "live_streams.json", SearchOption.AllDirectories).Single();
                    var catFile = Directory.GetFiles(dir, "live_categories.json", SearchOption.AllDirectories).Single();
                    Assert.True(File.ReadAllText(file).Contains("Trois"), "cache remplacé");
                    Assert.True(DateTime.UtcNow - File.GetLastWriteTimeUtc(file) < TimeSpan.FromMinutes(5), "copie fraîche");
                    Assert.True(DateTime.UtcNow - File.GetLastWriteTimeUtc(catFile) < TimeSpan.FromMinutes(5), "catégories identiques : de nouveau fraîches");

                    // Rien de nouveau sur le serveur : vérifié, mais pas d'avis
                    delay = 0;
                    Age(dir, "live_categories.json", "live_streams.json");
                    var same = new Repository(source, dir);
                    int sameUpdates = 0;
                    same.ListsUpdated += () => Interlocked.Increment(ref sameUpdates);
                    Assert.Equal(3, (await same.LiveAsync()).Channels.Count, "copie");
                    await same.RefreshStaleAsync();
                    Assert.Equal(3, streamCalls, "vérifiée sur le serveur");
                    Assert.Equal(0, sameUpdates, "contenu identique : pas d'avis");
                    Assert.True(DateTime.UtcNow - File.GetLastWriteTimeUtc(file) < TimeSpan.FromMinutes(5), "de nouveau fraîche");

                    // Échecs en arrière-plan (page d'erreur, serveur en panne) : la liste reste, rien n'est levé, pas de
                    // nouvel essai avant une demi-heure
                    foreach (var (body, code) in new[] { ("<html><body>Maintenance</body></html>", 200), (Streams("X"), 503) })
                    {
                        Age(dir, "live_categories.json", "live_streams.json");
                        streams = body;
                        status = code;
                        var failing = new Repository(source, dir);
                        int failingUpdates = 0;
                        failing.ListsUpdated += () => Interlocked.Increment(ref failingUpdates);
                        int before = streamCalls;
                        Assert.Equal(3, (await failing.LiveAsync()).Channels.Count, "ancienne liste (" + code + ")");
                        await failing.RefreshStaleAsync();
                        Assert.Equal(before + 1, streamCalls, "un essai (" + code + ")");
                        Assert.Equal(0, failingUpdates, "pas d'avis (" + code + ")");
                        Assert.Equal(3, (await failing.LiveAsync()).Channels.Count, "liste gardée (" + code + ")");
                        await failing.RefreshStaleAsync();
                        Assert.Equal(before + 1, streamCalls, "pas de nouvel essai tout de suite (" + code + ")");
                        Assert.True(File.ReadAllText(file).Contains("Trois"), "cache intact (" + code + ")");
                        Assert.True(DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > TimeSpan.FromHours(11), "nouvel essai dans une demi-heure (" + code + ")");
                        // « force » attend toujours le téléchargement (et l'ancienne liste sert s'il échoue)
                        Assert.Equal(3, (await failing.LiveAsync(true)).Channels.Count, "« force » (" + code + ")");
                        Assert.Equal(before + 2, streamCalls, "« force » télécharge (" + code + ")");
                    }
                    status = 200;
                    streams = Streams("Neuf");
                    Assert.Equal(1, (await new Repository(source, dir).LiveAsync(true)).Channels.Count, "« force » : nouvelle liste");
                }
                finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
            }
        }

        /// <summary>
        /// 3.13 (playlist) : copie périmée rendue tout de suite, listes tirées refaites après la mise à jour ; mémoire
        /// libérée (app en arrière-plan) puis retour de veille ; démonstration jamais mise à jour.
        /// </summary>
        public static async Task TestStalePlaylistAndDemo()
        {
            string playlist = "#EXTM3U\n#EXTINF:-1 group-title=\"Infos\",Une\nhttp://cdn.example/1.m3u8\n";
            int calls = 0, delay = 0;
            using (var server = LocalServer.Start(async ctx =>
            {
                Interlocked.Increment(ref calls);
                await Task.Delay(delay);
                await LocalServer.Send(ctx, playlist);
            }))
            {
                if (server == null) return;
                var dir = TempDir();
                try
                {
                    var source = Source.Playlist(server.Prefix + "liste.m3u", null);
                    Assert.Equal(1, (await new Repository(source, dir).LiveAsync()).Channels.Count, "première ouverture");

                    Age(dir, "playlist.m3u");
                    playlist += "#EXTINF:-1 group-title=\"Sport\",Deux\nhttp://cdn.example/2.m3u8\n" +
                                "#EXTINF:-1 group-title=\"Films\",Dune (2021)\nhttp://cdn.example/movie/u/p/5.mkv\n";
                    delay = 1500;
                    var repo = new Repository(source, dir);
                    int updates = 0;
                    var updated = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    repo.ListsUpdated += () =>
                    {
                        Interlocked.Increment(ref updates);
                        updated.TrySetResult(true);
                    };
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    var live = await repo.LiveAsync();
                    var vod = await repo.VodCategoriesAsync();
                    Assert.True(clock.ElapsedMilliseconds < 1000, "rendues sans attendre le serveur (" + clock.ElapsedMilliseconds + " ms)");
                    Assert.Equal(1, live.Channels.Count, "ancienne playlist");
                    Assert.Equal(0, vod.Count, "pas encore de films");
                    await Within(updated.Task, 15000, "avis de mise à jour");
                    Assert.Equal(2, (await repo.LiveAsync()).Channels.Count, "nouvelle playlist");
                    Assert.Equal(1, (await repo.VodCategoriesAsync()).Count, "listes tirées refaites");
                    Assert.Equal("Dune", (await repo.AllMoviesAsync()).Single().Name, "films de la nouvelle playlist");
                    Assert.Equal(2, calls, "un seul téléchargement");
                    Assert.Equal(1, updates, "un avis");

                    // App en arrière-plan (mémoire libérée) puis retour de veille : copie périmée mise à jour, app prévenue
                    delay = 0;
                    Age(dir, "playlist.m3u");
                    playlist += "#EXTINF:-1 group-title=\"Sport\",Trois\nhttp://cdn.example/3.m3u8\n";
                    repo.ReleaseMemory();
                    await repo.RefreshStaleAsync();
                    Assert.Equal(2, updates, "prévenue au retour");
                    int before = calls;
                    Assert.Equal(3, (await repo.LiveAsync()).Channels.Count, "nouvelle liste");
                    Assert.Equal(before, calls, "déjà en mémoire, sans téléchargement");

                    // Nouvelle version arrivée pendant que la mémoire était libérée : signalée au retour de veille
                    Age(dir, "playlist.m3u");
                    playlist += "#EXTINF:-1 group-title=\"Sport\",Quatre\nhttp://cdn.example/4.m3u8\n";
                    delay = 800;
                    var sleepy = new Repository(source, dir);
                    int sleepyUpdates = 0;
                    sleepy.ListsUpdated += () => Interlocked.Increment(ref sleepyUpdates);
                    Assert.Equal(3, (await sleepy.LiveAsync()).Channels.Count, "copie périmée");
                    sleepy.ReleaseMemory();
                    await sleepy.RefreshStaleAsync();
                    Assert.Equal(1, sleepyUpdates, "mise à jour arrivée en arrière-plan : signalée");
                    Assert.Equal(4, (await sleepy.LiveAsync()).Channels.Count, "relue");

                    // Démonstration : rien à mettre à jour, jamais d'avis
                    var demoDir = TempDir();
                    try
                    {
                        var demo = new Repository(Source.Demo, demoDir);
                        int demoUpdates = 0;
                        demo.ListsUpdated += () => Interlocked.Increment(ref demoUpdates);
                        Assert.Equal(Demo.Channels.Count, (await demo.LiveAsync()).Channels.Count, "démo");
                        Assert.True(demo.RefreshStaleAsync().IsCompleted, "démo : rien à faire");
                        demo.ReleaseMemory();
                        Assert.Equal(8, (await demo.MoviesAsync((await demo.VodCategoriesAsync())[0].Id)).Count, "films de la démo");
                        Assert.Equal(0, demoUpdates, "démo : pas d'avis");
                        Assert.Equal(0, Directory.GetFiles(demoDir, "*", SearchOption.AllDirectories).Length, "démo : rien sur le disque");
                    }
                    finally { Directory.Delete(demoDir, true); }
                }
                finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
            }
        }

        /// <summary>
        /// 3.11 : jeton transmis jusqu'au téléchargement ; annulé → OperationCanceledException, cache intact, pas de
        /// fichier partiel, rien d'« empoisonné » pour l'appel suivant ; un appel annulé n'arrête pas les autres.
        /// </summary>
        public static async Task TestCancellation()
        {
            string account = "{\"user_info\":{\"auth\":1,\"status\":\"Active\"}}";
            string cats = "[{\"category_id\":\"1\",\"category_name\":\"Générales\"}]";
            string streams = Streams("Une");
            string playlist = "#EXTM3U\n#EXTINF:-1,Une\nhttp://cdn.example/1.m3u8\n";
            int delay = 0, requests = 0, vodCalls = 0;
            using (var server = LocalServer.Start(async ctx =>
            {
                Interlocked.Increment(ref requests);
                var action = ctx.Request.QueryString["action"];
                if (action == "get_vod_categories") Interlocked.Increment(ref vodCalls);
                await Task.Delay(delay);
                if (ctx.Request.Url.AbsolutePath == "/liste.m3u") await LocalServer.Send(ctx, playlist);
                else if (action == null) await LocalServer.Send(ctx, account);
                else await LocalServer.Send(ctx, action == "get_live_streams" ? streams : cats);
            }))
            {
                if (server == null) return;
                var dir = TempDir();
                try
                {
                    var source = Source.Xtream(new XtreamAccount(server.Prefix, "u", "p"));
                    async Task<Exception> Cancelled(Func<CancellationToken, Task> call, int afterMs)
                    {
                        using (var cts = new CancellationTokenSource(afterMs))
                        {
                            var clock = System.Diagnostics.Stopwatch.StartNew();
                            try { await call(cts.Token); }
                            catch (Exception e)
                            {
                                Assert.True(clock.ElapsedMilliseconds < 2500, "arrêté sans attendre le serveur (" + clock.ElapsedMilliseconds + " ms)");
                                return e;
                            }
                            return null;
                        }
                    }
                    delay = 4000;
                    // Vérification du compte annulée : OperationCanceledException, pas une erreur réseau
                    var checking = new Repository(source, dir);
                    var e1 = await Cancelled(c => checking.CheckAccountAsync(c), 200);
                    Assert.True(e1 is OperationCanceledException, "compte : " + e1?.GetType().Name);
                    Assert.Null(checking.Account, "compte inchangé");

                    // Première ouverture annulée : rien dans le cache, et l'appel suivant marche
                    var repo = new Repository(source, dir);
                    var e2 = await Cancelled(c => repo.LiveAsync(false, c), 200);
                    Assert.True(e2 is OperationCanceledException, "chaînes : " + e2?.GetType().Name);
                    Assert.Equal(0, Leftovers(dir).Length, "pas de fichier partiel");
                    Assert.Equal(0, Directory.GetFiles(dir, "live_*.json", SearchOption.AllDirectories).Length, "rien gardé");
                    delay = 0;
                    Assert.Equal(1, (await repo.LiveAsync()).Channels.Count, "appel suivant : téléchargé normalement");

                    // Actualisation forcée annulée : cache intact (contenu et date), liste en mémoire gardée
                    var file = Directory.GetFiles(dir, "live_streams.json", SearchOption.AllDirectories).Single();
                    var catFile = Directory.GetFiles(dir, "live_categories.json", SearchOption.AllDirectories).Single();
                    var stamps = (File.GetLastWriteTimeUtc(file), File.GetLastWriteTimeUtc(catFile));
                    streams = Streams("Une", "Deux");
                    delay = 4000;
                    var e3 = await Cancelled(c => repo.LiveAsync(true, c), 300);
                    Assert.True(e3 is OperationCanceledException, "forcée : " + e3?.GetType().Name);
                    Assert.Equal(stamps, (File.GetLastWriteTimeUtc(file), File.GetLastWriteTimeUtc(catFile)), "dates du cache inchangées");
                    Assert.False(File.ReadAllText(file).Contains("Deux"), "contenu du cache inchangé");
                    Assert.Equal(0, Leftovers(dir).Length, "pas de fichier partiel");
                    Assert.Equal(1, (await repo.LiveAsync()).Channels.Count, "liste en mémoire gardée");
                    delay = 0;
                    Assert.Equal(2, (await repo.LiveAsync(true)).Channels.Count, "pas de tâche empoisonnée");

                    // Deux appels sur la même liste : celui qui annule s'arrête, l'autre (sans jeton) a sa réponse
                    delay = 1500;
                    int before = vodCalls;
                    using (var cts = new CancellationTokenSource())
                    {
                        var withToken = repo.VodCategoriesAsync(true, cts.Token);
                        var without = repo.VodCategoriesAsync(true);
                        await Task.Delay(200);
                        cts.Cancel();
                        try
                        {
                            await withToken;
                            throw new Exception("annulation attendue");
                        }
                        catch (OperationCanceledException) { }
                        Assert.Equal(1, (await without).Count, "l'autre appel a sa réponse");
                    }
                    Assert.Equal(before + 1, vodCalls, "un seul téléchargement");
                    // Jeton déjà annulé : rien n'est demandé au serveur
                    delay = 0;
                    int sent = requests;
                    try
                    {
                        await repo.SeriesCategoriesAsync(false, new CancellationToken(true));
                        throw new Exception("annulation attendue");
                    }
                    catch (OperationCanceledException) { }
                    Assert.Equal(sent, requests, "rien demandé");
                    Assert.Equal(1, (await repo.SeriesCategoriesAsync()).Count, "puis demandé normalement");

                    // Playlist : téléchargement annulé, pas de fichier partiel, puis l'appel suivant marche
                    var listDir = TempDir();
                    try
                    {
                        var list = new Repository(Source.Playlist(server.Prefix + "liste.m3u", null), listDir);
                        delay = 4000;
                        var e4 = await Cancelled(c => list.LiveAsync(true, c), 300);
                        Assert.True(e4 is OperationCanceledException, "playlist : " + e4?.GetType().Name);
                        Assert.Equal(0, Directory.GetFiles(listDir, "*", SearchOption.AllDirectories).Length, "playlist : rien sur le disque");
                        delay = 0;
                        Assert.Equal(1, (await list.LiveAsync()).Channels.Count, "playlist : appel suivant");
                    }
                    finally { try { Directory.Delete(listDir, true); } catch (IOException) { } }
                }
                finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
            }
        }

        /// <summary>3.14 : pertinence (égal, début, début d'un mot, contient), tri stable, « 60+ ».</summary>
        public static void TestSearchRank()
        {
            Assert.Equal(0, SearchRank.Of("Dune", "dune"), "égal");
            Assert.Equal(0, SearchRank.Of("  Été  ", "ete"), "égal, accents et espaces ignorés");
            Assert.Equal(1, SearchRank.Of("Dune : deuxième partie", "dune"), "commence par");
            Assert.Equal(2, SearchRank.Of("The Dark Knight", "knight"), "un mot commence par");
            Assert.Equal(2, SearchRank.Of("Spider-Man", "man"), "après un tiret");
            Assert.Equal(2, SearchRank.Of("L’Odyssée de Pi", "odyssee"), "après une apostrophe");
            Assert.Equal(2, SearchRank.Of("The Dark Knight", "DARK  knight"), "phrase au début d'un mot");
            Assert.Equal(3, SearchRank.Of("Batman", "man"), "contient");
            Assert.Equal(3, SearchRank.Of("The Dark Knight", "knight dark"), "tous les mots, dans le désordre");
            Assert.Equal(1, SearchRank.Of("Le Cœur des hommes", "le coeur"), "ligature");
            Assert.Equal(-1, SearchRank.Of("Dune", "dunes"), "absent");
            Assert.Equal(-1, SearchRank.Of("The Dark Knight", "dark day"), "un mot absent");
            Assert.Equal(-1, SearchRank.Of(null, "x"), "nom vide");
            Assert.Equal(-1, SearchRank.Of("Dune", "  "), "recherche vide");
            Assert.Equal(0, SearchRank.Of(TextTools.Fold("Ça Ira"), "ca ira"), "texte déjà plié");
            // Tout ce que trouvait l'ancienne recherche reste trouvé
            foreach (var (name, query) in new[] { ("Les Misérables", "misera les"), ("Die Straße", "strasse"), ("TF1 Séries Films", "films tf1") })
                Assert.True(TextTools.Matches(name, TextTools.QueryWords(query)) && SearchRank.Of(name, query) >= 0, name);

            var names = new[] { "Batman Begins", "Le Batman", "Batman", "Batman Returns", "Lego Batman", "Superman", "Batman & Robin", "batman" };
            var top = SearchRank.Top(names, n => n, "batman", 5, out var total);
            Assert.Equal(7, total, "nombre de résultats avant la coupe");
            Assert.Seq(new[] { "Batman", "batman", "Batman Begins", "Batman Returns", "Batman & Robin" }, top, "rang, longueur, puis ordre d'origine");
            var all = SearchRank.Top(names, n => n, "batman", 100, out total);
            Assert.Seq(new[] { "Batman", "batman", "Batman Begins", "Batman Returns", "Batman & Robin", "Le Batman", "Lego Batman" }, all, "tous");
            Assert.Equal(0, SearchRank.Top(names, n => n, "", 10, out total).Count + total, "recherche vide");
            Assert.Equal(0, SearchRank.Top(names, n => n, "batman", 0, out total).Count, "aucun demandé");
            Assert.Equal(7, total, "compte quand même");
            Assert.Equal(0, SearchRank.Top<string>(null, n => n, "x", 10, out total).Count, "pas de liste");
            var films = new[] { new { Name = "Dune (Partie 2)", Id = 1 }, new { Name = "Dune", Id = 2 }, new { Name = (string)null, Id = 3 } };
            Assert.Seq(new[] { 2, 1 }, SearchRank.Top(films, f => f.Name, "DUNE", 60, out total).Select(f => f.Id), "objets, nom vide ignoré");
        }

        /// <summary>3.19 : noms des langues (codes à 2 ou 3 lettres, région), dans la langue de l'app.</summary>
        public static void TestLanguages()
        {
            Assert.Equal("Français", Languages.Name("fr"), "fr");
            Assert.Equal("Français", Languages.Name("FRE"), "FRE");
            Assert.Equal("Français", Languages.Name(" fra "), "fra");
            Assert.Equal("Français", Languages.Name("fr-FR"), "région de la langue");
            Assert.Equal("Français", Languages.Name("fra-FR"), "code à 3 lettres et région");
            Assert.Equal("Français (Canada)", Languages.Name("fr-CA"), "fr-CA");
            Assert.Equal("Français (Canada)", Languages.Name("fr_ca"), "fr_ca");
            Assert.Equal("Français", Languages.Name("fr-XX"), "région inconnue : langue seule");
            Assert.Equal("Anglais (États-Unis)", Languages.Name("en-US"), "en-US");
            Assert.Equal("Anglais", Languages.Name("eng"), "eng");
            Assert.Equal("Allemand", Languages.Name("ger"), "ger");
            Assert.Equal("Allemand", Languages.Name("DEU"), "DEU");
            Assert.Equal("Portugais (Brésil)", Languages.Name("pt-BR"), "pt-BR");
            Assert.Equal("Espagnol (Amérique latine)", Languages.Name("es-419"), "es-419");
            Assert.Equal("Chinois (simplifié)", Languages.Name("zh-Hans"), "zh-Hans");
            Assert.Equal("Chinois (traditionnel)", Languages.Name("chi-TW"), "chi-TW");
            Assert.Equal("Japonais", Languages.Name("jpn"), "jpn");
            Assert.Equal("Néerlandais", Languages.Name("dut"), "dut");
            Assert.Equal("Arabe", Languages.Name("ara"), "ara");
            Assert.Equal("Version originale", Languages.Name("qaa"), "VO des télés françaises");
            Assert.Equal("Français", Languages.Name("French"), "nom en entier");
            Assert.Null(Languages.Name("xx"), "inconnu");
            Assert.Null(Languages.Name("und"), "indéterminé");
            Assert.Null(Languages.Name(""), "vide");
            Assert.Null(Languages.Name(null), "null");
            Tr.English = true;
            try
            {
                Assert.Equal("French", Languages.Name("fre"), "en anglais");
                Assert.Equal("French (Canada)", Languages.Name("FR-ca"), "région en anglais");
                Assert.Equal("English (United Kingdom)", Languages.Name("en-GB"), "en-GB");
                Assert.Equal("German", Languages.Name("de"), "de");
                Assert.Equal("Chinese (Simplified)", Languages.Name("zh-CN"), "zh-CN");
                Assert.Equal("Original version", Languages.Name("qaa"), "qaa");
                Assert.Equal("Spanish", Languages.Name("Espagnol"), "nom français reconnu");
            }
            finally { Tr.English = false; }
        }

        // ───────────────────────────── Lot 4 : guide, replay, favoris, contrôle parental ─────────────────────────────

        /// <summary>Programme Xtream (titre et résumé en base64, heures Unix).</summary>
        static string EpgItem(string title, DateTimeOffset start, DateTimeOffset stop, int? archive = null, string desc = null) =>
            "{\"title\":\"" + Convert.ToBase64String(Encoding.UTF8.GetBytes(title)) + "\",\"description\":\"" +
            Convert.ToBase64String(Encoding.UTF8.GetBytes(desc ?? "")) + "\",\"start_timestamp\":\"" + start.ToUnixTimeSeconds() +
            "\",\"stop_timestamp\":" + stop.ToUnixTimeSeconds() + (archive == null ? "" : ",\"has_archive\":" + archive) + "}";

        static string AccountJson(string timezone, DateTimeOffset now, TimeSpan localOffset) =>
            "{\"user_info\":{\"username\":\"u\",\"auth\":1,\"status\":\"Active\",\"allowed_output_formats\":[\"m3u8\",\"ts\"]}," +
            "\"server_info\":{\"timezone\":\"" + timezone + "\",\"timestamp_now\":" + now.ToUnixTimeSeconds() + ",\"time_now\":\"" +
            now.ToOffset(localOffset).ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) + "\"}}";

        /// <summary>Programmes d'une fenêtre : triés, sans doublon, jamais l'un sur l'autre ; « has_archive » à trois états.</summary>
        public static void TestProgrammeWindow()
        {
            var t = new DateTimeOffset(2026, 12, 1, 18, 0, 0, TimeSpan.Zero);
            Programme P(int startMin, int stopMin, string title) => new Programme(t.AddMinutes(startMin), t.AddMinutes(stopMin), title);
            var list = new List<Programme>
            {
                P(120, 180, "Film"),
                P(0, 60, "Journal"),
                P(0, 45, "Même début"),
                P(1, 61, "journal "),
                P(60, 130, "Jeu"),
                P(180, 180, "Vide"),
                P(200, 190, "À l'envers"),
                P(-120, -60, "Avant"),
                null,
            };
            var w = Programme.Window(list, t.AddMinutes(-30), t.AddMinutes(150));
            Assert.Seq(new[] { "Journal", "Jeu", "Film" }, w.Select(p => p.Title), "fenêtre triée, sans doublon");
            Assert.Equal(t.AddMinutes(60), w[0].Stop, "doublon décalé d'une minute fondu, puis arrêté au suivant");
            Assert.Equal(t.AddMinutes(120), w[1].Stop, "s'arrête au début du suivant");
            Assert.True(w.Zip(w.Skip(1), (a, b) => a.Stop <= b.Start).All(x => x), "jamais l'un sur l'autre");
            Assert.Seq(new[] { "Film" }, Programme.Window(list, t.AddMinutes(120), t.AddMinutes(240)).Select(p => p.Title), "fini pile au début : dehors");
            Assert.Equal(0, Programme.Window(list, t, t).Count, "fenêtre vide");
            Assert.Equal(0, Programme.Window(null, t, t.AddHours(1)).Count, "rien");
            Assert.Null(new Programme(t, t.AddHours(1), "x").Archive, "replay inconnu");
            Assert.False(new Programme(t, t.AddHours(1), "x", null, false).HasArchive, "pas de replay");
            Assert.True(new Programme(t, t.AddHours(1), "x", null, true).HasArchive, "replay");
            var epg = XtreamParse.EpgListings(Fixture("short_epg.json"));
            Assert.Equal(true, epg[0].Archive, "has_archive à 1");
            Assert.Null(epg[1].Archive, "has_archive absent");
            // Fenêtre gardée du guide XMLTV : de −2 h à +18 h (et la journée en cours) à toute heure
            var day = new DateTimeOffset(DateTime.Today, DateTimeOffset.Now.Offset);
            foreach (var h in new[] { 0.5, 1.5, 6, 12, 23.5 })
            {
                var now = day.AddHours(h);
                var (from, to) = XmlTv.Window(now);
                Assert.True(from <= now.AddHours(-2) && to >= now.AddHours(18) && to - from <= TimeSpan.FromHours(43), "fenêtre à " + h + " h");
            }
        }

        /// <summary>Guide en grille d'un compte Xtream : get_simple_data_table, en mémoire 20 min par chaîne, une requête à la fois.</summary>
        public static async Task TestGuideXtream()
        {
            var now = DateTimeOffset.UtcNow;
            var hour = now.AddTicks(-(now.UtcTicks % TimeSpan.TicksPerHour));
            var calls = new System.Collections.Concurrent.ConcurrentDictionary<string, int>();
            int Calls(string key) => calls.TryGetValue(key, out var n) ? n : 0;
            var longDesc = string.Join(" ", Enumerable.Repeat("résumé", 200));
            var table = "{\"epg_listings\":[" + string.Join(",",
                EpgItem("Il y a trois jours", hour.AddDays(-3), hour.AddDays(-3).AddHours(1), 1),
                EpgItem("Hier soir", hour.AddHours(-20), hour.AddHours(-19), 1),
                EpgItem("Avant", hour.AddHours(-2), hour.AddHours(-1), 1, longDesc),
                EpgItem("Avant (copie)", hour.AddHours(-2), hour.AddHours(-1), 1),
                EpgItem("En cours", hour.AddHours(-1), hour.AddHours(1), 0),
                EpgItem("Ensuite", hour.AddMinutes(30), hour.AddHours(2)),
                EpgItem("Ce soir", hour.AddHours(10), hour.AddHours(11)),
                EpgItem("Dans trois jours", hour.AddDays(3), hour.AddDays(3).AddHours(1))) + "]}";
            var shortEpg = "{\"epg_listings\":[" + EpgItem("Court", hour, hour.AddHours(1)) + "]}";
            using (var server = LocalServer.Start(async ctx =>
            {
                var q = ctx.Request.QueryString;
                var sid = q["stream_id"];
                calls.AddOrUpdate(q["action"] + ":" + sid, 1, (_, n) => n + 1);
                if (q["action"] == "get_short_epg") { await LocalServer.Send(ctx, shortEpg); return; }
                switch (sid)
                {
                    case "101": await LocalServer.Send(ctx, table); break;
                    case "102": await LocalServer.Send(ctx, "<html><body>Maintenance</body></html>"); break;
                    // Action inconnue : le serveur renvoie l'état du compte
                    case "103": await LocalServer.Send(ctx, AccountJson("UTC", now, TimeSpan.Zero)); break;
                    case "104": await Task.Delay(300); await LocalServer.Send(ctx, table); break;
                    default: await Task.Delay(3000); await LocalServer.Send(ctx, table); break;
                }
            }))
            {
                if (server == null) return;
                var dir = TempDir();
                try
                {
                    var repo = new Repository(Source.Xtream(new XtreamAccount(server.Prefix, "u", "p")), dir);
                    LiveChannel Ch(string sid) => new LiveChannel("live:" + sid, sid, "Chaîne " + sid, null, "10", null, 1, archiveDays: 7);
                    var g = await repo.GuideAsync(Ch("101"), now.AddHours(-2), now.AddHours(12));
                    Assert.Seq(new[] { "Avant", "En cours", "Ensuite", "Ce soir" }, g.Select(p => p.Title), "fenêtre −2 h / +12 h");
                    Assert.True(g[0].HasArchive && g[1].Archive == false && g[2].Archive == null, "has_archive des programmes passés");
                    Assert.True(g[0].Desc.Length <= XmlTv.DescriptionMax && g[0].Desc.EndsWith("…"), "résumé raccourci");
                    Assert.Equal(g[2].Start, g[1].Stop, "le programme en cours s'arrête au début du suivant");
                    Assert.True(repo.CanReplay(Ch("101"), g[0]), "programme passé rejouable");
                    var day = await repo.GuideAsync(Ch("101"), now.AddHours(-24), now.AddHours(18));
                    Assert.Equal(1, Calls("get_simple_data_table:101"), "une seule requête : la réponse est gardée");
                    Assert.True(day.Any(p => p.Title == "Hier soir"), "les dernières 24 h sont gardées (replay)");
                    Assert.False(day.Any(p => p.Title.Contains("trois jours")), "le reste n'est pas gardé");

                    // Une seule requête à la fois par chaîne
                    var together = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => repo.GuideAsync(Ch("104"), now.AddHours(-2), now.AddHours(12))));
                    Assert.Equal(1, Calls("get_simple_data_table:104"), "requête partagée");
                    Assert.True(together.All(l => l.Count == 4), "même réponse pour tous");

                    // Annulation : l'appel s'arrête tout de suite
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    using (var cts = new CancellationTokenSource(150))
                    {
                        bool cancelled = false;
                        try { await repo.GuideAsync(Ch("105"), now, now.AddHours(1), cts.Token); }
                        catch (OperationCanceledException) { cancelled = true; }
                        Assert.True(cancelled && watch.ElapsedMilliseconds < 2500, "annulé (" + watch.ElapsedMilliseconds + " ms)");
                    }
                    bool before = false;
                    try { await repo.GuideAsync(Ch("101"), now, now.AddHours(1), new CancellationToken(true)); }
                    catch (OperationCanceledException) { before = true; }
                    Assert.True(before, "déjà annulé");

                    // Échec : liste vide, jamais d'erreur, et pas de nouvelle requête avant 2 min
                    Assert.Equal(0, (await repo.GuideAsync(Ch("102"), now.AddHours(-2), now.AddHours(12))).Count, "échec : liste vide");
                    Assert.Equal(0, (await repo.GuideAsync(Ch("102"), now.AddHours(-2), now.AddHours(12))).Count, "toujours vide");
                    Assert.Equal(1, Calls("get_simple_data_table:102"), "nouvel essai plus tard seulement");

                    // Serveur sans get_simple_data_table : le programme court sert
                    Assert.Seq(new[] { "Court" }, (await repo.GuideAsync(Ch("103"), now.AddHours(-2), now.AddHours(12))).Select(p => p.Title), "repli");
                    Assert.Equal(0, (await repo.GuideAsync(new LiveChannel("u:1", null, "M3U", null, "", null, 0), now, now.AddHours(1))).Count, "sans stream_id");

                    // « Actualiser » : redemandé
                    repo.RequestRefresh();
                    Assert.Equal(4, (await repo.GuideAsync(Ch("101"), now.AddHours(-2), now.AddHours(12))).Count, "après « Actualiser »");
                    Assert.Equal(2, Calls("get_simple_data_table:101"), "retéléchargé");
                }
                finally { Directory.Delete(dir, true); }
            }
        }

        /// <summary>Guide en grille d'une playlist : le guide XMLTV en mémoire couvre −2 h / +12 h.</summary>
        public static async Task TestGuidePlaylist()
        {
            var now = DateTimeOffset.UtcNow;
            string Prog(string title, double fromH, double toH) =>
                "<programme start=\"" + Stamp(now.AddHours(fromH)) + "\" stop=\"" + Stamp(now.AddHours(toH)) + "\" channel=\"TF1.fr\"><title>" + title + "</title></programme>";
            var guide = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><tv>" + Prog("Trop tôt", -3, -2.5) + Prog("Il y a 1 h 30", -1.5, -1) +
                        Prog("En cours", -1, 0.5) + Prog("En double", -1, 0.25) + Prog("Ce soir", 11, 11.5) + Prog("Trop tard", 13, 14) + "</tv>";
            using (var server = LocalServer.Start(async ctx =>
            {
                var path = ctx.Request.Url.AbsolutePath;
                if (path == "/liste.m3u")
                    await LocalServer.Send(ctx, "#EXTM3U\n#EXTINF:-1 tvg-id=\"tf1.FR\",TF1\nhttp://cdn.example/1.m3u8\n#EXTINF:-1,Sans guide\nhttp://cdn.example/2.m3u8\n");
                else if (path == "/guide.xml") await LocalServer.Send(ctx, guide);
                else await LocalServer.Send(ctx, "", 404);
            }))
            {
                if (server == null) return;
                var dir = TempDir();
                try
                {
                    var repo = new Repository(Source.Playlist(server.Prefix + "liste.m3u", server.Prefix + "guide.xml"), dir);
                    var channels = (await repo.LiveAsync()).Channels;
                    var g = await repo.GuideAsync(channels[0], now.AddHours(-2), now.AddHours(12));
                    Assert.Seq(new[] { "Il y a 1 h 30", "En cours", "Ce soir" }, g.Select(p => p.Title), "guide XMLTV de −2 h à +12 h");
                    Assert.Equal(0, (await repo.GuideAsync(channels[1], now.AddHours(-2), now.AddHours(12))).Count, "chaîne sans tvg-id");
                    Assert.Equal(0, (await repo.GuideAsync(channels[0], now, now.AddHours(-1))).Count, "fenêtre à l'envers");
                    Assert.False(repo.CanReplay(channels[0], g[0]), "pas de replay pour une playlist");
                    bool cancelled = false;
                    try { await repo.GuideAsync(channels[0], now, now.AddHours(1), new CancellationToken(true)); }
                    catch (OperationCanceledException) { cancelled = true; }
                    Assert.True(cancelled, "annulé");
                }
                finally { Directory.Delete(dir, true); }
            }
        }

        /// <summary>Démo : programmes fictifs sur toute la fenêtre, les mêmes que dans le lecteur.</summary>
        public static async Task TestGuideDemo()
        {
            var repo = new Repository(Source.Demo, Path.GetTempPath());
            var ch = (await repo.LiveAsync()).Channels[0];
            var now = DateTimeOffset.UtcNow;
            var g = await repo.GuideAsync(ch, now.AddHours(-2), now.AddHours(12));
            Assert.True(g.Count > 0 && g[0].Start <= now.AddHours(-2) && g[g.Count - 1].Stop >= now.AddHours(12), "toute la fenêtre");
            Assert.True(g.Zip(g.Skip(1), (a, b) => a.Stop <= b.Start).All(x => x), "triés, sans chevauchement");
            Assert.Equal(Programme.NowNext(await repo.ProgrammesAsync(ch), now).Now?.Title, Programme.NowNext(g, now).Now?.Title, "comme dans le lecteur");
            var wide = await repo.GuideAsync(ch, DateTimeOffset.MinValue, DateTimeOffset.MaxValue);
            Assert.True(wide.Count > 0 && wide.Count < 2000, "fenêtre démesurée bornée : " + wide.Count);
            Assert.False(repo.CanReplay(ch, g[0]), "pas de replay dans la démo");
            Assert.Null(repo.ReplayItem(ch, g[0]), "pas d'adresse de replay");
        }

        /// <summary>Replay : programme rejouable, adresse timeshift à l'heure du serveur, jamais retenu par la bibliothèque.</summary>
        public static async Task TestReplay()
        {
            var tf1 = new LiveChannel("live:101", "101", "FR| TF1 FHD", "http://logos.example/tf1.png", "10", "TF1.fr", 1, archiveDays: 7);
            var noArchive = new LiveChannel("live:102", "102", "France 2", null, "10", null, 2);
            var now = new DateTimeOffset(2026, 7, 1, 20, 30, 0, TimeSpan.Zero);
            Programme P(double fromH, double toH, bool? archive = null) => new Programme(now.AddHours(fromH), now.AddHours(toH), "Film", null, archive);
            var serverNow = DateTimeOffset.UtcNow;
            var parisNow = ServerTime.BuiltinRules("Europe/Paris")(serverNow);
            var reported = parisNow;
            using (var server = LocalServer.Start(ctx => LocalServer.Send(ctx, AccountJson("Europe/Paris", serverNow, reported))))
            {
                if (server == null) return;
                var dirs = new List<string>();
                string Dir() { var d = TempDir(); dirs.Add(d); return d; }
                try
                {
                    var source = Source.Xtream(new XtreamAccount(server.Prefix, "u", "p"));
                    var dir = Dir();
                    var repo = new Repository(source, dir);
                    Assert.True(repo.CanReplay(tf1, P(-2, -1), now), "terminé, has_archive absent");
                    Assert.True(repo.CanReplay(tf1, P(-2, -1, true), now), "terminé, enregistré");
                    Assert.False(repo.CanReplay(tf1, P(-2, -1, false), now), "terminé, absent des archives");
                    Assert.True(repo.CanReplay(tf1, P(-0.5, 0.5, false), now), "en cours : depuis le début");
                    Assert.False(repo.CanReplay(tf1, P(0.5, 1.5), now), "à venir");
                    Assert.True(repo.CanReplay(tf1, P(-7 * 24 + 1, -7 * 24 + 2), now), "dans la fenêtre d'archive");
                    Assert.False(repo.CanReplay(tf1, P(-7 * 24 - 1, -7 * 24 + 1), now), "plus vieux que l'archive");
                    Assert.False(repo.CanReplay(noArchive, P(-2, -1, true), now), "chaîne sans replay");
                    Assert.False(repo.CanReplay(tf1, null, now), "pas de programme");
                    Assert.False(new Repository(Source.Playlist("http://h.example/l.m3u", null), dir).CanReplay(tf1, P(-2, -1, true), now), "playlist");
                    var utcNow = DateTimeOffset.UtcNow;
                    Assert.True(repo.CanReplay(tf1, new Programme(utcNow.AddHours(-2), utcNow.AddHours(-1), "x")), "maintenant");

                    // Compte vérifié : fuseau Europe/Paris, heure d'été comprise
                    await repo.CheckAccountAsync();
                    var summer = new Programme(new DateTimeOffset(2026, 7, 1, 18, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 7, 1, 19, 0, 0, TimeSpan.Zero), "Le film", "Résumé", true);
                    var item = repo.ReplayItem(tf1, summer);
                    Assert.Equal(server.Prefix.TrimEnd('/') + "/timeshift/u/p/60/2026-07-01:20-00/101.ts", item.Url, "été : UTC+2");
                    var winter = new Programme(new DateTimeOffset(2026, 1, 15, 19, 0, 30, TimeSpan.Zero), new DateTimeOffset(2026, 1, 15, 20, 30, 45, TimeSpan.Zero), "Le match");
                    Assert.Equal(server.Prefix.TrimEnd('/') + "/timeshift/u/p/91/2026-01-15:20-00/101.ts", repo.ReplayItem(tf1, winter).Url, "hiver : UTC+1, durée arrondie au-dessus");
                    Assert.False(item.IsLive, "pas du direct");
                    Assert.True(item.IsReplay, "replay");
                    Assert.Equal(ContentKind.Live, item.Ref.Kind);
                    Assert.Equal("replay:101:" + summer.Start.ToUnixTimeSeconds(), item.Ref.Id, "identifiant distinct");
                    Assert.Equal("Le film", item.Title);
                    Assert.Equal("TF1 · " + Format.Hour(summer.Start) + "–" + Format.Hour(summer.Stop), item.Subtitle);
                    Assert.Equal("http://logos.example/tf1.png", item.Artwork, "logo");
                    Assert.Equal("live:101", item.ChannelId);
                    Assert.True(ReferenceEquals(summer, item.Programme), "programme");
                    Assert.True(item.With(30).IsReplay && item.With(30).StartAt == 30, "copie");
                    Assert.Null(PlaybackResolver.Url(item.Ref, source), "jamais pris pour la chaîne");
                    Assert.Null(repo.ReplayItem(tf1, null), "sans programme");

                    // Jamais dans l'historique, les favoris ni les reprises
                    var lib = new LibraryData();
                    lib.AddHistory(item.Ref);
                    Assert.Equal(0, lib.History.Count, "pas dans l'historique");
                    Assert.Null(lib.LastLiveId, "pas la dernière chaîne");
                    Assert.False(lib.SavePosition(item.Ref, 600, 3600, DateTimeOffset.UtcNow), "pas de reprise");
                    Assert.Equal(0, lib.Positions.Count, "aucune position");
                    Assert.False(lib.ToggleFavorite(item.Ref), "pas un favori");
                    Assert.Equal(0, lib.Favorites.Count, "aucun favori");

                    // Dépôt refait sans vérifier le compte (langue changée, démarrage hors ligne) : fuseau gardé
                    var later = new Repository(source, dir);
                    Assert.Null(later.Account, "compte pas encore vérifié");
                    Assert.Equal(item.Url, later.ReplayItem(tf1, summer).Url, "fuseau gardé dans le cache");
                    later.ClearCache();
                    Assert.Equal(TimeSpan.Zero, new Repository(source, dir).ServerOffsetAt(summer.Start), "déconnexion : oublié");

                    // Le serveur donne son heure en UTC malgré son fuseau : son heure fait foi
                    reported = TimeSpan.Zero;
                    var utcRepo = new Repository(source, Dir());
                    await utcRepo.CheckAccountAsync();
                    Assert.Equal(server.Prefix.TrimEnd('/') + "/timeshift/u/p/60/2026-07-01:18-00/101.ts", utcRepo.ReplayItem(tf1, summer).Url, "heure du serveur");
                }
                finally { foreach (var d in dirs) Directory.Delete(d, true); }
            }
        }

        /// <summary>Fuseau du serveur : table intégrée (pour .NET Native, sans noms IANA) identique au système, heure d'été comprise.</summary>
        public static void TestServerTime()
        {
            TimeSpan B(string zone, int y, int mo, int d, int h, int mi = 0, int s = 0) =>
                ServerTime.BuiltinRules(zone)(new DateTimeOffset(y, mo, d, h, mi, s, TimeSpan.Zero));
            Assert.Equal(TimeSpan.FromHours(1), B("Europe/Paris", 2026, 1, 15, 12), "Paris, hiver");
            Assert.Equal(TimeSpan.FromHours(2), B("Europe/Paris", 2026, 7, 15, 12), "Paris, été");
            Assert.Equal(TimeSpan.FromHours(1), B("europe/paris", 2026, 3, 29, 0, 59, 59), "juste avant l'heure d'été");
            Assert.Equal(TimeSpan.FromHours(2), B("Europe/Paris", 2026, 3, 29, 1), "heure d'été");
            Assert.Equal(TimeSpan.FromHours(2), B("Europe/Paris", 2026, 10, 25, 0, 59, 59), "juste avant l'heure d'hiver");
            Assert.Equal(TimeSpan.FromHours(1), B("Europe/Paris", 2026, 10, 25, 1), "heure d'hiver");
            Assert.Equal(TimeSpan.FromHours(-5), B("America/New_York", 2026, 3, 8, 6, 59, 59), "New York, hiver");
            Assert.Equal(TimeSpan.FromHours(-4), B("America/New_York", 2026, 3, 8, 7), "New York, été");
            Assert.Equal(TimeSpan.FromHours(-4), B("America/New_York", 2026, 11, 1, 5, 59, 59), "New York, fin de l'été");
            Assert.Equal(TimeSpan.FromHours(-5), B("America/New_York", 2026, 11, 1, 6), "New York, heure d'hiver");
            Assert.Equal(new TimeSpan(5, 30, 0), B("Asia/Kolkata", 2026, 7, 15, 12), "Inde");
            Assert.Equal(TimeSpan.FromHours(3), B("Etc/GMT-3", 2026, 7, 15, 12), "Etc/GMT-3 : UTC+3");
            Assert.Equal(TimeSpan.FromHours(-5), B("Etc/GMT+5", 2026, 7, 15, 12), "Etc/GMT+5 : UTC−5");
            Assert.Equal(TimeSpan.FromHours(2), B("UTC+02:00", 2026, 7, 15, 12), "UTC+02:00");
            Assert.Equal(new TimeSpan(-3, -30, 0), B("GMT-3:30", 2026, 7, 15, 12), "GMT-3:30");
            Assert.Null(ServerTime.BuiltinRules("Mars/Olympus"), "fuseau inconnu");
            // La table donne les mêmes décalages que la base IANA du système (tzdata, sous Linux et macOS), sur un an à
            // partir de décembre 2026 (tzdata 2026e). Sous Windows, .NET passe par les fuseaux Windows (un seul pour
            // plusieurs noms IANA, règles mises à jour à leur rythme) : pas de comparaison
            var wrong = new List<string>();
            int compared = 0;
            bool tzdata = !System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows);
            foreach (var zone in tzdata ? ServerTime.TableZones : Enumerable.Empty<string>())
            {
                TimeZoneInfo tz;
                try { tz = TimeZoneInfo.FindSystemTimeZoneById(zone); }
                catch (Exception) { continue; }
                var rules = ServerTime.BuiltinRules(zone);
                for (int m = 0; m < 12; m++)
                {
                    var at = new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero).AddMonths(m);
                    compared++;
                    if (tz.GetUtcOffset(at) != rules(at)) wrong.Add(zone + " " + at.ToString("yyyy-MM") + " : " + tz.GetUtcOffset(at) + " ≠ " + rules(at));
                }
            }
            Assert.True(wrong.Count == 0, compared + " comparaisons, différences : " + string.Join(" ; ", wrong.Take(12)));
            // Le nom donne l'heure d'été, mais l'heure envoyée par le serveur fait foi si elle le contredit
            var winter = new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);
            var summer = new DateTimeOffset(2026, 7, 15, 12, 0, 0, TimeSpan.Zero);
            Assert.Equal(TimeSpan.FromHours(2), ServerTime.Offset("Europe/Paris", TimeSpan.FromHours(1), winter, summer), "heure d'été d'après le nom");
            Assert.Equal(TimeSpan.Zero, ServerTime.Offset("Europe/Paris", TimeSpan.Zero, winter, summer), "heure du serveur");
            Assert.Equal(TimeSpan.FromHours(3), ServerTime.Offset("Mars/Olympus", TimeSpan.FromHours(3), winter, summer), "nom inconnu");
            Assert.Equal(TimeSpan.FromHours(-4), ServerTime.Offset("US/Eastern", null, null, summer), "nom seul");
            Assert.Equal(TimeSpan.Zero, ServerTime.Offset(null, null, null, summer), "rien de connu : UTC");
            // Heure locale envoyée par le serveur (time_now)
            var t = DateTimeOffset.FromUnixTimeSeconds(1760000000);
            Assert.Equal((TimeSpan?)TimeSpan.FromHours(2), XtreamParse.ReportedOffset("2025-10-09 10:53:20", t), "Paris");
            Assert.Equal((TimeSpan?)TimeSpan.FromHours(2), XtreamParse.ReportedOffset("2025-10-09 10:53:23", t), "à quelques secondes près");
            Assert.Equal((TimeSpan?)new TimeSpan(-3, -30, 0), XtreamParse.ReportedOffset("2025-10-09 05:23:20", t), "Terre-Neuve");
            Assert.Null(XtreamParse.ReportedOffset("2025-10-10 12:53:20", t), "écart impossible");
            Assert.Null(XtreamParse.ReportedOffset("hier", t), "illisible");
            var info = XtreamParse.Account("{\"user_info\":{\"auth\":1},\"server_info\":{\"timezone\":\"Europe/Paris\",\"timestamp_now\":1760000000,\"time_now\":\"2025-10-09 10:53:20\"}}");
            Assert.Equal((TimeSpan?)TimeSpan.FromHours(2), info.ServerOffset, "décalage du serveur");
            Assert.Equal((DateTimeOffset?)t, info.ServerNow, "heure du serveur");
            Assert.Equal(TimeSpan.FromHours(1), info.OffsetAt(winter), "hiver");
            var fixture = XtreamParse.Account(Fixture("account.json"));
            Assert.Null(fixture.ServerOffset, "sans time_now");
            Assert.Equal(TimeSpan.FromHours(2), fixture.OffsetAt(summer), "nom seul (fichier d'exemple)");
        }

        /// <summary>Favoris réordonnés parmi ceux du même genre ; l'ordre est enregistré.</summary>
        public static void TestMoveFavorite()
        {
            var lib = new LibraryData();
            foreach (var (id, kind) in new[] { ("live:1", ContentKind.Live), ("vod:5", ContentKind.Movie), ("live:2", ContentKind.Live),
                                               ("ser:3", ContentKind.Series), ("live:4", ContentKind.Live) })
                lib.ToggleFavorite(new ContentRef { Id = id, Kind = kind, Name = id });
            IEnumerable<string> Live() => lib.FavoritesOf(ContentKind.Live).Select(f => f.Id);
            Assert.True(lib.MoveFavorite("live:2", -1), "monte");
            Assert.Seq(new[] { "live:2", "vod:5", "live:1", "ser:3", "live:4" }, lib.Favorites.Select(f => f.Id), "les autres genres gardent leur place");
            Assert.False(lib.MoveFavorite("live:2", -1), "déjà en tête");
            Assert.False(lib.MoveFavorite("vod:5", 1), "seul film");
            Assert.False(lib.MoveFavorite("live:9", 1), "inconnu");
            Assert.False(lib.MoveFavorite("live:1", 0), "delta nul");
            Assert.False(lib.MoveFavorite(null, 1), "sans identifiant");
            Assert.True(lib.MoveFavorite("live:2", 10), "jusqu'au bout");
            Assert.Seq(new[] { "live:1", "live:4", "live:2" }, Live(), "en bas");
            Assert.False(lib.MoveFavorite("live:2", 1), "déjà en bas");
            // Chaîne masquée ou disparue : elle garde sa place sans retenir le déplacement
            Assert.True(lib.MoveFavorite("live:2", -1, r => r.Id != "live:4"), "passe la chaîne visible");
            Assert.Seq(new[] { "live:2", "live:4", "live:1" }, Live(), "la chaîne masquée garde sa place");
            Assert.True(new[] { "live:1", "live:2", "live:4", "vod:5", "ser:3" }.All(lib.IsFavorite), "toujours favoris");
            var again = LibraryData.FromJson(lib.ToJson());
            Assert.Seq(lib.Favorites.Select(f => f.Id), again.Favorites.Select(f => f.Id), "ordre enregistré");
        }

        /// <summary>Code parental : jamais en clair (PBKDF2-HMAC-SHA256 salé), vérifié en temps constant.</summary>
        public static void TestParentalPin()
        {
            foreach (var good in new[] { "0000", "1234", "9876" }) Assert.True(ParentalPin.IsValid(good), good);
            foreach (var bad in new[] { "123", "12345", "12a4", " 123", "123 ", "１２３４", "", null }) Assert.False(ParentalPin.IsValid(bad), "« " + bad + " »");
            var salt = ParentalPin.NewSalt();
            var other = ParentalPin.NewSalt();
            Assert.True(salt != other && Convert.FromBase64String(salt).Length == 16, "sel aléatoire");
            var hash = ParentalPin.Hash("1234", salt);
            Assert.Equal(32, Convert.FromBase64String(hash).Length, "empreinte de 32 octets");
            Assert.Equal(hash, ParentalPin.Hash("1234", salt), "toujours la même");
            Assert.True(hash != ParentalPin.Hash("1235", salt) && hash != ParentalPin.Hash("1234", other), "dépend du code et du sel");
            Assert.False(hash.Contains("1234"), "pas en clair");
            Assert.True(ParentalPin.Verify("1234", salt, hash), "bon code");
            Assert.False(ParentalPin.Verify("4321", salt, hash), "mauvais code");
            Assert.False(ParentalPin.Verify("1234", other, hash), "autre sel");
            Assert.False(ParentalPin.Verify("1234", salt, hash.Substring(1)), "empreinte abîmée");
            Assert.False(ParentalPin.Verify("12345", salt, hash) || ParentalPin.Verify(null, salt, hash) || ParentalPin.Verify("1234", "", hash)
                         || ParentalPin.Verify("1234", salt, null), "entrées invalides");
            // Même calcul que le PBKDF2 de .NET
            var expected = System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2("1234", Encoding.UTF8.GetBytes(salt), ParentalPin.Iterations,
                                                                                  System.Security.Cryptography.HashAlgorithmName.SHA256, 32);
            Assert.Equal(Convert.ToBase64String(expected), hash, "PBKDF2-HMAC-SHA256");
            var one = System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes("passwd"), Encoding.UTF8.GetBytes("salt"), 1,
                                                                             System.Security.Cryptography.HashAlgorithmName.SHA256, 32);
            Assert.Equal(Convert.ToBase64String(one), Convert.ToBase64String(ParentalPin.Pbkdf2(Encoding.UTF8.GetBytes("passwd"), Encoding.UTF8.GetBytes("salt"), 1)), "un tour");
        }

        /// <summary>Catégories masquées : texte simple, un identifiant (genre compris) par ligne.</summary>
        public static void TestHiddenCategories()
        {
            Assert.Equal(0, HiddenCategories.Parse(null).Count, "rien");
            Assert.Equal(0, HiddenCategories.Parse("").Count, "vide");
            var set = HiddenCategories.Parse("live:10\r\nvod:Sports\n\nlive:10\n");
            Assert.Seq(new[] { "live:10", "vod:Sports" }, set.OrderBy(x => x, StringComparer.Ordinal), "lignes lues");
            Assert.Equal("live:10\nvod:Sports", HiddenCategories.Format(new[] { "vod:Sports", "live:10", "live:10", "", null, "deux\nlignes" }), "texte enregistré");
            Assert.Equal("", HiddenCategories.Format(null), "rien à enregistrer");
            var sports = HiddenCategories.Key(ContentKind.Live, "Sports");
            Assert.Equal("live:Sports", sports);
            Assert.True(sports != HiddenCategories.Key(ContentKind.Movie, "Sports") && HiddenCategories.Key(ContentKind.Movie, "Sports") != HiddenCategories.Key(ContentKind.Series, "Sports"),
                        "même nom, genres différents");
            var others = HiddenCategories.Key(ContentKind.Live, "");
            Assert.Equal("live:", others, "« Autres »");
            var round = HiddenCategories.Parse(HiddenCategories.Format(new[] { sports, others, HiddenCategories.Key(ContentKind.Episode, "7") }));
            Assert.True(round.SetEquals(new[] { "live:Sports", "live:", "series:7" }), "aller-retour");
        }
    }

    /// <summary>Petit serveur HTTP local pour les essais (une tâche par requête).</summary>
    sealed class LocalServer : IDisposable
    {
        readonly System.Net.HttpListener listener;
        readonly Task serving;
        public string Prefix { get; }

        LocalServer(System.Net.HttpListener listener, string prefix, Func<System.Net.HttpListenerContext, Task> handle)
        {
            this.listener = listener;
            Prefix = prefix;
            serving = Task.Run(async () =>
            {
                while (true)
                {
                    System.Net.HttpListenerContext ctx;
                    try { ctx = await listener.GetContextAsync(); }
                    catch (Exception) { return; }
                    _ = Task.Run(async () =>
                    {
                        try { await handle(ctx); }
                        catch (Exception) { }
                        finally
                        {
                            try { ctx.Response.Close(); }
                            catch (Exception) { }
                        }
                    });
                }
            });
        }

        /// <summary>Serveur démarré, ou null si l'environnement ne le permet pas (essai ignoré).</summary>
        public static LocalServer Start(Func<System.Net.HttpListenerContext, Task> handle)
        {
            var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            probe.Start();
            int port = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            var prefix = "http://127.0.0.1:" + port + "/";
            var listener = new System.Net.HttpListener();
            listener.Prefixes.Add(prefix);
            try { listener.Start(); }
            catch (System.Net.HttpListenerException e)
            {
                Console.WriteLine("  (serveur local indisponible ici, essai ignoré : " + e.Message + ")");
                return null;
            }
            return new LocalServer(listener, prefix, handle);
        }

        public static async Task Send(System.Net.HttpListenerContext ctx, string body, int status = 200)
        {
            var bytes = Encoding.UTF8.GetBytes(body ?? "");
            ctx.Response.StatusCode = status;
            ctx.Response.ContentLength64 = bytes.Length;
            await ctx.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length);
        }

        public void Dispose()
        {
            try
            {
                listener.Stop();
                listener.Close();
            }
            catch (Exception) { }
            try { serving.Wait(2000); }
            catch (Exception) { }
        }
    }
}
