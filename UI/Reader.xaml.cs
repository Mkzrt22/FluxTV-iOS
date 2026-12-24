using Windows.UI.Xaml;
using Windows.UI.Xaml.Input;

namespace FluxTV.UI
{
    /// <summary>
    /// Résumé en entier (film, série, épisode), par-dessus tout l'écran (<see cref="Modal"/>). La croix fait défiler le texte ;
    /// Ⓐ ou Ⓑ referme. Le focus reste sur « Fermer » tant qu'il est ouvert, puis revient où il était.
    /// </summary>
    public sealed partial class Reader : Modal
    {
        Reader(string title, string text, string credits)
        {
            InitializeComponent();
            TitleText.Text = title ?? "";
            BodyText.Text = text;
            CreditsText.Text = credits ?? "";
            CreditsText.Visibility = string.IsNullOrWhiteSpace(credits) ? Visibility.Collapsed : Visibility.Visible;
            SetScroller(Scroller, Texts, Fade, ScrollHint);
        }

        /// <summary>Affiche un résumé ; <paramref name="credits"/> : réalisation et acteurs, à la suite. Rien si le texte est vide.</summary>
        public static void Show(string title, string text, string credits = null)
        {
            if (!string.IsNullOrWhiteSpace(text)) new Reader(title, text.Trim(), credits).Open();
        }

        protected override void FocusFirst() => CloseButton.Focus(FocusState.Keyboard);

        void OnClose(object sender, RoutedEventArgs e) => Close();

        /// <summary>La croix ne quitte pas « Fermer » (⬅➡ n'y font rien).</summary>
        protected override void OnKey(KeyRoutedEventArgs e)
        {
            if (!ScrollWith(e)) e.Handled = e.Handled || Keys.IsLeft(e.Key) || Keys.IsRight(e.Key);
        }
    }
}
