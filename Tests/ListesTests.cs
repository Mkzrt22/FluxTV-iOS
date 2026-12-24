using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FluxTV.Core;

namespace FluxTV.Tests
{
    /// <summary>1.6.1 : listes (actualisation ratée, programmes redemandés).</summary>
    public static partial class CoreTests
    {
        /// <summary>« Actualiser les listes » : une ancienne liste gardée faute de réponse utile n'est pas « Listes actualisées ».</summary>
        public static async Task TestRefreshError()
        {
            string Streams(params string[] names) =>
                "[" + string.Join(",", names.Select((n, i) => "{\"num\":" + (i + 1) + ",\"name\":\"" + n + "\",\"stream_id\":" + (i + 1) + ",\"category_id\":\"1\"}")) + "]";
            string streams = Streams("Une", "Deux"), categories = "[{\"category_id\":\"1\",\"category_name\":\"Infos\"}]", playlist = "#EXTM3U\n#EXTINF:-1,Une\nhttp://x/1\n";
            int streamsCode = 200, categoriesCode = 200, playlistCode = 200;
            using (var server = LocalServer.Start(async ctx =>
            {
                var q = ctx.Request.Url.Query;
                if (ctx.Request.Url.AbsolutePath == "/liste.m3u") await LocalServer.Send(ctx, playlist, playlistCode);
                else if (q.Contains("get_live_categories")) await LocalServer.Send(ctx, categories, categoriesCode);
                else if (q.Contains("get_live_streams")) await LocalServer.Send(ctx, streams, streamsCode);
                else await LocalServer.Send(ctx, "[]");
            }))
            {
                if (server == null) return;
                var dir = TempDir();
                try
                {
                    var repo = new Repository(Source.Xtream(new XtreamAccount(server.Prefix, "u", "p")), dir);
                    async Task<FluxException> Refresh(int channels, string what)
                    {
                        repo.RequestRefresh();
                        Assert.Null(repo.LiveRefreshError, what + " : rien avant la réponse");
                        Assert.Equal(channels, (await repo.LiveAsync(true)).Channels.Count, what);
                        return repo.LiveRefreshError;
                    }
                    Assert.Equal(2, (await repo.LiveAsync()).Channels.Count, "première ouverture");
                    Assert.Null(repo.LiveRefreshError, "première ouverture");
                    streams = Streams("Une", "Deux", "Trois");
                    Assert.Null(await Refresh(3, "actualisée"), "actualisée");

                    // Serveur en panne : l'ancienne liste est rendue, et l'échec se sait
                    streamsCode = 503;
                    var error = await Refresh(3, "panne");
                    Assert.True(error != null && error.Kind == FluxError.Http && error.Unreachable, "panne : " + error?.Message);
                    streamsCode = 403;
                    error = await Refresh(3, "accès refusé");
                    Assert.True(error != null && error.Code == 403 && !error.Unreachable, "accès refusé : " + error?.Message);
                    streamsCode = 200;
                    streams = "<html>Maintenance</html>";
                    error = await Refresh(3, "page d'erreur");
                    Assert.True(error?.Kind == FluxError.UnexpectedResponse, "page d'erreur : " + error?.Message);
                    streams = "[]";
                    Assert.True((await Refresh(3, "liste vide"))?.Kind == FluxError.UnexpectedResponse, "liste soudain vide");

                    // Une seule des deux listes : tout n'est pas à jour non plus
                    streams = Streams("Une");
                    categoriesCode = 500;
                    Assert.True((await Refresh(1, "catégories"))?.Unreachable == true, "catégories en panne");

                    // Le serveur revient : plus d'erreur
                    categoriesCode = 200;
                    Assert.Null(await Refresh(1, "rétabli"), "rétabli");

                    // Source sans chaînes : toujours aussi vide, ce n'est pas un échec
                    var empty = TempDir();
                    streams = "[]";
                    repo = new Repository(Source.Xtream(new XtreamAccount(server.Prefix, "sans", "direct")), empty);
                    Assert.Equal(0, (await repo.LiveAsync()).Channels.Count, "source sans chaînes");
                    Assert.Null(await Refresh(0, "source sans chaînes"), "source sans chaînes, actualisée");
                    Directory.Delete(empty, true);

                    // Playlist : la même règle
                    var other = TempDir();
                    repo = new Repository(Source.Playlist(server.Prefix + "liste.m3u", null), other);
                    Assert.Equal(1, (await repo.LiveAsync()).Channels.Count, "playlist");
                    Assert.Null(await Refresh(1, "playlist actualisée"), "playlist actualisée");
                    playlistCode = 502;
                    Assert.True((await Refresh(1, "playlist en panne"))?.Unreachable == true, "playlist en panne");
                    playlistCode = 200;
                    playlist = "#EXTM3U\n";
                    Assert.True((await Refresh(1, "playlist vide"))?.Kind == FluxError.EmptyPlaylist, "playlist vide");
                    Directory.Delete(other, true);
                }
                finally
                {
                    Directory.Delete(dir, true);
                }
            }
            Assert.True(new FluxException(FluxError.Offline).Unreachable && new FluxException(FluxError.Timeout).Unreachable
                        && new FluxException(FluxError.Network, "x").Unreachable, "sans connexion");
            Assert.False(new FluxException(FluxError.AuthRefused).Unreachable, "identifiants refusés");
        }

        /// <summary>Programmes d'une chaîne : 20 min, moins si le dernier finit avant, jamais de rafale ; 2 min après une panne.</summary>
        public static void TestProgrammesUntil()
        {
            var now = new DateTimeOffset(2026, 12, 20, 20, 0, 0, TimeSpan.Zero);
            Programme P(int from, int to) => new Programme(now.AddMinutes(from), now.AddMinutes(to), "P");
            double Minutes(List<Programme> list, bool failed = false) => (Repository.ProgrammesUntil(list, failed, now) - now).TotalMinutes;
            Assert.Equal(20.0, Minutes(new List<Programme> { P(-30, 30), P(30, 90) }), "20 min");
            Assert.Equal(20.0, Minutes(new List<Programme>()), "aucun programme");
            Assert.Equal(20.0, Minutes(null), "rien");
            Assert.Equal(12.0, Minutes(new List<Programme> { P(-30, 12) }), "jusqu'à la fin du dernier");
            Assert.Equal(2.0, Minutes(new List<Programme> { P(-90, -30) }), "tous finis (horloge du serveur décalée) : pas de rafale");
            Assert.Equal(2.0, Minutes(new List<Programme> { P(-30, 90) }, true), "panne : bientôt, même avec une ancienne réponse");
        }

        /// <summary>Catégories de nouveautés reconnues en français, en anglais et en portugais (accents et majuscules ignorés).</summary>
        public static void TestNewReleases()
        {
            foreach (var name in new[]
            {
                "Nouveautés", "FR | NOUVEAUX FILMS", "Derniers ajouts", "Ajouts récents", "New Releases", "Latest Movies", "Recently added",
                "Lançamentos", "FILMES | LANÇAMENTOS 2026", "Novidades", "Últimos adicionados",
            })
                Assert.True(TextTools.IsNewReleases(name), name);
            foreach (var name in new[] { "Action", "Ação", "Comédies", "Ultimate Fighting", "Documentários", "", null })
                Assert.False(TextTools.IsNewReleases(name), name ?? "(rien)");
        }
    }
}
