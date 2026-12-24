using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;

namespace FluxTV.UI
{
    /// <summary>
    /// Fenêtre surgissante d'un panneau affiché par-dessus tout l'écran (code parental, résumé en entier) : aucune page n'a à
    /// l'accueillir. Sur Xbox, le panneau couvre la télé ; sur PC, il est agrandi avec la fenêtre, comme le reste de l'app
    /// (<see cref="Tv.Stage"/>).
    /// </summary>
    sealed class Overlay
    {
        readonly Popup popup;
        /// <summary>Élément à la taille de la fenêtre : le panneau lui-même (Xbox) ou ce qui entoure sa scène (PC).</summary>
        readonly FrameworkElement host;

        Overlay(FrameworkElement panel)
        {
            if (Device.IsXbox)
            {
                host = panel;
            }
            else
            {
                var around = new Grid();
                around.Children.Add(Tv.Stage(panel));
                host = around;
            }
            var bounds = Window.Current.Bounds;
            host.Width = bounds.Width;
            host.Height = bounds.Height;
            popup = new Popup { Child = host };
            Window.Current.SizeChanged += OnWindowSizeChanged;
        }

        /// <summary>Affiche le panneau ; à refermer avec <see cref="Close"/>.</summary>
        public static Overlay Open(FrameworkElement panel)
        {
            var overlay = new Overlay(panel);
            overlay.popup.IsOpen = true;
            return overlay;
        }

        public void Close()
        {
            Window.Current.SizeChanged -= OnWindowSizeChanged;
            popup.IsOpen = false;
        }

        void OnWindowSizeChanged(object sender, WindowSizeChangedEventArgs e)
        {
            host.Width = e.Size.Width;
            host.Height = e.Size.Height;
        }
    }
}
