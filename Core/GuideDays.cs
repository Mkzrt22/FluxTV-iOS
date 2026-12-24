using System;
using System.Collections.Generic;

namespace FluxTV.Core
{
    /// <summary>Programme d'une chaîne rangé par jour (jours de l'appareil), pour l'écran qui les montre un par un.</summary>
    public static class GuideDays
    {
        /// <summary>La page d'aujourd'hui va au moins 6 h avant et après maintenant : la soirée ne s'arrête pas à minuit.</summary>
        const int AroundHours = 6;

        /// <summary>
        /// Jours où un programme commence, dans l'ordre ; aujourd'hui y est toujours. Sans replay, les jours passés n'y sont
        /// pas : il n'y a rien à y revoir.
        /// </summary>
        public static List<DateTime> Of(List<Programme> list, bool replay, DateTimeOffset now)
        {
            var today = Day(now);
            var days = new SortedSet<DateTime> { today };
            if (list != null)
                foreach (var p in list)
                {
                    var day = Day(p.Start);
                    if (day >= today || replay) days.Add(day);
                }
            return new List<DateTime>(days);
        }

        /// <summary>Programmes d'un jour, de minuit à minuit (celui à cheval sur minuit est aux deux jours).</summary>
        public static List<Programme> On(List<Programme> list, DateTime day, DateTimeOffset now)
        {
            var from = Repository.Midnight(day);
            var to = Repository.Midnight(day.AddDays(1));
            if (day.Date == Day(now))
            {
                if (now.AddHours(-AroundHours) < from) from = now.AddHours(-AroundHours);
                if (now.AddHours(AroundHours) > to) to = now.AddHours(AroundHours);
            }
            return Programme.Window(list, from, to);
        }

        /// <summary>Place du programme à cette heure ; sinon du prochain, sinon du dernier (-1 si la liste est vide).</summary>
        public static int IndexAt(List<Programme> list, DateTimeOffset at)
        {
            if (list == null || list.Count == 0) return -1;
            for (int i = 0; i < list.Count; i++)
                if (list[i].Stop > at) return i;
            return list.Count - 1;
        }

        /// <summary>Même heure, un autre jour (heure de l'appareil, changement d'heure compris).</summary>
        public static DateTimeOffset SameTime(DateTimeOffset at, DateTime day) =>
            new DateTimeOffset(DateTime.SpecifyKind(day.Date + at.ToLocalTime().TimeOfDay, DateTimeKind.Local));

        /// <summary>Jour d'un moment, à l'heure de l'appareil.</summary>
        public static DateTime Day(DateTimeOffset at) => at.ToLocalTime().Date;
    }
}
