using System;
using System.Threading.Tasks;
using FluxTV.Core;
using FluxTV.Services;
using Windows.System;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Shapes;

namespace FluxTV.UI
{
    /// <summary>
    /// Pavé du code parental, par-dessus tout l'écran (fenêtre surgissante : aucune page n'a à l'accueillir). Manette :
    /// la croix choisit une touche, Ⓐ la tape, Ⓑ efface le dernier chiffre (annule s'il n'y en a plus) ; clavier ou
    /// télécommande : chiffres, Retour arrière, Échap. Le 4ᵉ chiffre valide. Le focus ne quitte pas le pavé tant qu'il
    /// est ouvert, puis revient où il était. Le code n'est jamais gardé : seule son empreinte l'est (<see cref="ParentalStore"/>).
    /// </summary>
    public sealed partial class PinPad : UserControl
    {
        enum Mode { Ask, Create, Change, Remove }
        enum Step { Verify, New, Confirm }

        /// <summary>Pavé ouvert (un seul à la fois).</summary>
        static PinPad open;
        /// <summary>Dernier Ⓑ (ou Échap) traité par le pavé : le retour du système levé par le même appui est ignoré.</summary>
        static DateTime lastBackKey;
        static readonly TimeSpan SameBack = TimeSpan.FromMilliseconds(300);

        readonly AppState app = AppState.Current;
        readonly TaskCompletionSource<bool> done = new TaskCompletionSource<bool>();
        readonly DispatcherTimer lockTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        readonly Mode mode;
        readonly string reason;
        /// <summary>Touches dans l'ordre du pavé (4 rangées de 3) : la croix s'y déplace sans jamais en sortir.</summary>
        readonly Button[] keys;
        readonly Ellipse[] dots;
        Step step;
        string code = "";
        /// <summary>Nouveau code tapé une première fois (en attente de confirmation).</summary>
        string first;
        bool busy;
        bool closing;
        Popup popup;
        object before;

        PinPad(Mode mode, string reason)
        {
            this.mode = mode;
            this.reason = reason;
            InitializeComponent();
            keys = new[] { Key1, Key2, Key3, Key4, Key5, Key6, Key7, Key8, Key9, EraseKey, Key0, CancelKey };
            dots = new[] { Dot1, Dot2, Dot3, Dot4 };
            AutomationProperties.SetName(EraseKey, Tr.T("Effacer", "Erase"));
            AutomationProperties.SetName(CancelKey, Tr.T("Annuler", "Cancel"));
            lockTimer.Tick += (s, e) => ShowLock();
            LosingFocus += OnLosingFocus;
            Loaded += (s, e) =>
            {
                ShowAnim.Begin();
                Key1.Focus(FocusState.Keyboard);
            };
        }

        // ───────────────────────────── Ouverture ─────────────────────────────

        /// <summary>Un pavé est ouvert.</summary>
        public static bool IsOpen => open != null;

        /// <summary>
        /// Code demandé avant un réglage protégé (<paramref name="reason"/> : pour quoi faire). Sans code parental : true
        /// tout de suite. False si le pavé est refermé sans le bon code.
        /// </summary>
        public static Task<bool> AskAsync(string reason) =>
            AppState.Current.Parental.HasPin ? Show(new PinPad(Mode.Ask, reason)) : Task.FromResult(true);

        /// <summary>
        /// Création du code : deux fois les mêmes 4 chiffres. True s'il est enregistré. Si un code existe déjà, il est
        /// demandé d'abord, comme pour un changement : jamais remplacé sans lui.
        /// </summary>
        public static Task<bool> CreateAsync() => ChangeAsync();

        /// <summary>Changement : le code actuel, puis deux fois le nouveau. True si le nouveau est enregistré.</summary>
        public static Task<bool> ChangeAsync() =>
            Show(new PinPad(AppState.Current.Parental.HasPin ? Mode.Change : Mode.Create, null));

        /// <summary>Suppression : le code actuel est demandé. True s'il est supprimé.</summary>
        public static Task<bool> RemoveAsync() =>
            AppState.Current.Parental.HasPin ? Show(new PinPad(Mode.Remove, null)) : Task.FromResult(true);

        /// <summary>Captures automatiques : création du code, deux chiffres déjà tapés (rien n'est enregistré).</summary>
        public static void ShowForTest()
        {
            _ = CreateAsync();
            open?.Type('1');
            open?.Type('9');
        }

        /// <summary>
        /// Ⓑ reçu par la page (retour du système) : true s'il est pour le pavé, qui le traite s'il ne l'a pas déjà fait
        /// (le même appui n'efface pas deux chiffres, et ne ramène pas en arrière après avoir refermé le pavé).
        /// </summary>
        public static bool HandleBack()
        {
            var same = DateTime.UtcNow - lastBackKey < SameBack;
            if (open == null) return same;
            if (!same) open.Back();
            return true;
        }

        static Task<bool> Show(PinPad pad)
        {
            // Deux demandes rapprochées : la seconde n'ouvre rien
            if (open != null) return Task.FromResult(false);
            open = pad;
            pad.before = FocusManager.GetFocusedElement();
            var bounds = Window.Current.Bounds;
            pad.Width = bounds.Width;
            pad.Height = bounds.Height;
            pad.popup = new Popup { Child = pad };
            Window.Current.SizeChanged += pad.OnWindowSizeChanged;
            pad.GoTo(pad.mode == Mode.Create ? Step.New : Step.Verify);
            pad.popup.IsOpen = true;
            return pad.done.Task;
        }

        void OnWindowSizeChanged(object sender, WindowSizeChangedEventArgs e)
        {
            Width = e.Size.Width;
            Height = e.Size.Height;
        }

        /// <summary>Refermé : le focus revient d'abord où il était (l'appelant peut ensuite le déplacer).</summary>
        void Close(bool result)
        {
            if (closing) return;
            closing = true;
            lockTimer.Stop();
            Window.Current.SizeChanged -= OnWindowSizeChanged;
            Tv.FocusControl(before);
            before = null;
            popup.IsOpen = false;
            open = null;
            done.TrySetResult(result);
        }

        /// <summary>Le focus reste dans le pavé : rien derrière ne le prend (croix, menu, page qui se recharge).</summary>
        void OnLosingFocus(UIElement sender, LosingFocusEventArgs e)
        {
            if (closing) return;
            if (e.NewFocusedElement is DependencyObject target && !Tv.IsInside(target, this)) e.TryCancel();
        }

        // ───────────────────────────── Étapes ─────────────────────────────

        void GoTo(Step next)
        {
            step = next;
            code = "";
            if (next == Step.New) first = null;
            switch (next)
            {
                case Step.Verify:
                    TitleText.Text = Tr.T("Code parental", "Parental PIN");
                    ReasonText.Text = reason ?? (mode == Mode.Change ? Tr.T("Entre d’abord ton code actuel.", "First enter your current PIN.")
                        : mode == Mode.Remove ? Tr.T("Entre ton code pour le supprimer.", "Enter your PIN to remove it.")
                        : Tr.T("Entre ton code à 4 chiffres.", "Enter your 4-digit PIN."));
                    break;
                case Step.New:
                    TitleText.Text = mode == Mode.Change ? Tr.T("Nouveau code", "New PIN") : Tr.T("Crée ton code parental", "Create your parental PIN");
                    ReasonText.Text = mode == Mode.Change
                        ? Tr.T("Choisis 4 nouveaux chiffres.", "Choose 4 new digits.")
                        : Tr.T("4 chiffres, à garder pour toi\u00A0: ils protègent la source, les contenus pour adultes et les catégories masquées.",
                               "4 digits to keep to yourself: they protect the source, adult content and hidden categories.");
                    break;
                default:
                    TitleText.Text = Tr.T("Confirme ton code", "Confirm your PIN");
                    ReasonText.Text = Tr.T("Tape les mêmes 4 chiffres une seconde fois.", "Type the same 4 digits again.");
                    break;
            }
            SetMessage(null, false);
            Dots.Opacity = 1;
            UpdateDots();
            ShowLock();
        }

        /// <summary>Points pleins pour les chiffres tapés ; aide de Ⓑ selon ce qu'il fera.</summary>
        void UpdateDots()
        {
            for (int i = 0; i < dots.Length; i++)
            {
                var filled = i < code.Length;
                dots[i].Fill = filled ? Res("TextBrush") : null;
                dots[i].Stroke = Res(filled ? "TextBrush" : "TextFaintBrush");
            }
            BackHint.Text = code.Length > 0 ? Tr.T("Effacer", "Erase")
                : step == Step.Confirm ? Tr.T("Retour", "Back") : Tr.T("Annuler", "Cancel");
            AutomationProperties.SetName(Dots, Tr.T(code.Length + " chiffres sur 4", code.Length + " of 4 digits", code.Length + " de 4 dígitos"));
        }

        static Brush Res(string key) => (Brush)Application.Current.Resources[key];

        void SetMessage(string text, bool error)
        {
            MessageText.Text = text ?? "";
            MessageText.Foreground = Res(error ? "ErrorBrush" : "GoldBrush");
        }

        /// <summary>Attente après trop de codes faux : compte à rebours affiché ; true tant qu'elle dure.</summary>
        bool ShowLock()
        {
            if (step != Step.Verify) return false;
            var left = app.Parental.LockRemaining();
            if (left <= TimeSpan.Zero)
            {
                if (lockTimer.IsEnabled)
                {
                    lockTimer.Stop();
                    Dots.Opacity = 1;
                    SetMessage(Tr.T("Tu peux réessayer.", "You can try again."), false);
                }
                return false;
            }
            var seconds = (int)Math.Ceiling(left.TotalSeconds);
            SetMessage(Tr.T("Trop d’essais. Réessaie dans " + seconds + " s.", "Too many tries. Try again in " + seconds + " s.", "Tentativas demais. Tente de novo em " + seconds + " s."), false);
            Dots.Opacity = 0.4;
            if (!lockTimer.IsEnabled) lockTimer.Start();
            return true;
        }

        static string WrongMessage(int left) =>
            left > 1
                ? Tr.T("Code incorrect. Encore " + left + " essais.", "Wrong PIN. " + left + " tries left.", "PIN incorreto. Restam " + left + " tentativas.")
                : Tr.T("Code incorrect. Dernier essai avant une minute d’attente.", "Wrong PIN. Last try before a one-minute wait.");

        // ───────────────────────────── Saisie ─────────────────────────────

        void Type(char digit)
        {
            if (busy || closing) return;
            if (ShowLock())
            {
                ShakeAnim.Begin();
                return;
            }
            if (code.Length >= ParentalPin.Length) return;
            code += digit;
            if (code.Length == 1) SetMessage(null, false);
            UpdateDots();
            if (code.Length == ParentalPin.Length) _ = SubmitAsync();
        }

        void Erase()
        {
            if (busy || closing || code.Length == 0) return;
            code = code.Substring(0, code.Length - 1);
            UpdateDots();
        }

        /// <summary>Ⓑ : efface le dernier chiffre ; sans chiffre, revient au premier code (confirmation) ou annule.</summary>
        void Back()
        {
            if (busy || closing) return;
            if (code.Length > 0) Erase();
            else if (step == Step.Confirm) GoTo(Step.New);
            else Close(false);
        }

        /// <summary>4ᵉ chiffre : code vérifié, retenu (premier tapé) ou comparé au premier puis enregistré.</summary>
        async Task SubmitAsync()
        {
            busy = true;
            var typed = code;
            try
            {
                // Le 4ᵉ point se voit rempli avant la suite
                await Task.Delay(150);
                if (closing) return;
                if (step == Step.Verify)
                {
                    var check = await app.Parental.CheckAsync(typed);
                    if (closing) return;
                    if (check == PinCheck.Ok)
                    {
                        if (mode == Mode.Change)
                        {
                            GoTo(Step.New);
                            return;
                        }
                        if (mode == Mode.Remove) app.Parental.RemovePin();
                        Close(true);
                        return;
                    }
                    code = "";
                    UpdateDots();
                    ShakeAnim.Begin();
                    if (check == PinCheck.Wrong) SetMessage(WrongMessage(app.Parental.AttemptsLeft), true);
                    else ShowLock();
                    return;
                }
                if (step == Step.New)
                {
                    first = typed;
                    GoTo(Step.Confirm);
                    return;
                }
                if (typed != first)
                {
                    GoTo(Step.New);
                    ShakeAnim.Begin();
                    SetMessage(Tr.T("Les deux codes ne sont pas les mêmes. Recommence.", "The two PINs don’t match. Start again."), true);
                    return;
                }
                if (await app.Parental.SetPinAsync(typed))
                {
                    Close(true);
                    return;
                }
                if (closing) return;
                code = "";
                UpdateDots();
                SetMessage(Tr.T("Le code n’a pas pu être enregistré. Réessaie.", "The PIN couldn’t be saved. Try again."), true);
            }
            finally
            {
                busy = false;
            }
        }

        // ───────────────────────────── Touches ─────────────────────────────

        void OnDigit(object sender, RoutedEventArgs e)
        {
            if (sender is Button b && b.Content is string s && s.Length == 1) Type(s[0]);
        }

        void OnErase(object sender, RoutedEventArgs e) => Erase();

        void OnCancel(object sender, RoutedEventArgs e)
        {
            if (!busy) Close(false);
        }

        /// <summary>
        /// Chiffres et effacement au clavier (ou à la télécommande) ; Ⓑ et Échap ; croix et flèches gérées ici, pour
        /// rester dans le pavé (Ⓐ, Entrée et Espace : la touche qui a le focus).
        /// </summary>
        void OnPadKeyDown(object sender, KeyRoutedEventArgs e)
        {
            var k = e.Key;
            var digit = DigitOf(k);
            if (digit >= 0)
            {
                e.Handled = true;
                // Touche maintenue : un seul chiffre
                if (!e.KeyStatus.WasKeyDown) Type((char)('0' + digit));
                return;
            }
            if (k == VirtualKey.Back || k == VirtualKey.Delete)
            {
                e.Handled = true;
                if (!e.KeyStatus.WasKeyDown) Erase();
                return;
            }
            if (k == VirtualKey.GamepadB || k == VirtualKey.Escape)
            {
                e.Handled = true;
                lastBackKey = DateTime.UtcNow;
                if (!e.KeyStatus.WasKeyDown) Back();
                return;
            }
            int dx = Keys.IsLeft(k) ? -1 : Keys.IsRight(k) ? 1 : 0;
            int dy = Keys.IsUp(k) ? -1 : Keys.IsDown(k) ? 1 : 0;
            if (dx == 0 && dy == 0) return;
            e.Handled = true;
            Move(dx, dy);
        }

        static int DigitOf(VirtualKey k)
        {
            if (k >= VirtualKey.Number0 && k <= VirtualKey.Number9) return k - VirtualKey.Number0;
            if (k >= VirtualKey.NumberPad0 && k <= VirtualKey.NumberPad9) return k - VirtualKey.NumberPad0;
            return -1;
        }

        /// <summary>Touche voisine dans le pavé (arrêt sur les bords).</summary>
        void Move(int dx, int dy)
        {
            var at = Array.IndexOf(keys, FocusManager.GetFocusedElement());
            if (at < 0)
            {
                Key1.Focus(FocusState.Keyboard);
                return;
            }
            var row = Math.Max(0, Math.Min(3, at / 3 + dy));
            var col = Math.Max(0, Math.Min(2, at % 3 + dx));
            keys[row * 3 + col].Focus(FocusState.Keyboard);
        }
    }
}
