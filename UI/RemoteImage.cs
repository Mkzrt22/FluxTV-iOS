using System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Automation.Peers;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Animation;
using Windows.UI.Xaml.Media.Imaging;

namespace FluxTV.UI
{
    /// <summary>
    /// Image distante (affiche, logo, vignette) : coins arrondis, apparition en fondu, icône de remplacement
    /// tant que l'image manque ou si elle est illisible. Décodée à la taille affichée (mémoire de la console).
    /// Nouvelle adresse (carte recyclée pour un autre contenu) : le téléchargement de l'ancienne image est abandonné
    /// et l'icône d'attente revient jusqu'à l'arrivée de la nouvelle. Image arrivée presque aussitôt (déjà en cache) :
    /// affichée d'un coup, sans fondu qui ferait clignoter la carte.
    /// </summary>
    public sealed class RemoteImage : Grid
    {
        /// <summary>Délai (ms) en deçà duquel l'image s'affiche sans fondu.</summary>
        const int InstantMs = 80;

        readonly TextBlock glyph;
        readonly Border picture;
        ImageBrush brush;
        BitmapImage bitmap;
        Storyboard fade;
        int loadStartedAt;

        /// <summary>Image affichée : sa largeur et sa hauteur d'origine (affiche verticale ou image large).</summary>
        public event Action<RemoteImage, int, int> Opened;

        public RemoteImage()
        {
            IsHitTestVisible = false;
            glyph = new TextBlock
            {
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 24,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0.35,
                Foreground = Palette.TextDim,
                IsTextScaleFactorEnabled = false,
                Text = "",
            };
            // Icône décorative (caractère de police d'icônes) : le Narrateur lit le nom de la carte, pas ce caractère
            AutomationProperties.SetAccessibilityView(glyph, AccessibilityView.Raw);
            picture = new Border { Opacity = 0 };
            Children.Add(glyph);
            Children.Add(picture);
        }

        public static readonly DependencyProperty UrlProperty = DependencyProperty.Register(
            nameof(Url), typeof(string), typeof(RemoteImage), new PropertyMetadata(null, (d, e) => ((RemoteImage)d).Load()));

        public string Url
        {
            get => (string)GetValue(UrlProperty);
            set => SetValue(UrlProperty, value);
        }

        public static readonly DependencyProperty ImageStretchProperty = DependencyProperty.Register(
            nameof(ImageStretch), typeof(Stretch), typeof(RemoteImage), new PropertyMetadata(Stretch.UniformToFill, (d, e) =>
            {
                var r = (RemoteImage)d;
                if (r.brush != null) r.brush.Stretch = (Stretch)e.NewValue;
            }));

        public Stretch ImageStretch
        {
            get => (Stretch)GetValue(ImageStretchProperty);
            set => SetValue(ImageStretchProperty, value);
        }

        public static readonly DependencyProperty DecodeWidthProperty = DependencyProperty.Register(
            nameof(DecodeWidth), typeof(int), typeof(RemoteImage), new PropertyMetadata(0));

        /// <summary>Largeur de décodage en pixels effectifs (0 = taille d'origine).</summary>
        public int DecodeWidth
        {
            get => (int)GetValue(DecodeWidthProperty);
            set => SetValue(DecodeWidthProperty, value);
        }

        public static readonly DependencyProperty DecodeHeightProperty = DependencyProperty.Register(
            nameof(DecodeHeight), typeof(int), typeof(RemoteImage), new PropertyMetadata(0));

        /// <summary>
        /// Hauteur de décodage en pixels effectifs (0 = non utilisée), pour une zone dont la hauteur est la contrainte
        /// (image large dans une zone haute, logo de hauteur fixe). Ignorée si <see cref="DecodeWidth"/> est donnée :
        /// une seule dimension est transmise au décodeur, qui garde ainsi les proportions de l'image.
        /// </summary>
        public int DecodeHeight
        {
            get => (int)GetValue(DecodeHeightProperty);
            set => SetValue(DecodeHeightProperty, value);
        }

        public static readonly DependencyProperty RadiusProperty = DependencyProperty.Register(
            nameof(Radius), typeof(CornerRadius), typeof(RemoteImage), new PropertyMetadata(new CornerRadius(0), (d, e) =>
                ((RemoteImage)d).picture.CornerRadius = (CornerRadius)e.NewValue));

        public CornerRadius Radius
        {
            get => (CornerRadius)GetValue(RadiusProperty);
            set => SetValue(RadiusProperty, value);
        }

        public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(
            nameof(Glyph), typeof(string), typeof(RemoteImage), new PropertyMetadata("", (d, e) =>
                ((RemoteImage)d).glyph.Text = (string)e.NewValue ?? ""));

        /// <summary>Icône (Segoe MDL2) affichée sans image.</summary>
        public string Glyph
        {
            get => (string)GetValue(GlyphProperty);
            set => SetValue(GlyphProperty, value);
        }

        public static readonly DependencyProperty ImagePaddingProperty = DependencyProperty.Register(
            nameof(ImagePadding), typeof(Thickness), typeof(RemoteImage), new PropertyMetadata(new Thickness(0), (d, e) =>
                ((RemoteImage)d).picture.Margin = (Thickness)e.NewValue));

        public Thickness ImagePadding
        {
            get => (Thickness)GetValue(ImagePaddingProperty);
            set => SetValue(ImagePaddingProperty, value);
        }

        void Load()
        {
            fade?.Stop();
            fade = null;
            Release();
            picture.Opacity = 0;
            glyph.Visibility = Visibility.Visible;

            var url = Url?.Trim();
            if (string.IsNullOrEmpty(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri)) return;
            var image = new BitmapImage();
            if (DecodeWidth > 0)
            {
                image.DecodePixelType = DecodePixelType.Logical;
                image.DecodePixelWidth = DecodeWidth;
            }
            else if (DecodeHeight > 0)
            {
                image.DecodePixelType = DecodePixelType.Logical;
                image.DecodePixelHeight = DecodeHeight;
            }
            try
            {
                image.UriSource = uri;
            }
            catch (Exception)
            {
                return;
            }
            bitmap = image;
            loadStartedAt = Environment.TickCount;
            brush = new ImageBrush
            {
                ImageSource = image,
                Stretch = ImageStretch,
                AlignmentX = AlignmentX.Center,
                AlignmentY = AlignmentY.Center,
            };
            brush.ImageOpened += OnOpened;
            brush.ImageFailed += OnFailed;
            picture.Background = brush;
        }

        /// <summary>
        /// Détache l'image précédente. Si elle se télécharge encore (carte recyclée avant son arrivée), le téléchargement
        /// est abandonné ; si elle était affichée, sa mémoire est rendue sans attendre le ramasse-miettes.
        /// </summary>
        void Release()
        {
            if (brush != null)
            {
                brush.ImageOpened -= OnOpened;
                brush.ImageFailed -= OnFailed;
                brush = null;
            }
            picture.Background = null;
            if (bitmap == null) return;
            var old = bitmap;
            bitmap = null;
            try
            {
                old.UriSource = null;
            }
            catch (Exception)
            {
                // Image déjà détachée : rien à abandonner
            }
        }

        void OnOpened(object sender, RoutedEventArgs e)
        {
            if (!ReferenceEquals(sender, brush)) return;
            glyph.Visibility = Visibility.Collapsed;
            // Écart calculé sans débordement : juste même quand le compteur de millisecondes repasse par zéro
            if (unchecked(Environment.TickCount - loadStartedAt) < InstantMs)
            {
                picture.Opacity = 1;
            }
            else
            {
                var anim = new DoubleAnimation { To = 1, Duration = TimeSpan.FromMilliseconds(220) };
                Storyboard.SetTarget(anim, picture);
                Storyboard.SetTargetProperty(anim, "Opacity");
                fade = new Storyboard();
                fade.Children.Add(anim);
                fade.Completed += (s, a) => picture.Opacity = 1;
                fade.Begin();
            }
            if (brush.ImageSource is BitmapImage b) Opened?.Invoke(this, b.PixelWidth, b.PixelHeight);
        }

        void OnFailed(object sender, ExceptionRoutedEventArgs e)
        {
            if (!ReferenceEquals(sender, brush)) return;
            picture.Background = null;
            glyph.Visibility = Visibility.Visible;
        }
    }
}
