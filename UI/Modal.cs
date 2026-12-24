using System;
using System.Collections.Generic;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Animation;

namespace FluxTV.UI
{
    /// <summary>
    /// Panneau modal par-dessus tout l'écran (<see cref="Overlay"/>) : résumé en entier, fiche d'un programme, sauvegarde… Son
    /// contenu est un fond assombri qui porte une carte (style « ModalCard » ; elle grandit à l'ouverture). Le focus y reste tant
    /// qu'il est ouvert, puis revient où il était. Ⓑ (ou Échap) : <see cref="OnBack"/>. Un panneau peut en ouvrir un autre.
    /// </summary>
    public class Modal : UserControl
    {
        /// <summary>Défilement d'un appui sur ⬆ ou ⬇ : trois lignes.</summary>
        const double Step = 81;

        /// <summary>Panneaux ouverts, le dernier par-dessus les autres.</summary>
        static readonly List<Modal> open = new List<Modal>();
        /// <summary>Dernier Ⓑ (ou Échap) traité ici : le retour du système levé par le même appui est ignoré.</summary>
        static DateTime lastBackKey;
        static readonly TimeSpan SameBack = TimeSpan.FromMilliseconds(300);

        object before;
        Overlay overlay;
        ScrollViewer scroller;
        UIElement fade, scrollHint;
        /// <summary>Position visée : des appuis rapprochés s'ajoutent, sans attendre la fin de l'animation.</summary>
        double target;

        public Modal()
        {
            IsTabStop = false;
            KeyDown += OnModalKeyDown;
            LosingFocus += OnModalLosingFocus;
            Loaded += (s, e) =>
            {
                Animate();
                FocusFirst();
            };
        }

        /// <summary>Un panneau est ouvert.</summary>
        public static bool IsAnyOpen => open.Count > 0;

        /// <summary>Focus perdu alors qu'un panneau est ouvert : il revient au dernier. Faux s'il n'y en a pas.</summary>
        public static bool Recover()
        {
            if (open.Count == 0) return false;
            open[open.Count - 1].FocusFirst();
            return true;
        }

        /// <summary>Tous les panneaux refermés, le dernier ouvert d'abord (une chaîne s'ouvre depuis une notification).</summary>
        public static void CloseAll()
        {
            for (int i = open.Count - 1; i >= 0; i--) open[i].Close();
        }

        protected bool IsClosing { get; private set; }

        /// <summary>
        /// Ⓑ reçu par la page (retour du système) : true s'il est pour le panneau ouvert, ou s'il vient de le refermer (le même
        /// appui ne ramène pas aussi en arrière).
        /// </summary>
        public static bool HandleBack()
        {
            var same = DateTime.UtcNow - lastBackKey < SameBack;
            if (open.Count == 0) return same;
            if (!same) open[open.Count - 1].OnBack();
            return true;
        }

        /// <summary>Affiche le panneau ; faux si un panneau du même genre est déjà ouvert (deux appuis rapprochés).</summary>
        protected bool Open()
        {
            foreach (var m in open)
                if (m.GetType() == GetType()) return false;
            before = FocusManager.GetFocusedElement();
            open.Add(this);
            overlay = Overlay.Open(this);
            return true;
        }

        /// <summary>Refermé : le focus revient d'abord où il était (l'appelant peut ensuite le déplacer).</summary>
        protected void Close()
        {
            if (IsClosing) return;
            IsClosing = true;
            Tv.FocusControl(before);
            before = null;
            overlay?.Close();
            open.Remove(this);
            OnClosed();
        }

        /// <summary>Élément qui prend le focus à l'ouverture.</summary>
        protected virtual void FocusFirst() => Tv.FocusFirst(this);

        /// <summary>Ⓑ : ferme le panneau, sauf s'il a mieux à faire (revenir d'une étape).</summary>
        protected virtual void OnBack() => Close();

        /// <summary>Après la fermeture : demandes en cours à arrêter, minuteries.</summary>
        protected virtual void OnClosed() { }

        /// <summary>Touche reçue par le panneau (Ⓑ et Échap sont déjà pris) ; la croix fait défiler s'il y a un texte à lire.</summary>
        protected virtual void OnKey(KeyRoutedEventArgs e) => ScrollWith(e);

        void OnModalKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.GamepadB || e.Key == VirtualKey.Escape)
            {
                e.Handled = true;
                lastBackKey = DateTime.UtcNow;
                if (!e.KeyStatus.WasKeyDown) OnBack();
                return;
            }
            OnKey(e);
        }

        /// <summary>
        /// Le focus reste ici : rien derrière ne le prend (croix, menu, page qui se recharge). Un panneau ouvert par-dessus et le
        /// pavé du code parental le prennent, eux.
        /// </summary>
        void OnModalLosingFocus(UIElement sender, LosingFocusEventArgs e)
        {
            if (IsClosing || open.Count == 0 || !ReferenceEquals(open[open.Count - 1], this) || PinPad.IsOpen) return;
            if (e.NewFocusedElement is DependencyObject to && !Tv.IsInside(to, this)) e.TryCancel();
        }

        /// <summary>Le retour du système levé par l'appui en cours (Ⓑ ou Échap) est déjà pris.</summary>
        protected static void TakeBack() => lastBackKey = DateTime.UtcNow;

        /// <summary>Ouverture : le fond s'assombrit, la carte grandit un peu.</summary>
        protected virtual void Animate()
        {
            var story = new Storyboard();
            void Add(DependencyObject on, string property, double from, double seconds, EasingFunctionBase ease)
            {
                var a = new DoubleAnimation { From = from, To = 1, Duration = TimeSpan.FromSeconds(seconds), EasingFunction = ease };
                Storyboard.SetTarget(a, on);
                Storyboard.SetTargetProperty(a, property);
                story.Children.Add(a);
            }
            if (!(Content is Panel shade)) return;
            Add(shade, "Opacity", 0, 0.2, null);
            if (shade.Children.Count > 0 && shade.Children[0] is FrameworkElement card)
            {
                var zoom = new ScaleTransform();
                card.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
                card.RenderTransform = zoom;
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                Add(zoom, "ScaleX", 0.94, 0.3, ease);
                Add(zoom, "ScaleY", 0.94, 0.3, ease);
            }
            story.Begin();
        }

        // ───────────────────────────── Texte à faire défiler ─────────────────────────────

        /// <summary>
        /// Texte long : ⬆⬇ le font défiler ; tant qu'il reste à lire, il s'efface en douceur (<paramref name="fade"/>) et l'aide
        /// de défilement est montrée.
        /// </summary>
        protected void SetScroller(ScrollViewer scroller, FrameworkElement content, UIElement fade, UIElement hint)
        {
            this.scroller = scroller;
            this.fade = fade;
            scrollHint = hint;
            scroller.ViewChanged += (s, e) =>
            {
                // Défilement à la souris ou au doigt : la croix repart de là
                if (!e.IsIntermediate) target = scroller.VerticalOffset;
                UpdateFade();
            };
            content.SizeChanged += (s, e) => Tv.Later(UpdateFade);
        }

        /// <summary>⬆⬇ : trois lignes plus haut ou plus bas. Vrai si la touche a servi.</summary>
        protected bool ScrollWith(KeyRoutedEventArgs e)
        {
            var dy = Keys.IsUp(e.Key) ? -1 : Keys.IsDown(e.Key) ? 1 : 0;
            if (scroller == null || dy == 0) return false;
            e.Handled = true;
            var wanted = Math.Max(0, Math.Min(scroller.ScrollableHeight, target + dy * Step));
            if (wanted == target) return true;
            target = wanted;
            scroller.ChangeView(null, target, null);
            return true;
        }

        void UpdateFade()
        {
            var height = scroller.ScrollableHeight;
            scrollHint.Visibility = height > 1 ? Visibility.Visible : Visibility.Collapsed;
            fade.Visibility = scroller.VerticalOffset < height - 1 ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
