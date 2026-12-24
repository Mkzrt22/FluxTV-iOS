using System;
using System.Threading.Tasks;
using FluxTV.Core;
using FluxTV.Services;
using Windows.UI.Core;

namespace FluxTV.UI
{
    /// <summary>
    /// Réglages, « Avec mon téléphone » : QR code vers la page où le téléphone télécharge une sauvegarde, ou en renvoie une à
    /// restaurer. La page se ferme avec cet écran.
    /// </summary>
    public sealed partial class BackupScreen : Modal
    {
        readonly AppState app = AppState.Current;
        readonly CoreDispatcher dispatcher;

        BackupScreen()
        {
            InitializeComponent();
            dispatcher = Dispatcher;
            Phone.Opened += OnPage;
            Phone.BackRequested += Close;
        }

        /// <summary>Ouvre l'écran ; <paramref name="test"/> : capture d'écran, sans ouvrir de page sur le réseau.</summary>
        public static void Show(bool test = false)
        {
            var screen = new BackupScreen();
            if (!screen.Open()) return;
            if (test) screen.Phone.ShowForTest(PhoneLinkPurpose.Backup);
            else screen.Phone.Start(PhoneLinkPurpose.Backup);
        }

        protected override void FocusFirst() => Phone.FocusDefault();

        protected override void OnClosed() => Phone.Stop();

        void OnPage(PhoneLinkServer page)
        {
            page.Link.Export = () => OnScreen(() =>
            {
                var file = app.MakeBackup();
                Report(page, true, Tr.T("Sauvegarde envoyée sur ton téléphone.", "Backup sent to your phone."));
                return Task.FromResult(file);
            });
            page.Link.Restore = file => OnScreen(async () =>
            {
                var count = await app.RestoreBackupAsync(file);
                Report(page, count > 0, count > 0 ? Tr.T("Sauvegarde restaurée depuis ton téléphone.", "Backup restored from your phone.") : Backup.Result(count));
                return count;
            });
        }

        void Report(PhoneLinkServer page, bool done, string message)
        {
            if (Phone.IsCurrent(page)) Phone.Show(done ? PhoneScreen.Step.Done : PhoneScreen.Step.Failed, message);
        }

        /// <summary>Demande du téléphone, reçue hors du fil de l'interface : faite sur ce fil. Valeur vide si elle échoue.</summary>
        Task<T> OnScreen<T>(Func<Task<T>> work)
        {
            var done = new TaskCompletionSource<T>();
            _ = dispatcher.RunAsync(CoreDispatcherPriority.Normal, async () =>
            {
                try
                {
                    done.TrySetResult(await work());
                }
                catch (Exception ex)
                {
                    Journal.Write("Sauvegarde : " + ex.GetType().Name);
                    done.TrySetResult(default);
                }
            });
            return done.Task;
        }
    }
}
