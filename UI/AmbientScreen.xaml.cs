using System;
using System.Collections.Generic;
using FluxTV.Core;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media.Animation;

namespace FluxTV.UI
{
    /// <summary>
    /// Écran d'ambiance, après 5 minutes sans rien toucher sur l'accueil (<see cref="Ambience"/>) : les affiches de l'accueil se
    /// suivent en fondu lent, avec l'heure et la date. L'affiche et l'heure changent de côté toutes les minutes : rien ne marque
    /// l'écran. Une touche, la souris ou un doigt en sort, sans rien faire d'autre : l'appui reste pour cet écran jusqu'à ce
    /// qu'il soit relâché.
    /// </summary>
    public sealed partial class AmbientScreen : Modal
    {
        const int SlideSeconds = 12;

        static AmbientScreen current;

        readonly List<(string Image, string Title)> slides;
        readonly Action closed;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        /// <summary>Affiche visible, et celle qui se charge pour la remplacer.</summary>
        RemoteImage front, back;
        int index = -1, seconds, minute = -1;
        /// <summary>Sortie demandée, puis écran effacé.</summary>
        bool leaving, faded;
        /// <summary>Dernier signe de la touche encore enfoncée ; null : aucune.</summary>
        DateTime? heldAt;

        AmbientScreen(List<(string Image, string Title)> slides, Action closed)
        {
            InitializeComponent();
            this.slides = slides;
            this.closed = closed;
            // L'écran lui-même a le focus : toutes les touches sont pour lui
            IsTabStop = true;
            UseSystemFocusVisuals = false;
            AutomationProperties.SetName(this, Tr.T("Écran d’ambiance", "Ambient screen"));
            front = PictureA;
            back = PictureB;
            PictureA.Opened += OnPictureOpened;
            PictureB.Opened += OnPictureOpened;
            AddHandler(KeyDownEvent, new KeyEventHandler(OnAnyKeyDown), true);
            AddHandler(KeyUpEvent, new KeyEventHandler(OnAnyKeyUp), true);
            timer.Tick += (s, e) => Tick();
        }

        public static bool IsOpen => current != null;

        /// <summary>Affiche l'écran (sans affiche : l'heure seule). <paramref name="closed"/> : après sa fermeture.</summary>
        public static void Show(List<(string Image, string Title)> slides, Action closed)
        {
            var screen = new AmbientScreen(slides, closed);
            if (!screen.Open()) return;
            current = screen;
            screen.Tick();
            screen.timer.Start();
        }

        /// <summary>Une touche, la souris ou un doigt : il s'efface.</summary>
        public static void Wake() => current?.Leave();

        /// <summary>Il laisse la place tout de suite (un rappel arrive).</summary>
        public static void CloseNow() => current?.Close();

        protected override void Animate() => Fade(Root, 1, 0.9);

        protected override void FocusFirst() => Focus(FocusState.Programmatic);

        protected override void OnBack() => Leave();

        protected override void OnClosed()
        {
            timer.Stop();
            current = null;
            PictureA.Url = null;
            PictureB.Url = null;
            closed?.Invoke();
        }

        void Tick()
        {
            if (leaving)
            {
                // Touche dont le relâchement n'est jamais arrivé (manette éteinte)
                if (faded && heldAt is DateTime at && DateTime.UtcNow - at > TimeSpan.FromSeconds(1)) Close();
                return;
            }
            var now = DateTimeOffset.Now;
            if (now.Minute != minute)
            {
                ClockText.Text = Format.Hour(now);
                // « 10:48 AM » : un peu plus petit, sur une ligne
                ClockText.FontSize = ClockText.Text.Length > 5 ? 72 : 84;
                DateText.Text = Format.WeekDay(now);
                if (minute >= 0) SwapSides(now.Minute);
                minute = now.Minute;
            }
            if (seconds++ % SlideSeconds == 0) NextPicture();
        }

        // ───────────────────────────── Affiches ─────────────────────────────

        void NextPicture()
        {
            if (slides.Count == 0 || (slides.Count == 1 && index == 0)) return;
            index = (index + 1) % slides.Count;
            // Vidée d'abord : la même adresse qu'avant (deux affiches en tout) se recharge aussi
            back.Url = null;
            back.Url = slides[index].Image;
        }

        /// <summary>Image prête : elle apparaît pendant que l'autre s'efface. Illisible, elle ne vient jamais ici : l'autre reste.</summary>
        void OnPictureOpened(RemoteImage image, int width, int height)
        {
            if (leaving || !ReferenceEquals(image, back)) return;
            var (w, h) = Ambience.Fit(width, height, 380, 420);
            image.Width = w;
            image.Height = h;
            Fade(image, 1, 1.8);
            Fade(front, 0, 1.8);
            back = front;
            front = image;
            var title = slides[index].Title ?? "";
            Fade(TitleText, 0, 0.7, () =>
            {
                TitleText.Text = title;
                Fade(TitleText, 1, 0.9);
            });
        }

        /// <summary>L'affiche et l'heure échangent leurs places, l'heure un peu plus haut ou plus bas qu'avant.</summary>
        void SwapSides(int shift) => Fade(Scene, 0, 0.7, () =>
        {
            var posterLeft = Grid.GetColumn(Posters) == 0;
            Grid.SetColumn(Posters, posterLeft ? 1 : 0);
            Grid.SetColumn(Info, posterLeft ? 0 : 1);
            InfoShift.Y = shift * 17 % 49 - 24;
            Fade(Scene, 1, 0.9);
        });

        static void Fade(UIElement on, double to, double seconds, Action then = null)
        {
            var fade = new DoubleAnimation { To = to, Duration = TimeSpan.FromSeconds(seconds) };
            Storyboard.SetTarget(fade, on);
            Storyboard.SetTargetProperty(fade, "Opacity");
            var story = new Storyboard();
            story.Children.Add(fade);
            if (then != null) story.Completed += (s, e) => then();
            story.Begin();
        }

        // ───────────────────────────── Sortie ─────────────────────────────

        void OnAnyKeyDown(object sender, KeyRoutedEventArgs e)
        {
            e.Handled = true;
            heldAt = DateTime.UtcNow;
            Leave();
        }

        void OnAnyKeyUp(object sender, KeyRoutedEventArgs e)
        {
            e.Handled = true;
            heldAt = null;
            if (e.Key == VirtualKey.GamepadB || e.Key == VirtualKey.Escape) TakeBack();
            CloseWhenReleased();
        }

        void Leave()
        {
            if (leaving) return;
            leaving = true;
            Fade(Root, 0, 0.25, () =>
            {
                faded = true;
                CloseWhenReleased();
            });
        }

        /// <summary>Refermé une fois effacé et la touche relâchée : tenue plus longtemps, elle n'agit pas sur l'accueil.</summary>
        void CloseWhenReleased()
        {
            if (faded && heldAt == null) Close();
        }
    }
}
