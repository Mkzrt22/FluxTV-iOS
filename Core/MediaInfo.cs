using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace FluxTV.Core
{
    /// <summary>Informations techniques de la vidéo en cours, telles que le lecteur les donne, mises en mots.</summary>
    public sealed class MediaInfo
    {
        /// <summary>« FFmpeg », ou le lecteur du système (« Console », « Windows »).</summary>
        public string Player;
        public int Width, Height;
        /// <summary>Images par seconde (0 : inconnu).</summary>
        public double FrameRate;
        /// <summary>Noms donnés par le lecteur (« h264 », « AACADTS »…) : voir <see cref="Codec"/>.</summary>
        public string VideoCodec, AudioCodec;
        public int Channels, SampleRate;
        /// <summary>« ts », « m3u8 », « matroska,webm »… : voir <see cref="Format"/>.</summary>
        public string Container;
        /// <summary>Débit reçu en ce moment, ou débit moyen du fichier, en bits par seconde (0 : inconnu).</summary>
        public double ReceivedBitrate, AverageBitrate;
        /// <summary>En dessous, ce n'est pas le débit de la vidéo (chaîne HLS lue par FFmpeg : la ligne disait « 0 Mbit/s »).</summary>
        const double LeastBitrate = 50000;
        /// <summary>Vidéo déjà reçue après la position en cours, en secondes (0 : inconnu).</summary>
        public double Buffered;

        public List<(string Title, string Value)> Lines()
        {
            var lines = new List<(string Title, string Value)>();
            void Add(string title, string value) { if (!string.IsNullOrEmpty(value)) lines.Add((title, value)); }
            if (Width > 0 && Height > 0)
                Add(Tr.T("Image", "Picture"), Width + " × " + Height + (FrameRate > 0 ? " · " + Number(FrameRate) + Tr.T(" images/s", " fps") : ""));
            Add(Tr.T("Vidéo", "Video"), Codec(VideoCodec));
            Add(Tr.T("Son", "Sound"), string.Join(" · ", new[] { Codec(AudioCodec), Layout(Channels), SampleRate > 0 ? Number(SampleRate / 1000.0) + " kHz" : null }.Where(x => x != null)));
            Add("Format", Format(Container));
            if (ReceivedBitrate >= LeastBitrate) Add(Tr.T("Débit reçu", "Incoming bitrate"), Number(ReceivedBitrate / 1e6) + " Mbit/s");
            else if (AverageBitrate >= LeastBitrate) Add(Tr.T("Débit moyen", "Average bitrate"), Number(AverageBitrate / 1e6) + " Mbit/s");
            if (Buffered >= 1) Add(Tr.T("D’avance", "Buffered"), (int)Buffered + " s");
            Add(Tr.T("Lecteur", "Player"), Player);
            return lines;
        }

        /// <summary>« 25 », « 23,98 » (virgule en français et en portugais).</summary>
        public static string Number(double v)
        {
            var s = Math.Round(v, 2, MidpointRounding.AwayFromZero).ToString("0.##", CultureInfo.InvariantCulture);
            return Tr.English ? s : s.Replace('.', ',');
        }

        public static string Layout(int channels)
        {
            switch (channels)
            {
                case 0: return null;
                case 1: return "Mono";
                case 2: return Tr.T("Stéréo", "Stereo");
                case 6: return "5.1";
                case 8: return "7.1";
                default: return Tr.T(channels + " canaux", channels + " channels", channels + " canais");
            }
        }

        static readonly Dictionary<string, string> Codecs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            // Noms de FFmpeg et de Windows
            ["h264"] = "H.264", ["h264es"] = "H.264", ["avc1"] = "H.264", ["hevc"] = "HEVC (H.265)", ["hevces"] = "HEVC (H.265)", ["hvc1"] = "HEVC (H.265)",
            ["mpeg2video"] = "MPEG-2", ["mpeg2"] = "MPEG-2", ["mpeg1video"] = "MPEG-1", ["mpeg1"] = "MPEG-1", ["mpeg4"] = "MPEG-4", ["mp4v"] = "MPEG-4",
            ["msmpeg4v3"] = "MPEG-4", ["mp43"] = "MPEG-4", ["av1"] = "AV1", ["av01"] = "AV1", ["vp8"] = "VP8", ["vp80"] = "VP8", ["vp9"] = "VP9", ["vp90"] = "VP9",
            ["vc1"] = "VC-1", ["wvc1"] = "VC-1", ["wmv3"] = "WMV",
            ["aac"] = "AAC", ["aac_latm"] = "AAC", ["aacadts"] = "AAC", ["ac3"] = "AC3 (Dolby Digital)", ["eac3"] = "E-AC3 (Dolby Digital+)",
            ["truehd"] = "TrueHD", ["mlp"] = "MLP", ["dts"] = "DTS", ["mp2"] = "MPEG Audio", ["mpeg"] = "MPEG Audio", ["mp3"] = "MP3", ["flac"] = "FLAC",
            ["alac"] = "ALAC", ["opus"] = "Opus", ["vorbis"] = "Vorbis", ["pcm"] = "PCM", ["lpcm"] = "PCM", ["float"] = "PCM",
        };

        /// <summary>Nom courant d'un format d'image ou de son ; null s'il n'est pas lisible.</summary>
        public static string Codec(string name)
        {
            name = name?.Trim();
            // Windows donne un identifiant entre accolades quand il ne connaît pas le nom
            if (string.IsNullOrEmpty(name) || name[0] == '{') return null;
            if (name.StartsWith("pcm_", StringComparison.OrdinalIgnoreCase)) return "PCM";
            return Codecs.TryGetValue(name, out var known) ? known : name.ToUpperInvariant();
        }

        /// <summary>« MKV », « TS », « HLS »… d'après l'extension de l'adresse ou le nom que donne FFmpeg.</summary>
        public static string Format(string container)
        {
            var name = container?.Split(',')[0].Trim().ToLowerInvariant();
            switch (name)
            {
                case null: case "": return null;
                case "matroska": return "MKV";
                case "mov": return "MP4";
                case "mpegts": return "TS";
                case "m3u8": return "HLS";
                default: return name.ToUpperInvariant();
            }
        }
    }

    /// <summary>Taille des sous-titres en texte (« normal » : celle du système).</summary>
    public static class SubtitleSizes
    {
        public const string Normal = "normal";
        public static readonly string[] All = { "small", Normal, "large", "huge" };

        /// <summary>Taille enregistrée, « normal » si elle n'est pas reconnue.</summary>
        public static string Of(string key) => Array.IndexOf(All, key) >= 0 ? key : Normal;

        /// <summary>Choix suivant (après le dernier : le premier).</summary>
        public static string Next(string key) => All[(Array.IndexOf(All, Of(key)) + 1) % All.Length];

        /// <summary>Par rapport à la taille normale : les mêmes proportions que sur les autres apps (1/20, 1/16, 1/12 et 1/9 de l'image).</summary>
        public static double Scale(string key)
        {
            switch (Of(key))
            {
                case "small": return 16.0 / 20;
                case "large": return 16.0 / 12;
                case "huge": return 16.0 / 9;
                default: return 1;
            }
        }

        public static string Label(string key)
        {
            switch (Of(key))
            {
                case "small": return Tr.T("Petite", "Small");
                case "large": return Tr.T("Grande", "Large");
                case "huge": return Tr.T("Très grande", "Very large");
                default: return Tr.T("Normale", "Normal");
            }
        }
    }

    /// <summary>Vitesses de lecture proposées (films, épisodes, replays).</summary>
    public static class PlaybackSpeed
    {
        public static readonly double[] All = { 0.75, 1, 1.25, 1.5, 2 };
        public static string Label(double speed) => speed == 1 ? Tr.T("Normale", "Normal") : MediaInfo.Number(speed) + "×";
    }
}
