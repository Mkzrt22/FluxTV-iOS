using System;
using System.Collections.Generic;
using System.Linq;
using FluxTV.Core;

namespace FluxTV.Tests
{
    /// <summary>1.7 : « Mes pays et catégories » (mêmes règles que l'app iPhone).</summary>
    public static partial class CoreTests
    {
        static LiveChannel Ch(int id, string name, string category, bool adult = false) =>
            new LiveChannel("live:" + id, id.ToString(), name, null, category, null, id, isAdult: adult);

        /// <summary>« Film4 » suit sa catégorie anglaise, « Eurosport » la catégorie française ; « Musique » n'a pas de pays.</summary>
        static LiveCatalog CountriesCatalog() => new LiveCatalog
        {
            Categories = { new Category("1", "FR| SPORTS"), new Category("2", "UK| MOVIES"), new Category("3", "DIVERS"), new Category("4", "FR| ADULTES") },
            Channels =
            {
                Ch(1, "FR| TF1 HD", "1"), Ch(2, "UK: BBC One", "1"), Ch(3, "Film4", "2"), Ch(4, "Musique", "3"), Ch(5, "FR| XXX", "4", true),
                Ch(6, "Eurosport", "1"),
            },
        };

        static ShownLive Show(CatalogChoices choices, bool hideAdult = false, params string[] hidden) =>
            new ShownLive(CountriesCatalog(), hideAdult, id => hidden.Contains(id), choices);

        static IEnumerable<string> Names(ShownLive live) => live.Channels.Select(c => c.Name);

        /// <summary>Essai dans une autre langue ; le français revient ensuite.</summary>
        static void In(string language, Action test)
        {
            try
            {
                Tr.Language = language;
                test();
            }
            finally { Tr.Language = Tr.Fr; }
        }

        public static void TestCountryNames()
        {
            Assert.Seq(new[] { "France", "Royaume-Uni", "Anglais", "Afrique", "Sans pays précisé" }, new[] { "FR", "GB", "en", "AFR", "" }.Select(Countries.Name));
            // Tous les pays que les préfixes savent reconnaître ont un nom dans les trois langues
            for (char a = 'A'; a <= 'Z'; a++)
                for (char b = 'A'; b <= 'Z'; b++)
                    if (TextTools.Country(a + "" + b + "| X") is string code)
                        foreach (var language in new[] { Tr.Fr, Tr.En, Tr.Pt })
                            In(language, () => Assert.False(string.IsNullOrWhiteSpace(Countries.Name(code)) || Countries.Name(code) == code, "nom de " + code + " en " + language));
            In(Tr.Pt, () => Assert.Seq(new[] { "Alemanha", "Árabe", "Todos os países" }, new[] { Countries.Name("DE"), Countries.Name("ar"), Countries.Summary(new string[0]) }));
            Assert.Equal("France", Countries.Summary(new[] { "FR" }));
            Assert.Equal("Belgique et 1 autre", Countries.Summary(new[] { "FR", "BE" }));
            Assert.Equal("France et 2 autres", Countries.Summary(new[] { "", "FR", "GB" }), "un vrai pays d'abord");
        }

        public static void TestCountriesFound()
        {
            var found = Countries.Detect(Show(CatalogChoices.Default), new[] { new Category("9", "FR| ACTION"), new Category("8", "IT| CINEMA") }, new Category[0]);
            Assert.Seq(new[] { "FR", "GB", "IT", "" }, found.Select(c => c.Code), "ce qui n'a pas de pays vient à la fin");
            Assert.Seq(new[] { 3, 2, 0, 1 }, found.Select(c => c.Channels), "chaînes");
            Assert.Equal(1, found[0].Categories, "catégories de films et de séries");
            Assert.False(Countries.Detect(Show(CatalogChoices.Default, false, "2", "1"), new Category[0], new Category[0]).Any(c => c.Code == "GB"),
                         "un pays qu'on ne verrait pas n'est pas proposé");
        }

        public static void TestCountryChoice()
        {
            var known = new[] { "FR", "GB", "" };
            string Kept(CatalogChoices c) => string.Join(",", c.Countries.OrderBy(x => x, StringComparer.Ordinal));
            var c = CatalogChoices.Default.Toggle("FR", known);
            Assert.Equal(",FR", Kept(c), "le premier pays choisi garde aussi ce qui n'en précise pas");
            c = c.Toggle("", known);
            Assert.Equal("FR", Kept(c));
            Assert.Equal(0, c.Toggle("GB", known).Toggle("", known).Countries.Count, "tout coché : tous les pays");
            Assert.Equal(0, c.Toggle("FR", known).Countries.Count, "plus rien de coché : tous les pays");
            Assert.Equal(",FR", Kept(CatalogChoices.Default.Toggle("FR", known)), "les choix d'avant ne bougent pas");
        }

        public static void TestShownLive()
        {
            Assert.Equal(6, Show(CatalogChoices.Default).Channels.Count, "aucun choix : tout");
            Assert.Seq(new[] { "1", "2", "3", "4" }, Show(CatalogChoices.Default).Categories.Select(c => c.Id));
            var uk = Show(CatalogChoices.Default.WithCountries(new[] { "GB" }));
            Assert.Seq(new[] { "BBC One", "Film4" }, Names(uk));
            Assert.Seq(new[] { "1", "2" }, uk.Categories.Select(c => c.Id), "une catégorie reste s'il lui reste une chaîne");
            Assert.Seq(new[] { "BBC One" }, uk.Of("1").Select(c => c.Name), "chaînes d'une catégorie");
            Assert.Equal(0, uk.Of("3").Count, "catégorie d'un autre pays");
            // Masqué : adultes, catégorie masquée par le contrôle parental
            Assert.Seq(new[] { "Film4", "Musique" }, Names(Show(CatalogChoices.Default, true, "1")));
            Assert.Seq(new[] { "2", "3" }, Show(CatalogChoices.Default, true, "1").Categories.Select(c => c.Id));
            // Catégorie inconnue : rangée avec « Autres », et masquée avec elle
            var odd = new LiveCatalog { Categories = { new Category("1", "A"), new Category("", "Autres") }, Channels = { Ch(1, "Un", "1"), Ch(2, "Perdue", "99") } };
            Assert.Seq(new[] { "Un", "Perdue" }, Names(new ShownLive(odd, false, id => false, CatalogChoices.Default)));
            Assert.Seq(new[] { "Un" }, Names(new ShownLive(odd, false, id => id == "", CatalogChoices.Default)));
            Assert.Seq(new[] { "Un", "Perdue" }, Names(new ShownLive(odd, false, id => false, CatalogChoices.Default.WithOrder(new List<string> { "", "1" }, ContentKind.Live))),
                       "sans catégorie connue : à la fin");
        }

        public static void TestCategoryOrder()
        {
            var c = CatalogChoices.Default.WithOrder(new List<string> { "3", "1" }, ContentKind.Live);
            Assert.Seq(new[] { "3", "1", "2", "4" }, Show(c).Categories.Select(x => x.Id), "les autres suivent, dans l'ordre du fournisseur");
            Assert.Seq(new[] { "Musique", "TF1", "BBC One", "Eurosport", "Film4", "XXX" }, Names(Show(c)), "le zapping suit");
            Assert.Seq(new[] { "1", "2", "3", "4" }, c.Sorted(CountriesCatalog().Categories, ContentKind.Movie).Select(x => x.Id), "les films ont leur propre ordre");
            // Ordre refait alors que seules deux catégories sont affichées : la place des autres est gardée
            c = c.WithOrder(new List<string> { "2", "3" }, ContentKind.Live);
            Assert.Seq(new[] { "2", "3", "1", "4" }, Show(c).Categories.Select(x => x.Id));
            Assert.True(c.HasOrder(ContentKind.Live) && !c.HasOrder(ContentKind.Series), "un ordre par genre");
            c = c.WithoutOrder(ContentKind.Live);
            Assert.True(c.IsEmpty && !c.HasOrder(ContentKind.Live), "ordre du fournisseur remis");
            Assert.Seq(Names(Show(CatalogChoices.Default)), Names(Show(c)));
        }

        /// <summary>Enregistrés avec la source, repris à sa nouvelle adresse ; rien d'écrit sans choix (fichier de la 1.6 inchangé).</summary>
        public static void TestChoicesPerSource()
        {
            var lib = new LibraryData();
            lib.UseSource("a");
            lib.Choices = lib.Choices.WithCountries(new[] { "FR", "" }).WithOrder(new List<string> { "3", "1" }, ContentKind.Live);
            lib.UseSource("b");
            Assert.True(lib.Choices.IsEmpty, "rien d'une autre source");
            lib.Choices = lib.Choices.WithOrder(new List<string> { "9" }, ContentKind.Movie);
            lib = LibraryData.FromJson(lib.ToJson());
            lib.UseSource("a");
            Assert.Equal("{\"countries\":[\"\",\"FR\"],\"order\":{\"live\":[\"3\",\"1\"]}}", lib.Choices.ToJson(), "de retour avec sa source");
            Assert.False(new LibraryData().ToJson().Contains("choices"), "rien d'écrit sans choix");
            Assert.True(CatalogChoices.From(null).IsEmpty && LibraryData.FromJson("{\"choices\":[1]}").Choices.IsEmpty, "choix absents ou abîmés");

            var merged = CatalogChoices.Default.WithOrder(new List<string> { "1" }, ContentKind.Live).MergedWith(lib.Choices);
            Assert.Equal("{\"countries\":[\"\",\"FR\"],\"order\":{\"live\":[\"1\"]}}", merged.ToJson(), "deux adresses du même abonnement");
        }
    }
}
