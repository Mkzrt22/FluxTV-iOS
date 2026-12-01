using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FluxTV.Core;
using Windows.ApplicationModel;
using Windows.Foundation.Collections;
using Windows.Security.Credentials;
using Windows.Security.Cryptography;
using Windows.Security.Cryptography.DataProtection;
using Windows.Storage;
using Windows.Storage.Streams;
using Windows.UI.Xaml;

namespace FluxTV.Services
{
    /// <summary>Réglages de l'app (paramètres locaux de la console).</summary>
    public sealed class SettingsStore
    {
        readonly IPropertySet values = ApplicationData.Current.LocalSettings.Values;

        T Get<T>(string key, T fallback)
        {
            try { return values.TryGetValue(key, out var v) && v is T t ? t : fallback; }
            catch (Exception) { return fallback; }
        }

        void Put(string key, object value)
        {
            try { values[key] = value; }
            catch (Exception) { }
        }

        public bool HideAdult { get => Get("hideAdult", true); set => Put("hideAdult", value); }
        public bool AutoplayNext { get => Get("autoplayNext", true); set => Put("autoplayNext", value); }
        /// <summary>Fréquence de l'écran calée sur celle de la vidéo (24, 25/50, 30/60 images par seconde).</summary>
        public bool MatchFrameRate { get => Get("matchFrameRate", true); set => Put("matchFrameRate", value); }
        /// <summary>Format du direct : "auto", "m3u8" (HLS) ou "ts".</summary>
        public string LiveFormat { get => Get("liveFormat", "auto"); set => Put("liveFormat", value); }
        /// <summary>Animation de lancement déjà vue en entier : ensuite, seulement sa version courte.</summary>
        public bool IntroSeen { get => Get("introSeen", false); set => Put("introSeen", value); }

        /// <summary>Fréquence de l'écran aussi calée sur les chaînes en direct (la télé se resynchronise au zapping).</summary>
        public bool MatchFrameRateLive { get => Get("matchFrameRateLive", false); set => Put("matchFrameRateLive", value); }
        /// <summary>Au lancement, la dernière chaîne regardée démarre directement (sinon : l'accueil).</summary>
        public bool StartOnLastChannel { get => Get("startOnLastChannel", false); set => Put("startOnLastChannel", value); }
        /// <summary>Langue audio préférée (code de langue comme « fr », « en ») ; vide = piste par défaut du flux.</summary>
        public string PreferredAudioLanguage { get => Get("prefAudioLang", ""); set => Put("prefAudioLang", value ?? ""); }
        /// <summary>Sous-titres préférés : vide = aucun choix (défaut du flux), « off » = désactivés, sinon code de langue.</summary>
        public string PreferredSubtitleLanguage { get => Get("prefSubLang", ""); set => Put("prefSubLang", value ?? ""); }
        /// <summary>Format d'image du lecteur : "uniform" (adapter), "uniformToFill" (remplir) ou "fill" (étirer).</summary>
        public string VideoStretch { get => Get("videoStretch", "uniform"); set => Put("videoStretch", value ?? "uniform"); }
        /// <summary>Retard voulu sur le direct HLS, en secondes : 0 = celui du flux ; plus grand = moins de coupures.</summary>
        public int LiveBufferSeconds { get => Get("liveBuffer", 0); set => Put("liveBuffer", value); }
        /// <summary>Tri des films et séries : "provider" (ordre du fournisseur), "recent", "title" ou "rating".</summary>
        public string CatalogSort { get => Get("catalogSort", "provider"); set => Put("catalogSort", value ?? "provider"); }
        /// <summary>Dernières recherches (les plus récentes d'abord), séparées par un saut de ligne.</summary>
        public string RecentSearches { get => Get("recentSearches", ""); set => Put("recentSearches", value ?? ""); }
    }

    /// <summary>Favoris, historique, reprises : en mémoire, enregistrés peu après chaque changement.</summary>
    public sealed class LibraryStore
    {
        readonly LibraryFile file;
        readonly object gate = new object();
        DispatcherTimer saveTimer;
        /// <summary>Numéro de la dernière copie préparée, et de celle qui est sur le disque.</summary>
        long version, writtenVersion;

        public LibraryData Data { get; }

        /// <summary>Favoris ou historique modifiés (les écrans se mettent à jour).</summary>
        public event Action Changed;

        public LibraryStore()
        {
            file = new LibraryFile(Path.Combine(ApplicationData.Current.LocalFolder.Path, "library.json"));
            Data = file.Load();
        }

        public bool IsFavorite(string id) => Data.IsFavorite(id);
        public bool IsWatched(string id) => Data.IsWatched(id);
        public PlaybackPosition Resume(string id) => Data.Resume(id);

        public bool ToggleFavorite(ContentRef r)
        {
            var added = Data.ToggleFavorite(r);
            Commit(true);
            return added;
        }

        /// <summary>
        /// Ajoute à l'historique. <paramref name="notify"/> à false : les écrans ne sont pas refaits tout de
        /// suite (lecture en cours : ils le sont à la fermeture du lecteur).
        /// </summary>
        public void AddHistory(ContentRef r, bool notify = true)
        {
            Data.AddHistory(r);
            Commit(notify);
        }

        /// <summary>Épisode suivant d'une série terminée, proposé dans « Continuer à regarder » (silencieux).</summary>
        public void SetUpNext(ContentRef nextEpisode)
        {
            if (nextEpisode == null) return;
            Data.SetUpNext(nextEpisode);
            Commit(false);
        }

        public void RemoveHistory(string id)
        {
            Data.RemoveHistory(id);
            Commit(true);
        }

        public void SetWatched(string id, bool watched)
        {
            if (watched) Data.MarkWatched(id);
            else Data.MarkUnwatched(id);
            Commit(true);
        }

        /// <summary>Position de lecture (silencieux : les écrans sont rafraîchis à la fermeture du lecteur).</summary>
        public bool SavePosition(ContentRef r, double position, double duration)
        {
            var finished = Data.SavePosition(r, position, duration, DateTimeOffset.UtcNow);
            Commit(false);
            return finished;
        }

        /// <summary>Réglages : historique et reprises oubliés.</summary>
        public void ClearHistory()
        {
            Data.ClearHistory();
            Commit(true);
        }

        /// <summary>Réglages : contenus vus et favoris oubliés.</summary>
        public void ClearWatchedAndFavorites()
        {
            Data.ClearWatched();
            Data.ClearFavorites();
            Commit(true);
        }

        public void NotifyChanged() => Changed?.Invoke();

        /// <summary>Interface refaite (changement de langue) : les anciens écrans ne sont plus prévenus.</summary>
        public void ClearSubscribers() => Changed = null;

        void Commit(bool notify)
        {
            if (notify) Changed?.Invoke();
            if (saveTimer == null)
            {
                saveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
                saveTimer.Tick += (s, e) => Flush();
            }
            saveTimer.Stop();
            saveTimer.Start();
        }

        /// <summary>Enregistre en arrière-plan.</summary>
        public void Flush()
        {
            saveTimer?.Stop();
            var json = Data.ToJson();
            var v = Interlocked.Increment(ref version);
            _ = Task.Run(() => Write(json, v));
        }

        /// <summary>Enregistre tout de suite (mise en veille de l'app).</summary>
        public void FlushNow()
        {
            saveTimer?.Stop();
            Write(Data.ToJson(), Interlocked.Increment(ref version));
        }

        void Write(string json, long v)
        {
            lock (gate)
            {
                // Copie plus récente déjà écrite (enregistrement immédiat à la mise en veille pendant qu'une
                // copie plus ancienne attendait son tour) : celle-ci ne doit pas la remplacer
                if (v <= writtenVersion) return;
                try
                {
                    file.SaveText(json);
                    writtenVersion = v;
                }
                catch (Exception e) { Journal.Write("Bibliothèque non enregistrée : " + e.Message); }
            }
        }
    }

    /// <summary>
    /// Source choisie (compte Xtream, playlist) : gardée dans le coffre-fort de Windows (chiffré, propre à
    /// l'app), sinon dans un fichier privé de l'app, chiffré lui aussi (protection des données de Windows,
    /// liée à l'utilisateur). Jamais de mot de passe dans le journal.
    /// </summary>
    public static class SourceStore
    {
        const string Resource = "FluxTV";
        const string UserName = "source";

        /// <summary>Repli chiffré (coffre-fort indisponible, ou source trop longue pour lui : longue adresse M3U…).</summary>
        static string FallbackPath => Path.Combine(ApplicationData.Current.LocalFolder.Path, "source.dat");
        /// <summary>Ancien repli, en clair (version 1.4 et avant) : relu une fois, puis réenregistré chiffré.</summary>
        static string PlainPath => Path.Combine(ApplicationData.Current.LocalFolder.Path, "source.json");

        public static Source Load()
        {
            try
            {
                var vault = new PasswordVault();
                var c = vault.Retrieve(Resource, UserName);
                c.RetrievePassword();
                var s = Source.FromJson(c.Password);
                if (s != null) return s;
            }
            catch (Exception) { }
            foreach (var path in new[] { FallbackPath, FallbackPath + ".tmp" })
            {
                try
                {
                    if (!File.Exists(path)) continue;
                    var s = Source.FromJson(Unprotect(File.ReadAllBytes(path)));
                    if (s != null) return s;
                }
                catch (Exception) { }
            }
            try
            {
                if (!File.Exists(PlainPath)) return null;
                var s = Source.FromJson(File.ReadAllText(PlainPath, Encoding.UTF8));
                // Migration : chiffrée à son tour, puis le fichier en clair est effacé
                if (s != null) Save(s);
                return s;
            }
            catch (Exception) { return null; }
        }

        /// <summary>
        /// Enregistre la nouvelle source, puis seulement efface les autres copies : si l'écriture échoue,
        /// l'ancienne source reste enregistrée.
        /// </summary>
        public static void Save(Source s)
        {
            var json = s.ToJson();
            try
            {
                // Remplace l'identifiant de même ressource et même nom
                new PasswordVault().Add(new PasswordCredential(Resource, UserName, json));
                DeleteFiles();
                return;
            }
            catch (Exception e)
            {
                Journal.Write("Coffre-fort indisponible (" + e.HResult.ToString("X8") + ") : source gardée dans un fichier privé chiffré.");
            }
            try
            {
                var tmp = FallbackPath + ".tmp";
                File.WriteAllBytes(tmp, Protect(json));
                if (File.Exists(FallbackPath)) File.Delete(FallbackPath);
                File.Move(tmp, FallbackPath);
            }
            catch (Exception e)
            {
                Journal.Write("Source non enregistrée (" + e.HResult.ToString("X8") + ").");
                return;
            }
            // Le coffre-fort est lu en premier : l'ancienne source ne doit pas y rester
            DeleteVault();
            DeleteFile(PlainPath);
        }

        public static void Delete()
        {
            DeleteVault();
            DeleteFiles();
        }

        static void DeleteVault()
        {
            try
            {
                var vault = new PasswordVault();
                foreach (var c in vault.FindAllByResource(Resource)) vault.Remove(c);
            }
            catch (Exception) { }
        }

        static void DeleteFiles()
        {
            DeleteFile(FallbackPath);
            DeleteFile(FallbackPath + ".tmp");
            DeleteFile(PlainPath);
        }

        static void DeleteFile(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception) { }
        }

        /// <summary>Chiffré pour l'utilisateur de cette console (illisible ailleurs).</summary>
        static byte[] Protect(string text)
        {
            var provider = new DataProtectionProvider("LOCAL=user");
            var data = CryptographicBuffer.ConvertStringToBinary(text, BinaryStringEncoding.Utf8);
            // Hors du fil de l'interface : l'appel attend la fin du chiffrement sans risque de blocage
            IBuffer done = Task.Run(async () => await provider.ProtectAsync(data)).GetAwaiter().GetResult();
            CryptographicBuffer.CopyToByteArray(done, out byte[] bytes);
            return bytes;
        }

        static string Unprotect(byte[] bytes)
        {
            var provider = new DataProtectionProvider();
            var data = CryptographicBuffer.CreateFromByteArray(bytes);
            IBuffer done = Task.Run(async () => await provider.UnprotectAsync(data)).GetAwaiter().GetResult();
            return CryptographicBuffer.ConvertBinaryToString(BinaryStringEncoding.Utf8, done);
        }

        /// <summary>
        /// Compte intégré à une copie personnelle de l'app : fichier « compte.flux » du paquet (JSON en
        /// base64 : serveur, utilisateur, motdepasse). Absent de l'app ordinaire.
        /// </summary>
        public static Source LoadEmbedded()
        {
            try
            {
                var path = Path.Combine(Package.Current.InstalledLocation.Path, "compte.flux");
                if (!File.Exists(path)) return null;
                var json = Encoding.UTF8.GetString(Convert.FromBase64String(File.ReadAllText(path).Trim()));
                var o = Json.ParseObject(json);
                if (o == null) return null;
                var a = new XtreamAccount(o.Str("serveur"), o.Str("utilisateur"), o.Str("motdepasse"));
                return a.IsComplete ? Source.Xtream(a) : null;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }

    /// <summary>Journal d'erreurs de l'app (dossier privé de l'app), sans adresse ni identifiant.</summary>
    public static class Journal
    {
        static readonly object gate = new object();

        public static string FilePath => Path.Combine(ApplicationData.Current.LocalFolder.Path, "journal.txt");

        public static void Write(string line)
        {
            try
            {
                lock (gate)
                {
                    var p = FilePath;
                    if (File.Exists(p) && new FileInfo(p).Length > 200_000) File.Delete(p);
                    File.AppendAllText(p, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + line + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch (Exception) { }
        }
    }
}
