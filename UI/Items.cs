using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text;
using FluxTV.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Media;

namespace FluxTV.UI
{
    /// <summary>
    /// Nom d'un élément de liste lu par le Narrateur : une liste affiche ses éléments par modèle, et le Narrateur lit
    /// alors le ToString() de l'élément (sinon le nom de sa classe).
    /// </summary>
    static class Spoken
    {
        /// <summary>Morceaux non vides séparés par des virgules (pauses naturelles), « · » de l'affichage compris.</summary>
        public static string Join(params string[] parts)
        {
            var sb = new StringBuilder();
            foreach (var p in parts)
            {
                if (string.IsNullOrWhiteSpace(p)) continue;
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(p.Trim().Replace(" · ", ", "));
            }
            return sb.ToString();
        }

        public static string Channel(string number) =>
            string.IsNullOrEmpty(number) ? null : Tr.T("chaîne ", "channel ") + number;

        public static string Progress(double fraction) =>
            string.Format(Tr.T("regardé à {0} %", "{0}% watched"), (int)Math.Round(fraction * 100));

        public static string Watched => Tr.T("déjà vu", "watched");
    }

    /// <summary>Élément affiché dont certaines valeurs changent après coup (guide TV, reprise…).</summary>
    public abstract class Bindable : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        protected bool Set<T>(ref T field, T value, [CallerMemberName] string name = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            Notify(name);
            return true;
        }

        protected void Notify(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public static class Palette
    {
        static Brush Get(string key) => (Brush)Application.Current.Resources[key];
        public static Brush Text => Get("TextBrush");
        public static Brush TextDim => Get("TextDimBrush");
        public static Brush TextFaint => Get("TextFaintBrush");
        public static Brush Accent => Get("AccentBrush");
        public static Brush AccentBright => Get("AccentBrightBrush");
        public static Brush AccentSoft => Get("AccentSoftBrush");
        public static Brush OnAir => Get("OnAirBrush");
        public static Brush Gold => Get("GoldBrush");
        public static Brush Glass => Get("GlassBrush");
        public static Brush GlassStrong => Get("GlassStrongBrush");
        // Cases du guide TV : programme passé, en cours, à venir, créneau sans programme (ou en chargement)
        public static Brush GuidePast => Get("GuidePastBrush");
        public static Brush GuideNow => Get("GuideNowBrush");
        public static Brush GuideFuture => Get("GuideFutureBrush");
        public static Brush GuideEmpty => Get("GuideEmptyBrush");
    }

    public enum CardKind { Channel, Movie, Series, Resume }

    /// <summary>Carte d'une rangée ou d'une grille (affiche, chaîne, reprise).</summary>
    public sealed class CardItem : Bindable
    {
        public CardKind Kind { get; set; }
        /// <summary>LiveChannel, Movie, Series ou ContentRef selon le genre de carte.</summary>
        public object Payload { get; set; }
        public string Id { get; set; }
        public string Title { get; set; }
        public string Image { get; set; }
        public string Badge { get; set; }
        public string Number { get; set; }
        public bool IsLogo { get; set; }
        public bool LiveProgress { get; set; }

        string subtitle;
        public string Subtitle { get => subtitle; set => Set(ref subtitle, value); }

        double progress;
        public double Progress
        {
            get => progress;
            set { if (Set(ref progress, value)) Notify(nameof(HasProgress)); }
        }
        public bool HasProgress => progress > 0.005;

        bool watched;
        public bool Watched { get => watched; set => Set(ref watched, value); }

        public bool HasBadge => !string.IsNullOrEmpty(Badge);
        public bool HasNumber => !string.IsNullOrEmpty(Number);
        /// <summary>Logos de chaînes : image entière et centrée ; affiches : image qui remplit la carte.</summary>
        public Stretch ImageStretch => IsLogo ? Stretch.Uniform : Stretch.UniformToFill;
        public Thickness ImagePadding => IsLogo ? new Thickness(26, 18, 26, 18) : new Thickness(0);
        public Brush ProgressBrush => LiveProgress ? Palette.OnAir : Palette.Accent;

        /// <summary>Même carte à l'écran : tout ce qui est affiché sans suivi des changements est identique.</summary>
        public bool SameCard(CardItem o) =>
            o != null && o.Kind == Kind && o.Id == Id && o.Title == Title && o.Image == Image && o.Badge == Badge
            && o.Number == Number && o.IsLogo == IsLogo && o.LiveProgress == LiveProgress;

        /// <summary>Reprend les valeurs d'une carte refaite (la carte affichée et son focus restent).</summary>
        public void UpdateFrom(CardItem o)
        {
            Payload = o.Payload;
            Subtitle = o.Subtitle;
            Progress = o.Progress;
            Watched = o.Watched;
        }

        /// <summary>Nom lu par le Narrateur : titre, numéro de chaîne, sous-titre, badge, avancement, « vu ».</summary>
        public override string ToString() => Spoken.Join(
            Title,
            Kind == CardKind.Channel ? Spoken.Channel(Number) : null,
            subtitle,
            Badge,
            HasProgress && !LiveProgress ? Spoken.Progress(progress) : null,
            watched ? Spoken.Watched : null);
    }

    /// <summary>Catégorie (liste du direct, du catalogue) ou saison d'une série.</summary>
    public sealed class CategoryItem : Bindable
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public int Season { get; set; }

        string count;
        public string Count { get => count; set => Set(ref count, value); }

        bool isCurrent;
        public bool IsCurrent
        {
            get => isCurrent;
            set
            {
                if (!Set(ref isCurrent, value)) return;
                Notify(nameof(NameBrush));
                Notify(nameof(ChipBrush));
            }
        }

        public Brush NameBrush => isCurrent ? Palette.Text : Palette.TextDim;
        public Brush ChipBrush => isCurrent ? Palette.AccentSoft : Palette.Glass;

        /// <summary>Nom lu par le Narrateur : nom, nombre d'éléments, catégorie (ou saison) affichée.</summary>
        public override string ToString() => Spoken.Join(Name, count, isCurrent ? Tr.T("sélectionnée", "selected") : null);
    }

    /// <summary>Chaîne de la liste du direct ou du panneau des chaînes du lecteur, avec son programme en cours.</summary>
    public sealed class ChannelItem : Bindable
    {
        public LiveChannel Channel { get; }
        public string Name => Channel.Name;
        public string Logo => Channel.Logo;
        public string Number => Channel.Num > 0 ? Channel.Num.ToString() : "";
        /// <summary>Place du numéro devant le logo, la même pour toute la liste (<see cref="NumberWidthOf"/>).</summary>
        public double NumberWidth { get; set; } = NumberMin;
        /// <summary>Place d'un numéro de 4 chiffres au plus.</summary>
        const double NumberMin = 38;

        public ChannelItem(LiveChannel channel)
        {
            Channel = channel;
        }

        /// <summary>
        /// Place des numéros d'une liste de chaînes, d'après le plus long : aucun n'est coupé et les logos restent alignés
        /// (texte de 13 : 8 epx au plus par chiffre, 4 d'écart). Jamais moins que <paramref name="min"/>.
        /// </summary>
        public static double NumberWidthOf(IEnumerable<LiveChannel> channels, double min = NumberMin)
        {
            var longest = 0;
            foreach (var c in channels)
                if (c.Num > longest) longest = c.Num;
            var digits = longest.ToString().Length;
            return digits > 3 ? Math.Max(min, digits * 8 + 4) : min;
        }

        string nowTitle;
        public string NowTitle
        {
            get => nowTitle;
            set { if (Set(ref nowTitle, value)) Notify(nameof(HasNow)); }
        }
        public bool HasNow => !string.IsNullOrEmpty(nowTitle);

        double progress;
        public double Progress { get => progress; set => Set(ref progress, value); }

        bool isFavorite;
        public bool IsFavorite
        {
            get => isFavorite;
            set { if (Set(ref isFavorite, value)) Notify(nameof(ShowsStar)); }
        }

        bool isMoving;
        /// <summary>
        /// Chaîne favorite en cours de déplacement (☰ dans « Favoris » sur le Direct) : ligne teintée d'accent et
        /// flèches ⬆⬇ à la place de l'étoile.
        /// </summary>
        public bool IsMoving
        {
            get => isMoving;
            set { if (Set(ref isMoving, value)) Notify(nameof(ShowsStar)); }
        }

        /// <summary>Étoile des favoris (remplacée par les flèches pendant un déplacement).</summary>
        public bool ShowsStar => isFavorite && !isMoving;

        bool isPlaying;
        /// <summary>
        /// Chaîne en cours de lecture (panneau des chaînes du lecteur) : la ligne montre un ▷ d'accent à la place du
        /// numéro et un logo cerclé d'accent, distincts du liseré blanc du focus.
        /// </summary>
        public bool IsPlaying
        {
            get => isPlaying;
            set { if (Set(ref isPlaying, value)) Notify(nameof(ShowsNumber)); }
        }

        /// <summary>Numéro affiché dans la ligne (remplacé par l'indicateur de lecture sur la chaîne en cours).</summary>
        public bool ShowsNumber => !isPlaying;

        /// <summary>Nom lu par le Narrateur : nom, numéro, lecture en cours, programme en cours, favori, déplacement.</summary>
        public override string ToString() => Spoken.Join(
            Name,
            Spoken.Channel(Number),
            isPlaying ? Tr.T("en cours de lecture", "now playing") : null,
            HasNow ? Tr.T("en ce moment : ", "now: ") + nowTitle : null,
            isFavorite ? Tr.T("dans tes favoris", "in your favorites") : null,
            isMoving ? Tr.T("en cours de déplacement", "moving") : null);
    }

    /// <summary>Épisode d'une série.</summary>
    public sealed class EpisodeItem : Bindable
    {
        public Episode Episode { get; }
        public string Label => Episode.Label;
        public string Title { get; }
        public string Plot { get; }
        /// <summary>Résumé à lire en entier (⧉).</summary>
        public bool HasPlot => !string.IsNullOrWhiteSpace(Plot);
        public string Image { get; }
        public string Duration { get; }

        public EpisodeItem(Episode e, string fallbackImage)
        {
            Episode = e;
            Title = string.IsNullOrWhiteSpace(e.Title) ? Tr.T("Épisode ", "Episode ") + e.Number : e.Title;
            Plot = e.Plot ?? "";
            Image = e.Image ?? fallbackImage;
            Duration = e.DurationSecs is int d && d > 0 ? Format.Duration(d) : "";
        }

        double progress;
        public double Progress
        {
            get => progress;
            set { if (Set(ref progress, value)) Notify(nameof(HasProgress)); }
        }
        public bool HasProgress => progress > 0.005;

        bool watched;
        public bool Watched { get => watched; set => Set(ref watched, value); }

        /// <summary>Nom lu par le Narrateur : numéro, titre, durée, avancement, « vu », puis le résumé.</summary>
        public override string ToString() => Spoken.Join(
            Label,
            Title,
            Duration,
            HasProgress ? Spoken.Progress(progress) : null,
            watched ? Spoken.Watched : null,
            Plot);
    }

    /// <summary>Choix d'un panneau du lecteur (piste audio, sous-titres, chaîne…).</summary>
    public sealed class OptionItem : Bindable
    {
        public string Title { get; set; }
        public string Detail { get; set; }
        public int Index { get; set; }
        public bool HasDetail => !string.IsNullOrEmpty(Detail);

        bool isCurrent;
        public bool IsCurrent { get => isCurrent; set => Set(ref isCurrent, value); }

        /// <summary>Nom lu par le Narrateur : choix, précision, choix en cours.</summary>
        public override string ToString() => Spoken.Join(Title, Detail, isCurrent ? Tr.T("sélection actuelle", "current choice") : null);
    }

    // ───────────────────────────── Guide TV ─────────────────────────────

    /// <summary>Jours et heures du guide TV, dans la langue de l'app.</summary>
    public static class GuideText
    {
        /// <summary>« Hier », « Demain », « lun. 3 » (« Mon 3 ») ; vide pour aujourd'hui (heure locale).</summary>
        public static string Day(DateTimeOffset t, DateTimeOffset now)
        {
            var local = t.ToLocalTime();
            var days = (local.Date - now.ToLocalTime().Date).Days;
            if (days == 0) return "";
            if (days == -1) return Tr.T("Hier", "Yesterday");
            if (days == 1) return Tr.T("Demain", "Tomorrow");
            return local.ToString("ddd d", Tr.Culture);
        }

        /// <summary>Comme <see cref="Day"/>, avec « Aujourd’hui » pour aujourd'hui.</summary>
        public static string DayOrToday(DateTimeOffset t, DateTimeOffset now)
        {
            var d = Day(t, now);
            return d.Length > 0 ? d : Tr.T("Aujourd’hui", "Today");
        }

        /// <summary>Jour en entier : « Hier », « Aujourd’hui », « Demain », « Lundi 3 novembre ».</summary>
        public static string LongDay(DateTimeOffset t, DateTimeOffset now)
        {
            var days = (t.ToLocalTime().Date - now.ToLocalTime().Date).Days;
            return days >= -1 && days <= 1 ? DayOrToday(t, now) : Format.WeekDay(t);
        }

        /// <summary>
        /// Titre d'un créneau sans programme (<see cref="Repository.GuideGapOf"/>) : un serveur qui ne répond pas ne se
        /// lit pas « Programme non communiqué ».
        /// </summary>
        public static string Missing(GuideGap gap)
        {
            switch (gap)
            {
                case GuideGap.Unavailable: return Tr.T("Programme indisponible pour l’instant", "Schedule unavailable right now");
                case GuideGap.NoGuide: return Tr.T("Pas de guide TV", "No TV guide");
                default: return Tr.T("Programme non communiqué", "No programme info");
            }
        }

        /// <summary>
        /// Explication d'un créneau (ou d'une chaîne entière) sans programme. <paramref name="error"/> : message du guide
        /// d'une playlist (<see cref="Repository.LastGuideError"/>), plus précis s'il y en a un.
        /// </summary>
        public static string MissingDetail(GuideGap gap, string error, bool channel)
        {
            switch (gap)
            {
                case GuideGap.Unavailable:
                    return error ?? Tr.T("Le serveur n’a pas répondu. Nouvel essai dans quelques minutes.", "The server didn’t respond. Trying again in a few minutes.");
                case GuideGap.NoGuide:
                    return Tr.T("Ta playlist n’a pas de guide TV. Pour en ajouter un : Réglages, « Changer de source », « Playlist M3U ».",
                                "Your playlist has no TV guide. To add one: Settings, “Change source”, “M3U playlist”.");
                default:
                    if (error != null) return error;
                    return channel
                        ? Tr.T("Ton fournisseur ne donne pas de programme pour cette chaîne.", "Your provider doesn’t list a schedule for this channel.")
                        : Tr.T("Ton fournisseur ne donne pas de programme pour ce créneau.", "Your provider doesn’t list a programme for this slot.");
            }
        }

        /// <summary>« 20:00 – 21:30 ».</summary>
        public static string Range(DateTimeOffset start, DateTimeOffset stop) => Format.Hour(start) + " – " + Format.Hour(stop);

        /// <summary>
        /// Ⓐ sur un programme à venir : « « Sintel » commence à 20:30 », « … demain à 06:00 », « … le mercredi 3 à 21:00 » ;
        /// en portugais « “Sintel” começa na quarta-feira, dia 3, às 21:00 » (« no » devant samedi et dimanche).
        /// </summary>
        public static string StartsAt(ProgrammeItem c, DateTimeOffset now)
        {
            if (c?.Programme == null) return Tr.T("Pas encore de programme pour ce créneau", "No programme listed for this slot yet");
            var start = c.Programme.Start;
            var local = start.ToLocalTime();
            var days = (local.Date - now.ToLocalTime().Date).Days;
            string day;
            if (days <= 0) day = "";
            else if (days == 1) day = Tr.T("demain ", "tomorrow ");
            else
            {
                var weekend = local.DayOfWeek == DayOfWeek.Saturday || local.DayOfWeek == DayOfWeek.Sunday;
                day = Tr.T("le " + local.ToString("dddd d", Tr.Culture) + " ", "on " + local.ToString("dddd d", Tr.Culture) + " ",
                           (weekend ? "no " : "na ") + local.ToString("dddd, 'dia' d,", Tr.Culture) + " ");
            }
            var hour = Format.Hour(start);
            return Tr.T("« " + c.Title + " » commence " + day + "à " + hour, "“" + c.Title + "” starts " + day + "at " + hour,
                        "“" + c.Title + "” começa " + day + "às " + hour);
        }
    }

    public enum ProgrammeState { Past, Now, Future }

    /// <summary>
    /// Programme d'une chaîne : case de la grille du guide TV, ou ligne du programme d'une chaîne (Ⓧ sur le Direct).
    /// Sans <see cref="Programme"/> : créneau dont le guide ne dit rien, ou case provisoire d'une ligne en chargement.
    /// État (passé, en cours, à venir) et replay remis à jour par <see cref="Refresh"/> (chaque minute).
    /// </summary>
    public sealed class ProgrammeItem : Bindable
    {
        public LiveChannel Channel { get; }
        /// <summary>Remplaçable par le même programme, au résumé plus long.</summary>
        public Programme Programme { get; set; }
        /// <summary>Début et fin affichés (bornés à la fenêtre du guide pour une case de la grille).</summary>
        public DateTimeOffset Start { get; }
        public DateTimeOffset Stop { get; }
        /// <summary>Case provisoire d'une ligne du guide dont les programmes arrivent.</summary>
        public bool IsLoading { get; }
        /// <summary>Créneau sans programme : pourquoi.</summary>
        public GuideGap Gap { get; }
        /// <summary>Jour de la page où il est montré (programme d'une chaîne, jour par jour) : seul un autre jour est écrit à côté de l'heure.</summary>
        public DateTime? PageDay { get; set; }

        public ProgrammeItem(LiveChannel channel, Programme programme, DateTimeOffset start, DateTimeOffset stop, bool loading = false,
                             GuideGap gap = GuideGap.NotListed)
        {
            Channel = channel;
            Programme = programme;
            Start = start;
            Stop = stop;
            IsLoading = loading;
            Gap = gap;
        }

        public bool HasProgramme => Programme != null;

        public string Title =>
            Programme != null
                ? (string.IsNullOrWhiteSpace(Programme.Title) ? Tr.T("Sans titre", "Untitled") : Programme.Title.Trim())
                : IsLoading ? Tr.T("Chargement du programme…", "Loading schedule…") : GuideText.Missing(Gap);

        public string Desc => Programme?.Desc?.Trim() ?? "";

        /// <summary>Heure de début (ligne du programme d'une chaîne).</summary>
        public string Time => Format.Hour(Start);

        /// <summary>Horaire complet du programme (pas seulement la partie visible dans la grille).</summary>
        public string Range => Programme != null ? GuideText.Range(Programme.Start, Programme.Stop) : GuideText.Range(Start, Stop);

        ProgrammeState state;
        public ProgrammeState State => state;
        public bool IsNow => state == ProgrammeState.Now;
        public bool IsPast => state == ProgrammeState.Past;
        public bool IsFuture => state == ProgrammeState.Future;

        bool canReplay;
        /// <summary>Programme passé (ou en cours) que le serveur peut rejouer (<see cref="Repository.CanReplay"/>).</summary>
        public bool CanReplay => canReplay;

        string day = "";
        /// <summary>« Hier », « Demain »… ; vide pour aujourd'hui.</summary>
        public string Day => day;
        public bool HasDay => day.Length > 0;

        double progress;
        public double Progress => progress;

        string detail = "";
        /// <summary>« En direct · reste 12 min », « Replay · 1 h », « À venir · 45 min »…</summary>
        public string Detail => detail;

        /// <summary>● pour le programme en cours, ↺ pour un programme passé rejouable.</summary>
        public string Glyph => IsNow ? "●" : IsPast && canReplay ? "↺" : "";
        public Brush GlyphBrush => IsNow ? Palette.OnAir : Palette.AccentBright;

        /// <summary>Titre gris pâle pour un programme passé sans replay, gris pour un programme à venir.</summary>
        public Brush TitleBrush => IsPast && !canReplay ? Palette.TextFaint : IsFuture ? Palette.TextDim : Palette.Text;

        /// <summary>Durée du programme entier (ou du créneau).</summary>
        double Seconds => Programme != null ? (Programme.Stop - Programme.Start).TotalSeconds : (Stop - Start).TotalSeconds;

        /// <summary>
        /// État au moment <paramref name="now"/>, replay (rien n'est demandé au serveur) et avancement. Renvoie true si
        /// l'état ou le replay a changé (la case de la grille change alors d'aspect).
        /// </summary>
        public bool Refresh(DateTimeOffset now, Repository repo)
        {
            var start = Programme?.Start ?? Start;
            var stop = Programme?.Stop ?? Stop;
            var s = stop <= now ? ProgrammeState.Past : start <= now ? ProgrammeState.Now : ProgrammeState.Future;
            var r = Programme != null && repo != null && repo.CanReplay(Channel, Programme);
            var changed = s != state || r != canReplay;
            state = s;
            canReplay = r;
            day = PageDay == null ? GuideText.Day(start, now) : GuideDays.Day(start) == PageDay ? "" : GuideText.DayOrToday(start, now);
            progress = Programme != null && s == ProgrammeState.Now ? Programme.Progress(now) : 0;
            if (Programme == null) detail = s == ProgrammeState.Now ? Tr.T("En direct", "Live") : "";
            else if (s == ProgrammeState.Now) detail = Tr.T("En direct · ", "Live · ") + Format.Remaining((stop - now).TotalSeconds);
            else if (s == ProgrammeState.Past) detail = (r ? Tr.T("Replay · ", "Replay · ") : Tr.T("Terminé · ", "Ended · ")) + Format.Duration(Seconds);
            else detail = Tr.T("À venir · ", "Upcoming · ") + Format.Duration(Seconds);
            Notify(nameof(State));
            Notify(nameof(IsNow));
            Notify(nameof(CanReplay));
            Notify(nameof(Day));
            Notify(nameof(HasDay));
            Notify(nameof(Progress));
            Notify(nameof(Detail));
            Notify(nameof(Glyph));
            Notify(nameof(GlyphBrush));
            Notify(nameof(TitleBrush));
            return changed;
        }

        /// <summary>État lu par le Narrateur et affiché au-dessus du titre (« EN DIRECT », « REPLAY ↺ »…).</summary>
        public string StateText =>
            IsLoading ? Tr.T("Chargement", "Loading")
            : IsNow ? Tr.T("En direct", "Live")
            : IsPast ? (canReplay ? Tr.T("Replay disponible", "Replay available") : Tr.T("Terminé", "Ended"))
            : Tr.T("À venir", "Upcoming");

        /// <summary>Nom lu par le Narrateur : chaîne, titre, jour, horaire, état.</summary>
        public override string ToString() => Spoken.Join(
            Channel?.Name,
            Title,
            GuideText.Day(Programme?.Start ?? Start, DateTimeOffset.UtcNow),
            Programme != null ? Format.Hour(Programme.Start) + Tr.T(" à ", " to ") + Format.Hour(Programme.Stop) : null,
            StateText);
    }

    /// <summary>
    /// Ligne du guide TV : une chaîne et ses programmes de la fenêtre du guide (<see cref="Cells"/> null tant qu'ils
    /// ne sont pas arrivés). Les cases sont dessinées par la page, pour les lignes à l'écran seulement.
    /// </summary>
    public sealed class GuideRow : Bindable
    {
        public LiveChannel Channel { get; }
        /// <summary>Place dans la liste affichée.</summary>
        public int Index { get; }
        public string Name => Channel.Name;
        public string Logo => Channel.Logo;
        public string Number => Channel.Num > 0 ? Channel.Num.ToString() : "";
        /// <summary>Place du numéro devant le logo, la même pour toute la liste (<see cref="ChannelItem.NumberWidthOf"/>).</summary>
        public double NumberWidth { get; }

        public GuideRow(LiveChannel channel, int index, double numberWidth)
        {
            Channel = channel;
            Index = index;
            NumberWidth = numberWidth;
        }

        /// <summary>Cases de la ligne, dans l'ordre, sans trou ni chevauchement sur toute la fenêtre (null : pas encore chargées).</summary>
        public List<ProgrammeItem> Cells { get; set; }

        /// <summary>Le serveur n'a pas répondu : programmes à redemander à partir de ce moment.</summary>
        public DateTimeOffset? RetryAt { get; set; }

        /// <summary>
        /// Case provisoire « Chargement du programme… » couvrant toute la fenêtre, montrée tant que <see cref="Cells"/>
        /// est null (créée par la page au premier affichage de la ligne).
        /// </summary>
        public List<ProgrammeItem> Pending { get; set; }

        bool isCurrent;
        /// <summary>Ligne du focus : nom en blanc et fond plus clair, la chaîne se repère d'un coup d'œil.</summary>
        public bool IsCurrent
        {
            get => isCurrent;
            set
            {
                if (!Set(ref isCurrent, value)) return;
                Notify(nameof(NameBrush));
                Notify(nameof(CellBrush));
            }
        }

        public Brush NameBrush => isCurrent ? Palette.Text : Palette.TextDim;
        public Brush CellBrush => isCurrent ? Palette.GlassStrong : Palette.Glass;

        /// <summary>Nom lu par le Narrateur : nom et numéro de la chaîne.</summary>
        public override string ToString() => Spoken.Join(Name, Spoken.Channel(Number));
    }
}
