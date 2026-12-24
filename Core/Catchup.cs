using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace FluxTV.Core
{
    /// <summary>Comment fabriquer l'adresse du replay d'une chaîne de playlist (voir <see cref="Catchup.Template"/>).</summary>
    public sealed class CatchupTemplate
    {
        /// <summary>« default », « append », « shift », « flussonic », « flussonic-hls » ou « flussonic-ts ».</summary>
        public string Type { get; }
        /// <summary>Gabarit (« catchup-source ») ; null quand tout vient de l'adresse du direct.</summary>
        public string Source { get; }

        internal CatchupTemplate(string type, string source = null)
        {
            Type = type;
            Source = source;
        }
    }

    /// <summary>
    /// Replay (« catchup », « timeshift ») : revoir un programme passé, ou reprendre depuis le début celui qui est en cours.
    /// Mêmes règles que les autres apps FluxTV. Playlist M3U : l'adresse est fabriquée d'après ce qu'annonce la playlist
    /// (attributs « catchup », « catchup-source », « catchup-days », « tvg-rec », « timeshift », ou ceux de l'en-tête) ;
    /// types gérés : « default » (gabarit complet), « append » (gabarit collé à l'adresse du direct), « shift »
    /// (?utc=…&amp;lutc=…), « flussonic ». Compte Xtream : adresse « /timeshift/ » du serveur (<see cref="XtreamAccount.TimeshiftUrl"/>).
    /// </summary>
    public static class Catchup
    {
        /// <summary>Jours de replay quand la playlist annonce un type sans durée.</summary>
        public const int DefaultDays = 5;
        /// <summary>Jours de replay montrés au plus.</summary>
        public const int MaxDays = 7;
        /// <summary>Certains serveurs refusent un replay plus long (« programme » de 30 h dans le guide).</summary>
        public const int MaxMinutes = 6 * 60;

        // ───────────────────────────── Ce qu'annonce la source ─────────────────────────────

        static readonly HashSet<string> Off = new HashSet<string>(StringComparer.Ordinal) { "none", "off", "disabled", "0", "false", "vod" };

        // Sans gabarit, la même instance pour toutes les chaînes d'une grosse playlist
        static readonly CatchupTemplate Shift = new CatchupTemplate("shift"), Flussonic = new CatchupTemplate("flussonic"),
                                        FlussonicHls = new CatchupTemplate("flussonic-hls"), FlussonicTs = new CatchupTemplate("flussonic-ts");

        /// <summary>
        /// Type et gabarit retenus, ou null si le replay ne peut pas se construire : « catchup="none" », « append » ou
        /// « default » sans gabarit, type inconnu sans gabarit. Un type inconnu avec un gabarit se lit comme « default ».
        /// </summary>
        public static CatchupTemplate Template(string type, string source)
        {
            var raw = (type ?? "").Trim().ToLowerInvariant();
            if (Off.Contains(raw)) return null;
            source = source?.Trim();
            if (string.IsNullOrEmpty(source)) source = null;
            switch (raw)
            {
                case "append": return source == null ? null : new CatchupTemplate("append", source);
                case "shift":
                case "timeshift": return Shift;
                case "flussonic":
                case "fs":
                case "flussonic-archive": return Flussonic;
                case "flussonic-hls": return FlussonicHls;
                case "flussonic-ts": return FlussonicTs;
                default: return source == null ? null : new CatchupTemplate("default", source);
            }
        }

        /// <summary>« 3 » → 3, « 30 » → 7 ; null si le texte n'est pas un nombre de jours.</summary>
        public static int? Days(string raw) =>
            int.TryParse((raw ?? "").Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) && n >= 0
                ? Math.Min(n, MaxDays) : (int?)null;

        static readonly string[] DaysKeys = { "catchup-days", "tvg-rec", "timeshift" }, TypeKeys = { "catchup", "catchup-type" },
                                 SourceKeys = { "catchup-source" };

        /// <summary>
        /// Replay d'une chaîne de playlist : ses attributs, à défaut ceux de l'en-tête (<paramref name="header"/>, ou null).
        /// Sans gabarit utilisable, ou « 0 jour » : pas de replay (null, 0).
        /// </summary>
        public static (CatchupTemplate Template, int Days) Announced(Dictionary<string, string> own, Dictionary<string, string> header)
        {
            string Find(string[] keys) => ValueOf(own, keys) ?? ValueOf(header, keys);
            var template = Template(Find(TypeKeys), Find(SourceKeys));
            if (template == null) return (null, 0);
            var days = Days(Find(DaysKeys));
            return days == 0 ? (null, 0) : (template, days ?? DefaultDays);
        }

        static string ValueOf(Dictionary<string, string> attributes, string[] keys)
        {
            if (attributes == null) return null;
            foreach (var k in keys)
                if (attributes.TryGetValue(k, out var v) && !string.IsNullOrWhiteSpace(v)) return v.Trim();
            return null;
        }

        /// <summary>
        /// Ce programme peut-il être revu ? Fini : dans les jours gardés par la chaîne, sauf si le serveur dit ne pas l'avoir
        /// (« has_archive » à 0). En cours : « Depuis le début » (ce champ n'est alors pas regardé : les serveurs ne marquent
        /// « gardé » que ce qui est fini). Rien n'est demandé au serveur.
        /// </summary>
        public static bool CanReplay(LiveChannel channel, Programme p, DateTimeOffset now)
        {
            if (channel == null || p == null || !channel.HasReplay || p.Start >= now || p.Stop <= p.Start) return false;
            if (p.Start < now.AddDays(-Math.Min(channel.ArchiveDays, MaxDays))) return false;
            return !(p.Stop <= now && p.Archive == false);
        }

        // ───────────────────────────── Adresses ─────────────────────────────

        /// <summary>
        /// Minutes à demander, de la minute du début (l'adresse ne porte pas les secondes) à la fin, minute entamée comprise ;
        /// 6 h au plus.
        /// </summary>
        public static int Minutes(DateTimeOffset start, DateTimeOffset stop)
        {
            var minute = new DateTimeOffset(start.UtcTicks - start.UtcTicks % TimeSpan.TicksPerMinute, TimeSpan.Zero);
            return (int)Math.Max(1, Math.Min(MaxMinutes, Math.Ceiling((stop - minute).TotalMinutes)));
        }

        /// <summary>Adresse du replay d'une chaîne de playlist, à partir de celle du direct ; null si le gabarit ne le permet pas.</summary>
        public static string Url(string live, CatchupTemplate template, DateTimeOffset start, DateTimeOffset stop, DateTimeOffset now)
        {
            if (string.IsNullOrEmpty(live) || template == null) return null;
            long s = start.ToUnixTimeSeconds(), e = stop.ToUnixTimeSeconds(), n = now.ToUnixTimeSeconds();
            switch (template.Type)
            {
                case "shift": return Join(live, "utc=" + Text(s) + "&lutc=" + Text(n));
                case "append": return Join(live, Expand(template.Source, start, stop, now));
                case "default":
                    var built = Expand(template.Source, start, stop, now);
                    // Sans adresse complète : collé au direct
                    return HasScheme(built) ? built : Join(live, built);
                default: return FlussonicUrl(live, template.Type, s, Math.Max(1, e - s));
            }
        }

        static string Text(long v) => v.ToString(CultureInfo.InvariantCulture);

        static bool HasScheme(string s)
        {
            int at = s.IndexOf("://", StringComparison.Ordinal);
            if (at <= 0 || !char.IsLetter(s[0])) return false;
            for (int i = 0; i < at; i++)
                if (!char.IsLetterOrDigit(s[i]) && s[i] != '+' && s[i] != '.' && s[i] != '-') return false;
            return true;
        }

        /// <summary>Colle un complément à une adresse : « ?… » ou « &amp;… » selon qu'elle a déjà des paramètres.</summary>
        internal static string Join(string address, string extra)
        {
            if (string.IsNullOrEmpty(extra)) return address;
            if (extra[0] != '?' && extra[0] != '&' && (extra.IndexOf('/') >= 0 || extra.IndexOf('=') < 0)) return address + extra;
            var link = address.IndexOf('?') < 0 ? "?" : address.EndsWith("?", StringComparison.Ordinal) || address.EndsWith("&", StringComparison.Ordinal) ? "" : "&";
            return address + link + extra.TrimStart('?', '&');
        }

        /// <summary>
        /// Flussonic : …/index.m3u8 → …/archive-début-durée.m3u8 ; …/mpegts → …/archive-début-durée.ts. Les paramètres de
        /// l'adresse sont gardés.
        /// </summary>
        static string FlussonicUrl(string live, string type, long start, long duration)
        {
            int q = live.IndexOf('?');
            string path = q >= 0 ? live.Substring(0, q) : live, query = q >= 0 ? live.Substring(q) : "";
            int slash = path.LastIndexOf('/');
            if (slash < 0 || !HasScheme(path)) return null;
            var file = path.Substring(slash + 1).ToLowerInvariant();
            string natural;
            if (file == "mpegts" || file.EndsWith(".ts", StringComparison.Ordinal)) natural = "ts";
            else if (file.EndsWith(".m3u8", StringComparison.Ordinal)) natural = "m3u8";
            else return null;
            var ext = type == "flussonic-hls" ? "m3u8" : type == "flussonic-ts" ? "ts" : natural;
            return path.Substring(0, slash + 1) + "archive-" + Text(start) + "-" + Text(duration) + "." + ext + query;
        }

        // ───────────────────────────── Gabarits ─────────────────────────────

        /// <summary>« ${(b)yyyyMMddHHmmss|UTC} » : date de début (b), de fin (e) ou d'aujourd'hui (n), dans un fuseau.</summary>
        static readonly Regex Dated = new Regex(@"\$\{\((b|e|n)\)([^}|]*)(?:\|([^}]*))?\}", RegexOptions.CultureInvariant);
        /// <summary>« {utc} », « ${start} », « {duration:60} », « {utc:YmdHMS} »…</summary>
        static readonly Regex Marks = new Regex(@"\$?\{([A-Za-z]+)(?::([^}]*))?\}", RegexOptions.CultureInvariant);

        /// <summary>
        /// Remplace les repères d'un gabarit : début ({utc}, {start}, ${start}), fin ({utcend}, {end}), maintenant ({lutc},
        /// {now}, {timestamp}), {duration} en secondes ({duration:60} : en minutes), {offset} (secondes écoulées depuis le
        /// début), {Y}{m}{d}{H}{M}{S} (début, heure de l'appareil), {utc:YmdHMS}, ${(b)yyyyMMddHHmmss|UTC}. Un repère
        /// inconnu reste tel quel.
        /// </summary>
        /// <param name="local">Décalage de l'heure de l'appareil à un moment donné (essais) ; null : celui du système.</param>
        internal static string Expand(string template, DateTimeOffset start, DateTimeOffset stop, DateTimeOffset now, Func<DateTimeOffset, TimeSpan> local = null)
        {
            var dated = Dated.Replace(template ?? "", m =>
            {
                var at = m.Groups[1].Value == "b" ? start : m.Groups[1].Value == "e" ? stop : now;
                var format = m.Groups[2].Value;
                if (format.Length == 0) return "";
                // Fuseau inconnu : heure universelle
                var zone = m.Groups[3].Success ? ServerTime.Offset(m.Groups[3].Value, null, null, at) : TimeSpan.Zero;
                // Une seule lettre serait prise pour un format tout fait (« d » : date courte)
                try { return at.ToOffset(zone).ToString(format.Length == 1 ? "%" + format : format, CultureInfo.InvariantCulture); }
                catch (FormatException) { return m.Value; }
            });
            long s = start.ToUnixTimeSeconds(), e = stop.ToUnixTimeSeconds(), n = now.ToUnixTimeSeconds();
            return Marks.Replace(dated, m =>
            {
                var arg = m.Groups[2].Value;
                string Moment(DateTimeOffset t) => arg.Length == 0 ? Text(t.ToUnixTimeSeconds()) : Kodi(arg, t.ToUniversalTime());
                string Number(long v) =>
                    arg.Length == 0 ? Text(v)
                    : long.TryParse(arg, NumberStyles.None, CultureInfo.InvariantCulture, out var unit) && unit > 0 ? Text(v / unit) : m.Value;
                switch (m.Groups[1].Value)
                {
                    case "utc":
                    case "start": return Moment(start);
                    case "utcend":
                    case "end": return Moment(stop);
                    case "lutc":
                    case "now":
                    case "timestamp": return Moment(now);
                    case "duration": return Number(Math.Max(0, e - s));
                    case "offset": return Number(Math.Max(0, n - s));
                    case "Y":
                    case "y":
                    case "m":
                    case "d":
                    case "H":
                    case "M":
                    case "S":
                        return arg.Length == 0 ? Kodi(m.Groups[1].Value, local == null ? start.ToLocalTime() : start.ToOffset(local(start))) : m.Value;
                    default: return m.Value;
                }
            });
        }

        /// <summary>Y année, y (2 chiffres), m mois, d jour, H heure, M minute, S seconde ; le reste est gardé.</summary>
        static string Kodi(string format, DateTimeOffset t)
        {
            string Two(int v) => v.ToString("00", CultureInfo.InvariantCulture);
            var text = new StringBuilder();
            foreach (var c in format)
                switch (c)
                {
                    case 'Y': text.Append(t.Year.ToString(CultureInfo.InvariantCulture)); break;
                    case 'y': text.Append(Two(t.Year % 100)); break;
                    case 'm': text.Append(Two(t.Month)); break;
                    case 'd': text.Append(Two(t.Day)); break;
                    case 'H': text.Append(Two(t.Hour)); break;
                    case 'M': text.Append(Two(t.Minute)); break;
                    case 'S': text.Append(Two(t.Second)); break;
                    default: text.Append(c); break;
                }
            return text.ToString();
        }
    }
}
