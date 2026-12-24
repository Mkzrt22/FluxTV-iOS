using System;
using System.Linq;
using System.Threading.Tasks;
using FluxTV.Core;
using FluxTV.Services;
using Windows.ApplicationModel.DataTransfer;
using Windows.Security.ExchangeActiveSyncProvisioning;
using Windows.System;
using Windows.System.Profile;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation;

namespace FluxTV.UI
{
    /// <summary>
    /// Réglages, « Assistance » : QR code vers l'aide du site (ou la politique de confidentialité), adresse e-mail, et infos
    /// techniques sans rien du compte (voir <see cref="Assistance"/>). Sur PC, la page et le message s'ouvrent directement.
    /// </summary>
    public sealed partial class AssistanceScreen : Modal
    {
        readonly AppState app = AppState.Current;
        readonly string report;
        /// <summary>Le QR code mène à la politique de confidentialité (sinon : à l'aide).</summary>
        bool privacy;

        AssistanceScreen()
        {
            InitializeComponent();
            var details = Assistance.Details(DeviceName(), SystemVersion(), DisplayRate.Describe(), app.Source, app.Live?.Channels.Count ?? 0,
                                             app.Settings.LiveFormat, app.LiveExtension, app.Settings.LiveBufferSeconds);
            report = Assistance.Report(details);
            DetailTitles.Text = string.Join("\n", details.Select(l => l.Title));
            DetailValues.Text = string.Join("\n", details.Select(l => l.Value));
            AutomationProperties.SetName(DetailValues, report);
            PcButtons.Visibility = app.ConsoleTexts ? Visibility.Collapsed : Visibility.Visible;
            Note.Text = app.ConsoleTexts
                ? Tr.T("Si on te les demande, prends cet écran en photo\u00A0: ni ton serveur ni tes identifiants n’y figurent.",
                    "If we ask for this, take a photo of the screen: your server and login details aren’t included.")
                : Tr.T("Ni ton serveur ni tes identifiants n’y figurent\u00A0: tu peux les envoyer sans crainte.",
                    "Your server and login details aren’t included: you can send this safely.");
            ShowPage();
        }

        public static void Show() => new AssistanceScreen().Open();

        protected override void FocusFirst()
        {
            if (!app.ConsoleTexts) OpenButton.Focus(FocusState.Keyboard);
            else OtherButton.Focus(FocusState.Keyboard);
        }

        string PageUrl => privacy ? Assistance.Privacy : Assistance.Help;

        void ShowPage()
        {
            var help = Tr.T("Aide et questions fréquentes", "Help and FAQ");
            var policy = Tr.T("Politique de confidentialité", "Privacy policy");
            PageTitle.Text = privacy ? policy : help;
            PageText.Text = privacy ? Tr.T("Scanne ce QR code avec ton téléphone pour la lire\u00A0:", "Scan this QR code with your phone to read it:")
                                    : Tr.T("Scanne ce QR code avec ton téléphone, ou écris-nous\u00A0:", "Scan this QR code with your phone, or email us:");
            PageAddress.Text = Assistance.Readable(PageUrl) + (privacy ? "" : "\n" + Assistance.Email);
            OtherButton.Content = privacy ? help : policy;
            Qr.Show(PageUrl);
        }

        /// <summary>L'autre page : confidentialité, ou retour à l'aide.</summary>
        void OnOther(object sender, RoutedEventArgs e)
        {
            privacy = !privacy;
            ShowPage();
        }

        void OnBackClick(object sender, RoutedEventArgs e) => Close();

        void OnOpenPage(object sender, RoutedEventArgs e) => _ = LaunchAsync(PageUrl);

        void OnMail(object sender, RoutedEventArgs e) => _ = LaunchAsync(Assistance.Mail(report));

        static async Task LaunchAsync(string url)
        {
            try { await Launcher.LaunchUriAsync(new Uri(url)); }
            catch (Exception) { }
        }

        void OnCopy(object sender, RoutedEventArgs e)
        {
            try
            {
                var data = new DataPackage();
                data.SetText(report);
                Clipboard.SetContent(data);
                CopyButton.Content = Tr.T("Infos copiées", "Info copied");
            }
            catch (Exception) { }
        }

        /// <summary>Modèle de la console (« Xbox Series X ») ou du PC ; jamais le nom que l'utilisateur lui a donné.</summary>
        static string DeviceName()
        {
            try
            {
                if (Device.IsXbox)
                {
                    var form = AnalyticsInfo.DeviceForm ?? "";
                    return form.IndexOf("Xbox", StringComparison.OrdinalIgnoreCase) >= 0 ? form : "Xbox";
                }
                var info = new EasClientDeviceInformation();
                var maker = (info.SystemManufacturer ?? "").Trim();
                var name = (info.SystemProductName ?? "").Trim();
                if (name.Length == 0) return "PC";
                return name.StartsWith(maker, StringComparison.OrdinalIgnoreCase) ? name : maker + " " + name;
            }
            catch (Exception)
            {
                return Device.IsXbox ? "Xbox" : "PC";
            }
        }

        /// <summary>« 10.0.26100.4061 » (donné par Windows en un seul nombre).</summary>
        static string SystemVersion() =>
            ulong.TryParse(AnalyticsInfo.VersionInfo.DeviceFamilyVersion, out var v)
                ? (v >> 48) + "." + ((v >> 32) & 0xFFFF) + "." + ((v >> 16) & 0xFFFF) + "." + (v & 0xFFFF) : null;
    }
}
