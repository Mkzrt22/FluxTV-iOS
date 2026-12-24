using System;
using FluxTV.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Controls;

namespace FluxTV.UI
{
    /// <summary>
    /// Résumé d'une fiche (film, série), sur <see cref="Lines"/> lignes au plus. S'il est coupé, la dernière ligne devient
    /// « Lire la suite » et il prend le focus : Ⓐ le demande en entier (<see cref="Opened"/>, puis <see cref="Reader"/>). Un
    /// résumé qui tient reste un simple texte, sans arrêt du focus en trop.
    /// </summary>
    public sealed partial class Summary : UserControl
    {
        /// <summary>Ⓐ (ou un clic) sur un résumé coupé.</summary>
        public event Action Opened;

        int lines = 5;
        bool cut;

        public Summary()
        {
            InitializeComponent();
            Visibility = Visibility.Collapsed;
            Apply();
        }

        /// <summary>Lignes affichées, « Lire la suite » comprise.</summary>
        public int Lines
        {
            get => lines;
            set
            {
                lines = value;
                Apply();
            }
        }

        /// <summary>Résumé complet ; vide : rien à l'écran.</summary>
        public string Text
        {
            get => Body.Text;
            set
            {
                Body.Text = value ?? "";
                Visibility = string.IsNullOrWhiteSpace(value) ? Visibility.Collapsed : Visibility.Visible;
                Apply();
            }
        }

        /// <summary>Le texte ne tient plus, ou tient de nouveau (résumé remplacé par un plus court).</summary>
        void OnTrimmedChanged(TextBlock sender, IsTextTrimmedChangedEventArgs args)
        {
            if (cut == Body.IsTextTrimmed) return;
            cut = Body.IsTextTrimmed;
            Apply();
        }

        void Apply()
        {
            Body.MaxLines = cut ? Math.Max(1, lines - 1) : lines;
            MoreText.Visibility = cut ? Visibility.Visible : Visibility.Collapsed;
            Zone.IsTabStop = cut;
            Zone.IsHitTestVisible = cut;
            // Narrateur : le résumé est lu en entier dès qu'il a le focus
            AutomationProperties.SetName(Zone, Spoken.Join(cut ? MoreText.Text : null, Body.Text));
        }

        void OnClick(object sender, RoutedEventArgs e)
        {
            if (cut) Opened?.Invoke();
        }
    }
}
