using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using FluxTV.Core;

namespace FluxTV.Tests
{
    /// <summary>
    /// Portugais du Brésil : formats (dates, heures, nombres), démonstration, et surtout aucune phrase de l'app sans
    /// traduction (le test relit le C# et le XAML de l'app, comme le ferait un relecteur).
    /// </summary>
    public static partial class CoreTests
    {
        public static void TestPortuguese()
        {
            Tr.Language = Tr.Pt;
            try
            {
                Assert.True(Tr.Portuguese && !Tr.English, "langue portugaise");
                Assert.Equal("pt-BR", Tr.Culture.Name);
                Assert.Equal("1h58", Format.Duration(7080));
                Assert.Equal("Continuar", Format.Resume(20));
                Assert.Equal("Continuar de 4 min", Format.Resume(250));
                Assert.Equal("★ 7,5", Format.Rating(7.5));
                var day = new DateTimeOffset(2025, 10, 2, 12, 0, 0, TimeSpan.Zero);
                Assert.Equal("Quinta-feira, 2 de outubro de 2025", Format.Day(day));
                Assert.Equal("2 de outubro de 2025", Format.Date(day));
                Assert.Equal("Faltam 42 min", Format.Remaining(2520));
                Assert.Equal("Falta 1 min", Format.Remaining(60));
                Assert.Equal("1 canal", Format.Count(1, "chaîne", "chaînes", "channel", "channels", "canal", "canais"));
                Assert.Equal("0 canais", Format.Count(0, "chaîne", "chaînes", "channel", "channels", "canal", "canais"));
                Assert.Equal("2 canais", Format.Count(2, "chaîne", "chaînes", "channel", "channels", "canal", "canais"));
                // Toujours sur 24 heures au Brésil, quelle que soit l'horloge de l'appareil
                var evening = new DateTimeOffset(new DateTime(2025, 10, 2, 20, 5, 0, DateTimeKind.Local));
                Tr.Clock24 = false;
                Assert.Equal("20:05", Format.Hour(evening));
                Tr.Clock24 = true;
                // Messages du cœur
                Assert.Equal("Sem conexão com a internet.", new FluxException(FluxError.Offline).Message);
                Assert.Equal("Outros", M3U.Parse("#EXTM3U\n#EXTINF:-1,Canal\nhttp://h/1.ts\n").Entries[0].Group);
                Assert.Equal("Episódio 3", Tr.T("Épisode ", "Episode ") + 3);
                // Langues des pistes audio et des sous-titres
                Assert.Equal("Português (Brasil)", Languages.Name("pt-BR"));
                Assert.Equal("Português", Languages.Name("por"));
                Assert.Equal("Inglês", Languages.Name("eng"));
                Assert.Equal("Espanhol (América Latina)", Languages.Name("es-419"));
                Assert.Equal("Chinês (simplificado)", Languages.Name("zh-Hans"));
                Assert.Equal("Francês", Languages.Name("Français"), "nom écrit en français");
                // Démonstration : vignettes et affiches portugaises
                Assert.Equal("Tela de teste ao vivo", Demo.Channels[0].Name);
                Assert.True(Demo.Channels[0].Logo.EndsWith("DemoLive1Pt.png"), "vignette « AO VIVO »");
                Assert.True(Demo.Channels.Any(c => c.Logo.EndsWith("DemoLive3Pt.png")), "vignette « ANIMAÇÃO »");
                Assert.Equal("Sinais de teste", Demo.LiveCategory.Name);
                Assert.True(Demo.Movies[0].Poster.EndsWith("DemoPosterTosPt.png"), "affiche « FICÇÃO CIENTÍFICA »");
                Assert.True(Demo.SeriesList[0].Cover.EndsWith("DemoPosterOpenPt.png"), "affiche « SÉRIE DE DEMONSTRAÇÃO »");
                Assert.True(Demo.Movies.First(m => m.Id == "demo:wingit").Poster.EndsWith("DemoPosterWingPt.png"), "affiche « ANIMAÇÃO »");
                Assert.True(Demo.SeriesList[1].Cover.EndsWith("DemoPosterCaminandesPt.png"), "affiche de Caminandes « ANIMAÇÃO »");
                Assert.Equal("Tela de teste FluxTV", Demo.Movies.Single(m => m.Id == "demo:mire").Name);
            }
            finally
            {
                Tr.Language = Tr.Fr;
                Tr.Clock24 = true;
            }
            Assert.Equal("Portugais (Brésil)", Languages.Name("pt-BR"));
            Assert.Equal("Portugais", Languages.Name("Português"), "nom écrit en portugais");
            Tr.Language = "de";
            Assert.Equal(Tr.Fr, Tr.Language, "langue inconnue : français");
        }

        /// <summary>Textes de la démonstration dans les trois langues : rien de vide, rien resté en français.</summary>
        public static void TestPortugueseDemo()
        {
            List<string> Texts()
            {
                var now = new DateTimeOffset(2026, 12, 16, 20, 0, 0, TimeSpan.Zero);
                var list = new List<string> { Demo.Credits, Demo.StreamCredits, Demo.LiveCategory.Name, Demo.VodCategory.Name, Demo.SeriesCategory.Name };
                list.AddRange(Demo.Catalog.LiveCategories.Select(c => c.Name));
                list.AddRange(Demo.Catalog.VodCategories.Select(c => c.Name));
                list.AddRange(Demo.Channels.Select(c => c.Name));
                foreach (var c in Demo.Channels)
                    foreach (var p in Demo.Programmes(c.Id, now))
                    {
                        list.Add(p.Title);
                        list.Add(p.Desc);
                    }
                list.AddRange(Demo.Movies.Select(m => m.Name));
                foreach (var info in Demo.MovieInfos.Values)
                {
                    list.Add(info.Plot);
                    list.Add(info.Genre);
                }
                foreach (var s in Demo.SeriesList)
                {
                    list.Add(s.Plot);
                    list.Add(s.Genre);
                    list.AddRange(s.Episodes.Select(e => e.Plot));
                }
                return list;
            }
            List<string> fr, en, pt;
            try
            {
                Tr.Language = Tr.En;
                en = Texts();
                Tr.Language = Tr.Pt;
                pt = Texts();
            }
            finally { Tr.Language = Tr.Fr; }
            fr = Texts();
            Assert.Equal(fr.Count, pt.Count, "nombre de textes");
            for (int i = 0; i < fr.Count; i++)
            {
                Assert.False(string.IsNullOrWhiteSpace(pt[i]), "texte portugais n°" + i + " vide (français : « " + fr[i] + " »)");
                if (fr[i] != en[i]) Assert.True(pt[i] != fr[i], "texte resté en français : « " + fr[i] + " »");
            }
        }

        /// <summary>Chaque image de la démonstration existe, dans les trois langues (« ms-appx:/// » = racine du paquet).</summary>
        public static void TestDemoImages()
        {
            var root = RepoRoot();
            var missing = new List<string>();
            foreach (var language in new[] { Tr.Fr, Tr.En, Tr.Pt })
            {
                Tr.Language = language;
                try
                {
                    var images = new List<string>();
                    images.AddRange(Demo.Movies.Select(m => m.Poster));
                    images.AddRange(Demo.MovieInfos.Values.SelectMany(i => new[] { i.Cover, i.Backdrop }));
                    images.AddRange(Demo.SeriesList.Select(s => s.Cover));
                    images.AddRange(Demo.SeriesList.SelectMany(s => s.Episodes.Select(e => e.Image)));
                    images.AddRange(Demo.Channels.Select(c => c.Logo));
                    images.Add(Demo.OfflineClip);
                    foreach (var url in images.Distinct())
                    {
                        Assert.True(url.StartsWith("ms-appx:///", StringComparison.Ordinal), "image fournie avec l'app : " + url);
                        var path = Path.Combine(root, url.Substring("ms-appx:///".Length).Replace('/', Path.DirectorySeparatorChar));
                        if (!File.Exists(path)) missing.Add(language + " : " + url);
                    }
                }
                finally { Tr.Language = Tr.Fr; }
            }
            if (missing.Count > 0) throw new Exception("images manquantes : " + string.Join(", ", missing));
        }

        /// <summary>
        /// Aucune phrase de l'app sans portugais : chaque Tr.T("…", "…") du C# et chaque {ui:T Fr='…'} du XAML a sa
        /// traduction dans <see cref="Portugues"/> ; un texte construit (nom, nombre…) donne son portugais à côté
        /// (Tr.T(fr, en, pt)) ; la table ne garde aucune phrase que l'app n'affiche plus ; typographie brésilienne.
        /// </summary>
        public static void TestPortugueseComplete()
        {
            var root = RepoRoot();
            var problems = new List<string>();
            var used = new HashSet<string>(StringComparer.Ordinal);
            int literals = 0, built = 0, xaml = 0;
            foreach (var file in AppFiles(root, "*.cs"))
            {
                var rel = Path.GetRelativePath(root, file).Replace('\\', '/');
                var src = File.ReadAllText(file);
                foreach (Match m in Regex.Matches(src, @"\bTr\.T\("))
                {
                    var lineStart = src.LastIndexOf('\n', m.Index) + 1;
                    var before = src.Substring(lineStart, m.Index - lineStart);
                    if (before.Contains("//") && !before.Contains("\"")) continue; // commentaire
                    var line = src.Take(m.Index).Count(c => c == '\n') + 1;
                    var args = CallArguments(src, m.Index + m.Length);
                    var where = rel + ":" + line;
                    if (args.Count == 3)
                    {
                        built++;
                        continue;
                    }
                    if (args.Count != 2)
                    {
                        problems.Add(where + " : Tr.T avec " + args.Count + " argument(s)");
                        continue;
                    }
                    var fr = Literal(args[0]);
                    var en = Literal(args[1]);
                    if (fr == null || en == null)
                    {
                        // Seule exception : l'extension XAML {ui:T}, dont les textes sont vérifiés plus bas
                        if (rel != "UI/T.cs") problems.Add(where + " : texte construit sans portugais, écrire Tr.T(fr, en, pt)");
                        continue;
                    }
                    literals++;
                    used.Add(fr);
                    if (!Portugues.Has(fr)) problems.Add(where + " : pas de portugais pour « " + fr + " »");
                }
            }
            foreach (var file in AppFiles(root, "*.xaml"))
            {
                var rel = Path.GetRelativePath(root, file).Replace('\\', '/');
                // Le XML est décodé avant l'extension (« &#160; », « &apos; »…), comme le fait le lecteur XAML
                var text = WebUtility.HtmlDecode(File.ReadAllText(file));
                int at = 0;
                while ((at = text.IndexOf("{ui:T ", at, StringComparison.Ordinal)) >= 0)
                {
                    int i = at + 6;
                    bool quoted = false;
                    for (; i < text.Length; i++)
                    {
                        if (quoted && text[i] == '\\') { i++; continue; }
                        if (text[i] == '\'') quoted = !quoted;
                        else if (text[i] == '}' && !quoted) break;
                    }
                    var body = text.Substring(at + 6, i - at - 6);
                    var line = text.Take(at).Count(c => c == '\n') + 1;
                    at = i;
                    var frMatch = Regex.Match(body, @"(?:^|,)\s*Fr\s*=\s*'((?:[^'\\]|\\.)*)'");
                    var enMatch = Regex.Match(body, @"(?:^|,)\s*En\s*=\s*'((?:[^'\\]|\\.)*)'");
                    if (!frMatch.Success || !enMatch.Success)
                    {
                        problems.Add(rel + ":" + line + " : {ui:T} sans Fr ou En");
                        continue;
                    }
                    var fr = Regex.Replace(frMatch.Groups[1].Value, @"\\(.)", "$1");
                    xaml++;
                    used.Add(fr);
                    if (!Portugues.Has(fr)) problems.Add(rel + ":" + line + " : pas de portugais pour « " + fr + " »");
                }
            }
            foreach (var fr in Portugues.French)
                if (!used.Contains(fr)) problems.Add("Core/Portugues.cs : phrase que l'app n'affiche plus, à retirer : « " + fr + " »");
            foreach (var pt in Portugues.Translations)
            {
                if (string.IsNullOrWhiteSpace(pt)) problems.Add("Core/Portugues.cs : traduction vide");
                else if (pt.IndexOfAny(new[] { '«', '»' }) >= 0 || Regex.IsMatch(pt, "[   ][:;!?]"))
                    problems.Add("Core/Portugues.cs : typographie française dans « " + pt + " » (portugais : “ ”, pas d'espace avant : ; ! ?)");
            }
            // Le relevé a bien trouvé les textes de l'app (un chemin faux ne doit pas donner un test vert)
            Assert.True(literals > 400 && xaml > 200 && built > 30, "textes relevés : " + literals + " en C#, " + xaml + " en XAML, " + built + " construits");
            if (problems.Count > 0)
                throw new Exception(problems.Count + " problème(s) de traduction :\n  " + string.Join("\n  ", problems.Take(40)));
        }

        /// <summary>
        /// Typographie des textes de l'app. Français : apostrophe « ’ », espace insécable avant « : ; ! ? » et à l'intérieur des
        /// guillemets, « … » en un seul caractère. Anglais : apostrophe « ’ », « … ». Les textes français entiers sont les clés
        /// de <see cref="Portugues"/> (le test précédent garantit qu'elles y sont toutes) ; ceux construits avec un nom ou un
        /// nombre, et les textes anglais, sont relus morceau par morceau.
        /// </summary>
        public static void TestFrenchTypography()
        {
            var problems = new List<string>();
            void Check(string where, string text, bool french)
            {
                // Titre d'un film, écrit comme sur son affiche
                text = text.Replace("Wing It!", "");
                var wrong = Regex.IsMatch(text, @"\w'\w") ? "apostrophe droite"
                    : text.Contains("...") ? "« … » en un seul caractère"
                    : !french ? null
                    : Regex.IsMatch(text, "«([^\u00A0\u202F]|$)|(^|[^\u00A0\u202F])»") ? "espace insécable dans les guillemets"
                    : Regex.IsMatch(text, "[ \\w][:;!?](?!//|[\\w=/])") ? "espace insécable avant « : ; ! ? »" : null;
                if (wrong != null) problems.Add(where + " : " + wrong + " dans « " + text + " »");
            }
            var whole = 0;
            foreach (var fr in Portugues.French)
            {
                whole++;
                Check("Core/Portugues.cs", fr, true);
            }
            var root = RepoRoot();
            int pieces = 0, english = 0;
            // Morceaux de texte d'un argument (« "« " + nom + " »" » : deux morceaux)
            void CheckPieces(string where, string arg, bool french)
            {
                for (int i = 0; i < arg.Length; i++)
                {
                    if (arg[i] != '"') continue;
                    var end = SkipString(arg, i);
                    if (Literal(arg.Substring(i, end - i)) is string piece)
                    {
                        if (french) pieces++;
                        else english++;
                        Check(where, piece, french);
                    }
                    i = end - 1;
                }
            }
            foreach (var file in AppFiles(root, "*.cs"))
            {
                var rel = Path.GetRelativePath(root, file).Replace('\\', '/');
                if (rel == "UI/T.cs") continue; // extension XAML : aucun texte à elle
                var src = File.ReadAllText(file);
                foreach (Match m in Regex.Matches(src, @"\bTr\.T\("))
                {
                    var lineStart = src.LastIndexOf('\n', m.Index) + 1;
                    var before = src.Substring(lineStart, m.Index - lineStart);
                    if (before.Contains("//") && !before.Contains("\"")) continue; // commentaire
                    var args = CallArguments(src, m.Index + m.Length);
                    var where = rel + ":" + (src.Take(m.Index).Count(c => c == '\n') + 1);
                    if (args.Count == 3) CheckPieces(where, args[0], true);
                    CheckPieces(where, args[1], false);
                }
            }
            foreach (var file in AppFiles(root, "*.xaml"))
                foreach (Match m in Regex.Matches(WebUtility.HtmlDecode(File.ReadAllText(file)), @"\{ui:T\s+Fr\s*=\s*'(?:[^'\\]|\\.)*'\s*,\s*En\s*=\s*'((?:[^'\\]|\\.)*)'"))
                {
                    english++;
                    Check(Path.GetFileName(file), Regex.Replace(m.Groups[1].Value, @"\\(.)", "$1"), false);
                }
            Assert.True(whole > 450 && pieces > 50 && english > 600, "textes relus : " + whole + " français entiers, " + pieces + " morceaux, " + english + " anglais");
            if (problems.Count > 0)
                throw new Exception(problems.Count + " texte(s) à corriger :\n  " + string.Join("\n  ", problems.Take(60)));
        }

        // ───────────────────────────── Relevé des textes ─────────────────────────────

        /// <summary>Dossier racine du dépôt (celui de Package.appxmanifest), en remontant depuis les tests.</summary>
        static string RepoRoot()
        {
            foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
                for (var d = new DirectoryInfo(start); d != null; d = d.Parent)
                    if (File.Exists(Path.Combine(d.FullName, "Package.appxmanifest"))) return d.FullName;
            throw new Exception("racine du dépôt introuvable");
        }

        /// <summary>Fichiers de l'app, comme dans FluxTV.Xbox.csproj : la racine (App), Core, Services, UI, Views.</summary>
        static IEnumerable<string> AppFiles(string root, string pattern)
        {
            var files = new List<string>(Directory.GetFiles(root, pattern, SearchOption.TopDirectoryOnly));
            foreach (var dir in new[] { "Core", "Services", "UI", "Views" })
                files.AddRange(Directory.GetFiles(Path.Combine(root, dir), pattern, SearchOption.TopDirectoryOnly));
            files.Sort(StringComparer.Ordinal);
            return files;
        }

        /// <summary>Arguments bruts d'un appel C#, à partir du caractère qui suit « ( ».</summary>
        static List<string> CallArguments(string s, int start)
        {
            var args = new List<string>();
            int depth = 0, from = start, i = start;
            while (i < s.Length)
            {
                char c = s[i];
                if (c == '"' || ((c == '$' || c == '@') && i + 1 < s.Length && (s[i + 1] == '"' || s[i + 1] == '$' || s[i + 1] == '@')))
                {
                    i = SkipString(s, i);
                    continue;
                }
                if (c == '\'')
                {
                    i++;
                    while (s[i] != '\'') i += s[i] == '\\' ? 2 : 1;
                    i++;
                    continue;
                }
                if (c == '/' && i + 1 < s.Length && s[i + 1] == '/')
                {
                    i = s.IndexOf('\n', i);
                    if (i < 0) break;
                    continue;
                }
                if (c == '(' || c == '[' || c == '{') depth++;
                else if (c == ')' || c == ']' || c == '}')
                {
                    if (depth == 0)
                    {
                        args.Add(s.Substring(from, i - from));
                        return args;
                    }
                    depth--;
                }
                else if (c == ',' && depth == 0)
                {
                    args.Add(s.Substring(from, i - from));
                    from = i + 1;
                }
                i++;
            }
            throw new Exception("appel Tr.T non fermé");
        }

        /// <summary>Fin d'une chaîne C# (ordinaire, @verbatim, $interpolée) qui commence en i.</summary>
        static int SkipString(string s, int i)
        {
            bool verbatim = false, interpolated = false;
            for (; s[i] == '$' || s[i] == '@'; i++)
            {
                if (s[i] == '@') verbatim = true;
                else interpolated = true;
            }
            i++;
            int holes = 0;
            while (true)
            {
                char c = s[i];
                if (interpolated && c == '{')
                {
                    if (holes == 0 && s[i + 1] == '{') { i += 2; continue; }
                    holes++;
                    i++;
                    continue;
                }
                if (interpolated && c == '}' && holes > 0) { holes--; i++; continue; }
                if (holes > 0 && c == '"') { i = SkipString(s, i); continue; }
                if (!verbatim && c == '\\') { i += 2; continue; }
                if (c == '"')
                {
                    if (verbatim && s[i + 1] == '"') { i += 2; continue; }
                    return i + 1;
                }
                i++;
            }
        }

        /// <summary>Valeur d'un argument qui n'est qu'une chaîne C# ordinaire ; null pour tout le reste.</summary>
        static string Literal(string arg)
        {
            var m = Regex.Match(arg, "^\\s*\"((?:[^\"\\\\\\r\\n]|\\\\.)*)\"\\s*$");
            if (!m.Success) return null;
            var v = m.Groups[1].Value;
            var sb = new StringBuilder(v.Length);
            for (int i = 0; i < v.Length; i++)
            {
                if (v[i] != '\\') { sb.Append(v[i]); continue; }
                var e = v[++i];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case '0': sb.Append('\0'); break;
                    case 'u':
                        sb.Append((char)Convert.ToInt32(v.Substring(i + 1, 4), 16));
                        i += 4;
                        break;
                    case 'U':
                        sb.Append(char.ConvertFromUtf32(Convert.ToInt32(v.Substring(i + 1, 8), 16)));
                        i += 8;
                        break;
                    case 'x':
                        var hex = Regex.Match(v.Substring(i + 1), "^[0-9a-fA-F]{1,4}").Value;
                        sb.Append((char)Convert.ToInt32(hex, 16));
                        i += hex.Length;
                        break;
                    default: sb.Append(e); break;
                }
            }
            return sb.ToString();
        }
    }
}
