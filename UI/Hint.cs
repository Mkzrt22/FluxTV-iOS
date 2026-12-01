using FluxTV.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;

namespace FluxTV.UI
{
    /// <summary>
    /// Aide de manette : pastille du bouton (Ⓐ vert, Ⓑ rouge, Ⓧ bleu, Ⓨ jaune) et action, lisibles à 3 m
    /// (pastille de 22 epx, lettre de 12, libellé de 14).
    /// </summary>
    public sealed class Hint : StackPanel
    {
        readonly Border badge;
        readonly TextBlock keyText;
        readonly TextBlock label;

        public Hint()
        {
            Orientation = Orientation.Horizontal;
            Margin = new Thickness(0, 0, 20, 0);
            keyText = new TextBlock
            {
                FontFamily = (FontFamily)Application.Current.Resources["FontBold"],
                FontWeight = Windows.UI.Text.FontWeights.Bold,
                FontSize = 12,
                Foreground = Tv.Brush(0xFF04040D),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsTextScaleFactorEnabled = false,
            };
            badge = new Border
            {
                MinWidth = 22,
                Height = 22,
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(6, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = keyText,
            };
            label = new TextBlock
            {
                FontFamily = (FontFamily)Application.Current.Resources["FontSemi"],
                FontWeight = Windows.UI.Text.FontWeights.SemiBold,
                FontSize = 14,
                Foreground = Palette.TextDim,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                IsTextScaleFactorEnabled = false,
            };
            Children.Add(badge);
            Children.Add(label);
            Apply();
        }

        public static readonly DependencyProperty KeyProperty = DependencyProperty.Register(
            nameof(Key), typeof(string), typeof(Hint), new PropertyMetadata("A", (d, e) => ((Hint)d).Apply()));

        /// <summary>A, B, X, Y, LB, RB, LT, RT, Menu ou Vue.</summary>
        public string Key
        {
            get => (string)GetValue(KeyProperty);
            set => SetValue(KeyProperty, value);
        }

        public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
            nameof(Text), typeof(string), typeof(Hint), new PropertyMetadata("", (d, e) => ((Hint)d).label.Text = (string)e.NewValue ?? ""));

        public string Text
        {
            get => (string)GetValue(TextProperty);
            set => SetValue(TextProperty, value);
        }

        void Apply()
        {
            var b = Key ?? "A";
            uint color;
            switch (b)
            {
                case "A": color = 0xFF4CC35A; break;
                case "B": color = 0xFFF0545C; break;
                case "X": color = 0xFF4A90E8; break;
                case "Y": color = 0xFFF5C33B; break;
                default: color = 0xFFC9CCE6; break;
            }
            badge.Background = Tv.Brush(color);
            keyText.Text = b == "Menu" ? "☰" : b == "Vue" ? "⧉" : b;
            // Narrateur : les symboles ☰ et ⧉ sont lus sous le nom des boutons de la manette
            if (b == "Menu") AutomationProperties.SetName(keyText, "Menu");
            else if (b == "Vue") AutomationProperties.SetName(keyText, Tr.T("Affichage", "View"));
            else keyText.ClearValue(AutomationProperties.NameProperty);
        }
    }
}
