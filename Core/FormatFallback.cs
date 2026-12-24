using System;
using System.Collections.Generic;

namespace FluxTV.Core
{
    /// <summary>
    /// Chaîne (ou replay) dont le lecteur de la console refuse l'image ou le son : l'autre format du direct est essayé tout
    /// de suite, puis FFmpeg, une seule fois. Une chaîne qui s'ouvre n'y passe jamais, une simple panne de réseau non plus.
    /// </summary>
    public sealed class FormatFallback
    {
        readonly List<string> tried = new List<string>();
        string refused;

        /// <summary>FFmpeg a déjà été proposé pour cet élément.</summary>
        public bool Done { get; private set; }

        /// <summary>
        /// Échec du lecteur de la console sur <paramref name="url"/>, avant qu'il ait vraiment lu l'élément.
        /// </summary>
        /// <param name="alternate">La même chaîne dans l'autre format ; null s'il n'y en a pas.</param>
        /// <param name="formatRefused">Format refusé (sinon : panne, délai dépassé, réponse du serveur).</param>
        /// <returns>Ce qu'il faut essayer tout de suite, et avec quel lecteur ; null : suite habituelle des essais.</returns>
        public (string Url, bool FFmpeg)? After(string url, string alternate, bool formatRefused)
        {
            if (Done || url == null) return null;
            tried.Add(url);
            // Les deux formats refusés : FFmpeg lira le flux continu (une seule connexion, ouverture plus courte)
            if (formatRefused && (refused == null || url.EndsWith(".ts", StringComparison.OrdinalIgnoreCase))) refused = url;
            if (refused == null) return null;
            if (alternate != null && !tried.Contains(alternate)) return (alternate, false);
            Done = true;
            return (refused, true);
        }

        /// <summary>Chaîne ouverte par la console, mais noire ou muette (image ou son qu'elle ne décode pas) : FFmpeg, s'il n'a pas déjà été essayé.</summary>
        public bool TakeOver()
        {
            if (Done) return false;
            Done = true;
            return true;
        }
    }
}
