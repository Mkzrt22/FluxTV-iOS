using System;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;

namespace FluxTV.UI
{
    /// <summary>
    /// Résumé en entier (film, série, épisode), par-dessus tout l'écran (<see cref="Overlay"/>). La croix fait défiler le
    /// texte ; Ⓐ ou Ⓑ referme. Le focus reste sur « Fermer » tant qu'il est ouvert, puis revient où il était.
    /// </summary>
    public sealed partial class Reader : UserControl
    {
        /// <summary>Défilement d'un appui sur ⬆ ou ⬇ : trois lignes.</summary>
        const double Step = 81;

        /// <summary>Résumé ouvert (un seul à la fois).</summary>
        static Reader open;
        /// <summary>Dernier Ⓑ (ou Échap) traité ici : le retour du système levé par le même appui est ignoré.</summary>
        static DateTime lastBackKey;
        static readonly TimeSpan SameBack = TimeSpan.FromMilliseconds(300);

        readonly object before;
        Overlay overlay;
        /// <summary>Position visée : des appuis rapprochés s'ajoutent, sans attendre la fin de l'animation.</summary>
        double target;
        bool closing;

        Reader(string title, string text, string credits)
        {
            InitializeComponent();
            before = FocusManager.GetFocusedElement();
            TitleText.Text = title ?? "";
            BodyText.Text = text;
            CreditsText.Text = credits ?? "";
            CreditsText.Visibility = string.IsNullOrWhiteSpace(credits) ? Visibility.Collapsed : Visibility.Visible;
            LosingFocus += OnLosingFocus;
            Loaded += (s, e) =>
            {
                ShowAnim.Begin();
                CloseButton.Focus(FocusState.Keyboard);
            };
        }

        /// <summary>Affiche un résumé ; <paramref name="credits"/> : réalisation et acteurs, à la suite. Rien si le texte est vide.</summary>
        public static void Show(string title, string text, string credits = null)
        {
            if (open != null || string.IsNullOrWhiteSpace(text)) return;
            open = new Reader(title, text.Trim(), credits);
            open.overlay = Overlay.Open(open);
        }

        /// <summary>
        /// Ⓑ reçu par la page (retour du système) : true s'il est pour le résumé ouvert, ou s'il vient de le refermer (le même
        /// appui ne ramène pas aussi en arrière).
        /// </summary>
        public static bool HandleBack()
        {
            var same = DateTime.UtcNow - lastBackKey < SameBack;
            if (open == null) return same;
            if (!same) open.Close();
            return true;
        }

        /// <summary>Refermé : le focus revient où il était.</summary>
        void Close()
        {
            if (closing) return;
            closing = true;
            Tv.FocusControl(before);
            overlay.Close();
            open = null;
        }

        void OnClose(object sender, RoutedEventArgs e) => Close();

        /// <summary>Le focus reste ici : rien derrière ne le prend (croix, menu, page qui se recharge).</summary>
        void OnLosingFocus(UIElement sender, LosingFocusEventArgs e)
        {
            if (closing) return;
            if (e.NewFocusedElement is DependencyObject to && !Tv.IsInside(to, this)) e.TryCancel();
        }

        /// <summary>Ⓑ et Échap referment ; la croix et les flèches font défiler (Ⓐ, Entrée et Espace : « Fermer »).</summary>
        void OnReaderKeyDown(object sender, KeyRoutedEventArgs e)
        {
            var k = e.Key;
            if (k == VirtualKey.GamepadB || k == VirtualKey.Escape)
            {
                e.Handled = true;
                lastBackKey = DateTime.UtcNow;
                if (!e.KeyStatus.WasKeyDown) Close();
                return;
            }
            var dy = Keys.IsUp(k) ? -1 : Keys.IsDown(k) ? 1 : 0;
            if (dy == 0 && !Keys.IsLeft(k) && !Keys.IsRight(k)) return;
            e.Handled = true;
            var wanted = Math.Max(0, Math.Min(Scroller.ScrollableHeight, target + dy * Step));
            if (wanted == target) return;
            target = wanted;
            Scroller.ChangeView(null, target, null);
        }

        void OnViewChanged(object sender, ScrollViewerViewChangedEventArgs e)
        {
            // Défilement à la souris ou au doigt : la croix repart de là
            if (!e.IsIntermediate) target = Scroller.VerticalOffset;
            UpdateFade();
        }

        void OnTextSizeChanged(object sender, SizeChangedEventArgs e) => Tv.Later(UpdateFade);

        /// <summary>Texte plus long que la carte : l'aide de défilement, et le fondu tant qu'il reste à lire.</summary>
        void UpdateFade()
        {
            var height = Scroller.ScrollableHeight;
            ScrollHint.Visibility = height > 1 ? Visibility.Visible : Visibility.Collapsed;
            Fade.Visibility = Scroller.VerticalOffset < height - 1 ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
