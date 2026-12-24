using System;
using System.Collections.Generic;
using System.Linq;
using FluxTV.Core;
using FluxTV.UI;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace FluxTV.Services
{
    /// <summary>
    /// Rappels de programmes quand FluxTV n'est pas à l'écran : notifications de Windows, préparées sur ce PC quand l'app passe
    /// en arrière-plan et retirées à son retour (elle montre alors les siens). La Xbox n'en affiche pas pour les apps : là, un
    /// rappel ne paraît que si FluxTV est ouvert.
    /// </summary>
    static class Notices
    {
        const string Launch = "rappel:";

        /// <summary>Cet appareil peut prévenir même si FluxTV est fermé (notifications permises à l'app).</summary>
        public static bool Available
        {
            get
            {
                if (Device.IsXbox) return false;
                try { return ToastNotificationManager.CreateToastNotifier().Setting == NotificationSetting.Enabled; }
                catch (Exception) { return false; }
            }
        }

        /// <summary>Prépare une notification par rappel, à la place des précédentes.</summary>
        public static void Schedule(IEnumerable<Reminder> reminders)
        {
            if (!Available) return;
            Clear();
            try
            {
                var notifier = ToastNotificationManager.CreateToastNotifier();
                foreach (var r in reminders.Where(r => r.At > DateTimeOffset.UtcNow.AddSeconds(5)))
                    notifier.AddToSchedule(new ScheduledToastNotification(Content(r), r.At) { ExpirationTime = r.Stop });
            }
            catch (Exception e) { Journal.Write("Rappels non préparés : " + e.Message); }
        }

        /// <summary>App à l'écran : plus rien de prévu ni d'affiché dans Windows.</summary>
        public static void Clear()
        {
            if (Device.IsXbox) return;
            try
            {
                var notifier = ToastNotificationManager.CreateToastNotifier();
                foreach (var planned in notifier.GetScheduledToastNotifications()) notifier.RemoveFromSchedule(planned);
                ToastNotificationManager.History.Clear();
            }
            catch (Exception) { }
        }

        /// <summary>Chaîne à ouvrir quand une notification est touchée (null : ce n'en est pas une de rappel).</summary>
        public static string ChannelOf(string arguments) =>
            arguments != null && arguments.StartsWith(Launch, StringComparison.Ordinal) ? arguments.Substring(Launch.Length) : null;

        static XmlDocument Content(Reminder r)
        {
            var hour = Format.Hour(r.Start);
            var doc = new XmlDocument();
            var toast = doc.CreateElement("toast");
            toast.SetAttribute("launch", Launch + r.Channel.Id);
            doc.AppendChild(toast);
            var visual = doc.CreateElement("visual");
            toast.AppendChild(visual);
            var binding = doc.CreateElement("binding");
            binding.SetAttribute("template", "ToastGeneric");
            visual.AppendChild(binding);
            foreach (var line in new[] { r.Title, Tr.T("À " + hour + " sur " + r.Channel.Name, "At " + hour + " on " + r.Channel.Name, "Às " + hour + " em " + r.Channel.Name) })
            {
                var text = doc.CreateElement("text");
                text.AppendChild(doc.CreateTextNode(line));
                binding.AppendChild(text);
            }
            return doc;
        }
    }
}
