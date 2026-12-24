using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace FluxTV.Core
{
    public enum FluxError
    {
        BadAddress, Http, Offline, Timeout, Network, AuthRefused, AccountInactive, UnexpectedResponse, EmptyPlaylist,
    }

    /// <summary>Erreur affichée à l'utilisateur, dans la langue de l'app.</summary>
    public sealed class FluxException : Exception
    {
        public FluxError Kind { get; }
        public int Code { get; }
        /// <summary>Précision (message du système, état du compte…), telle que reçue.</summary>
        public string Detail { get; }
        /// <summary>Compte refusé (AccountInactive) : son état et son échéance. Null sinon.</summary>
        public AccountInfo Account { get; }
        /// <summary>Serveur injoignable ou en panne : pas de connexion, pas de réponse à temps, code 5xx.</summary>
        public bool Unreachable =>
            Kind == FluxError.Offline || Kind == FluxError.Timeout || Kind == FluxError.Network || (Kind == FluxError.Http && Code >= 500);

        public FluxException(FluxError kind, string detail = null, int code = 0, AccountInfo account = null)
            : base(Describe(kind, detail, code, account))
        {
            Kind = kind;
            Code = code;
            Detail = detail;
            Account = account;
        }

        static string Describe(FluxError kind, string detail, int code, AccountInfo account)
        {
            switch (kind)
            {
                case FluxError.BadAddress: return Tr.T("Adresse invalide. Vérifie le serveur (exemple\u00A0: http://mon-serveur.com:8080).",
                    "Invalid address. Check the server (example: http://my-server.com:8080).");
                case FluxError.Http:
                    if (code == 401 || code == 403) return Tr.T($"Accès refusé par le serveur (code {code}). Vérifie tes identifiants.",
                        $"Access denied by the server (code {code}). Check your login details.",
                        $"Acesso recusado pelo servidor (código {code}). Verifique seus dados de acesso.");
                    if (code == 404) return Tr.T("Adresse introuvable sur le serveur (code 404).", "Address not found on the server (code 404).");
                    if (code >= 500 && code <= 599) return Tr.T($"Le serveur du fournisseur ne répond pas correctement (code {code}). Réessaie plus tard.",
                        $"The provider’s server isn’t responding properly (code {code}). Try again later.",
                        $"O servidor do provedor não está respondendo corretamente (código {code}). Tente de novo mais tarde.");
                    return Tr.T($"Le serveur a répondu avec le code {code}.", $"The server responded with code {code}.", $"O servidor respondeu com o código {code}.");
                case FluxError.Offline: return Tr.T("Pas de connexion internet.", "No internet connection.");
                case FluxError.Timeout: return Tr.T("Le serveur met trop de temps à répondre.", "The server is taking too long to respond.");
                case FluxError.Network: return Tr.T("Connexion impossible\u00A0: ", "Couldn’t connect: ") + (detail ?? Tr.T("erreur réseau", "network error")) + ".";
                case FluxError.AuthRefused: return Tr.T("Identifiants refusés par le serveur.", "The server rejected the login details.");
                case FluxError.AccountInactive: return AccountMessage(account, detail);
                case FluxError.UnexpectedResponse: return Tr.T("Réponse inattendue du serveur. Vérifie l’adresse du serveur.", "Unexpected response from the server. Check the server address.");
                case FluxError.EmptyPlaylist: return Tr.T("Cette playlist ne contient aucune chaîne ni aucun film.", "This playlist contains no channels and no movies.");
                default: return detail ?? Tr.T("Erreur", "Error");
            }
        }

        /// <summary>
        /// Compte refusé, selon l'état donné par le serveur (« Expired », « Banned », « Disabled »…) :
        /// avant, le message affichait l'état brut, en anglais (« Compte Expired »).
        /// </summary>
        static string AccountMessage(AccountInfo account, string detail)
        {
            var raw = (account?.Status ?? detail ?? "").Trim();
            switch (raw.ToLowerInvariant())
            {
                case "expired":
                    if (account?.Expiry is DateTimeOffset exp)
                        return Tr.T("Ton abonnement a expiré le " + Format.Date(exp) + ".", "Your subscription expired on " + Format.Date(exp) + ".", "Sua assinatura expirou em " + Format.Date(exp) + ".");
                    return Tr.T("Ton abonnement a expiré.", "Your subscription has expired.");
                case "banned":
                    return Tr.T("Ton compte a été banni par le fournisseur.", "Your account has been banned by the provider.");
                case "disabled":
                    return Tr.T("Ton compte a été désactivé par le fournisseur.", "Your account has been disabled by the provider.");
                case "":
                case "inactif":
                case "inactive":
                    return Tr.T("Ton compte n’est pas actif chez le fournisseur.", "Your account isn’t active with the provider.");
                default:
                    return Tr.T("Ton compte n’est pas actif chez le fournisseur (état : « " + raw + " »).",
                        "Your account isn’t active with the provider (status: “" + raw + "”).",
                        "Sua conta não está ativa no provedor (status: “" + raw + "”).");
            }
        }

        /// <summary>Message lisible pour n'importe quelle erreur, dans la langue actuelle de l'app.</summary>
        public static string MessageOf(Exception e)
        {
            if (e is FluxException f) return Describe(f.Kind, f.Detail, f.Code, f.Account);
            if (e is HttpRequestException h) return HttpLoader.Map(h).Message;
            return new FluxException(FluxError.Network, e?.Message).Message;
        }
    }

    /// <summary>Requêtes HTTP simples (API du fournisseur, playlists, guide TV).</summary>
    public static class HttpLoader
    {
        /// <summary>Navigateur ordinaire : certains serveurs refusent les clients inconnus.</summary>
        public const string UserAgent =
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64; Xbox; Xbox Series S) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0 Safari/537.36 Edg/120.0";

        /// <summary>Silence le plus long accepté au milieu d'un transfert (le délai demandé, s'il est plus court).</summary>
        public static readonly TimeSpan StallLimit = TimeSpan.FromSeconds(30);

        /// <summary>Durée maximale d'un transfert, même s'il avance (guides TV de plusieurs centaines de Mo).</summary>
        public static readonly TimeSpan TransferLimit = TimeSpan.FromMinutes(20);

        static readonly HttpClient Client = CreateClient();

        static HttpClient CreateClient()
        {
            var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
                AllowAutoRedirect = true,
            };
            var c = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", UserAgent);
            return c;
        }

        static Uri Check(string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
                throw new FluxException(FluxError.BadAddress);
            return uri;
        }

        /// <summary>
        /// Corps de la réponse (octets). <paramref name="timeout"/> borne l'attente de la réponse puis chaque
        /// silence du transfert, et non plus sa durée totale. Lève FluxException avec un message lisible.
        /// </summary>
        public static async Task<byte[]> BytesAsync(string url, TimeSpan timeout, CancellationToken cancel = default)
        {
            var uri = Check(url);
            using (var output = new MemoryStream())
            {
                await TransferAsync(uri, output, timeout, cancel).ConfigureAwait(false);
                return output.ToArray();
            }
        }

        /// <summary>
        /// Télécharge vers un fichier sans garder le contenu en mémoire (playlists et guides TV de
        /// plusieurs centaines de Mo). Le fichier n'apparaît, ou n'est remplacé, qu'une fois complet.
        /// Une connexion lente mais qui avance n'est plus coupée (avant : 120 s au total, soit plus de
        /// 4 Mbit/s exigés pour une playlist de 60 Mo).
        /// </summary>
        public static async Task DownloadAsync(string url, string file, TimeSpan timeout, CancellationToken cancel = default)
        {
            var uri = Check(url);
            var part = file + ".part";
            bool done = false;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                using (var output = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
                {
                    await TransferAsync(uri, output, timeout, cancel).ConfigureAwait(false);
                    // Sur le disque avant de remplacer quoi que ce soit (coupure de courant)
                    output.Flush(true);
                }
                if (File.Exists(file)) File.Delete(file);
                File.Move(part, file);
                done = true;
            }
            catch (Exception e) when (cancel.IsCancellationRequested && !(e is OperationCanceledException))
            {
                // Annulé par l'appelant : jamais une erreur de disque ou de réseau
                throw new OperationCanceledException(cancel);
            }
            catch (IOException e)
            {
                // Disque plein, fichier occupé
                throw new FluxException(FluxError.Network, e.Message);
            }
            catch (UnauthorizedAccessException e)
            {
                throw new FluxException(FluxError.Network, e.Message);
            }
            finally
            {
                if (!done)
                {
                    try { if (File.Exists(part)) File.Delete(part); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }

        /// <summary>
        /// Requête puis copie du corps, avec un délai d'inactivité relancé à chaque bloc reçu et un plafond
        /// global (<see cref="TransferLimit"/>). Certains flux ignorent l'annulation : l'attente est bornée
        /// quand même, et la réponse est fermée.
        /// </summary>
        static async Task TransferAsync(Uri uri, Stream output, TimeSpan timeout, CancellationToken cancel)
        {
            var idle = timeout < StallLimit ? timeout : StallLimit;
            var clock = Stopwatch.StartNew();
            using (var cts = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            {
                var stalled = Task.Delay(Timeout.Infinite, cts.Token);
                cts.CancelAfter(timeout);
                try
                {
                    var get = Client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cts.Token);
                    if (await Task.WhenAny(get, stalled).ConfigureAwait(false) != get)
                    {
                        Abandon(get);
                        throw new OperationCanceledException(cts.Token);
                    }
                    using (var response = await get.ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode)
                            throw new FluxException(FluxError.Http, code: (int)response.StatusCode);
                        var open = response.Content.ReadAsStreamAsync();
                        if (await Task.WhenAny(open, stalled).ConfigureAwait(false) != open)
                        {
                            Forget(open);
                            throw new OperationCanceledException(cts.Token);
                        }
                        using (var input = await open.ConfigureAwait(false))
                        {
                            var buffer = new byte[81920];
                            while (true)
                            {
                                cts.CancelAfter(idle);
                                var read = input.ReadAsync(buffer, 0, buffer.Length, cts.Token);
                                if (await Task.WhenAny(read, stalled).ConfigureAwait(false) != read)
                                {
                                    Forget(read);
                                    throw new OperationCanceledException(cts.Token);
                                }
                                int n = await read.ConfigureAwait(false);
                                if (n <= 0) break;
                                await output.WriteAsync(buffer, 0, n).ConfigureAwait(false);
                                if (clock.Elapsed > TransferLimit) throw new FluxException(FluxError.Timeout);
                            }
                        }
                    }
                }
                catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
                {
                    throw new FluxException(FluxError.Timeout);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception) when (cancel.IsCancellationRequested)
                {
                    // Annulé par l'appelant : connexion coupée par l'annulation, réponse arrivée trop tard… jamais
                    // une erreur réseau à afficher
                    throw new OperationCanceledException(cancel);
                }
                catch (FluxException)
                {
                    throw;
                }
                catch (Exception e)
                {
                    // HttpRequestException, coupure pendant le transfert (IOException), erreur du système (COMException)
                    throw Map(e);
                }
            }
        }

        /// <summary>Requête abandonnée (délai dépassé) : sa réponse éventuelle est fermée, son erreur observée.</summary>
        static void Abandon(Task<HttpResponseMessage> get) =>
            get.ContinueWith(t =>
            {
                if (t.Status == TaskStatus.RanToCompletion) t.Result.Dispose();
                else { var ignored = t.Exception; }
            }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

        static void Forget(Task t) =>
            t.ContinueWith(x => { var ignored = x.Exception; }, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

        public static async Task<string> TextAsync(string url, TimeSpan timeout, CancellationToken cancel = default)
        {
            var bytes = await BytesAsync(url, timeout, cancel).ConfigureAwait(false);
            return Decode(bytes);
        }

        /// <summary>
        /// Texte UTF-8 (BOM retiré) ; gzip décompressé si le serveur l'envoie tel quel ; Windows-1252
        /// (Latin-1) si les octets ne sont pas de l'UTF-8 valable.
        /// </summary>
        public static string Decode(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return "";
            if (Gzip.IsGzip(bytes)) bytes = Gzip.Decompress(bytes) ?? new byte[0];
            int offset = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
            var encoding = offset == 0 ? TextEncoding.Detect(bytes, bytes.Length, true) : TextEncoding.Utf8;
            return encoding.GetString(bytes, offset, bytes.Length - offset);
        }

        // ───────────────────────────── Erreurs réseau ─────────────────────────────

        internal static FluxException Map(Exception e) => Map(e, NetworkAvailable());

        /// <summary>
        /// Erreur réseau → message. Reconnue d'abord par son code (WinINet sur la console, socket ailleurs) :
        /// le texte du système est dans la langue de la console, il ne peut pas servir de repère.
        /// </summary>
        internal static FluxException Map(Exception e, bool networkAvailable)
        {
            if (!networkAvailable) return new FluxException(FluxError.Offline);
            for (var x = e; x != null; x = x.InnerException)
            {
                switch (unchecked((uint)x.HResult))
                {
                    case 0x80072EE7: // ERROR_INTERNET_NAME_NOT_RESOLVED
                        return NotFound();
                    case 0x80072EFD: // ERROR_INTERNET_CANNOT_CONNECT
                        return Refused();
                    case 0x80072EE2: // ERROR_INTERNET_TIMEOUT
                        return new FluxException(FluxError.Timeout);
                    case 0x80072EE5: // ERROR_INTERNET_INVALID_URL
                    case 0x80072EE6: // ERROR_INTERNET_UNRECOGNIZED_SCHEME
                        return new FluxException(FluxError.BadAddress);
                    case 0x80072F8F: // ERROR_INTERNET_DECODING_FAILED (certificat)
                    case 0x80072F0D: // ERROR_INTERNET_INVALID_CA
                    case 0x80072F06: // ERROR_INTERNET_SEC_CERT_CN_INVALID
                    case 0x80072F05: // ERROR_INTERNET_SEC_CERT_DATE_INVALID
                    case 0x80072F7D: // ERROR_INTERNET_SECURITY_CHANNEL_ERROR
                        return Secure();
                }
                if (x is SocketException se)
                {
                    switch (se.SocketErrorCode)
                    {
                        case SocketError.HostNotFound:
                        case SocketError.NoData:
                        case SocketError.TryAgain:
                            return NotFound();
                        case SocketError.ConnectionRefused:
                            return Refused();
                        case SocketError.TimedOut:
                            return new FluxException(FluxError.Timeout);
                        case SocketError.NetworkUnreachable:
                        case SocketError.NetworkDown:
                            return new FluxException(FluxError.Offline);
                    }
                }
                if (x is System.Security.Authentication.AuthenticationException) return Secure();
            }
            // Dernier recours : le texte (anglais ou français)
            var msg = (e.InnerException?.Message ?? e.Message ?? "").ToLowerInvariant();
            if (msg.Contains("name") && (msg.Contains("resolve") || msg.Contains("not known") || msg.Contains("introuvable")))
                return NotFound();
            if (msg.Contains("refused") || msg.Contains("refus"))
                return Refused();
            if (msg.Contains("certificate") || msg.Contains("ssl") || msg.Contains("tls") || msg.Contains("security"))
                return Secure();
            return new FluxException(FluxError.Network, e.InnerException?.Message ?? e.Message);
        }

        static FluxException NotFound() => new FluxException(FluxError.Network, Tr.T("serveur introuvable", "server not found"));
        static FluxException Refused() => new FluxException(FluxError.Network, Tr.T("le serveur refuse la connexion", "the server refuses the connection"));
        static FluxException Secure() => new FluxException(FluxError.Network, Tr.T("connexion sécurisée impossible (essaie avec http://)", "secure connection impossible (try with http://)"));

        static bool NetworkAvailable()
        {
            try { return System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable(); }
            catch (Exception) { return true; }
        }
    }

    /// <summary>
    /// Encodages des fichiers reçus : UTF-8 le plus souvent, mais des playlists et des guides en Latin-1 /
    /// Windows-1252 existent (« Télé » devenait « T�l� », un guide déclaré « windows-1252 » restait vide).
    /// </summary>
    public static class TextEncoding
    {
        /// <summary>Taille de l'échantillon examiné en tête de fichier.</summary>
        public const int SampleSize = 256 * 1024;

        public static readonly Encoding Utf8 = new UTF8Encoding(false);
        public static readonly Encoding Windows1252 = new Windows1252Encoding();

        /// <summary>
        /// UTF-8 si les octets en sont (ou s'ils ne sont que de l'ASCII), sinon Windows-1252.
        /// <paramref name="complete"/> : faux si la suite du fichier n'est pas dans l'échantillon
        /// (un caractère coupé à la fin est alors permis).
        /// </summary>
        public static Encoding Detect(byte[] bytes, int count, bool complete) =>
            IsUtf8(bytes, 0, count, complete) ? Utf8 : Windows1252;

        public static bool IsUtf8(byte[] b, int offset, int count, bool complete = true)
        {
            int i = offset, end = offset + count;
            while (i < end)
            {
                int c = b[i];
                if (c < 0x80) { i++; continue; }
                int need;
                if (c >= 0xC2 && c <= 0xDF) need = 1;
                else if (c >= 0xE0 && c <= 0xEF) need = 2;
                else if (c >= 0xF0 && c <= 0xF4) need = 3;
                else return false;
                int available = Math.Min(need, end - i - 1);
                for (int k = 1; k <= available; k++)
                    if ((b[i + k] & 0xC0) != 0x80) return false;
                // Caractère coupé par la fin : permis seulement si la suite du fichier n'a pas été lue
                if (available < need) return !complete;
                i += need + 1;
            }
            return true;
        }
    }

    /// <summary>Windows-1252, sans dépendre des pages de codes du système (absentes par défaut sous .NET Core).</summary>
    public sealed class Windows1252Encoding : Encoding
    {
        /// <summary>Caractères des octets 0x80 à 0x9F ; les autres octets valent leur code Unicode (Latin-1).</summary>
        static readonly char[] High =
        {
            '€', '\u0081', '‚', 'ƒ', '„', '…', '†', '‡', 'ˆ', '‰', 'Š', '‹', 'Œ', '\u008D', 'Ž', '\u008F',
            '\u0090', '‘', '’', '“', '”', '•', '–', '—', '˜', '™', 'š', '›', 'œ', '\u009D', 'ž', 'Ÿ',
        };

        public override string WebName => "windows-1252";
        public override bool IsSingleByte => true;

        public override int GetByteCount(char[] chars, int index, int count) => count;

        public override int GetBytes(char[] chars, int charIndex, int charCount, byte[] bytes, int byteIndex)
        {
            for (int i = 0; i < charCount; i++)
            {
                char c = chars[charIndex + i];
                byte b = (byte)'?';
                if (c < 0x80 || (c >= 0xA0 && c <= 0xFF)) b = (byte)c;
                else
                {
                    int k = Array.IndexOf(High, c);
                    if (k >= 0) b = (byte)(0x80 + k);
                }
                bytes[byteIndex + i] = b;
            }
            return charCount;
        }

        public override int GetCharCount(byte[] bytes, int index, int count) => count;

        public override int GetChars(byte[] bytes, int byteIndex, int byteCount, char[] chars, int charIndex)
        {
            for (int i = 0; i < byteCount; i++)
            {
                byte b = bytes[byteIndex + i];
                chars[charIndex + i] = b >= 0x80 && b < 0xA0 ? High[b - 0x80] : (char)b;
            }
            return byteCount;
        }

        public override int GetMaxByteCount(int charCount) => charCount;
        public override int GetMaxCharCount(int byteCount) => byteCount;
    }

    /// <summary>Flux qui rend d'abord des octets déjà lus (examen de l'en-tête), puis la suite d'un autre flux.</summary>
    sealed class PrefixedStream : Stream
    {
        readonly byte[] head;
        readonly int headCount;
        readonly Stream rest;
        int position;

        public PrefixedStream(byte[] head, int headCount, Stream rest)
        {
            this.head = head;
            this.headCount = headCount;
            this.rest = rest;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (position < headCount)
            {
                int n = Math.Min(count, headCount - position);
                Buffer.BlockCopy(head, position, buffer, offset, n);
                position += n;
                return n;
            }
            return rest.Read(buffer, offset, count);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) rest.Dispose();
            base.Dispose(disposing);
        }

        /// <summary>Lit jusqu'à remplir <paramref name="buffer"/> (moins seulement à la fin du flux).</summary>
        public static int Fill(Stream s, byte[] buffer)
        {
            int total = 0;
            while (total < buffer.Length)
            {
                int n = s.Read(buffer, total, buffer.Length - total);
                if (n <= 0) break;
                total += n;
            }
            return total;
        }
    }

    /// <summary>Décompression gzip (guides TV « .xml.gz », réponses compressées).</summary>
    public static class Gzip
    {
        public static bool IsGzip(byte[] data) => data != null && data.Length > 2 && data[0] == 0x1F && data[1] == 0x8B;

        /// <summary>Lecture décompressée au fil de l'eau (rien n'est gardé en mémoire).</summary>
        public static Stream Reading(Stream compressed) =>
            new System.IO.Compression.GZipStream(compressed, System.IO.Compression.CompressionMode.Decompress);

        /// <summary>Fichier ouvert en lecture, décompressé au fil de l'eau s'il est en gzip.</summary>
        public static Stream OpenFile(string path)
        {
            // Partagé aussi en suppression : un téléchargement peut remplacer le fichier pendant qu'on le lit
            var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 81920);
            try
            {
                int a = file.ReadByte(), b = file.ReadByte();
                file.Position = 0;
                return a == 0x1F && b == 0x8B ? Reading(file) : file;
            }
            catch
            {
                file.Dispose();
                throw;
            }
        }

        /// <summary>
        /// Texte d'un fichier, lu en flux (gzip et BOM gérés) : UTF-8, ou Windows-1252 si le début du
        /// fichier n'est pas de l'UTF-8 valable.
        /// </summary>
        public static StreamReader OpenText(string path)
        {
            var stream = OpenFile(path);
            try
            {
                var head = new byte[TextEncoding.SampleSize];
                int n = PrefixedStream.Fill(stream, head);
                var encoding = TextEncoding.Detect(head, n, n < head.Length);
                return new StreamReader(new PrefixedStream(head, n, stream), encoding, true, 81920);
            }
            catch
            {
                stream.Dispose();
                throw;
            }
        }

        public static byte[] Decompress(byte[] data)
        {
            try
            {
                using (var input = new System.IO.MemoryStream(data))
                using (var gz = new System.IO.Compression.GZipStream(input, System.IO.Compression.CompressionMode.Decompress))
                using (var output = new System.IO.MemoryStream())
                {
                    gz.CopyTo(output);
                    return output.ToArray();
                }
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
