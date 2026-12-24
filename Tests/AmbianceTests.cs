using System;
using System.Linq;
using FluxTV.Core;

namespace FluxTV.Tests
{
    /// <summary>1.7 : écran d'ambiance (quand il vient, et ce qu'il montre).</summary>
    public static partial class CoreTests
    {
        public static void TestAmbienceDelay()
        {
            var step = TimeSpan.FromSeconds(10);
            var ambience = new Ambience();
            // Passages de la minuterie jusqu'à l'écran d'ambiance (0 : toujours pas là)
            int Wait(int most)
            {
                for (int i = 1; i <= most; i++)
                    if (ambience.Tick(true, step)) return i;
                return 0;
            }
            Assert.Equal(31, Wait(100), "cinq minutes entières après le premier passage");
            ambience.Touch();
            Assert.Equal(0, Wait(30), "une touche fait repartir le compte");
            ambience.Touch();
            Assert.Equal(31, Wait(100));
            // Deux heures de film : rien pendant la lecture, ni dès le retour sur l'accueil
            for (int i = 0; i < 720; i++) Assert.False(ambience.Tick(false, step), "jamais ailleurs que sur l'accueil");
            Assert.Equal(31, Wait(100), "cinq minutes sur l'accueil après un film");
        }

        public static void TestAmbienceSlides()
        {
            var contents = new[] { ("a.jpg", "Film A"), ("", "Sans affiche"), (null, "Sans affiche"), ("b.jpg", "Film B"), ("a.jpg", "Film A (4K)"), ("c.jpg", "Série C") };
            var slides = Ambience.Slides(contents, new Random(7));
            Assert.Seq(new[] { "Film A", "Film B", "Série C" }, slides.Select(s => s.Title).OrderBy(t => t, StringComparer.Ordinal));
            var many = Enumerable.Range(0, 40).Select(i => (i + ".jpg", "Film " + i)).ToList();
            var mixed = Ambience.Slides(many, new Random(7));
            Assert.Equal(40, mixed.Select(s => s.Image).Distinct().Count());
            Assert.False(mixed.Select(s => s.Image).SequenceEqual(many.Select(m => m.Item1)), "ordre au hasard");
            Assert.Equal(0, Ambience.Slides(Array.Empty<(string, string)>(), new Random()).Count);
        }

        public static void TestAmbienceFit()
        {
            Assert.Equal((280.0, 420.0), Ambience.Fit(1000, 1500, 380, 420), "affiche verticale : toute la hauteur");
            Assert.Equal((380.0, 214.0), Ambience.Fit(1920, 1080, 380, 420), "image large : toute la largeur, entière");
            Assert.Equal((280.0, 420.0), Ambience.Fit(200, 300, 380, 420), "petite image agrandie");
            Assert.Equal((380.0, 420.0), Ambience.Fit(0, 0, 380, 420), "taille inconnue");
        }
    }
}
