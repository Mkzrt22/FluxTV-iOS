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

        void Put(string key, object value) => TryPut(key, value);

        /// <summary>Enregistre ; false si le réglage a été refusé (trop long : 8 Ko par valeur, 64 Ko par valeur composée).</summary>
        bool TryPut(string key, object value)
        {
            try
            {
                values[key] = value;
                return true;
            }
            catch (Exception) { return false; }
        }

        void Remove(string key)
        {
            try { values.Remove(key); }
            catch (Exception) { }
        }

        /// <summary>Texte d'une valeur composée (enregistrée d'un bloc : jamais à moitié écrite).</summary>
        static string Part(ApplicationDataCompositeValue c, string name) =>
            c != null && c.TryGetValue(name, out var v) && v is string s ? s : "";

        ApplicationDataCompositeValue Composite(string key)
        {
            try { return values.TryGetValue(key, out var v) ? v as ApplicationDataCompositeValue : null; }
            catch (Exception) { return null; }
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
        /// <summary>Taille des sous-titres en texte : voir <see cref="SubtitleSizes"/> (« normal » : celle de la console).</summary>
        public string SubtitleSize { get => SubtitleSizes.Of(Get("subtitleSize", SubtitleSizes.Normal)); set => Put("subtitleSize", SubtitleSizes.Of(value)); }
        /// <summary>Fond sombre derrière les sous-titres en texte.</summary>
        public bool SubtitleBackground { get => Get("subtitleBackground", false); set => Put("subtitleBackground", value); }
        /// <summary>Format d'image du lecteur : "uniform" (adapter), "uniformToFill" (remplir) ou "fill" (étirer).</summary>
        public string VideoStretch { get => Get("videoStretch", "uniform"); set => Put("videoStretch", value ?? "uniform"); }
        /// <summary>Écran d'ambiance (affiches et heure) après 5 minutes sans rien toucher sur l'accueil.</summary>
        public bool AmbientScreen { get => Get("ambientScreen", true); set => Put("ambientScreen", value); }
        /// <summary>Retard voulu sur le direct HLS, en secondes : 0 = celui du flux ; plus grand = moins de coupures.</summary>
        public int LiveBufferSeconds { get => Get("liveBuffer", 0); set => Put("liveBuffer", value); }
        /// <summary>Tri des films et séries : "provider" (ordre du fournisseur), "recent", "title" ou "rating".</summary>
        public string CatalogSort { get => Get("catalogSort", "provider"); set => Put("catalogSort", value ?? "provider"); }
        /// <summary>Dernières recherches (les plus récentes d'abord), séparées par un saut de ligne.</summary>
        public string RecentSearches { get => Get("recentSearches", ""); set => Put("recentSearches", value ?? ""); }

        // ───────────── Contrôle parental : réglages locaux de la console, jamais itinérants ─────────────

        /// <summary>
        /// Code parental : son sel et son empreinte (<see cref="ParentalPin"/>), jamais le code lui-même. Écrits
        /// ensemble (un sel neuf ne va jamais avec l'ancienne empreinte). Vides : pas de code.
        /// </summary>
        public (string Salt, string Hash) ParentalPinHash
        {
            get
            {
                var c = Composite("parentalPin");
                return (Part(c, "salt"), Part(c, "hash"));
            }
        }

        public bool SetParentalPinHash(string salt, string hash) =>
            TryPut("parentalPin", new ApplicationDataCompositeValue { ["salt"] = salt ?? "", ["hash"] = hash ?? "" });

        public void ClearParentalPin() => Remove("parentalPin");

        /// <summary>Codes faux d'affilée (à <see cref="ParentalStore.MaxFailures"/> : attente).</summary>
        public int ParentalFailures { get => Get("parentalFails", 0); set => Put("parentalFails", value); }

        /// <summary>Fin de l'attente après trop de codes faux (UTC, en ticks ; 0 : aucune). Gardée si l'app est relancée.</summary>
        public long ParentalLockedUntil { get => Get("parentalLockUntil", 0L); set => Put("parentalLockUntil", value); }

        /// <summary>
        /// Catégories masquées d'une source (<see cref="Source.Fingerprint"/>) : leurs identifiants
        /// (<see cref="HiddenCategories.Format"/>) et les noms à afficher dans les réglages, écrits ensemble.
        /// </summary>
        public (string Ids, string Names) HiddenCategoriesOf(string source)
        {
            var c = Composite("hiddenCategories:" + source);
            return (Part(c, "ids"), Part(c, "names"));
        }

        /// <summary>False si le réglage n'a pas pu être enregistré (liste trop longue). Liste vide : réglage effacé.</summary>
        public bool SetHiddenCategories(string source, string ids, string names)
        {
            var key = "hiddenCategories:" + source;
            if (string.IsNullOrEmpty(ids))
            {
                Remove(key);
                return true;
            }
            return TryPut(key, new ApplicationDataCompositeValue { ["ids"] = ids, ["names"] = names ?? "" });
        }
    }

    /// <summary>Réponse à un code parental tapé.</summary>
    public enum PinCheck { Ok, Wrong, Locked }

    /// <summary>
    /// Code parental (4 chiffres) : seuls un sel tiré au hasard et une empreinte PBKDF2 sont enregistrés
    /// (<see cref="ParentalPin"/>), dans les réglages locaux de la console. <see cref="MaxFailures"/> codes faux
    /// d'affilée : <see cref="LockTime"/> d'attente, qui tient même si l'app est relancée.
    /// </summary>
    public sealed class ParentalStore
    {
        public const int MaxFailures = 5;
        public static readonly TimeSpan LockTime = TimeSpan.FromSeconds(60);

        readonly SettingsStore settings;

        public ParentalStore(SettingsStore settings) => this.settings = settings;

        /// <summary>Un code parental est en place : il est demandé pour les réglages protégés.</summary>
        public bool HasPin
        {
            get
            {
                var (salt, hash) = settings.ParentalPinHash;
                return salt.Length > 0 && hash.Length > 0;
            }
        }

        /// <summary>Essais avant l'attente.</summary>
        public int AttemptsLeft => Math.Max(1, MaxFailures - Math.Max(0, settings.ParentalFailures));

        /// <summary>Attente qui reste après trop de codes faux (zéro : on peut essayer).</summary>
        public TimeSpan LockRemaining()
        {
            var until = settings.ParentalLockedUntil;
            if (until <= 0) return TimeSpan.Zero;
            var now = DateTime.UtcNow;
            if (until > DateTime.MaxValue.Ticks) until = now.Ticks;
            var left = new DateTime(until, DateTimeKind.Utc) - now;
            if (left <= TimeSpan.Zero)
            {
                settings.ParentalLockedUntil = 0;
                return TimeSpan.Zero;
            }
            // Horloge reculée entre-temps : jamais plus que l'attente prévue
            if (left > LockTime)
            {
                settings.ParentalLockedUntil = (now + LockTime).Ticks;
                return LockTime;
            }
            return left;
        }

        /// <summary>
        /// Vérifie un code tapé (PBKDF2, quelques dizaines de millisecondes : hors du fil de l'interface). Un bon code
        /// remet les erreurs à zéro ; le dernier essai faux déclenche l'attente (<see cref="PinCheck.Locked"/>).
        /// </summary>
        public async Task<PinCheck> CheckAsync(string pin)
        {
            if (LockRemaining() > TimeSpan.Zero) return PinCheck.Locked;
            var (salt, hash) = settings.ParentalPinHash;
            if (salt.Length == 0 || hash.Length == 0) return PinCheck.Ok;
            var ok = await Task.Run(() => ParentalPin.Verify(pin, salt, hash));
            if (ok)
            {
                settings.ParentalFailures = 0;
                settings.ParentalLockedUntil = 0;
                return PinCheck.Ok;
            }
            var failures = Math.Max(0, settings.ParentalFailures) + 1;
            if (failures >= MaxFailures)
            {
                // Après l'attente, de nouveau 5 essais
                settings.ParentalFailures = 0;
                settings.ParentalLockedUntil = (DateTime.UtcNow + LockTime).Ticks;
                return PinCheck.Locked;
            }
            settings.ParentalFailures = failures;
            return PinCheck.Wrong;
        }

        /// <summary>
        /// Nouveau code (création ou changement), avec un sel neuf. False si le code n'a pas 4 chiffres ou n'a pas pu
        /// être enregistré (l'ancien reste alors en place).
        /// </summary>
        public async Task<bool> SetPinAsync(string pin)
        {
            if (!ParentalPin.IsValid(pin)) return false;
            var salt = ParentalPin.NewSalt();
            var hash = await Task.Run(() => ParentalPin.Hash(pin, salt));
            if (!settings.SetParentalPinHash(salt, hash)) return false;
            settings.ParentalFailures = 0;
            settings.ParentalLockedUntil = 0;
            return true;
        }

        /// <summary>Plus de code : les réglages protégés redeviennent libres.</summary>
        public void RemovePin()
        {
            settings.ClearParentalPin();
            settings.ParentalFailures = 0;
            settings.ParentalLockedUntil = 0;
        }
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

        /// <summary>
        /// Met en place les données de cette source (<see cref="LibraryData.UseSource"/>) ; false si elles l'étaient déjà. Les
        /// écrans sont refaits par l'arrivée de la source.
        /// </summary>
        public bool UseSource(string fingerprint)
        {
            if (!Data.UseSource(fingerprint)) return false;
            Commit(false);
            return true;
        }

        /// <summary>Même abonnement à une nouvelle adresse : ses données la suivent.</summary>
        public void Relabel(Source from, Source to)
        {
            Data.Relabel(from, to);
            Commit(false);
        }

        /// <summary>La source en place a des favoris ou un historique.</summary>
        public bool HasData => Data.Favorites.Count > 0 || Data.History.Count > 0;

        /// <summary>Contenus enregistrés avant la 1.6.1 vérifiés : plus rien à refaire au prochain lancement.</summary>
        public void AdultMarksDone()
        {
            Data.AdultMarked = true;
            Commit(true);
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
        /// Déplace un favori parmi ceux du même genre (<see cref="LibraryData.MoveFavorite"/>) ; false s'il n'a pas
        /// bougé (bout de la liste). <paramref name="notify"/> à false : les écrans ne sont pas prévenus (déplacement
        /// en cours sous la manette, ils le sont à la fin).
        /// </summary>
        public bool MoveFavorite(string id, int delta, Func<ContentRef, bool> among = null, bool notify = true)
        {
            if (!Data.MoveFavorite(id, delta, among)) return false;
            Commit(notify);
            return true;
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

        /// <summary>Ajoute une sauvegarde à ce qui est déjà là (<see cref="LibraryData.Restore"/>).</summary>
        public void Restore(BackupContent found)
        {
            Data.Restore(found);
            Commit(true);
        }

        /// <summary>« Mes pays et catégories » (silencieux : les listes sont refaites en quittant l'écran, voir <see cref="AppState.NotifyFilterChanged"/>).</summary>
        public void SetChoices(CatalogChoices choices)
        {
            if (ReferenceEquals(Data.Choices, choices)) return;
            Data.Choices = choices;
            Commit(false);
        }

        /// <summary>Rappel d'un programme (silencieux : seul le guide les montre) ; faux : voir <see cref="LibraryData.AddReminder"/>.</summary>
        public bool AddReminder(Reminder r)
        {
            if (!Data.AddReminder(r, DateTimeOffset.UtcNow)) return false;
            Commit(false);
            return true;
        }

        public bool RemoveReminder(string channelId, DateTimeOffset start)
        {
            if (!Data.RemoveReminder(channelId, start)) return false;
            Commit(false);
            return true;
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
