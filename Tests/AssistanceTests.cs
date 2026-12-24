using System.Linq;
using FluxTV.Core;

namespace FluxTV.Tests
{
    /// <summary>1.7 : assistance (pages du site, message, infos techniques sans rien du compte).</summary>
    public static partial class CoreTests
    {
        public static void TestAssistanceLinks()
        {
            Assert.Equal("getfluxtv.com/assistance", Assistance.Readable(Assistance.Help));
            Assert.Equal("getfluxtv.com/confidentialite", Assistance.Readable(Assistance.Privacy));
            foreach (var language in new[] { Tr.En, Tr.Pt })
                In(language, () =>
                {
                    Assert.Equal("https://getfluxtv.com/en/help/", Assistance.Help);
                    Assert.Equal("https://getfluxtv.com/en/privacy/", Assistance.Privacy);
                });
            var mail = new System.Uri(Assistance.Mail("Appareil : Xbox & télé"));
            Assert.Equal("fluxtv.support", mail.UserInfo);
            Assert.True(mail.Query.Contains("body=%0A%0A%0AAppareil") && mail.Query.Contains("%26"), "texte du message protégé");
        }

        public static void TestAssistanceDetails()
        {
            var account = Source.Xtream(new XtreamAccount("http://serveur.example:8080", "identifiant-secret", "motdepasse-secret"));
            var lines = Assistance.Details("Xbox Series X", "10.0.26100", "3840 × 2160 · 60 Hz", account, 12500, "auto", "m3u8", 0);
            Assert.Seq(new[] { "FluxTV", "Appareil", "Système", "Écran", "Langue", "Source", "Chaînes", "Format du direct", "Mémoire tampon" }, lines.Select(l => l.Title));
            Assert.Equal("Compte Xtream", lines[5].Value);
            Assert.Equal("auto (m3u8)", lines[7].Value);
            var playlist = Source.Playlist("http://serveur.example/liste.m3u?cle=identifiant-secret", "http://serveur.example/guide.xml");
            var shorter = Assistance.Details(null, null, "", playlist, 0, "ts", "ts", 8);
            Assert.Seq(new[] { AppInfo.Version, "Français", "Playlist M3U + XMLTV", "ts", "8 s" }, shorter.Select(l => l.Value), "sans ce qui est inconnu");
            foreach (var report in new[] { Assistance.Report(lines), Assistance.Report(shorter), Assistance.Mail(Assistance.Report(lines)) })
                Assert.False(report.Contains("secret") || report.Contains("serveur.example"), "rien du compte dans les infos techniques");
        }
    }
}
