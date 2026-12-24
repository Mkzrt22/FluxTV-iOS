using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using FluxTV.Core;
using Windows.Graphics.Display;
using Windows.Graphics.Display.Core;

namespace FluxTV.Services
{
    /// <summary>
    /// Fréquence de la télé calée sur celle de la vidéo (24, 50 ou 60 Hz) : mouvements fluides, sans
    /// saccades. Seulement sur Xbox, et si les modes 24/50 Hz sont autorisés dans les réglages de la console.
    /// Le lecteur met la vidéo en pause pendant le changement de mode (la télé se resynchronise), puis la relance ;
    /// s'il est fermé pendant le changement, la télé revient tout de suite à son mode d'origine.
    /// </summary>
    public static class DisplayRate
    {
        static bool changed;
        /// <summary>Retours au mode d'origine demandés : un changement de mode qui aboutit après l'un d'eux est annulé.</summary>
        static int restores;

        /// <summary>« 3840 × 2160 · 59,94 Hz » : l'écran en ce moment (sans fréquence sur PC, où Windows ne la dit pas).</summary>
        public static string Describe()
        {
            try
            {
                var mode = HdmiDisplayInformation.GetForCurrentView()?.GetCurrentDisplayMode();
                if (mode != null) return mode.ResolutionWidthInRawPixels + " × " + mode.ResolutionHeightInRawPixels + " · " + MediaInfo.Number(mode.RefreshRate) + " Hz";
                var screen = DisplayInformation.GetForCurrentView();
                return screen.ScreenWidthInRawPixels + " × " + screen.ScreenHeightInRawPixels;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// Change le mode de l'écran si besoin. Renvoie true si l'écran est à la bonne fréquence.
        /// <paramref name="beforeChange"/> est appelé juste avant de changer de mode, seulement s'il faut en changer
        /// (sur le fil de l'appelant, avant toute attente) : le lecteur y met la vidéo en pause.
        /// </summary>
        public static async Task<bool> MatchAsync(double fps, Action beforeChange = null)
        {
            try
            {
                var hdmi = HdmiDisplayInformation.GetForCurrentView();
                if (hdmi == null) return false;
                var current = hdmi.GetCurrentDisplayMode();
                var targets = TargetRates(fps);
                if (current == null || targets.Length == 0) return false;
                if (Near(current.RefreshRate, targets[0])) return true;
                var modes = hdmi.GetSupportedDisplayModes();
                foreach (var t in targets)
                {
                    var candidates = modes.Where(m =>
                        m.ResolutionWidthInRawPixels == current.ResolutionWidthInRawPixels
                        && m.ResolutionHeightInRawPixels == current.ResolutionHeightInRawPixels
                        && !m.StereoEnabled
                        && Near(m.RefreshRate, t)).ToList();
                    var mode = candidates.FirstOrDefault(m => m.ColorSpace == current.ColorSpace && m.BitsPerPixel == current.BitsPerPixel)
                               ?? candidates.FirstOrDefault(m => m.ColorSpace == current.ColorSpace)
                               ?? candidates.FirstOrDefault();
                    if (mode == null) continue;
                    if (Near(current.RefreshRate, mode.RefreshRate)) return true;
                    var before = restores;
                    try { beforeChange?.Invoke(); }
                    catch (Exception) { }
                    var ok = await hdmi.RequestSetCurrentDisplayModeAsync(mode);
                    Journal.Write("Fréquence de la télé : " + Hz(current.RefreshRate) + " → " + Hz(mode.RefreshRate) + " (vidéo à "
                                  + fps.ToString("0.###", CultureInfo.InvariantCulture) + " i/s)" + (ok ? "" : ", refusé par la console"));
                    if (ok) changed = true;
                    if (ok && restores != before)
                    {
                        // Lecteur fermé pendant le changement de mode : la télé revient tout de suite à son mode d'origine
                        await RestoreAsync();
                        return false;
                    }
                    return ok;
                }
            }
            catch (Exception e)
            {
                Journal.Write("Fréquence de l'écran : " + e.Message);
            }
            return false;
        }

        /// <summary>Mode d'origine de la console (fermeture du lecteur).</summary>
        public static async Task RestoreAsync()
        {
            restores++;
            if (!changed) return;
            changed = false;
            try
            {
                var hdmi = HdmiDisplayInformation.GetForCurrentView();
                if (hdmi != null) await hdmi.SetDefaultDisplayModeAsync();
            }
            catch (Exception e)
            {
                Journal.Write("Fréquence de l'écran (retour) : " + e.Message);
            }
        }

        /// <summary>Fréquences possibles, de la meilleure à la moins bonne.</summary>
        static double[] TargetRates(double fps)
        {
            if (Near(fps, 23.976)) return new[] { 23.976, 24.0 };
            if (Near(fps, 24)) return new[] { 24.0, 23.976 };
            if (Near(fps, 25) || Near(fps, 50)) return new[] { 50.0 };
            if (Near(fps, 29.97) || Near(fps, 59.94)) return new[] { 59.94, 60.0 };
            if (Near(fps, 30) || Near(fps, 60)) return new[] { 60.0, 59.94 };
            return new double[0];
        }

        static bool Near(double a, double b) => Math.Abs(a - b) < 0.012;

        static string Hz(double rate) => rate.ToString("0.###", CultureInfo.InvariantCulture) + " Hz";
    }
}
