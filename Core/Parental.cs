using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace FluxTV.Core
{
    /// <summary>
    /// Code parental à 4 chiffres. Jamais enregistré en clair : on garde son empreinte (<see cref="Hash"/>) et le sel
    /// tiré au hasard à sa création (<see cref="NewSalt"/>), puis <see cref="Verify"/> compare un code tapé.
    /// </summary>
    public static class ParentalPin
    {
        public const int Length = 4;

        /// <summary>Tours de PBKDF2 : quelques dizaines de millisecondes sur la Xbox pour chaque code vérifié.</summary>
        public const int Iterations = 10000;

        /// <summary>Exactement 4 chiffres de 0 à 9 (ni espace, ni chiffres d'autres alphabets).</summary>
        public static bool IsValid(string pin) => pin != null && pin.Length == Length && pin.All(Ids.IsAsciiDigit);

        /// <summary>Sel neuf (16 octets aléatoires, en base64), à tirer à chaque création ou changement du code.</summary>
        public static string NewSalt()
        {
            var bytes = new byte[16];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
            return Convert.ToBase64String(bytes);
        }

        /// <summary>
        /// Empreinte du code : PBKDF2-HMAC-SHA256 (<see cref="Iterations"/> tours, 32 octets), en base64. Le sel est
        /// pris tel quel (ses caractères en UTF-8). Toujours la même pour le même code et le même sel.
        /// </summary>
        public static string Hash(string pin, string salt) =>
            Convert.ToBase64String(Pbkdf2(Encoding.UTF8.GetBytes(pin ?? ""), Encoding.UTF8.GetBytes(salt ?? ""), Iterations));

        /// <summary>
        /// Le code tapé est le bon. Comparaison en temps constant : la durée ne dit pas combien de caractères de
        /// l'empreinte correspondent. Faux pour un code mal formé (<see cref="IsValid"/>) ou sans sel ni empreinte.
        /// </summary>
        public static bool Verify(string pin, string salt, string hash)
        {
            if (!IsValid(pin) || string.IsNullOrEmpty(salt) || string.IsNullOrEmpty(hash)) return false;
            var computed = Hash(pin, salt);
            if (computed.Length != hash.Length) return false;
            int diff = 0;
            for (int i = 0; i < computed.Length; i++) diff |= computed[i] ^ hash[i];
            return diff == 0;
        }

        /// <summary>
        /// PBKDF2-HMAC-SHA256 sur un seul bloc de 32 octets (RFC 8018) : Rfc2898DeriveBytes n'a que SHA-1 en
        /// .NET Standard 2.0.
        /// </summary>
        internal static byte[] Pbkdf2(byte[] password, byte[] salt, int iterations)
        {
            using (var hmac = new HMACSHA256(password))
            {
                var first = new byte[salt.Length + 4];
                Buffer.BlockCopy(salt, 0, first, 0, salt.Length);
                first[first.Length - 1] = 1;
                var u = hmac.ComputeHash(first);
                var result = (byte[])u.Clone();
                for (int i = 1; i < iterations; i++)
                {
                    u = hmac.ComputeHash(u);
                    for (int j = 0; j < result.Length; j++) result[j] ^= u[j];
                }
                return result;
            }
        }
    }

    /// <summary>
    /// Catégories masquées (contrôle parental) : un texte simple, un identifiant par ligne (séparés par « \n »).
    /// Les identifiants à stocker viennent de <see cref="Key"/> : le genre y précède l'identifiant de la catégorie,
    /// car une playlist donne le même (son nom) à la catégorie « Sports » des chaînes et à celle des films, et
    /// « Autres » a un identifiant vide.
    /// </summary>
    public static class HiddenCategories
    {
        /// <summary>Identifiants lus (lignes vides ignorées, « \r » des fins de ligne Windows retiré). Jamais null.</summary>
        public static HashSet<string> Parse(string stored)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(stored)) return set;
            foreach (var line in stored.Split('\n'))
            {
                var id = line.EndsWith("\r", StringComparison.Ordinal) ? line.Substring(0, line.Length - 1) : line;
                if (id.Length > 0) set.Add(id);
            }
            return set;
        }

        /// <summary>
        /// Texte à enregistrer : identifiants sans doublon, dans l'ordre alphabétique (texte stable), séparés par « \n ».
        /// Les identifiants vides ou sur plusieurs lignes, impossibles à relire, sont ignorés. Rien : texte vide.
        /// </summary>
        public static string Format(IEnumerable<string> ids) =>
            ids == null
                ? ""
                : string.Join("\n", ids.Where(i => !string.IsNullOrEmpty(i) && i.IndexOf('\n') < 0 && i.IndexOf('\r') < 0)
                                       .Distinct(StringComparer.Ordinal).OrderBy(i => i, StringComparer.Ordinal));

        /// <summary>
        /// Catégories masquées reprises à une nouvelle adresse du fournisseur : son nouveau serveur peut les avoir numérotées
        /// autrement. Celle dont l'identifiant n'existe plus, ou désigne une autre catégorie, est remplacée par celles qui
        /// portent le même nom ; introuvable, elle est gardée telle quelle. Seules celles du genre donné sont comparées.
        /// </summary>
        /// <param name="hidden">Identifiants masqués (<see cref="Key"/>) et noms de leurs catégories.</param>
        /// <param name="categories">Toutes les catégories de ce genre à la nouvelle adresse.</param>
        public static Dictionary<string, string> Follow(IEnumerable<KeyValuePair<string, string>> hidden, ContentKind kind, List<Category> categories)
        {
            var prefix = Key(kind, "");
            var output = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var h in hidden)
            {
                var known = string.IsNullOrEmpty(h.Value) || !h.Key.StartsWith(prefix, StringComparison.Ordinal)
                            || categories.Any(c => Key(kind, c.Id) == h.Key && c.Name == h.Value);
                var named = known ? new List<Category>() : categories.Where(c => c.Name == h.Value).ToList();
                if (named.Count == 0) output[h.Key] = h.Value;
                foreach (var c in named) output[Key(kind, c.Id)] = h.Value;
            }
            return output;
        }

        /// <summary>Identifiant à masquer : « live:10 », « vod:Sports », « series:… » (« live: » pour « Autres »).</summary>
        public static string Key(ContentKind kind, string categoryId)
        {
            string prefix;
            switch (kind)
            {
                case ContentKind.Live: prefix = "live"; break;
                case ContentKind.Movie: prefix = "vod"; break;
                case ContentKind.Series:
                case ContentKind.Episode: prefix = "series"; break;
                default: prefix = "other"; break;
            }
            return prefix + ":" + (categoryId ?? "");
        }
    }
}
