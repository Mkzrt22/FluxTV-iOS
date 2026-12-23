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
    /// <summary>1.6.1 : guide TV (panne du serveur signalée, playlist sans guide, plusieurs guides, chaînes retrouvées par leur nom).</summary>
    public static partial class CoreTests
    {
        /// <summary>« x-tvg-url » : une ou plusieurs adresses, une virgule à l'intérieur d'une adresse comprise.</summary>
        public static void TestGuideUrls()
        {
            void Check(string text, params string[] urls) => Assert.Seq(urls, M3U.GuideUrls(text), "« " + text + " »");
            Check("http://a.tv/g.xml", "http://a.tv/g.xml");
            Check("http://a.tv/g.xml.gz,https://b.tv/h.xml", "http://a.tv/g.xml.gz", "https://b.tv/h.xml");
            Check(" http://a.tv/1.xml , http://a.tv/2.xml;HTTP://a.tv/3.xml http://a.tv/1.xml,", "http://a.tv/1.xml", "http://a.tv/2.xml", "HTTP://a.tv/3.xml");
            Check("http://a.tv/epg?ids=1,2,3&u=http://b.tv/x", "http://a.tv/epg?ids=1,2,3&u=http://b.tv/x");
            Check("guide.xml, http://a.tv/g.xml", "http://a.tv/g.xml");
            Check("");
            Check(null);

            Assert.Equal("http://a.tv/1.xml,http://a.tv/2.xml", M3U.Parse("#EXTM3U url-tvg=\"http://a.tv/1.xml, http://a.tv/2.xml\"\n").EpgUrl, "en-tête");
            Assert.Null(M3U.Parse("#EXTM3U x-tvg-url=\"guide.xml\"\n").EpgUrl, "adresse incomplète");
        }

        /// <summary>Guide d'une playlist sans « tvg-id » : la chaîne est retrouvée par son nom, l'identifiant restant prioritaire.</summary>
        public static void TestGuideByName()
        {
            Assert.Equal(XmlTv.NameKey("TF1 HD"), XmlTv.NameKey("FR| TF1 FHD"), "préfixe et qualité ignorés");
            Assert.Equal(XmlTv.NameKey("beIN SPORTS 1"), XmlTv.NameKey("Bein Sports1"), "casse et espaces");
            Assert.Equal(XmlTv.NameKey("Télé Québec"), XmlTv.NameKey("TELE QUEBEC"), "accents");
            Assert.True(XmlTv.NameKey("Canal+") != XmlTv.NameKey("Canal"), "« Canal » et « Canal+ »");
            Assert.True(XmlTv.NameKey("TF1 +1") != XmlTv.NameKey("TF1"), "chaîne décalée d'une heure");
            Assert.Equal("", XmlTv.NameKey(" -- "), "rien d'utile");

            var now = DateTimeOffset.UtcNow;
            string Channel(string id, params string[] names) =>
                "<channel id=\"" + id + "\">" + string.Concat(names.Select(n => "<display-name lang=\"fr\">" + n + "</display-name>")) + "<icon src=\"http://x/i.png\"/></channel>";
            string Prog(string id, string title) =>
                "<programme start=\"" + Stamp(now.AddHours(-1)) + "\" stop=\"" + Stamp(now.AddHours(1)) + "\" channel=\"" + id + "\"><title>" + title + "</title></programme>";
            var xml = Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?><tv>"
                + Channel("192", "TF1", "TF1 HD") + Channel("4", "France 2") + Channel("5", "France 2 HD") + Channel("M6.fr", "Six") + Channel("7", "Autre")
                + Prog("192", "Le film") + Prog("4", "Le jeu") + Prog("5", "Doublon") + Prog("M6.fr", "La série") + Prog("7", "Ailleurs") + "</tv>");
            var ids = new HashSet<string> { "M6.fr", "tf1.fr" };
            var wanted = new[] { "FR| TF1 FHD", "France 2", "M6" };
            var map = XmlTv.Parse(xml, ids, now, new HashSet<string>(wanted.Select(XmlTv.NameKey)));
            string Title(string key) => map.TryGetValue(key, out var l) ? string.Join("+", l.Select(p => p.Title)) : null;
            Assert.Equal("Le film", Title(XmlTv.NameKey("TF1")), "trouvée par son nom");
            Assert.Equal("Le jeu", Title(XmlTv.NameKey("France 2")), "deux chaînes du même nom : la première");
            Assert.Equal("La série", Title("m6.fr"), "trouvée par son identifiant");
            Assert.Null(Title(XmlTv.NameKey("M6")), "nom absent du guide");
            Assert.Equal(3, map.Count, "les autres chaînes ne sont pas gardées");
            Assert.Seq(new[] { "m6.fr" }, XmlTv.Parse(xml, ids, now).Keys, "sans noms : identifiants seulement");
        }

        /// <summary>
        /// Playlist : plusieurs guides (une chaîne garde le premier qui la connaît, un guide en panne n'empêche pas l'autre),
        /// et guide corrigé pour la même playlist (avant, la copie de l'ancien servait encore 6 h).
        /// </summary>
        public static async Task TestGuideSeveral()
        {
            var now = DateTimeOffset.UtcNow;
            string Guide(params (string Id, string Name, string Title)[] list) =>
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?><tv>" + string.Concat(list.Select(c => "<channel id=\"" + c.Id + "\"><display-name>" + c.Name + "</display-name></channel>"))
                + string.Concat(list.Select(c => "<programme start=\"" + Stamp(now.AddMinutes(-30)) + "\" stop=\"" + Stamp(now.AddMinutes(30)) + "\" channel=\"" + c.Id + "\"><title>" + c.Title + "</title></programme>"))
                + "</tv>";
            int statusA = 200;
            string prefix = null;
            using (var server = LocalServer.Start(async ctx =>
            {
                switch (ctx.Request.Url.AbsolutePath)
                {
                    case "/liste.m3u":
                        await LocalServer.Send(ctx, "#EXTM3U x-tvg-url=\"" + prefix + "a.xml," + prefix + "b.xml\"\n#EXTINF:-1 tvg-id=\"TF1.fr\",TF1\nhttp://cdn.example/1.m3u8\n"
                                                    + "#EXTINF:-1,FR| M6 HD\nhttp://cdn.example/2.m3u8\n");
                        break;
                    case "/a.xml": await LocalServer.Send(ctx, Guide(("TF1.fr", "TF1", "Guide A")), statusA); break;
                    case "/b.xml": await LocalServer.Send(ctx, Guide(("TF1.fr", "TF1", "Guide B"), ("6", "M6", "Série"))); break;
                    case "/corrige.xml": await LocalServer.Send(ctx, Guide(("TF1.fr", "TF1", "Corrigé"))); break;
                    default: await LocalServer.Send(ctx, "", 404); break;
                }
            }))
            {
                if (server == null) return;
                prefix = server.Prefix;
                var dirs = new List<string>();
                string Dir() { var d = TempDir(); dirs.Add(d); return d; }
                async Task<string> Titles(Repository r)
                {
                    var titles = new List<string>();
                    foreach (var ch in (await r.LiveAsync()).Channels) titles.Add((await r.ProgrammesAsync(ch)).SingleOrDefault()?.Title ?? "rien");
                    return string.Join(", ", titles);
                }
                try
                {
                    var both = new Repository(Source.Playlist(server.Prefix + "liste.m3u", null), Dir());
                    Assert.Equal("Guide A, Série", await Titles(both), "les deux guides servent, le premier d'abord");
                    Assert.Null(both.LastGuideError, "pas d'erreur");
                    Assert.False(both.NoGuide, "guide annoncé par la playlist");

                    statusA = 503;
                    var half = new Repository(Source.Playlist(server.Prefix + "liste.m3u", null), Dir());
                    Assert.Equal("Guide B, Série", await Titles(half), "un guide en panne : l'autre sert");
                    Assert.Null(half.LastGuideError, "rien à signaler");
                    statusA = 200;

                    // Même playlist (même cache), autre adresse de guide
                    var dir = Dir();
                    Assert.Equal("Guide A, rien", await Titles(new Repository(Source.Playlist(server.Prefix + "liste.m3u", server.Prefix + "a.xml"), dir)), "guide saisi");
                    var corrected = Source.Playlist(server.Prefix + "liste.m3u", server.Prefix + "corrige.xml");
                    Assert.Equal("Corrigé, rien", await Titles(new Repository(corrected, dir)), "guide corrigé : pris tout de suite");
                    Assert.Equal(0, Directory.GetFiles(dir, "*epg-*", SearchOption.AllDirectories).Length, "pas de copie de trop");
                }
                finally { foreach (var d in dirs) Directory.Delete(d, true); }
            }
        }

        /// <summary>Guide vide : « pas de programme », « le serveur ne répond pas » et « playlist sans guide » ne se confondent plus.</summary>
        public static async Task TestGuideGap()
        {
            var now = DateTimeOffset.UtcNow;
            bool down = true;
            int calls = 0, shortCalls = 0;
            string guide = GuideXml(now, "Autre.fr", "Ailleurs");
            int guideStatus = 503;
            using (var server = LocalServer.Start(async ctx =>
            {
                var q = ctx.Request.QueryString;
                switch (q["action"])
                {
                    case "get_simple_data_table":
                    case "get_short_epg":
                        if (q["action"] == "get_short_epg") Interlocked.Increment(ref shortCalls);
                        else Interlocked.Increment(ref calls);
                        if (down) await LocalServer.Send(ctx, "<html>Maintenance</html>", q["stream_id"] == "101" ? 503 : 200);
                        else await LocalServer.Send(ctx, "{\"epg_listings\":[" + (q["stream_id"] == "101" ? EpgItem("En cours", now.AddMinutes(-30), now.AddMinutes(30)) : "") + "]}");
                        return;
                }
                switch (ctx.Request.Url.AbsolutePath)
                {
                    case "/liste.m3u": await LocalServer.Send(ctx, "#EXTM3U\n#EXTINF:-1 tvg-id=\"TF1.fr\",TF1\nhttp://cdn.example/1.m3u8\n"); break;
                    case "/guide.xml": await LocalServer.Send(ctx, guide, guideStatus); break;
                    default: await LocalServer.Send(ctx, "", 404); break;
                }
            }))
            {
                if (server == null) return;
                var dirs = new List<string>();
                string Dir() { var d = TempDir(); dirs.Add(d); return d; }
                Task<List<Programme>> Ask(Repository r, LiveChannel ch) => r.GuideAsync(ch, now.AddHours(-2), now.AddHours(12));
                try
                {
                    // Compte Xtream : panne, page de maintenance, puis réponse
                    var repo = new Repository(Source.Xtream(new XtreamAccount(server.Prefix, "u", "p")), Dir());
                    LiveChannel Ch(string sid) => new LiveChannel("live:" + sid, sid, "Chaîne " + sid, null, "10", null, 1);
                    Assert.Equal(GuideGap.NotListed, repo.GuideGapOf(Ch("101")), "rien demandé");
                    foreach (var sid in new[] { "101", "102" })
                    {
                        Assert.Equal(0, (await Ask(repo, Ch(sid))).Count, "panne : liste vide");
                        Assert.Equal(GuideGap.Unavailable, repo.GuideGapOf(Ch(sid)), "le serveur n'a pas répondu (" + sid + ")");
                    }
                    down = false;
                    repo.RequestRefresh();
                    Assert.Equal(1, (await Ask(repo, Ch("101"))).Count, "serveur revenu");
                    Assert.Equal(0, (await Ask(repo, Ch("102"))).Count, "aucun programme pour cette chaîne");
                    Assert.Equal(GuideGap.NotListed, repo.GuideGapOf(Ch("101")), "plus de panne");
                    Assert.Equal(GuideGap.NotListed, repo.GuideGapOf(Ch("102")), "le guide ne dit rien");

                    // Programme en cours (Direct, accueil, lecteur) : redemandé 2 min après un échec, pas 20
                    down = true;
                    shortCalls = 0;
                    Assert.Equal(0, (await repo.ProgrammesAsync(Ch("101"))).Count, "panne");
                    Assert.True(repo.ProgrammesFailed(Ch("101")), "échec connu");
                    await repo.ProgrammesAsync(Ch("101"));
                    Assert.Equal(1, shortCalls, "pas de rafale");
                    down = false;
                    var kept = (Dictionary<string, (DateTimeOffset At, List<Programme> List, bool Failed)>)typeof(Repository)
                        .GetField("epg", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(repo);
                    kept["101"] = (kept["101"].At.AddMinutes(-3), kept["101"].List, kept["101"].Failed);
                    Assert.Equal("En cours", (await repo.ProgrammesAsync(Ch("101"))).Single().Title, "3 min plus tard : redemandé");
                    Assert.False(repo.ProgrammesFailed(Ch("101")), "échec oublié");
                    kept["101"] = (kept["101"].At.AddMinutes(-3), kept["101"].List, kept["101"].Failed);
                    await repo.ProgrammesAsync(Ch("101"));
                    Assert.Equal(2, shortCalls, "une réponse sert 20 min");

                    // Playlist sans guide, guide en panne, puis guide qui ne connaît pas la chaîne
                    async Task<GuideGap> GapOf(Repository r)
                    {
                        var ch = (await r.LiveAsync()).Channels[0];
                        Assert.Equal(0, (await Ask(r, ch)).Count, "rien à montrer");
                        return r.GuideGapOf(ch);
                    }
                    var bare = new Repository(Source.Playlist(server.Prefix + "liste.m3u", null), Dir());
                    Assert.Equal(GuideGap.NoGuide, await GapOf(bare), "playlist sans guide");
                    Assert.True(bare.NoGuide && bare.LastGuideError == null, "aucune adresse, ce n'est pas une erreur");
                    var list = new Repository(Source.Playlist(server.Prefix + "liste.m3u", server.Prefix + "guide.xml"), Dir());
                    Assert.Equal(GuideGap.Unavailable, await GapOf(list), "guide injoignable");
                    Assert.False(list.NoGuide, "adresse connue");
                    guideStatus = 200;
                    typeof(Repository).GetField("xmltvNext", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(list, default(DateTimeOffset));
                    Assert.Equal(GuideGap.NotListed, await GapOf(list), "guide lu, chaîne inconnue");
                }
                finally { foreach (var d in dirs) Directory.Delete(d, true); }
            }
        }
    }
}
