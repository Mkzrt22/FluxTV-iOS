using System;
using System.Collections.Generic;
using FluxTV.Core;
using FluxTV.Services;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace FluxTV.UI
{
    /// <summary>
    /// Fiche d'un programme du guide (<see cref="Modal"/>) : résumé en entier et ce qu'on peut en faire selon l'heure : regarder
    /// le direct, le reprendre au début, le revoir (replay), être prévenu avant son début. Elle se referme avant d'agir.
    /// </summary>
    public sealed partial class ProgrammeSheet : Modal
    {
        readonly AppState app = AppState.Current;
        readonly ProgrammeItem item;
        readonly Action<LiveChannel> watch;
        readonly Action closed;

        ProgrammeSheet(ProgrammeItem item, Action<LiveChannel> watch, Action closed)
        {
            this.item = item;
            this.watch = watch;
            this.closed = closed;
            InitializeComponent();
            Fill();
            SetScroller(Scroller, Texts, Fade, ScrollHint);
        }

        /// <summary>
        /// Affiche la fiche. <paramref name="watch"/> : ouvre la chaîne (la page connaît sa liste, pour zapper) ;
        /// <paramref name="closed"/> : fiche refermée, le focus est à remettre s'il n'a pas retrouvé sa place.
        /// </summary>
        public static void Show(ProgrammeItem item, Action<LiveChannel> watch, Action closed = null)
        {
            if (item?.Programme != null && item.Channel != null) new ProgrammeSheet(item, watch, closed).Open();
        }

        void Fill()
        {
            var now = DateTimeOffset.UtcNow;
            item.Refresh(now, app.Repo);
            var p = item.Programme;
            StateLine.Text = item.StateText.ToUpper(Tr.Culture);
            StateLine.Foreground = item.IsNow ? Palette.OnAir : item.IsPast && !item.CanReplay ? Palette.TextFaint : Palette.AccentBright;
            TitleText.Text = item.Title;
            var parts = new List<string> { item.Channel.Name };
            var day = GuideText.Day(p.Start, now);
            if (day.Length > 0) parts.Add(day);
            parts.Add(item.Range);
            parts.Add(item.IsNow ? Format.Remaining((p.Stop - now).TotalSeconds) : Format.Duration((p.Stop - p.Start).TotalSeconds));
            InfoText.Text = string.Join(" · ", parts);
            Progress.Value = item.Progress;
            Progress.Visibility = Shown(item.IsNow);
            DescText.Text = item.Desc.Length > 0 ? item.Desc : Tr.T("Pas de résumé pour ce programme.", "No summary for this programme.");
            NoteText.Visibility = Shown(item.IsPast && !item.CanReplay);
            WatchButton.Visibility = Shown(item.IsNow);
            ReplayButton.Visibility = Shown(item.CanReplay && !item.IsFuture);
            ReplayButton.Content = item.IsNow ? Tr.T("Depuis le début", "From the start") : Tr.T("Revoir", "Replay");
            // Un seul bouton mis en avant : le direct, sinon le replay
            if (item.IsNow) ReplayButton.Style = (Style)Application.Current.Resources["FluxButton"];
            RemindButton.Visibility = Shown(item.IsFuture);
            RemindButton.Content = item.HasReminder ? Tr.T("Annuler le rappel", "Cancel the reminder") : Tr.T("Me prévenir", "Remind me");
            ChannelButton.Visibility = Shown(!item.IsNow);
        }

        static Visibility Shown(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

        protected override void FocusFirst()
        {
            foreach (var b in new Button[] { WatchButton, ReplayButton, RemindButton, ChannelButton, CloseButton })
                if (Tv.FocusControl(b)) return;
        }

        protected override void OnClosed() => closed?.Invoke();

        void OnClose(object sender, RoutedEventArgs e) => Close();

        void OnWatch(object sender, RoutedEventArgs e)
        {
            Close();
            watch(item.Channel);
        }

        void OnRemind(object sender, RoutedEventArgs e)
        {
            app.ToggleReminder(item.Channel, item.Programme);
            Close();
        }

        void OnReplay(object sender, RoutedEventArgs e)
        {
            Close();
            if (!app.PlayReplay(item.Channel, item.Programme))
                app.Toast(item.IsNow ? Tr.T("Impossible de reprendre ce programme au début", "Couldn’t play this programme from the start")
                                     : Tr.T("Pas de replay pour ce programme", "No replay for this programme"));
        }
    }
}
