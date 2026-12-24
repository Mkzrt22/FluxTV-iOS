using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluxTV.Core;

namespace FluxTV.Tests
{
    /// <summary>
    /// 1.7 : replay des playlists M3U (mêmes cas que les apps Android et iPhone) et programme d'une chaîne sur plusieurs jours.
    /// </summary>
    public static partial class CoreTests
    {
        // 5 mars 2024, 20 h 30 → 21 h 15 (heure universelle) ; « maintenant » : 22 h
        static readonly DateTimeOffset ReplayStart = DateTimeOffset.FromUnixTimeSeconds(1709670600), ReplayNow = DateTimeOffset.FromUnixTimeSeconds(1709676000);
        static DateTimeOffset ReplayStop => ReplayStart.AddMinutes(45);

        /// <summary>Adresse du replay selon ce qu'annonce la playlist (« catchup », « catchup-source »).</summary>
        public static void TestCatchupAddresses()
        {
            void Check(string live, string type, string source, string expected)
            {
                var template = Catchup.Template(type, source);
                Assert.Equal(expected, template == null ? null : Catchup.Url(live, template, ReplayStart, ReplayStop, ReplayNow), (type ?? "—") + " " + live);
            }
            Check("http://h/live/1.m3u8", "shift", null, "http://h/live/1.m3u8?utc=1709670600&lutc=1709676000");
            Check("http://h/1.m3u8?token=a", "timeshift", null, "http://h/1.m3u8?token=a&utc=1709670600&lutc=1709676000");
            Check("http://h/live/1", "default", "http://h/arch/1?start={utc}&end={utcend}&dur={duration}&now={lutc}",
                  "http://h/arch/1?start=1709670600&end=1709673300&dur=2700&now=1709676000");
            Check("http://h/live/1", "default", "http://h/arch/1?s=${start}&e=${end}&d=${duration}&t=${timestamp}&o=${offset}",
                  "http://h/arch/1?s=1709670600&e=1709673300&d=2700&t=1709676000&o=5400");
            Check("http://h/live/1", "default", "http://h/{duration:60}/x", "http://h/45/x");
            Check("http://h/live/1.ts", "default", "?from={utc}", "http://h/live/1.ts?from=1709670600");
            Check("http://h/live/1.ts?tok=z", "default", "?from={utc}", "http://h/live/1.ts?tok=z&from=1709670600");
            Check("http://h/1.m3u8", "append", "?utc={utc}&lutc={lutc}", "http://h/1.m3u8?utc=1709670600&lutc=1709676000");
            Check("http://h/1.m3u8?a=1", "append", "?utc={utc}", "http://h/1.m3u8?a=1&utc=1709670600");
            Check("http://h/1.m3u8?", "append", "&utc={utc}", "http://h/1.m3u8?utc=1709670600");
            Check("http://h/video/", "append", "{utc}.ts", "http://h/video/1709670600.ts");
            Check("http://h/tf1/index.m3u8", "flussonic", null, "http://h/tf1/archive-1709670600-2700.m3u8");
            Check("http://h/tf1/video.m3u8?token=a", "fs", null, "http://h/tf1/archive-1709670600-2700.m3u8?token=a");
            Check("http://h:80/tf1/mpegts", "flussonic", null, "http://h:80/tf1/archive-1709670600-2700.ts");
            Check("http://h/tf1/index.m3u8", "Flussonic-TS", null, "http://h/tf1/archive-1709670600-2700.ts");
            Check("http://h/tf1/mpegts", "flussonic-hls", null, "http://h/tf1/archive-1709670600-2700.m3u8");
            Check("http://h/tf1/live", "flussonic", null, null);
            Check("http://h/1", "inconnu", "http://x/{utc}", "http://x/1709670600");
            Check("http://h/1", null, "http://x/{utc}", "http://x/1709670600");
            Check("http://h/1", null, null, null);
            Check("http://h/1", "append", null, null);
            Check("http://h/1", "default", " ", null);
            Check("http://h/1", "none", "http://x/{utc}", null);
            Check("http://h/1", "xyz", null, null);
        }

        /// <summary>Repères de date des gabarits, dans le bon fuseau ; un repère inconnu ou illisible reste tel quel.</summary>
        public static void TestCatchupDates()
        {
            string Fill(string t, string zone = "UTC") =>
                Catchup.Expand(t, ReplayStart, ReplayStop, ReplayNow, at => ServerTime.Offset(zone, null, null, at));
            Assert.Equal("2024-03-05_20-30-00|20240305211500|24", Fill("{utc:Y-m-d_H-M-S}|{utcend:YmdHMS}|{lutc:y}"));
            Assert.Equal("20240305T203000-2115", Fill("${(b)yyyyMMdd'T'HHmmss|UTC}-${(e)HHmm|UTC}"));
            Assert.Equal("21:30", Fill("${(b)HH:mm|Europe/Paris}"), "fuseau nommé");
            Assert.Equal("20h", Fill("${(b)H}h"), "une seule lettre, sans fuseau");
            Assert.Equal("2024-03-05:21-30-00", Fill("{Y}-{m}-{d}:{H}-{M}-{S}", "Europe/Paris"), "heure de l'appareil");
            Assert.Equal("http://h/{zzz}/1709670600", Fill("http://h/{zzz}/{utc}"), "repère inconnu laissé tel quel");
            Assert.Equal("${(b)'}", Fill("${(b)'}"), "format illisible laissé tel quel");
            Assert.Equal("90", Fill("{offset:60}"));
            Assert.Equal("{offset:x}", Fill("{offset:x}"));
        }

        /// <summary>Jours de replay annoncés par une playlist : par la chaîne, à défaut par l'en-tête.</summary>
        public static void TestCatchupPlaylist()
        {
            var c = M3U.Catalog(@"#EXTM3U
#EXTINF:-1 tvg-id=""a"" catchup=""shift"" catchup-days=""2"",A
http://h/live/1.m3u8
#EXTINF:-1 tvg-id=""b"" catchup=""default"" catchup-source=""http://h/arch/2?s={utc}"" tvg-rec=""4"",B
http://h/live/2
#EXTINF:-1 tvg-id=""c"",C sans replay
http://h/live/3
#EXTINF:-1 tvg-id=""d"" catchup=""append"",D sans gabarit
http://h/live/4
#EXTINF:-1 tvg-id=""e"" catchup=""shift"" catchup-days=""0"",E replay coupé
http://h/live/5
#EXTINF:-1 catchup=""flussonic"",F
http://h/live/6/index.m3u8
#EXTINF:-1 catchup=""shift"" catchup-days=""30"",G
http://h/live/7.m3u8
").Live;
            Assert.Seq(new[] { 2, 4, 0, 0, 0, 5, 7 }, c.Select(x => x.ReplayDays), "jours");
            Assert.Seq(new[] { true, true, false, false, false, true, true }, c.Select(x => x.HasReplay), "replay");
            Assert.Equal("default http://h/arch/2?s={utc}", c[1].ReplayTemplate.Type + " " + c[1].ReplayTemplate.Source, "gabarit");
            Assert.True(ReferenceEquals(c[0].ReplayTemplate, c[6].ReplayTemplate), "même gabarit : une seule copie");
            var all = M3U.Catalog(@"#EXTM3U catchup=""shift"" catchup-days=""3"" x-tvg-url=""http://g/guide.xml""
#EXTINF:-1 tvg-id=""a"",A
http://h/live/1.m3u8
#EXTINF:-1 tvg-id=""b"" catchup-days=""1"",B
http://h/live/2.m3u8
#EXTINF:-1 tvg-id=""c"" catchup=""none"",C
http://h/live/3.m3u8
").Live;
            Assert.Seq(new[] { 3, 1, 0 }, all.Select(x => x.ReplayDays), "l'en-tête vaut pour toutes les chaînes");
        }

        /// <summary>Ce qui peut se revoir, et la durée demandée au serveur (6 h au plus).</summary>
        public static void TestCatchupRules()
        {
            LiveChannel Ch(int days) => new LiveChannel("live:1", "1", "A", null, "", null, 1, archiveDays: days);
            Programme Show(double hoursAgo, bool? archive = null) =>
                new Programme(ReplayNow.AddHours(-hoursAgo), ReplayNow.AddHours(-hoursAgo).AddMinutes(90), "x", null, archive);
            Assert.True(Catchup.CanReplay(Ch(3), Show(20), ReplayNow), "terminé, dans les jours gardés");
            Assert.False(Catchup.CanReplay(Ch(3), Show(80), ReplayNow), "trop ancien");
            Assert.False(Catchup.CanReplay(Ch(0), Show(20), ReplayNow), "chaîne sans replay");
            Assert.False(Catchup.CanReplay(Ch(3), Show(-1), ReplayNow), "pas commencé");
            Assert.False(Catchup.CanReplay(Ch(3), Show(20, false), ReplayNow), "le serveur dit ne pas l'avoir");
            Assert.True(Catchup.CanReplay(Ch(3), Show(1, false), ReplayNow), "en cours : depuis le début, le serveur ne marque que ce qui est fini");
            Assert.False(Catchup.CanReplay(Ch(30), Show(9 * 24), ReplayNow), "7 jours au plus");
            Assert.Equal(7, Ch(30).ReplayDays, "7 jours au plus");
            Assert.Equal(45, Catchup.Minutes(ReplayStart.AddSeconds(20), ReplayStop), "de la minute du début à la fin");
            Assert.Equal(46, Catchup.Minutes(ReplayStart, ReplayStop.AddSeconds(1)), "minute entamée comprise");
            Assert.Equal(360, Catchup.Minutes(ReplayStart, ReplayStart.AddHours(30)), "6 h au plus");
        }

        /// <summary>Programme d'une chaîne rangé par jour : jours montrés, page d'un jour, place de l'heure visée.</summary>
        public static void TestGuideDays()
        {
            var today = new DateTime(2025, 3, 18);
            DateTimeOffset At(int day, double hour) => Repository.Midnight(today.AddDays(day)).AddHours(hour);
            Programme P(string title, int day, double hour, double hours = 1) => new Programme(At(day, hour), At(day, hour + hours), title);
            var list = new List<Programme> { P("Avant-hier", -2, 10), P("Tard", -1, 23.5), P("Matin", 0, 8), P("Soir", 0, 20), P("Dans 3 jours", 3, 9) };
            var noon = At(0, 12);
            Assert.Seq(new[] { today.AddDays(-2), today.AddDays(-1), today, today.AddDays(3) }, GuideDays.Of(list, true, noon), "avec replay");
            Assert.Seq(new[] { today, today.AddDays(3) }, GuideDays.Of(list, false, noon), "sans replay : rien des jours passés");
            Assert.Seq(new[] { today.AddDays(-2), today.AddDays(-1), today, today.AddDays(1), today.AddDays(3) }, GuideDays.Of(list, true, At(1, 5)), "aujourd'hui, même vide");
            Assert.Seq(new[] { today }, GuideDays.Of(null, true, noon), "rien de connu");

            Assert.Seq(new[] { "Tard" }, GuideDays.On(list, today.AddDays(-1), noon).Select(p => p.Title), "hier");
            Assert.Seq(new[] { "Tard", "Matin", "Soir" }, GuideDays.On(list, today, noon).Select(p => p.Title), "à cheval sur minuit : aux deux jours");
            Assert.Equal(0, GuideDays.On(list, today.AddDays(1), noon).Count, "jour vide");
            // Au petit matin, aujourd'hui commence 6 h plus tôt
            Assert.Seq(new[] { "Soir", "Nuit" }, GuideDays.On(new List<Programme> { P("Soir", 0, 20), P("Nuit", 1, 1) }, today.AddDays(1), At(1, 2)).Select(p => p.Title), "la soirée reste");
            Assert.Seq(new[] { "Nuit" }, GuideDays.On(new List<Programme> { P("Soir", 0, 20), P("Nuit", 1, 1) }, today.AddDays(1), At(0, 21)).Select(p => p.Title), "la veille");

            var day = GuideDays.On(list, today, noon);
            Assert.Equal(1, GuideDays.IndexAt(day, At(0, 8.5)), "en cours");
            Assert.Equal(2, GuideDays.IndexAt(day, noon), "le prochain");
            Assert.Equal(2, GuideDays.IndexAt(day, At(0, 23)), "le dernier");
            Assert.Equal(-1, GuideDays.IndexAt(new List<Programme>(), noon), "liste vide");
            Assert.Equal(At(3, 12), GuideDays.SameTime(noon, today.AddDays(3)), "même heure, un autre jour");
        }

        /// <summary>
        /// Playlist : programme passé (lu sur plusieurs jours dans le guide du cache, sans grossir celui de la grille) et son replay ;
        /// rien n'est retenu par la bibliothèque.
        /// </summary>
        public static async Task TestDaysPlaylist()
        {
            var now = DateTimeOffset.UtcNow;
            string Prog(string channel, string title, double fromH, double toH, string desc = "") =>
                "<programme start=\"" + Stamp(now.AddHours(fromH)) + "\" stop=\"" + Stamp(now.AddHours(toH)) + "\" channel=\"" + channel + "\"><title>" + title + "</title>" +
                (desc.Length == 0 ? "" : "<desc>" + desc + "</desc>") + "</programme>";
            var summary = string.Join(" ", Enumerable.Repeat("résumé", 100));
            var guide = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><tv><channel id=\"9\"><display-name>M6 HD</display-name></channel>"
                        + Prog("TF1.fr", "Trop vieux", -80, -79) + Prog("TF1.fr", "À cheval", -72.5, -71) + Prog("TF1.fr", "Avant-hier", -48, -47, summary) + Prog("TF1.fr", "En cours", -1, 1)
                        + Prog("TF1.fr", "Dans 5 jours", 120, 121) + Prog("TF1.fr", "Dans 20 jours", 480, 481)
                        + Prog("9", "Ailleurs", -48, -47) + Prog("9", "La série", -1, 1) + Prog("9", "Demain", 30, 31) + "</tv>";
            using (var server = LocalServer.Start(async ctx =>
            {
                var path = ctx.Request.Url.AbsolutePath;
                if (path == "/liste.m3u")
                    await LocalServer.Send(ctx, "#EXTM3U catchup=\"shift\" catchup-days=\"3\"\n#EXTINF:-1 tvg-id=\"tf1.FR\",TF1\n#EXTVLCOPT:http-user-agent=Essai\nhttp://cdn.example/1.m3u8\n"
                                                + "#EXTINF:-1 catchup=\"none\",FR| M6 FHD\nhttp://cdn.example/2.m3u8\n#EXTINF:-1,Inconnue\nhttp://cdn.example/3.m3u8\n");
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
                    Assert.Equal(0, repo.KnownDays(channels[0]).Count, "rien en mémoire avant la première demande");
                    var days = await repo.DaysAsync(channels[0]);
                    Assert.Seq(new[] { "Avant-hier", "En cours", "Dans 5 jours" }, days.Select(p => p.Title), "de 3 jours avant à 7 jours après");
                    Assert.Equal(summary, days[0].Desc, "résumé entier");
                    Assert.Seq(days.Select(p => p.Title), repo.KnownDays(channels[0]).Select(p => p.Title), "gardé en mémoire");
                    // Sans replay : à partir de la journée en cours ; chaîne trouvée par son nom
                    Assert.Seq(new[] { "La série", "Demain" }, (await repo.DaysAsync(channels[1])).Select(p => p.Title), "sans replay : rien des jours passés");
                    Assert.Equal(0, (await repo.DaysAsync(channels[2])).Count, "chaîne inconnue du guide");
                    Assert.Equal(GuideGap.NotListed, repo.GuideGapOf(channels[2]), "le guide ne dit rien");
                    // Le guide de la grille garde sa petite fenêtre
                    Assert.Seq(new[] { "En cours" }, (await repo.GuideAsync(channels[0], now.AddDays(-3), now.AddDays(8))).Select(p => p.Title), "grille inchangée");
                    bool cancelled = false;
                    try { await repo.DaysAsync(channels[0], new CancellationToken(true)); }
                    catch (OperationCanceledException) { cancelled = true; }
                    Assert.True(cancelled, "annulé");

                    // Replay
                    Assert.True(repo.HasReplay(channels[0]) && repo.CanReplay(channels[0], days[0]), "rejouable");
                    Assert.True(repo.CanReplay(channels[0], days[1]), "depuis le début");
                    Assert.False(repo.CanReplay(channels[0], days[2]), "à venir");
                    Assert.False(repo.HasReplay(channels[1]), "replay coupé par la playlist");
                    var item = repo.ReplayItem(channels[0], days[0], now);
                    Assert.Equal("http://cdn.example/1.m3u8?utc=" + days[0].Start.ToUnixTimeSeconds() + "&lutc=" + now.ToUnixTimeSeconds(), item.Url, "adresse");
                    Assert.Equal("Essai", item.UserAgent, "identification de la playlist");
                    Assert.True(item.IsReplay && !item.IsLive, "replay");
                    Assert.Equal(channels[0].Id, item.ChannelId, "sa chaîne");
                    Assert.Null(repo.ReplayItem(channels[1], days[0], now), "pas d'adresse");
                    var lib = new LibraryData();
                    lib.AddHistory(item.Ref);
                    Assert.False(lib.ToggleFavorite(item.Ref) || lib.SavePosition(item.Ref, 900, 2700, now) || lib.History.Count > 0, "aucune trace");
                }
                finally { Directory.Delete(dir, true); }
            }
        }

        /// <summary>
        /// Compte Xtream : tous les jours donnés par le serveur, en une seule requête qui sert aussi à la grille ; panne : la journée déjà
        /// connue reste.
        /// </summary>
        public static async Task TestDaysXtream()
        {
            var now = DateTimeOffset.UtcNow;
            int calls = 0, status = 200;
            using (var server = LocalServer.Start(async ctx =>
            {
                Interlocked.Increment(ref calls);
                await LocalServer.Send(ctx, "{\"epg_listings\":[" + string.Join(",",
                    EpgItem("Trop vieux", now.AddDays(-9), now.AddDays(-9).AddHours(1), 1), EpgItem("Il y a 6 jours", now.AddDays(-6), now.AddDays(-6).AddHours(1), 1),
                    EpgItem("En cours", now.AddHours(-1), now.AddHours(1), 0), EpgItem("Dans 3 jours", now.AddDays(3), now.AddDays(3).AddHours(1)),
                    EpgItem("Dans 20 jours", now.AddDays(20), now.AddDays(20).AddHours(1))) + "]}", status);
            }))
            {
                if (server == null) return;
                var dir = TempDir();
                try
                {
                    var repo = new Repository(Source.Xtream(new XtreamAccount(server.Prefix, "u", "p")), dir);
                    LiveChannel Ch(string sid, int archive) => new LiveChannel("live:" + sid, sid, "Chaîne " + sid, null, "10", null, 1, archiveDays: archive);
                    Assert.Seq(new[] { "Il y a 6 jours", "En cours", "Dans 3 jours" }, (await repo.DaysAsync(Ch("101", 30))).Select(p => p.Title), "7 jours avant et après");
                    Assert.Equal(1, calls, "une requête");
                    Assert.Seq(new[] { "En cours" }, (await repo.GuideAsync(Ch("101", 30), now.AddHours(-2), now.AddHours(12))).Select(p => p.Title), "grille");
                    Assert.Equal(3, (await repo.DaysAsync(Ch("101", 30))).Count, "encore là");
                    Assert.Equal(1, calls, "la même réponse sert aux deux");
                    Assert.Seq(new[] { "En cours", "Dans 3 jours" }, (await repo.DaysAsync(Ch("102", 0))).Select(p => p.Title), "sans replay : à partir d'aujourd'hui");

                    // Panne : la journée connue de la grille reste, et l'écran sait pourquoi il n'y a rien d'autre
                    await repo.GuideAsync(Ch("103", 7), now.AddHours(-2), now.AddHours(12));
                    status = 503;
                    Assert.Seq(new[] { "En cours" }, (await repo.DaysAsync(Ch("103", 7))).Select(p => p.Title), "journée déjà connue");
                    Assert.Equal(0, (await repo.DaysAsync(Ch("104", 7))).Count, "rien de connu");
                    Assert.Equal(GuideGap.Unavailable, repo.GuideGapOf(Ch("104", 7)), "le serveur n'a pas répondu");
                }
                finally { Directory.Delete(dir, true); }
            }
        }
    }
}
