using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using FluxTV.Core;

namespace FluxTV.Tests
{
    /// <summary>1.7 : sauvegarde et restauration, dans le fichier commun aux apps FluxTV (mêmes cas que l'app iPhone).</summary>
    public static partial class CoreTests
    {
        static readonly DateTimeOffset BackupNow = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        static readonly Source BackupAccount = Source.Xtream(new XtreamAccount("http://panel.test:8080", "moi", "motdepasse"));
        static readonly List<Category> BackupLive = new List<Category> { new Category("1", "SPORT"), new Category("3", "FR| FRANCE") };

        static LibraryData BackupLibrary()
        {
            var lib = new LibraryData();
            lib.UseSource(BackupAccount.Fingerprint);
            lib.ToggleFavorite(new ContentRef { Id = "live:12", Kind = ContentKind.Live, Name = "TF1", Image = "http://i/1.png", Group = "France", TvgId = "tf1.fr", Num = 4, CategoryId = "3" });
            lib.ToggleFavorite(new ContentRef { Id = "ser:7", Kind = ContentKind.Series, Name = "Une série", SeriesId = "7", SeriesName = "Une série" });
            var film = new ContentRef { Id = "vod:34", Kind = ContentKind.Movie, Name = "Un film", Image = "http://panel.test:8080/images/a.jpg?token=abc", Ext = "mkv" };
            lib.AddHistory(film);
            lib.AddHistory(new ContentRef { Id = "ep:56", Kind = ContentKind.Episode, Name = "S01E02 · Suite", Group = "Une série", Ext = "mp4", SeriesId = "7", SeriesName = "Une série", Season = 1, Episode = 2 });
            lib.SavePosition(film, 1200, 6000, BackupNow);
            lib.MarkWatched("ep:55");
            lib.Choices = CatalogChoices.Default.WithCountries(new[] { "FR", "" }).WithOrder(new List<string> { "3", "1" }, ContentKind.Live)
                .WithOrder(new List<string> { "20" }, ContentKind.Movie).WithOrder(new List<string> { "7" }, ContentKind.Series);
            return lib;
        }

        static BackupContent ReadBackup(string json) => Backup.Read(Bytes(json), BackupAccount.Fingerprint, BackupLive);

        /// <summary>Tout ce qui est noté d'un contenu, pour comparer deux bibliothèques.</summary>
        static string Noted(ContentRef r) =>
            string.Join("|", r.Id, r.Kind, r.Name, r.Image, r.Group, r.Ext, r.SeriesId, r.SeriesName, r.Season, r.Episode, r.Url, r.UserAgent, r.TvgId, r.Num, r.CategoryId, r.Adult);

        public static void TestBackupRoundTrip()
        {
            var lib = BackupLibrary();
            var mark = Backup.Mark(BackupAccount.Fingerprint);
            var text = Backup.Make(lib, BackupLive, "fr", "off", BackupNow);
            foreach (var secret in new[] { "motdepasse", "moi", "panel.test", "token", BackupAccount.Fingerprint }) Assert.False(text.Contains(secret), "ne sort pas de l'appareil : " + secret);
            var root = Json.ParseObject(text);
            Assert.Equal(2, root.Int("format"), "format commun");
            Assert.Equal(12, mark.Length, "début de l'empreinte");
            Assert.Equal(mark, root.Str("source"));
            var favorites = root.Arr("favorites").Cast<Dictionary<string, object>>().ToList();
            Assert.Seq(new[] { "{H}/live/{U}/{P}/12.ts", "fluxtv://series/7" }, favorites.Select(f => f.Str("url")), "adresses sans le compte");
            Assert.Equal("series:7", favorites[1].Str("id"), "série d'un compte : la forme d'Android");
            Assert.Seq(new object[] { 1200000.0, 6000000.0, 1800000000000.0, mark }, root.Obj("positions").Arr("vod:34"), "reprise");
            Assert.Seq(new object[] { "FR| FRANCE", "SPORT" }, root.Obj("settings").Obj("channel_choices").Arr("order_live"), "ordre du direct noté par nom");

            var back = ReadBackup(text);
            Assert.Equal("fr/off", back.AudioLanguage + "/" + back.SubtitleLanguage, "langues");
            Assert.Equal(5, back.Count, "deux favoris, deux contenus de l'historique, une reprise");
            Assert.Seq(new[] { mark }, back.Sources.Keys, "une seule source");
            var read = back.Sources[mark];
            Assert.Seq(lib.Favorites.Select(Noted), read.Favorites.Select(Noted), "favoris");
            Assert.Seq(new[] { "ep:56", "vod:34" }, read.History.Select(r => r.Id), "le plus récent d'abord");
            Assert.Equal(Noted(lib.History[0]), Noted(read.History[0]), "épisode");
            var p = read.Resume("vod:34");
            Assert.Equal("1200/6000/" + BackupNow, p.Position + "/" + p.Duration + "/" + p.Updated, "reprise relue");
            Assert.True(read.IsWatched("ep:55"), "épisode vu");
            Assert.Equal(lib.Choices.ToJson(), read.Choices.ToJson(), "pays et ordre des catégories");

            // Ajoutée à une bibliothèque qui a déjà avancé : rien n'y recule
            var mine = new LibraryData();
            mine.UseSource(BackupAccount.Fingerprint);
            mine.SavePosition(lib.History[1], 3000, 6000, BackupNow.AddMinutes(1));
            mine.ToggleFavorite(lib.Favorites[1]);
            mine.Restore(back);
            Assert.Equal(3000.0, mine.Resume("vod:34").Position, "une reprise plus récente n'est pas remplacée");
            Assert.Seq(new[] { "ser:7", "live:12" }, mine.Favorites.Select(f => f.Id), "favoris ajoutés à la suite, sans doublon");
        }

        public static void TestBackupFromAndroid()
        {
            var mark = Backup.Mark(BackupAccount.Fingerprint);
            var c = ReadBackup(@"{""app"":""FluxTV"",""format"":2,""exported"":1800000000,""source"":""MARK"",""favorites"":[
                {""id"":""live:12"",""name"":""TF1"",""url"":""{H}/live/{U}/{P}/12.ts"",""group"":""France"",""num"":4,""arch"":3,""src"":""MARK""},
                {""id"":""series:7"",""name"":""Une série"",""url"":""fluxtv://series/7"",""series"":""7"",""src"":""MARK""},
                {""id"":""u:0123456789abcdef0123456789abcdef"",""name"":""Radio"",""url"":""http://radio.test/flux.mp3"",""src"":""autresource1""},
                {""id"":""vod:9"",""name"":""Ailleurs"",""url"":""{H}/movie/{U}/{P}/9.mp4"",""src"":""autresource1""}],
                ""history"":[{""id"":""vod:34"",""name"":""Film"",""url"":""{H}/movie/{U}/{P}/34.mkv"",""at"":1000,""src"":""MARK""},
                {""id"":""ep:56"",""name"":""Une série S02E05 Titre"",""url"":""{H}/series/{U}/{P}/56.mp4"",""series"":""7"",""group"":""Séries"",""at"":2000,""src"":""MARK""}],
                ""positions"":{""vod:34"":[1200000,6000000,1799999000000,""MARK""],""vod:9"":[60000,0,5,""autresource1""]},
                ""watched"":[""ep:55""],""series"":{""7"":""ep:56""},""others"":{""autresource1"":{""watched"":[""vod:8""],""positions"":{""vod:34"":[30000,60000,9,""autresource1""]}}},
                ""settings"":{""audio_lang"":""fra"",""sub_lang"":""en"",""subs_off"":false,""sort"":0,""channel_choices"":{""countries"":[""FR""],""order_vod"":[""vod:20""]}}}".Replace("MARK", mark));
            var lib = c.Sources[mark];
            Assert.Seq(new[] { "live:12", "ser:7" }, lib.Favorites.Select(r => r.Id));
            Assert.Seq(new[] { ContentKind.Live, ContentKind.Series }, lib.Favorites.Select(r => r.Kind));
            Assert.Seq(new[] { "ep:56", "vod:34" }, lib.History.Select(r => r.Id), "le plus récent d'abord");
            var episode = lib.History[0];
            Assert.Equal("Une série/S02E05 · Titre/2/5", episode.SeriesName + "/" + episode.Name + "/" + episode.Season + "/" + episode.Episode, "épisode écrit comme ici");
            Assert.Equal("mkv", lib.History[1].Ext, "format du film");
            Assert.Null(lib.History[1].Url, "adresse refaite avec le compte en place");
            Assert.Equal(1200.0, lib.Resume("vod:34").Position);
            Assert.Equal("fra/en", c.AudioLanguage + "/" + c.SubtitleLanguage, "langues (le lecteur ramène « fra » à « fr »)");
            Assert.Equal("{\"countries\":[\"FR\"],\"order\":{\"vod\":[\"20\"]}}", lib.Choices.ToJson(), "choix");
            Assert.False(lib.AdultMarked, "catégories des films et séries à chercher dans les listes");
            var other = c.Sources["autresource1"];
            Assert.Seq(new[] { Ids.FromUrl("http://radio.test/flux.mp3"), "vod:9" }, other.Favorites.Select(r => r.Id), "identifiant recalculé d'après l'adresse");
            Assert.Equal(30.0, other.Resume("vod:34").Position, "la même reprise, dans une autre source");
            Assert.True(other.IsWatched("vod:8") && !lib.IsWatched("vod:8"), "« vus » de chaque source");
        }

        public static void TestBackupRefused()
        {
            foreach (var bad in new[] { "", "null", "[]", "{}", "<html>", "{\"format\":1,\"favorites\":[]}", "{\"format\":2}" }) Assert.Null(ReadBackup(bad), "refusé : " + bad);
            Assert.Equal(1, ReadBackup("\uFEFF{\"format\":2,\"favorites\":[null,3,{\"name\":\"sans identifiant\"},{\"id\":\"live:1\"}],\"positions\":{\"vod:1\":\"?\",\"vod:2\":[]}}").Count, "ce qui est abîmé est ignoré");
            Assert.Null(Backup.Read(new byte[Backup.MaxBytes + 1], "x", null), "trop gros");
            // Texte fait d'un million d'accolades ouvertes : refusé, sans épuiser la pile
            Assert.Null(ReadBackup(new string('[', 1_000_000)), "imbrication sans fin");
            Assert.Null(ReadBackup("{\"format\":2,\"favorites\":" + string.Concat(Enumerable.Repeat("{\"a\":", 500_000))), "objets sans fin");
            Assert.Equal(200, Json.ParseArray("[" + string.Join(",", Enumerable.Repeat("[[1]]", 200)) + "]").Count, "une suite de tableaux n'est pas une imbrication");
        }

        public static void TestShareableAddresses()
        {
            foreach (var url in new[] { "http://h/live/u/p/12.ts", "http://h:80/u/p/12", "http://moi:code@h/x.m3u8", "http://h/x.m3u8?token=1", "http://h/get?password=x",
                                        "http://h/play/8f3a9b2c1d0e4f56/tf1", "http://h/x.m3u8?k=1", "http://h/timeshift/u/p/60/2026-01-01:20-00/5.ts" })
                Assert.False(Backup.IsShareable(url), url);
            foreach (var url in new[] { "http://radio.test/flux.mp3", "https://cdn.test/tv/france/tf1.m3u8" }) Assert.True(Backup.IsShareable(url), url);
            Assert.False(Backup.CarriesAccount("https://image.tmdb.org/t/p/w500/abc.jpg") || Backup.CarriesAccount("http://h/images/logo.png?v=3"), "images ordinaires");
        }

        /// <summary>Sauvegarde de plusieurs sources : ce qui est pour une autre l'attend, et revient avec elle.</summary>
        public static void TestBackupOfOtherSources()
        {
            var one = Source.Xtream(new XtreamAccount("http://un.test", "a", "b"));
            var two = Source.Playlist("http://listes.test/tv.m3u", null);
            var lib = new LibraryData();
            lib.UseSource(two.Fingerprint);
            var radio = new ContentRef { Id = Ids.FromUrl("http://radio.test/flux.mp3"), Kind = ContentKind.Live, Name = "Radio", Url = "http://radio.test/flux.mp3" };
            var show = new ContentRef { Id = "m3us:0123456789abcdef", Kind = ContentKind.Series, Name = "Brumes", SeriesId = "0123456789abcdef", SeriesName = "Brumes" };
            lib.ToggleFavorite(radio);
            lib.ToggleFavorite(show);
            lib.SetUpNext(new ContentRef { Id = "u:00000000000000aa", Kind = ContentKind.Episode, Name = "S01E03", SeriesId = show.SeriesId, SeriesName = "Brumes", Season = 1, Episode = 3 });
            lib.UseSource(one.Fingerprint);
            lib.ToggleFavorite(new ContentRef { Id = "vod:1", Kind = ContentKind.Movie, Name = "Film", CategoryId = "2" });
            var text = Backup.Make(lib, null, "", "", BackupNow);
            Assert.False(text.Contains("listes.test") || text.Contains("un.test"), "aucune adresse de source");

            // Appareil neuf, sur la première source : la seconde attend
            var mine = LibraryData.FromJson("{}");
            mine.UseSource(one.Fingerprint);
            mine.Restore(Backup.Read(Bytes(text), one.Fingerprint, null));
            Assert.Seq(new[] { "vod:1" }, mine.Favorites.Select(f => f.Id), "source en place");
            mine = LibraryData.FromJson(mine.ToJson());
            mine.UseSource(two.Fingerprint);
            Assert.Seq(new[] { Noted(radio), Noted(show) }, mine.Favorites.Select(Noted), "autre source retrouvée après un redémarrage");
            Assert.True(mine.IsUpNext("u:00000000000000aa"), "épisode suivant");

            // Terminé ici depuis la sauvegarde : ni la vieille reprise ni l'épisode suivant ne reviennent
            var film = new ContentRef { Id = "vod:5", Kind = ContentKind.Movie, Name = "Film" };
            var old = new LibraryData();
            old.UseSource(one.Fingerprint);
            old.SavePosition(film, 600, 6000, BackupNow);
            old.SetUpNext(new ContentRef { Id = "ep:2", Kind = ContentKind.Episode, Name = "S01E02", SeriesId = "7", SeriesName = "Série" });
            var saved = Backup.Read(Bytes(Backup.Make(old, null, "", "", BackupNow)), one.Fingerprint, null);
            mine = new LibraryData();
            mine.UseSource(one.Fingerprint);
            mine.MarkWatched("vod:5");
            mine.MarkWatched("ep:2");
            mine.Restore(saved);
            Assert.True(mine.Resume("vod:5") == null && !mine.IsUpNext("ep:2") && mine.IsWatched("vod:5"), "« vu » ici depuis");
        }

        // ───────────────────────────── Page du téléphone ─────────────────────────────

        static async Task<PhoneLink.Result> AskBackup(PhoneLink link, string method, string path, string body = "", string host = "test")
        {
            var content = Bytes(body);
            var raw = Bytes(method + " " + path + " HTTP/1.1\r\nHost: " + host + "\r\nContent-Length: " + content.Length + "\r\n\r\n");
            return await link.HandleBackupAsync(MiniHttp.TryParseHead(raw, raw.Length, Backup.MaxBytes), content, "192.168.1.20");
        }

        public static async Task TestBackupPage()
        {
            var link = new PhoneLink("ABC234", PhoneLinkPurpose.Backup);
            byte[] received = null;
            link.Export = () => Task.FromResult("{\"app\":\"FluxTV\"}");
            link.Restore = file =>
            {
                received = file;
                return Task.FromResult(file.Length == 0 ? (int?)null : 3);
            };
            Assert.True(BodyOf(await AskBackup(link, "GET", "/ABC234")).Contains("Télécharger la sauvegarde"), "page");
            var download = await AskBackup(link, "GET", "/ABC234/" + Backup.FileName);
            Assert.True(Encoding.UTF8.GetString(download.Response).Contains("attachment; filename=\"fluxtv-sauvegarde.json\"\r\n"), "le navigateur l'enregistre");
            Assert.Equal("{\"app\":\"FluxTV\"}", BodyOf(download), "fichier");
            Assert.Equal("{\"ok\":true,\"message\":\"3 éléments restaurés\"}", BodyOf(await AskBackup(link, "POST", "/ABC234/restaurer", "x")));
            Assert.Seq(Bytes("x"), received, "fichier reçu tel quel");
            Assert.True(BodyOf(await AskBackup(link, "POST", "/ABC234/restaurer")).StartsWith("{\"ok\":false,"), "fichier illisible");
            Assert.Equal(404, StatusOf(await AskBackup(link, "GET", "/ABC234/etat")), "rien d'autre");
            Assert.Equal(404, StatusOf(await AskBackup(link, "GET", "/ZZZZZZ/" + Backup.FileName)), "mauvais code");
            Assert.Equal(405, StatusOf(await AskBackup(link, "POST", "/ABC234")), "pas de formulaire ici");
            link.Export = () => Task.FromResult<string>(null);
            Assert.True(BodyOf(await AskBackup(link, "GET", "/ABC234/" + Backup.FileName)).Contains("n’a pas pu être préparée"), "sauvegarde impossible");
            // Adresse du QR code connue : une requête adressée à un autre nom n'est pas pour cette page
            link.Url("192.168.1.10", 8765);
            Assert.Equal(400, StatusOf(await AskBackup(link, "GET", "/ABC234", host: "ailleurs.test:8765")));
            Assert.Equal(200, StatusOf(await AskBackup(link, "GET", "/ABC234", host: "192.168.1.10:8765")));
            var page = Bytes("GET /ABC234 HTTP/1.1\r\nHost: 192.168.1.10:8765\r\n\r\n");
            foreach (var (language, button) in new[] { (Tr.En, "Download the backup"), (Tr.Pt, "Baixar o backup") })
                In(language, () => Assert.True(BodyOf(link.HandleBackupAsync(MiniHttp.TryParseHead(page, page.Length), new byte[0]).Result).Contains(button), "page traduite : " + button));
        }

        /// <summary>Une sauvegarde peut dépasser les 16 Ko d'un formulaire : acceptée avec le bon code, à la bonne adresse, jusqu'à 4 Mo.</summary>
        public static async Task TestBigBackupUpload()
        {
            async Task<(string Reply, int Received)> Send(string path, int announced, int sent, PhoneLinkPurpose purpose = PhoneLinkPurpose.Backup)
            {
                int received = -1;
                var link = new PhoneLink("ABC234", purpose) { Restore = file => { received = file.Length; return Task.FromResult<int?>(1); } };
                var output = new MemoryStream();
                var input = Bytes("POST " + path + " HTTP/1.1\r\nHost: test\r\nContent-Length: " + announced + "\r\n\r\n").Concat(new byte[sent]).ToArray();
                await link.ServeAsync(new MemoryStream(input), output, TimeSpan.FromSeconds(5), "192.168.1.20");
                var reply = Encoding.UTF8.GetString(output.ToArray());
                return (reply.Length < 12 ? "" : reply.Substring(9, 3), received);
            }
            Assert.Equal(("200", 300_000), await Send("/ABC234/restaurer", 300_000, 300_000), "gros fichier");
            Assert.Equal(("400", -1), await Send("/ZZZZZZ/restaurer", 300_000, 300_000), "mauvais code : rien n'est lu");
            Assert.Equal(("400", -1), await Send("/ABC234", 300_000, 300_000), "autre adresse");
            Assert.Equal(("400", -1), await Send("/ABC234/restaurer", Backup.MaxBytes + 1, 10), "trop gros");
            Assert.Equal(("400", -1), await Send("/ABC234/restaurer", 300_000, 300_000, PhoneLinkPurpose.Source), "ajout de la source : jamais plus d'un formulaire");
            Assert.Equal(("", -1), await Send("/ABC234/restaurer", 300_000, 1000), "envoi coupé en route");
        }
    }
}
