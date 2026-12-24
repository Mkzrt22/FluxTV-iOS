using System;
using FluxTV.Core;
using FluxTV.Services;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;

namespace FluxTV.UI
{
    /// <summary>
    /// QR code vers la petite page que l'app sert au téléphone sur le réseau local (<see cref="PhoneLinkServer"/>), étapes à
    /// suivre et état : ajout de la source (écran de bienvenue), sauvegarde (<see cref="BackupScreen"/>). Un nouveau code à
    /// chaque ouverture ; <see cref="Stop"/> ferme la page.
    /// </summary>
    public sealed partial class PhoneScreen : UserControl
    {
        /// <summary>Adresse montrée sur les captures (aucune page ouverte en essai).</summary>
        const string TestUrl = "http://192.168.1.20:8765/K7P2QX";

        /// <summary>État affiché sous les étapes.</summary>
        public enum Step { Starting, Waiting, Working, Done, Failed, NoNetwork, CannotOpen, TooManyAttempts, Expired }

        readonly AppState app = AppState.Current;
        PhoneLinkPurpose purpose;
        PhoneLinkServer server;
        /// <summary>Change à chaque ouverture et fermeture : une page ouverte trop tard ne sert plus.</summary>
        int generation;
        DispatcherTimer helpTimer;

        /// <summary>Page ouverte, avant que son adresse soit affichée : de quoi répondre au téléphone.</summary>
        public event Action<PhoneLinkServer> Opened;
        /// <summary>Source envoyée par le téléphone (la page a pu être fermée depuis : <see cref="IsCurrent"/>).</summary>
        public event Action<PhoneLinkServer, Source> SourceReceived;
        /// <summary>« Retour ».</summary>
        public event Action BackRequested;

        public PhoneScreen()
        {
            InitializeComponent();
            if (!app.ConsoleTexts) FirstStep.Text = Tr.T("Connecte ton téléphone au même Wi-Fi que ton PC.", "Connect your phone to the same Wi-Fi as your PC.");
        }

        public void FocusDefault() => (RetryButton.Visibility == Visibility.Visible ? RetryButton : BackButton).Focus(FocusState.Keyboard);

        /// <summary>Cette page est celle que montre le QR code.</summary>
        public bool IsCurrent(PhoneLinkServer page) => page != null && page == server;

        void SetPurpose(PhoneLinkPurpose value)
        {
            purpose = value;
            if (value != PhoneLinkPurpose.Backup) return;
            Eyebrow.Text = Tr.T("SAUVEGARDE ET RESTAURATION", "BACKUP AND RESTORE");
            LastStep.Text = Tr.T("Télécharge la sauvegarde pour la garder, ou choisis un fichier à restaurer.", "Download the backup to keep it, or choose a file to restore.");
        }

        /// <summary>Captures d'écran : le QR code d'une adresse type, sans ouvrir de page (avec l'aide, si demandé).</summary>
        public void ShowForTest(PhoneLinkPurpose purpose, bool help = false)
        {
            SetPurpose(purpose);
            ShowAddress(TestUrl);
            Show(Step.Waiting);
            if (help) ShowHelp();
        }

        /// <summary>Ouvre la page du téléphone (un nouveau code à chaque fois) et affiche son QR code.</summary>
        public async void Start(PhoneLinkPurpose purpose)
        {
            Stop();
            SetPurpose(purpose);
            int mine = generation;
            Show(Step.Starting);
            PhoneLinkServer page = null;
            bool failed = false;
            try
            {
                page = await PhoneLinkServer.StartAsync(purpose);
            }
            catch (Exception ex)
            {
                failed = true;
                Journal.Write("Téléphone\u00A0: page impossible à ouvrir\u00A0: " + ex.Message);
            }
            // Retour, ou autre essai, pendant l'ouverture : cette page-là ne sert plus
            if (mine != generation)
            {
                page?.Stop();
                return;
            }
            if (page == null)
            {
                Show(failed ? Step.CannotOpen : Step.NoNetwork);
                return;
            }
            server = page;
            var dispatcher = Dispatcher;
            page.SourceReceived += s => _ = dispatcher.RunAsync(CoreDispatcherPriority.Normal, () => SourceReceived?.Invoke(page, s));
            page.Ended += reason => _ = dispatcher.RunAsync(CoreDispatcherPriority.Normal, () => OnEnded(page, reason));
            Opened?.Invoke(page);
            ShowAddress(page.Url);
            Show(Step.Waiting);
            // Toujours rien au bout de 45 secondes : la raison la plus courante est affichée
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(45) };
            timer.Tick += (sender, args) =>
            {
                timer.Stop();
                if (page == server && !page.Link.Visited && page.Link.State == PhoneLinkState.Waiting) ShowHelp();
            };
            helpTimer = timer;
            timer.Start();
        }

        /// <summary>
        /// Ferme la page du téléphone. Si la source vient d'être ajoutée depuis le téléphone, elle reste
        /// ouverte quelques secondes : le téléphone a le temps d'afficher « C'est fait ».
        /// </summary>
        public void Stop()
        {
            generation++;
            helpTimer?.Stop();
            helpTimer = null;
            var page = server;
            server = null;
            if (page == null) return;
            var state = page.Link.State;
            if (state == PhoneLinkState.Connecting || state == PhoneLinkState.Connected) page.StopAfter(TimeSpan.FromSeconds(12));
            else page.Stop();
        }

        void OnEnded(PhoneLinkServer page, PhoneLinkEnd reason)
        {
            if (page != server) return;
            server = null;
            bool focusInside = ReferenceEquals(FocusManager.GetFocusedElement(), BackButton);
            Show(reason == PhoneLinkEnd.TooManyAttempts ? Step.TooManyAttempts : Step.Expired);
            if (focusInside) RetryButton.Focus(FocusState.Keyboard);
        }

        void OnRetry(object sender, RoutedEventArgs e)
        {
            Start(purpose);
            BackButton.Focus(FocusState.Keyboard);
        }

        void OnBack(object sender, RoutedEventArgs e) => BackRequested?.Invoke();

        void ShowAddress(string url)
        {
            UrlText.Text = url;
            Qr.Show(url);
        }

        /// <summary>État de la page ; <paramref name="message"/> : ce qui se passe, ou l'erreur à corriger.</summary>
        public void Show(Step step, string message = null)
        {
            bool open = step == Step.Waiting || step == Step.Working || step == Step.Done || step == Step.Failed;
            bool working = step == Step.Starting || step == Step.Waiting || step == Step.Working;
            Ring.IsActive = working;
            Ring.Visibility = working ? Visibility.Visible : Visibility.Collapsed;
            RetryButton.Visibility = open || step == Step.Starting ? Visibility.Collapsed : Visibility.Visible;
            RetryButton.Content = step == Step.NoNetwork || step == Step.CannotOpen ? Tr.T("Réessayer", "Try again") : Tr.T("Nouveau QR code", "New QR code");
            // Page fermée : QR code estompé (plus personne ne le scanne), adresse masquée
            Qr.Visibility = step == Step.NoNetwork || step == Step.CannotOpen ? Visibility.Collapsed : Visibility.Visible;
            Qr.Opacity = open ? 1 : step == Step.Starting ? 0 : 0.18;
            Address.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            if (step != Step.Waiting) Help.Visibility = Visibility.Collapsed;
            Status.Foreground = step == Step.Failed || !open && !working ? Palette.Error : step == Step.Done ? Palette.Text : Palette.TextDim;
            Status.Text = message ?? TextOf(step);
        }

        string TextOf(Step step)
        {
            switch (step)
            {
                case Step.Starting:
                    return Tr.T("Préparation du QR code…", "Preparing the QR code…");
                case Step.NoNetwork:
                    return app.ConsoleTexts
                        ? Tr.T("Ta console n’est connectée à aucun réseau local. Branche-la en Wi-Fi ou par câble, puis réessaie.",
                               "Your console isn’t connected to a local network. Connect it with Wi-Fi or a cable, then try again.")
                        : Tr.T("Ton PC n’est connecté à aucun réseau local. Connecte-le en Wi-Fi ou par câble, puis réessaie.",
                               "Your PC isn’t connected to a local network. Connect it with Wi-Fi or a cable, then try again.");
                case Step.CannotOpen:
                    if (purpose == PhoneLinkPurpose.Backup)
                        return app.ConsoleTexts
                            ? Tr.T("La console n’a pas pu ouvrir la page pour le téléphone. Réessaie.", "The console couldn’t open the page for your phone. Try again.")
                            : Tr.T("Le PC n’a pas pu ouvrir la page pour le téléphone. Réessaie.", "The PC couldn’t open the page for your phone. Try again.");
                    return app.ConsoleTexts
                        ? Tr.T("La console n’a pas pu ouvrir la page pour le téléphone. Réessaie, ou ajoute ta source avec la manette.",
                               "The console couldn’t open the page for your phone. Try again, or add your source with the controller.")
                        : Tr.T("Le PC n’a pas pu ouvrir la page pour le téléphone. Réessaie, ou ajoute ta source au clavier.",
                               "The PC couldn’t open the page for your phone. Try again, or add your source with the keyboard.");
                case Step.TooManyAttempts:
                    return Tr.T("Page fermée\u00A0: trop d’essais avec un mauvais code. Affiche un nouveau QR code pour recommencer.",
                                "Page closed: too many tries with a wrong code. Show a new QR code to start again.");
                case Step.Expired:
                    return Tr.T("Page fermée au bout de 15 minutes. Affiche un nouveau QR code pour recommencer.",
                                "Page closed after 15 minutes. Show a new QR code to start again.");
                default:
                    return Tr.T("En attente de ton téléphone…", "Waiting for your phone…");
            }
        }

        void ShowHelp()
        {
            Help.Text = (app.ConsoleTexts
                            ? Tr.T("Le téléphone n’arrive pas à ouvrir la page\u00A0? Vérifie qu’il est sur le même Wi-Fi que la console, et pas en 4G ou 5G.",
                                   "Your phone can’t open the page? Make sure it’s on the same Wi-Fi as the console, not on 4G or 5G.")
                            : Tr.T("Le téléphone n’arrive pas à ouvrir la page\u00A0? Vérifie qu’il est sur le même Wi-Fi que le PC, et pas en 4G ou 5G.",
                                   "Your phone can’t open the page? Make sure it’s on the same Wi-Fi as the PC, not on 4G or 5G."))
                        + (Device.IsXbox ? "" : " " + Tr.T("Sur PC, le réseau Wi-Fi doit aussi être «\u00A0Privé\u00A0» dans les paramètres de Windows.",
                                                           "On a PC, the Wi-Fi network must also be set to “Private” in Windows settings."));
            Help.Visibility = Visibility.Visible;
        }
    }
}
