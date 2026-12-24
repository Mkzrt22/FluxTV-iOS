using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace FluxTV.Core
{
    /// <summary>Rappel d'un programme à venir (« Me prévenir ») : sa chaîne, son titre, ses heures.</summary>
    public sealed class Reminder
    {
        public ContentRef Channel { get; }
        public string Title { get; }
        public DateTimeOffset Start { get; }
        public DateTimeOffset Stop { get; }

        public Reminder(ContentRef channel, string title, DateTimeOffset start, DateTimeOffset stop)
        {
            Channel = channel ?? throw new ArgumentNullException(nameof(channel));
            Title = title ?? "";
            Start = start;
            Stop = stop;
        }

        /// <summary>« live:12@1709670600 » : la chaîne et le début, comme dans les autres apps FluxTV.</summary>
        public string Id => Channel.Id + "@" + Start.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

        /// <summary>Moment où le rappel paraît : une minute avant le début.</summary>
        public DateTimeOffset At => Start.AddSeconds(-LibraryData.ReminderLeadSeconds);

        internal bool Is(string channelId, DateTimeOffset start) => Start == start && Channel.Id == channelId;

        internal string ToJson(Func<ContentRef, string> channel) =>
            "{\"channel\":" + channel(Channel) + ",\"title\":" + Json.Quote(Title)
            + ",\"start\":" + Start.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)
            + ",\"stop\":" + Stop.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture) + "}";

        /// <summary>Rappel relu ; null s'il est incomplet.</summary>
        internal static Reminder From(Dictionary<string, object> o, Func<Dictionary<string, object>, ContentRef> channel)
        {
            var c = o.Obj("channel") is Dictionary<string, object> saved ? channel(saved) : null;
            var start = o.UnixDate("start");
            var stop = o.UnixDate("stop");
            return c == null || start == null || stop == null ? null : new Reminder(c, o.Str("title"), start.Value, stop.Value);
        }
    }

    /// <summary>Rappels de la source en place, rangés par heure (enregistrés et gardés par source comme les favoris).</summary>
    public sealed partial class LibraryData
    {
        public const int RemindersMax = 50;
        public const int ReminderLeadSeconds = 60;
        /// <summary>Un rappel manqué (app en veille) paraît encore si le programme a commencé depuis moins de 5 minutes.</summary>
        const int ReminderLateSeconds = 300;

        public List<Reminder> Reminders = new List<Reminder>();

        public bool HasReminder(string channelId, DateTimeOffset start)
        {
            foreach (var r in Reminders)
                if (r.Is(channelId, start)) return true;
            return false;
        }

        /// <summary>Ajoute un rappel ; faux : programme déjà commencé, rappel déjà là, ou plus de place.</summary>
        public bool AddReminder(Reminder r, DateTimeOffset now)
        {
            PurgeReminders(now);
            if (r.Start <= now || Reminders.Count >= RemindersMax || HasReminder(r.Channel.Id, r.Start)) return false;
            Reminders.Add(r);
            Reminders = Reminders.OrderBy(x => x.Start).ThenBy(x => x.Id, StringComparer.Ordinal).ToList();
            return true;
        }

        public bool RemoveReminder(string channelId, DateTimeOffset start) => Reminders.RemoveAll(r => r.Is(channelId, start)) > 0;

        /// <summary>Oublie les programmes finis.</summary>
        public void PurgeReminders(DateTimeOffset now) => Reminders.RemoveAll(r => r.Stop <= now);

        /// <summary>
        /// Rappels à montrer maintenant : programmes qui commencent dans la minute, ou qui ont commencé il y a peu et durent encore.
        /// </summary>
        public List<Reminder> DueReminders(DateTimeOffset now) =>
            Reminders.Where(r => r.At <= now && now < r.Stop && now < r.Start.AddSeconds(ReminderLateSeconds)).ToList();
    }
}
