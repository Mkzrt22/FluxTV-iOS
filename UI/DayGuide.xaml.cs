using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using FluxTV.Core;
using FluxTV.Services;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;

namespace FluxTV.UI
{
    /// <summary>
    /// Programme d'une chaîne, un jour à la fois : jours passés que le fournisseur garde en replay (↺), aujourd'hui, jours suivants.
    /// Panneau posé par-dessus une page (Direct, guide), qui l'ouvre (<see cref="Open"/>), lui passe les touches
    /// (<see cref="HandleKey"/>) et reprend le focus à sa fermeture (<see cref="Closed"/>). ⬅➡ (ou LB/RB) changent de jour, Ⓐ
    /// regarde, revoit ou montre la fiche d'un programme, ☰ sa fiche, Ⓧ ou Ⓑ referment.
    /// </summary>
    public sealed partial class DayGuide : UserControl
    {
        readonly AppState app = AppState.Current;
        readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        /// <summary>Programmes connus, tous jours confondus ; jours à montrer ; lignes du jour montré.</summary>
        List<Programme> programmes = new List<Programme>();
        List<DateTime> days = new List<DateTime>();
        List<ProgrammeItem> items = new List<ProgrammeItem>();
        DateTime day, today;
        /// <summary>Heure visée par le focus : gardée d'un jour à l'autre, et quand la liste est refaite.</summary>
        DateTimeOffset wanted;
        CancellationTokenSource cancel;

        public DayGuide()
        {
            InitializeComponent();
            tick.Tick += (s, e) => OnTick();
            GotFocus += (s, e) =>
            {
                if (Focused is ProgrammeItem p && (wanted < p.Start || wanted >= p.Stop)) wanted = p.Start;
                UpdateHints();
            };
        }

        /// <summary>Refermé (<see cref="Channel"/> encore connue) ; vrai : la page reprend le focus.</summary>
        public event Action<bool> Closed;
        /// <summary>Chaîne à regarder en direct (le panneau est déjà refermé).</summary>
        public event Action<LiveChannel> Watch;

        public bool IsOpen { get; private set; }

        /// <summary>Chaîne montrée (null : fermé).</summary>
        public LiveChannel Channel { get; private set; }

        bool Loading => cancel != null;

        ProgrammeItem Focused => Tv.FocusedItem(Rows) as ProgrammeItem;

        bool HasFocus => Tv.IsInside(FocusManager.GetFocusedElement() as DependencyObject, this);

        // ───────────────────────────── Ouverture ─────────────────────────────

        /// <summary>
        /// Ouvre le programme d'une chaîne, sur le programme en cours (ou celui de l'heure <paramref name="at"/>). La journée déjà
        /// en mémoire s'affiche tout de suite, les autres jours arrivent ensuite.
        /// </summary>
        public async void Open(LiveChannel ch, DateTimeOffset? at = null)
        {
            if (ch == null) return;
            cancel?.Cancel();
            var loading = new CancellationTokenSource();
            cancel = loading;
            var repo = app.Repo;
            Channel = ch;
            IsOpen = true;
            wanted = at ?? DateTimeOffset.UtcNow;
            day = GuideDays.Day(wanted);
            items = new List<ProgrammeItem>();
            Rows.ItemsSource = null;
            ChannelName.Text = ch.Name;
            ChannelInfo.Text = InfoOf(ch);
            Visibility = Visibility.Visible;
            UpdateLayout();
            TakeFocus();
            Show(repo?.KnownDays(ch) ?? new List<Programme>());
            if (!HasFocus) FocusCurrent();
            tick.Start();
            List<Programme> all;
            try
            {
                all = repo == null ? new List<Programme>() : await repo.DaysAsync(ch, loading.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            finally
            {
                if (ReferenceEquals(cancel, loading)) cancel = null;
                loading.Dispose();
            }
            if (IsOpen && ReferenceEquals(Channel, ch)) Show(all);
        }

        /// <summary>Referme le panneau ; la page reprend le focus si <paramref name="focus"/>.</summary>
        public void Close(bool focus = true)
        {
            if (!IsOpen) return;
            IsOpen = false;
            tick.Stop();
            cancel?.Cancel();
            cancel = null;
            Closed?.Invoke(focus);
            Channel = null;
            Visibility = Visibility.Collapsed;
            Rows.ItemsSource = null;
            items = new List<ProgrammeItem>();
            programmes = new List<Programme>();
            MoreRing.IsActive = StateRing.IsActive = false;
        }

        /// <summary>« N° 2 · Cinéma · ↺ Replay 7 jours ».</summary>
        string InfoOf(LiveChannel ch)
        {
            var parts = new List<string>();
            if (ch.Num > 0) parts.Add(Tr.T("N° ", "Ch. ") + ch.Num);
            var category = app.CategoryName(ch.CategoryId);
            if (!string.IsNullOrEmpty(category)) parts.Add(category);
            if (app.Repo?.HasReplay(ch) == true)
                parts.Add("↺ " + Tr.T("Replay ", "Replay ") + Format.Count(ch.ReplayDays, "jour", "jours", "day", "days", "dia", "dias"));
            return string.Join(" · ", parts);
        }

        // ───────────────────────────── Jours ─────────────────────────────

        /// <summary>
        /// Programmes connus : d'abord la journée en mémoire, puis tous les jours. Le jour montré et le focus restent ; un jour
        /// demandé qui n'existe pas laisse place à aujourd'hui, une fois tout arrivé.
        /// </summary>
        void Show(List<Programme> list)
        {
            var now = DateTimeOffset.UtcNow;
            programmes = list;
            today = GuideDays.Day(now);
            days = GuideDays.Of(list, app.Repo?.HasReplay(Channel) == true, now);
            if (!days.Contains(day) && !Loading) day = today;
            ShowDay();
        }

        void ShowDay()
        {
            var now = DateTimeOffset.UtcNow;
            var hadFocus = HasFocus;
            var list = days.Contains(day) ? GuideDays.On(programmes, day, now) : new List<Programme>();
            if (Same(list))
            {
                // Même journée (les autres jours viennent d'arriver) : les lignes et le focus ne bougent pas, les résumés sont entiers
                for (int i = 0; i < list.Count; i++) items[i].Programme = list[i];
            }
            else
            {
                if (hadFocus) TakeFocus();
                items = list.Select(p => new ProgrammeItem(Channel, p, p.Start, p.Stop) { PageDay = day }).ToList();
                foreach (var p in items) p.Refresh(now, app.Repo);
                Rows.ItemsSource = items;
            }
            var at = days.IndexOf(day);
            DayText.Text = GuideText.LongDay(Repository.Midnight(day), now);
            SetDayButton(BeforeButton, at > 0 ? "‹  " + DayName(days[at - 1], now) : null);
            SetDayButton(AfterButton, at >= 0 && at < days.Count - 1 ? DayName(days[at + 1], now) + "  ›" : null);
            DayBar.Visibility = programmes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            ShowState();
            if (hadFocus) FocusCurrent();
        }

        static string DayName(DateTime d, DateTimeOffset now) => GuideText.DayOrToday(Repository.Midnight(d), now);

        static void SetDayButton(Button b, string text)
        {
            b.Content = text;
            b.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>Les lignes affichées montrent déjà ces programmes (un résumé peut s'être allongé).</summary>
        bool Same(List<Programme> list)
        {
            if (items.Count != list.Count || list.Count == 0 || items[0].PageDay != day) return false;
            for (int i = 0; i < list.Count; i++)
            {
                Programme a = items[i].Programme, b = list[i];
                if (a.Start != b.Start || a.Stop != b.Stop || a.Title != b.Title || a.Archive != b.Archive) return false;
            }
            return true;
        }

        /// <summary>Anneaux d'attente ; sans ligne : en chargement, jour vide, ou pourquoi la chaîne n'a pas de programme.</summary>
        void ShowState()
        {
            var empty = items.Count == 0;
            MoreRing.IsActive = Loading && !empty;
            State.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            StateRing.IsActive = empty && Loading;
            StateRing.Visibility = Loading ? Visibility.Visible : Visibility.Collapsed;
            if (!empty) return;
            StateText.Text = Loading ? Tr.T("Chargement du programme…", "Loading schedule…")
                : programmes.Count > 0 ? Tr.T("Pas de programme ce jour-là.", "No schedule for this day.")
                : GuideText.MissingDetail(app.Repo?.GuideGapOf(Channel) ?? GuideGap.Unavailable, app.Repo?.LastGuideError, true);
        }

        /// <summary>⬅➡ ou LB/RB : jour d'avant ou d'après, à la même heure (aujourd'hui : le programme en cours).</summary>
        void MoveDay(int delta)
        {
            var i = days.IndexOf(day) + delta;
            if (i < 0 || i >= days.Count) return;
            day = days[i];
            wanted = day == today ? DateTimeOffset.UtcNow : GuideDays.SameTime(wanted, day);
            ShowDay();
        }

        void OnBefore(object sender, RoutedEventArgs e) => MoveDay(-1);

        void OnAfter(object sender, RoutedEventArgs e) => MoveDay(1);

        /// <summary>En cours, passé (replay), à venir remis à l'heure ; après minuit, les jours changent de nom.</summary>
        void OnTick()
        {
            var now = DateTimeOffset.UtcNow;
            if (GuideDays.Day(now) != today) Show(programmes);
            foreach (var p in items) p.Refresh(now, app.Repo);
            UpdateHints();
        }

        // ───────────────────────────── Focus et manette ─────────────────────────────

        /// <summary>Le panneau lui-même garde le focus tant qu'il n'a pas de ligne à montrer.</summary>
        void TakeFocus()
        {
            IsTabStop = true;
            Focus(FocusState.Programmatic);
        }

        /// <summary>Focus sur le programme de l'heure visée, avec le précédent visible au-dessus.</summary>
        public void FocusCurrent()
        {
            if (!IsOpen || Modal.IsAnyOpen) return;
            var index = GuideDays.IndexAt(items.Select(p => p.Programme).ToList(), wanted);
            if (index < 0)
            {
                TakeFocus();
                UpdateHints();
                return;
            }
            var target = items[index];
            if (ReferenceEquals(Focused, target)) return;
            Rows.ScrollIntoView(items[Math.Max(0, index - 1)], ScrollIntoViewAlignment.Leading);
            Rows.UpdateLayout();
            FocusItem(target);
        }

        async void FocusItem(ProgrammeItem target)
        {
            if (await Tv.FocusItemAsync(Rows, target)) IsTabStop = false;
        }

        /// <summary>
        /// Touches de la page quand le panneau est ouvert (avant tout le reste) : ⬅➡ et LB/RB changent de jour, ☰ montre la fiche
        /// du programme, Ⓧ referme ; Ⓑ est laissé au retour du système. Focus resté derrière : rien d'autre ne répond.
        /// </summary>
        public void HandleKey(KeyRoutedEventArgs e)
        {
            var k = e.Key;
            var before = Keys.IsLeft(k) || Keys.IsPreviousPage(k);
            var after = Keys.IsRight(k) || Keys.IsNextPage(k);
            var known = before || after || Keys.IsX(k) || Keys.IsMenu(k) || Keys.IsFavorite(k);
            if (!known)
            {
                if (k != VirtualKey.GamepadB && k != VirtualKey.Escape && !HasFocus) e.Handled = true;
                return;
            }
            e.Handled = true;
            // Touche maintenue : un jour à la fois
            if (e.KeyStatus.WasKeyDown) return;
            if (before || after) MoveDay(after ? 1 : -1);
            else if (Keys.IsX(k)) Close();
            else if (Keys.IsMenu(k)) ShowSheet(Focused);
        }

        /// <summary>
        /// Ⓐ : programme en cours → le direct ; passé et gardé → son replay (le panneau reste, pour en choisir un autre au retour) ;
        /// sinon → sa fiche.
        /// </summary>
        void OnItemClick(object sender, ItemClickEventArgs e)
        {
            if (!(e.ClickedItem is ProgrammeItem p)) return;
            p.Refresh(DateTimeOffset.UtcNow, app.Repo);
            if (p.IsNow) WatchChannel(p.Channel);
            else if (!p.IsPast || !p.CanReplay || !app.PlayReplay(p.Channel, p.Programme)) ShowSheet(p);
        }

        void ShowSheet(ProgrammeItem p)
        {
            if (p == null) return;
            wanted = p.Start;
            ProgrammeSheet.Show(p, WatchChannel, () =>
            {
                // Rappel posé ou annulé
                p.Refresh(DateTimeOffset.UtcNow, app.Repo);
                FocusCurrent();
            });
        }

        void WatchChannel(LiveChannel ch)
        {
            Close();
            Watch?.Invoke(ch);
        }

        void OnOutsideTapped(object sender, TappedRoutedEventArgs e)
        {
            e.Handled = true;
            Close();
        }

        /// <summary>Captures automatiques : le lendemain, ou la fiche du programme en cours (du premier, un autre jour).</summary>
        public void ShowForTest(bool details)
        {
            if (details) ShowSheet(items.FirstOrDefault(p => p.IsNow) ?? items.FirstOrDefault());
            else MoveDay(1);
        }

        void UpdateHints()
        {
            var p = Focused;
            var watch = p != null && p.IsNow;
            var replay = p != null && p.IsPast && p.CanReplay;
            OpenHint.Visibility = p == null ? Visibility.Collapsed : Visibility.Visible;
            OpenHint.Text = watch ? Tr.T("Regarder", "Watch") : replay ? Tr.T("Revoir", "Replay") : Tr.T("Détails", "Details");
            DetailHint.Visibility = watch || replay ? Visibility.Visible : Visibility.Collapsed;
            DayHint.Visibility = days.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
