using System;
using System.Collections.Generic;
using System.Linq;

namespace FluxTV.Core
{
    /// <summary>
    /// Aide et contact : pages du site (en français ou en anglais, il n'y en a pas en portugais), adresse e-mail, et infos
    /// techniques à donner à l'assistance, sans rien du compte.
    /// </summary>
    public static class Assistance
    {
        public const string Email = "fluxtv.support@gmail.com";

        public static string Help => Tr.T("https://getfluxtv.com/assistance/", "https://getfluxtv.com/en/help/", "https://getfluxtv.com/en/help/");
        public static string Privacy => Tr.T("https://getfluxtv.com/confidentialite/", "https://getfluxtv.com/en/privacy/", "https://getfluxtv.com/en/privacy/");

        /// <summary>Adresse à lire ou à taper : « getfluxtv.com/assistance ».</summary>
        public static string Readable(string url) => url.Replace("https://", "").TrimEnd('/');

        /// <summary>
        /// Lignes « titre, valeur ». De la source, seulement son genre : jamais son adresse, un identifiant ou un nom de
        /// chaîne. Une valeur inconnue n'est pas affichée.
        /// </summary>
        /// <param name="liveExtension">Format demandé au serveur quand le réglage est « auto ».</param>
        public static List<(string Title, string Value)> Details(string device, string system, string screen, Source source, int channels,
                                                                 string liveFormat, string liveExtension, int bufferSeconds)
        {
            var lines = new List<(string Title, string Value)>
            {
                ("FluxTV", AppInfo.Version),
                (Tr.T("Appareil", "Device"), device),
                (Tr.T("Système", "System"), system),
                (Tr.T("Écran", "Screen"), screen),
                (Tr.T("Langue", "Language"), Languages.Name(Tr.Language)),
                (Tr.T("Source", "Source"), Kind(source)),
                (Tr.T("Chaînes", "Channels"), channels > 0 ? channels.ToString("N0", Tr.Culture) : null),
                (Tr.T("Format du direct", "Live format"), liveFormat == "auto" ? "auto (" + liveExtension + ")" : liveFormat),
                (Tr.T("Mémoire tampon", "Buffer"), bufferSeconds > 0 ? bufferSeconds + " s" : "auto"),
            };
            return lines.Where(l => !string.IsNullOrWhiteSpace(l.Value)).ToList();
        }

        static string Kind(Source source)
        {
            switch (source?.Kind)
            {
                case SourceKind.Xtream: return Tr.T("Compte Xtream", "Xtream account");
                case SourceKind.Playlist: return Tr.T("Playlist M3U", "M3U playlist") + (string.IsNullOrEmpty(source.EpgUrl) ? "" : " + XMLTV");
                case SourceKind.Demo: return Tr.T("Démonstration", "Demo");
                default: return null;
            }
        }

        /// <summary>Les mêmes lignes en un texte, à coller dans un message.</summary>
        public static string Report(IEnumerable<(string Title, string Value)> details) =>
            string.Join("\n", details.Select(l => l.Title + Tr.T("\u00A0: ", ": ") + l.Value));

        /// <summary>Message à l'assistance, avec les infos techniques en bas.</summary>
        public static string Mail(string report) =>
            "mailto:" + Email + "?subject=" + Uri.EscapeDataString("FluxTV " + AppInfo.Version) + "&body=" + Uri.EscapeDataString("\n\n\n" + report);
    }
}
