using System;
using System.Collections.Generic;
using System.Linq;
using FluxTV.Core;

namespace FluxTV.Tests
{
    /// <summary>1.7 : rappels de programmes (mêmes règles que les apps iPhone et Android), gardés par source.</summary>
    public static partial class CoreTests
    {
        static readonly DateTimeOffset RemindersNow = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());

        static Reminder Soon(double minutes, string title = "Film", string channel = "live:1") => new Reminder(
            new ContentRef { Id = channel, Kind = ContentKind.Live, Name = "TF1", Num = 1, CategoryId = "10" }, title,
            RemindersNow.AddMinutes(minutes), RemindersNow.AddMinutes(minutes + 90));

        public static void TestReminders()
        {
            var lib = new LibraryData();
            Assert.True(lib.AddReminder(Soon(120), RemindersNow), "ajouté");
            Assert.False(lib.AddReminder(Soon(120), RemindersNow), "déjà là");
            Assert.False(lib.AddReminder(Soon(-10), RemindersNow), "déjà commencé");
            Assert.True(lib.AddReminder(Soon(30, "Avant"), RemindersNow), "un autre, plus tôt");
            Assert.Seq(new[] { "Avant", "Film" }, lib.Reminders.Select(r => r.Title), "rangés par heure");
            Assert.Equal("live:1@" + RemindersNow.AddMinutes(30).ToUnixTimeSeconds(), lib.Reminders[0].Id, "identifiant commun aux apps");

            List<string> Due(double minutes) => lib.DueReminders(RemindersNow.AddMinutes(minutes)).Select(r => r.Title).ToList();
            Assert.Equal(0, Due(28).Count, "pas encore");
            Assert.Seq(new[] { "Avant" }, Due(29), "une minute avant");
            Assert.Seq(new[] { "Avant" }, Due(34), "commencé il y a peu");
            Assert.Equal(0, Due(36).Count, "commencé depuis trop longtemps");

            Assert.True(lib.HasReminder("live:1", RemindersNow.AddMinutes(120)) && !lib.HasReminder("live:2", RemindersNow.AddMinutes(120)), "sa chaîne et son heure");
            Assert.True(lib.RemoveReminder("live:1", RemindersNow.AddMinutes(120)) && !lib.RemoveReminder("live:1", RemindersNow.AddMinutes(120)), "annulé une fois");
            lib.AddReminder(Soon(300, "Plus tard"), RemindersNow);
            lib.PurgeReminders(RemindersNow.AddMinutes(121));
            Assert.Seq(new[] { "Plus tard" }, lib.Reminders.Select(r => r.Title), "les programmes finis sont oubliés");

            for (int i = 0; i < 60; i++) lib.AddReminder(Soon(400 + i), RemindersNow);
            Assert.Equal(LibraryData.RemindersMax, lib.Reminders.Count, "50 au plus");
        }

        /// <summary>Enregistrés, propres à leur source ; un fichier de la 1.6 n'en a pas et reste lisible.</summary>
        public static void TestRemindersPerSource()
        {
            var lib = new LibraryData();
            lib.UseSource("a");
            lib.AddReminder(Soon(60, "Chez A"), RemindersNow);
            lib = LibraryData.FromJson(lib.ToJson());
            Assert.Seq(new[] { "Chez A" }, lib.Reminders.Select(r => r.Title), "relu");
            var read = lib.Reminders[0];
            Assert.True(read.Start == RemindersNow.AddMinutes(60) && read.Stop == RemindersNow.AddMinutes(150), "heures relues");
            Assert.True(read.Channel.Name == "TF1" && read.Channel.Num == 1 && read.Channel.CategoryId == "10", "chaîne relue");
            lib.UseSource("b");
            Assert.Equal(0, lib.Reminders.Count, "rien d'une autre source");
            lib.AddReminder(Soon(90, "Chez B"), RemindersNow);
            lib = LibraryData.FromJson(lib.ToJson());
            lib.UseSource("a");
            Assert.Seq(new[] { "Chez A" }, lib.Reminders.Select(r => r.Title), "de retour avec sa source");
            Assert.False(new LibraryData().ToJson().Contains("reminders"), "rien d'écrit sans rappel");
            Assert.Equal(0, LibraryData.FromJson("{\"favorites\":[],\"reminders\":[{\"title\":\"sans chaîne\",\"start\":1,\"stop\":2},3]}").Reminders.Count, "rappel abîmé ignoré");

            // Essais de la démonstration rangés avec elle, pas chez la première vraie source
            var old = LibraryData.FromJson("{\"favorites\":[]}");
            old.AddReminder(Soon(60, "Démo", Demo.Channels[0].Id), RemindersNow);
            old.AddReminder(Soon(61, "Vrai"), RemindersNow);
            old.UseSource("a");
            Assert.Seq(new[] { "Vrai" }, old.Reminders.Select(r => r.Title), "la démonstration à part");
        }
    }
}
