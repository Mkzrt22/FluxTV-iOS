using System;
using System.Runtime.InteropServices.WindowsRuntime;
using FluxTV.Core;
using Windows.Graphics.Display;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;

namespace FluxTV.UI
{
    /// <summary>
    /// QR code noir sur une carte blanche, assez net pour être lu depuis le canapé : chaque module fait un nombre entier de pixels
    /// réels, et l'image est affichée à sa taille exacte (aucun lissage qui gênerait la lecture). Taille : <c>Width</c>.
    /// </summary>
    public sealed class QrCard : UserControl
    {
        const double Margins = 14;
        readonly Image image = new Image { Stretch = Stretch.Fill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

        public QrCard()
        {
            IsTabStop = false;
            Content = new Border { Background = Palette.White, CornerRadius = new CornerRadius(24), Padding = new Thickness(Margins), Child = image };
        }

        /// <summary>Dessine le code d'une adresse.</summary>
        public void Show(string text)
        {
            var qr = QrCode.Encode(text, QrCode.Correction.M);
            double scale = DisplayInformation.GetForCurrentView().RawPixelsPerViewPixel;
            if (scale <= 0) scale = 1;
            if (!Device.IsXbox)
            {
                // Sur PC, l'interface télé (960 × 540) est mise à l'échelle de la fenêtre
                var window = Window.Current.Bounds;
                if (window.Width > 0 && window.Height > 0) scale *= Math.Min(window.Width / 960, window.Height / 540);
            }
            double box = Width - 2 * Margins;
            const int quiet = 2;   // + la marge blanche de la carte : zone claire d'au moins 4 modules
            int modules = qr.Size + 2 * quiet;
            int px = Math.Max(1, (int)Math.Floor(box * scale / modules));
            int size = px * modules;
            var pixels = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
            {
                int my = y / px - quiet;
                for (int x = 0; x < size; x++)
                {
                    int mx = x / px - quiet;
                    byte v = mx >= 0 && my >= 0 && mx < qr.Size && my < qr.Size && qr[mx, my] ? (byte)0 : (byte)255;
                    int i = (y * size + x) * 4;
                    pixels[i] = v;
                    pixels[i + 1] = v;
                    pixels[i + 2] = v;
                    pixels[i + 3] = 255;
                }
            }
            var bitmap = new WriteableBitmap(size, size);
            using (var stream = bitmap.PixelBuffer.AsStream()) stream.Write(pixels, 0, pixels.Length);
            bitmap.Invalidate();
            image.Source = bitmap;
            image.Width = size / scale;
            image.Height = size / scale;
        }
    }
}
