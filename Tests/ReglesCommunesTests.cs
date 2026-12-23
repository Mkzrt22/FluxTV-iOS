using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using FluxTV.Core;

namespace FluxTV.Tests
{
    /// <summary>
    /// Règles communes aux apps FluxTV (Xbox, Android, iPhone, Apple TV) : noms nettoyés, contenus pour adultes, pays des
    /// préfixes. « Fixtures/vecteurs-communs.json » est le même fichier partout : il ne se modifie pas ici seulement.
    /// </summary>
    public static partial class CoreTests
    {
        /// <summary>Jeu d'essais commun, réussi en entier (chaque écart est listé, pas seulement le premier).</summary>
        public static void TestCommonVectors()
        {
            using var doc = JsonDocument.Parse(Fixture("vecteurs-communs.json"));
            var root = doc.RootElement;
            var wrong = new List<string>();
            int seen = 0;
            void Check(string what, string expected, string actual)
            {
                seen++;
                if (expected != actual) wrong.Add($"{what} : attendu « {expected} », obtenu « {actual} »");
            }
            // « 50 i/s » est la façon dont la Xbox écrit l'étiquette commune « 50FPS »
            string Badges(IEnumerable<string> badges) => string.Join("+", badges.Select(b => b.Replace(" i/s", "FPS")));
            string Expected(JsonElement e) => Badges(e.GetProperty("badges").EnumerateArray().Select(b => b.GetString()));

            foreach (var e in root.GetProperty("adulte_oui").EnumerateArray())
                Check("adulte « " + e.GetString() + " »", "oui", TextTools.IsAdult(e.GetString()) ? "oui" : "non");
            foreach (var e in root.GetProperty("adulte_non").EnumerateArray())
                Check("adulte « " + e.GetString() + " »", "non", TextTools.IsAdult(e.GetString()) ? "oui" : "non");
            foreach (var e in root.GetProperty("chaines").EnumerateArray())
            {
                var raw = e.GetProperty("brut").GetString();
                var (name, badges) = TextTools.CleanChannel(raw);
                Check("chaîne « " + raw + " »", e.GetProperty("nom").GetString() + " " + Expected(e), name + " " + Badges(badges));
            }
            foreach (var e in root.GetProperty("titres").EnumerateArray())
            {
                var raw = e.GetProperty("brut").GetString();
                var (name, year, badges) = TextTools.CleanTitle(raw);
                var expectedYear = e.GetProperty("annee").ValueKind == JsonValueKind.Null ? "" : e.GetProperty("annee").GetInt32().ToString();
                Check("titre « " + raw + " »", e.GetProperty("nom").GetString() + " " + expectedYear + " " + Expected(e), name + " " + year + " " + Badges(badges));
            }
            foreach (var e in root.GetProperty("categories").EnumerateArray())
            {
                var raw = e.GetProperty("brut").GetString();
                Check("catégorie « " + raw + " »", e.GetProperty("nom").GetString(), TextTools.CleanCategory(raw));
            }
            Assert.True(seen > 150, "jeu d'essais commun lu en entier (" + seen + ")");
            Assert.True(wrong.Count == 0, wrong.Count + " écart(s) :\n  " + string.Join("\n  ", wrong) + "\n ");
        }

        /// <summary>Pays du préfixe d'un nom (code ISO), à défaut la langue ou la région, sinon rien.</summary>
        public static void TestCountryOfPrefix()
        {
            void Country(string raw, string expected, bool title = false) => Assert.Equal(expected, TextTools.Country(raw, title), raw + (title ? " (titre)" : ""));
            Country("FR| TF1 FHD", "FR");
            Country("|FR| CANAL+ SPORT 4K", "FR");
            Country("[FR] M6 ᴴᴰ", "FR");
            Country("fr | Cinéma", "FR");
            Country("FRANCE - TF1", "FR");
            Country("QC| TVA", "CA");
            Country("UK: BBC One", "GB");
            Country("USA | ESPN", "US");
            Country("SUI| RTS 1", "CH");
            Country("GER: ZDF", "DE");
            // Brésil : toutes les écritures, même après une décoration ou une rubrique
            foreach (var raw in new[] { "BR: GLOBO SP FHD", "BRA - RECORD TV", "BRASIL | SBT HD", "BRAZIL: BAND", "PT-BR | SPORTV", "[PT-BR] SPORTV 2",
                                        "PTBR| GLOBO", "⭐ BR: GLOBO RJ ᶠᴴᴰ", "|BR| FILMES | FICÇÃO CIENTÍFICA", "CANAIS | BR | GLOBO" })
                Country(raw, "BR");
            // Le premier préfixe qui dit quelque chose l'emporte
            Country("VIP | FR | CANAL+ FHD", "FR");
            Country("SE| SVT1 HD", "SE");
            Country("GR: ERT1", "GR");
            // Langue ou région, sans pays précis
            Country("EN| Movies", "en");
            Country("ARAB| MBC 1", "ar");
            Country("AF| Canal+ Afrique", "AFR");
            foreach (var raw in new[] { null, "", "TF1", "VOD - ACTION", "CANAIS | ESPORTES", "RMC: Story", "AC - Milan TV", "De: Wereld", "[HD] M6", "[SD] M6", "CANAL BRASIL" })
                Country(raw, null);
            // Titres : le début d'un titre n'est pas un pays
            Country("IT - Il Postino (1994)", "IT", true);
            Country("IT: Chapter Two (2019)", null, true);
            Country("PS: I Love You (2007)", null, true);
            Country("FR - Dune (2021) [MULTI]", "FR", true);
        }
    }
}
