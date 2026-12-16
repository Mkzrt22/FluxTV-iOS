using System.Globalization;

namespace FluxTV.Core
{
    /// <summary>
    /// Langue des textes affichés : français, anglais ou portugais du Brésil. Réglée au démarrage par l'app
    /// (choix du premier lancement, modifiable dans les réglages) et par les tests.
    /// Le code garde le français et l'anglais côte à côte ; le portugais est rangé à part, dans la table
    /// <see cref="Portugues"/>, sous le texte français (un test vérifie qu'il n'en manque aucun).
    /// </summary>
    public static class Tr
    {
        /// <summary>Codes des langues de l'app (ceux enregistrés dans les réglages).</summary>
        public const string Fr = "fr", En = "en", Pt = "pt";

        static readonly CultureInfo French = new CultureInfo("fr-FR"), EnglishCulture = new CultureInfo("en-US"),
            PortugueseCulture = new CultureInfo("pt-BR");

        static string language = Fr;

        /// <summary>Langue de l'app : « fr », « en » ou « pt » (le français pour tout autre code).</summary>
        public static string Language
        {
            get => language;
            set => language = value == En || value == Pt ? value : Fr;
        }

        /// <summary>App en anglais (l'affecter choisit l'anglais ou le français).</summary>
        public static bool English
        {
            get => language == En;
            set => language = value ? En : Fr;
        }

        /// <summary>App en portugais du Brésil.</summary>
        public static bool Portuguese => language == Pt;

        /// <summary>Horloge sur 24 heures (en anglais, l'appareil peut préférer « 8:05 PM »).</summary>
        public static bool Clock24 { get; set; } = true;

        /// <summary>
        /// Texte dans la langue de l'app : le français et l'anglais côte à côte dans le code, le portugais lu dans
        /// <see cref="Portugues"/> (l'anglais s'il y manquait).
        /// </summary>
        public static string T(string fr, string en) =>
            language == Fr ? fr : language == En ? en : Portugues.Of(fr, en);

        /// <summary>Texte construit (nom, nombre, date…) : les trois versions côte à côte dans le code.</summary>
        public static string T(string fr, string en, string pt) => language == Fr ? fr : language == En ? en : pt;

        /// <summary>Culture des dates et des nombres (noms des jours et des mois, virgule ou point).</summary>
        public static CultureInfo Culture => language == En ? EnglishCulture : language == Pt ? PortugueseCulture : French;
    }
}
