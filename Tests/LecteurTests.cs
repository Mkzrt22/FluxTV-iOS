using System.Linq;
using FluxTV.Core;

namespace FluxTV.Tests
{
    /// <summary>1.7 : options du lecteur (infos techniques, vitesse, sous-titres), mêmes mots que l'app iPhone.</summary>
    public static partial class CoreTests
    {
        public static void TestMediaInfo()
        {
            var i = new MediaInfo();
            Assert.Equal(0, i.Lines().Count, "rien de connu : rien d'affiché");
            i = new MediaInfo
            {
                Width = 1920, Height = 1080, FrameRate = 23.976, VideoCodec = "h264", AudioCodec = "aac", Channels = 2, SampleRate = 44100,
                Container = "matroska,webm", ReceivedBitrate = 4_250_000, AverageBitrate = 1, Buffered = 27.9, Player = "FFmpeg",
            };
            Assert.Seq(new[] { "Image", "Vidéo", "Son", "Format", "Débit reçu", "D’avance", "Lecteur" }, i.Lines().Select(l => l.Title));
            Assert.Seq(new[] { "1920 × 1080 · 23,98 images/s", "H.264", "AAC · Stéréo · 44,1 kHz", "MKV", "4,25 Mbit/s", "27 s", "FFmpeg" }, i.Lines().Select(l => l.Value));
            In(Tr.En, () => Assert.Equal("1920 × 1080 · 23.98 fps", i.Lines()[0].Value));
            Assert.Seq(new[] { "Son" }, new MediaInfo { AudioCodec = "{E06D8033-DB46-11CF-B4D1-00805F6CBBEA}", Channels = 6 }.Lines().Select(l => l.Title), "format sans nom : le reste est dit");
            Assert.Seq(new[] { "Lecteur" }, new MediaInfo { AverageBitrate = 1500, ReceivedBitrate = 1500, Player = "FFmpeg" }.Lines().Select(l => l.Title), "débit sans rapport avec la vidéo : pas de « 0 Mbit/s »");
        }

        public static void TestMediaNames()
        {
            Assert.Seq(new[] { "50", "4,5", "100", "29,97" }, new[] { 50, 4.5, 100, 29.97002997 }.Select(MediaInfo.Number));
            Assert.Seq(new[] { "H.264", "AC3 (Dolby Digital)", "PCM", "XYZ1", null, null },
                       new[] { "H264", "ac3", "pcm_s16le", "xyz1", "{4D504125}", " " }.Select(MediaInfo.Codec), "formats");
            Assert.Seq(new[] { "HLS", "TS", "TS", "MP4", null }, new[] { "m3u8", "ts", "mpegts", "mov,mp4,m4a,3gp,3g2,mj2", "" }.Select(MediaInfo.Format), "conteneurs");
            Assert.Seq(new[] { "Mono", "5.1", "4 canaux" }, new[] { 1, 6, 4 }.Select(MediaInfo.Layout), "canaux");
        }

        public static void TestPlaybackChoices()
        {
            Assert.Seq(new[] { "0,75×", "Normale", "1,25×", "1,5×", "2×" }, PlaybackSpeed.All.Select(PlaybackSpeed.Label), "vitesses");
            Assert.Seq(new[] { "Petite", "Normale", "Grande", "Très grande" }, SubtitleSizes.All.Select(SubtitleSizes.Label), "tailles des sous-titres");
            Assert.Seq(new[] { 80, 100, 133, 178 }, SubtitleSizes.All.Select(s => (int)System.Math.Round(100 * SubtitleSizes.Scale(s))), "proportions communes aux apps");
            Assert.Equal(SubtitleSizes.Normal, SubtitleSizes.Of("énorme"), "réglage inconnu");
            Assert.Seq(new[] { "normal", "small", "large" }, new[] { "small", "huge", null }.Select(SubtitleSizes.Next), "choix suivant, et retour au premier");
        }

        /// <summary>Chaînes que le lecteur de la console refuse : l'autre format, puis FFmpeg, une fois.</summary>
        public static void TestFormatFallback()
        {
            const string hls = "http://s/live/1.m3u8", ts = "http://s/live/1.ts";
            var f = new FormatFallback();
            Assert.Equal((ts, false), f.After(hls, ts, true), "HLS refusé : le TS, toujours par la console");
            Assert.Equal((ts, true), f.After(ts, hls, true), "les deux refusés : FFmpeg, sur le flux continu");
            Assert.Null(f.After(hls, ts, true), "FFmpeg essayé une seule fois");

            f = new FormatFallback();
            Assert.Equal((hls, false), f.After(ts, hls, true));
            Assert.Equal((ts, true), f.After(hls, ts, true), "le TS même s'il a été refusé en premier");

            f = new FormatFallback();
            Assert.Null(f.After(hls, ts, false), "panne : essais habituels");
            Assert.Null(f.After(ts, hls, false), "panne dans les deux formats : toujours pas une affaire de format");
            Assert.False(f.Done, "FFmpeg pas encore proposé");
            Assert.Equal((ts, true), f.After(ts, hls, true), "le HLS ne répond pas, le TS est refusé : FFmpeg tout de suite");

            f = new FormatFallback();
            Assert.Equal((ts, false), f.After(hls, ts, true));
            Assert.Equal((hls, true), f.After(ts, hls, false), "HLS refusé, TS absent du serveur : FFmpeg sur le HLS");

            f = new FormatFallback();
            Assert.Equal((hls, true), f.After(hls, null, true), "playlist M3U : pas d'autre format");

            f = new FormatFallback();
            Assert.True(f.TakeOver(), "chaîne ouverte mais muette : FFmpeg");
            Assert.False(f.TakeOver(), "une seule fois");
            Assert.Null(f.After(hls, ts, true), "FFmpeg n'a pas su la lire non plus : essais habituels");
        }
    }
}
