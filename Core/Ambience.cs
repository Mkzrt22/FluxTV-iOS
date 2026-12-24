using System;
using System.Collections.Generic;
using System.Linq;

namespace FluxTV.Core
{
    /// <summary>
    /// Quand montrer l'écran d'ambiance (affiches et heure) : après 5 minutes sans rien toucher, l'accueil seul à l'écran. Le
    /// temps est compté par les passages d'une minuterie : ni la veille de l'appareil ni un changement d'heure ne le faussent.
    /// </summary>
    public sealed class Ambience
    {
        public static readonly TimeSpan After = TimeSpan.FromMinutes(5);

        /// <summary>Temps passé sans rien toucher ; null : il repart au prochain passage.</summary>
        TimeSpan? quiet;

        /// <summary>Touche, souris ou doigt.</summary>
        public void Touch() => quiet = null;

        /// <summary>
        /// Passage de la minuterie, <paramref name="elapsed"/> après le précédent. Vrai : c'est l'heure. Tant que l'accueil n'est
        /// pas seul à l'écran (lecture, autre page, panneau), le compte ne commence pas : la fin d'un film ne mène pas droit à
        /// l'écran d'ambiance.
        /// </summary>
        public bool Tick(bool alone, TimeSpan elapsed)
        {
            quiet = !alone ? (TimeSpan?)null : quiet == null ? TimeSpan.Zero : quiet + elapsed;
            return quiet >= After;
        }

        /// <summary>Affiches à montrer, dans un ordre au hasard : une seule fois chacune, et rien pour un contenu sans affiche.</summary>
        public static List<(string Image, string Title)> Slides(IEnumerable<(string Image, string Title)> contents, Random random) =>
            contents.Where(c => !string.IsNullOrWhiteSpace(c.Image)).GroupBy(c => c.Image).Select(g => g.First()).OrderBy(c => random.Next()).ToList();

        /// <summary>Taille d'une image entière dans une place donnée : affiche verticale, ou image large de certains fournisseurs.</summary>
        public static (double Width, double Height) Fit(int width, int height, double maxWidth, double maxHeight)
        {
            if (width <= 0 || height <= 0) return (maxWidth, maxHeight);
            var scale = Math.Min(maxWidth / width, maxHeight / height);
            return (Math.Round(width * scale), Math.Round(height * scale));
        }
    }
}
