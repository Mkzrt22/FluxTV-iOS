using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluxTV.Core;
using FluxTV.Services;
using FluxTV.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Navigation;

namespace FluxTV.Views
{
    /// <summary>
    /// Fiche d'une série : reprise de l'épisode en cours (« Reprendre S01E04 », « Épisode suivant · S01E05 »), saisons,
    /// épisodes (vus, commencés), « Saison vue ». Ⓧ : épisode commencé repris depuis le début ; Ⓨ : épisode vu ou non, ou la
    /// série en favori ailleurs que sur un épisode ; ⧉ : résumé d'un épisode en entier. Fiche introuvable : « Réessayer ».
    /// </summary>
    public sealed partial class SeriesDetailPage : TvPage
    {
        readonly AppState app = AppState.Current;
        readonly DispatcherTimer seasonTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(320) };
        Series series;
        string group;
        SeriesDetails details;
        List<CategoryItem> seasons = new List<CategoryItem>();
        List<EpisodeItem> episodes = new List<EpisodeItem>();
        CategoryItem currentSeason;
        CategoryItem pendingSeason;
        (Episode Episode, PlaybackPosition Resume)? next;

        string Cover => details?.Cover ?? series?.Cover;

        public SeriesDetailPage()
        {
            InitializeComponent();
            // Pas d'image de fond large : l'affiche verticale n'est pas étirée en fond (tache floue), elle reste à droite
            Backdrop.Opened += (img, w, h) => Backdrop.Opacity = h > w * 1.15 ? 0 : 0.9;
            seasonTimer.Tick += (s, e) =>
            {
                seasonTimer.Stop();
                // Focus déjà descendu dans les épisodes : il y reste, sur un épisode de la nouvelle saison
                if (pendingSeason != null && pendingSeason != currentSeason)
                    ShowSeason(pendingSeason, Tv.IsInside(FocusManager.GetFocusedElement() as DependencyObject, Episodes));
            };
            Loaded += (s, e) =>
            {
                app.Library.Changed += Refresh;
                Refresh();
            };
            Unloaded += (s, e) => app.Library.Changed -= Refresh;
            Plot.Opened += () => Reader.Show(series.Name, Plot.Text, CreditsText.Text);
            GotFocus += (s, e) => UpdateHints();
            KeyDown += OnPageKeyDown;
        }

        /// <summary>
        /// Aides manette du bas selon le focus : Ⓐ dit ce que fait l'élément (le bouton Favori n'a qu'une icône) ;
        /// Ⓧ (depuis le début) sur un épisode commencé ou sur « Reprendre » ; Ⓨ (vu / non vu) et ⧉ (résumé) sur un épisode ;
        /// Ⓨ (favori) ailleurs, sans répéter Ⓐ.
        /// </summary>
        void UpdateHints()
        {
            var focused = FocusManager.GetFocusedElement() as DependencyObject;
            var episode = Tv.IsInside(focused, Episodes) ? Tv.ItemOf(Episodes, focused) as EpisodeItem : null;
            if (episode != null)
                OpenHint.Text = Tr.T("Lecture", "Play");
            else if (Tv.IsInside(focused, Seasons) && Tv.ItemOf(Seasons, focused) is CategoryItem)
                OpenHint.Text = Tr.T("Voir la saison", "Show season");
            else if (ReferenceEquals(focused, FavoriteButton))
                OpenHint.Text = FavoriteAction();
            else if (Tv.IsInside(focused, Plot))
                OpenHint.Text = Tr.T("Lire la suite", "Read more");
            else if (ReferenceEquals(focused, SeasonWatchedButton))
                OpenHint.Text = SeasonWatchedAction();
            else if (ReferenceEquals(focused, RetryButton))
                OpenHint.Text = Tr.T("Réessayer", "Retry");
            else
                OpenHint.Text = PlayText.Text;
            RestartHint.Visibility = RestartTarget(focused) != null ? Visibility.Visible : Visibility.Collapsed;
            FavoriteHint.Visibility = episode == null && !ReferenceEquals(focused, FavoriteButton) ? Visibility.Visible : Visibility.Collapsed;
            WatchedHint.Visibility = episode != null ? Visibility.Visible : Visibility.Collapsed;
            SummaryHint.Visibility = episode != null && episode.HasPlot ? Visibility.Visible : Visibility.Collapsed;
        }

        string FavoriteAction() =>
            series != null && app.Library.IsFavorite(series.Id) ? Tr.T("Retirer des favoris", "Remove from favorites") : Tr.T("Ajouter aux favoris", "Add to favorites");

        string SeasonWatchedAction() =>
            SeasonWatched() ? Tr.T("Marquer la saison comme non vue", "Mark season as unwatched") : Tr.T("Marquer la saison comme vue", "Mark season as watched");

        /// <summary>Épisode que Ⓧ relance depuis le début : l'épisode commencé sous le focus, ou celui de « Reprendre ».</summary>
        Episode RestartTarget(DependencyObject focused)
        {
            if (details == null) return null;
            if (Tv.IsInside(focused, Episodes))
                return Tv.ItemOf(Episodes, focused) is EpisodeItem item && app.Library.Resume(item.Episode.Id) != null ? item.Episode : null;
            return ReferenceEquals(focused, PlayButton) && next?.Resume != null ? next.Value.Episode : null;
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            if (series != null || !(e.Parameter is SeriesArgs args)) return;
            series = args.Series;
            group = args.Group;
            FillHeader();
            _ = LoadAsync();
        }

        public override void FocusDefault()
        {
            if (PlayButton.IsEnabled) PlayButton.Focus(FocusState.Keyboard);
            else if (RetryButton.Visibility == Visibility.Visible) RetryButton.Focus(FocusState.Keyboard);
            else FavoriteButton.Focus(FocusState.Keyboard);
        }

        void OnTopFocus(object sender, RoutedEventArgs e) => Scroller.ChangeView(null, 0, null);

        // ───────────────────────────── Chargement ─────────────────────────────

        async Task LoadAsync()
        {
            var repo = app.Repo;
            if (repo == null) return;
            StatePanel.Visibility = Visibility.Visible;
            StateRing.Visibility = Visibility.Visible;
            StateRing.IsActive = true;
            StateText.Text = Tr.T("Chargement des épisodes…", "Loading episodes…");
            RetryButton.Visibility = Visibility.Collapsed;
            SeriesDetails loaded;
            try
            {
                loaded = await repo.SeriesDetailsAsync(series);
            }
            catch (OperationCanceledException)
            {
                // Source remplacée ou supprimée pendant le chargement : rien à afficher
                return;
            }
            catch (Exception e)
            {
                ShowError(FluxException.MessageOf(e));
                return;
            }
            details = loaded;
            FillHeader();
            var all = details.AllEpisodes;
            if (all.Count == 0)
            {
                ShowError(Tr.T("Aucun épisode disponible pour le moment.", "No episodes available yet."));
                return;
            }
            StatePanel.Visibility = Visibility.Collapsed;
            StateRing.IsActive = false;
            seasons = details.SeasonNumbers.Select(n => new CategoryItem
            {
                Id = n.ToString(),
                Season = n,
                Name = n == 0 ? Tr.T("Épisodes spéciaux", "Specials") : Tr.T("Saison ", "Season ") + n,
            }).ToList();
            Seasons.ItemsSource = seasons;
            Seasons.Visibility = seasons.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            EpisodesHeader.Visibility = Visibility.Visible;
            Episodes.Visibility = Visibility.Visible;
            next = app.Library.Data.NextEpisode(all);
            var startSeason = next?.Episode.Season ?? seasons[0].Season;
            ShowSeason(seasons.FirstOrDefault(s => s.Season == startSeason) ?? seasons[0], false);
            PlayButton.IsEnabled = true;
            Refresh();
            if (FocusWaits) PlayButton.Focus(FocusState.Keyboard);
        }

        /// <summary>
        /// Focus resté sur l'étoile, où la page l'a mis en attendant les épisodes : il peut passer à « Lecture » (ou à
        /// « Réessayer »). Parti ailleurs pendant un chargement lent (menu), il y reste ; pas encore arrivé sur la page, il
        /// ira au bon endroit tout seul (<see cref="FocusDefault"/>).
        /// </summary>
        bool FocusWaits
        {
            get
            {
                var focused = FocusManager.GetFocusedElement();
                return focused == null || ReferenceEquals(focused, FavoriteButton);
            }
        }

        /// <summary>Fiche introuvable : le message, et « Réessayer » qui prend le focus.</summary>
        void ShowError(string text)
        {
            StateRing.IsActive = false;
            StateRing.Visibility = Visibility.Collapsed;
            StateText.Text = text;
            RetryButton.Visibility = Visibility.Visible;
            if (FocusWaits) RetryButton.Focus(FocusState.Keyboard);
        }

        void OnRetry(object sender, RoutedEventArgs e)
        {
            // Le focus quitte le bouton avant qu'il disparaisse
            FavoriteButton.Focus(FocusState.Keyboard);
            _ = LoadAsync();
        }

        void FillHeader()
        {
            TitleText.Text = series.Name;
            var parts = new List<string>();
            var year = details?.Year ?? series.Year;
            if (year != null) parts.Add(year.Value.ToString());
            if (details != null && details.Seasons.Count > 0)
                parts.Add(Format.Count(details.Seasons.Count, "saison", "saisons", "season", "seasons", "temporada", "temporadas"));
            var rating = details?.Rating ?? series.Rating;
            if (rating is double r && r > 0) parts.Add(Format.Rating(r));
            var genre = details?.Genre ?? series.Genre;
            if (!string.IsNullOrWhiteSpace(genre)) parts.Add(genre);
            MetaText.Text = string.Join(" · ", parts);
            Plot.Text = details?.Plot ?? series.Plot;
            var credits = new List<string>();
            if (!string.IsNullOrWhiteSpace(details?.Director)) credits.Add(Tr.T("Création : ", "Created by: ") + details.Director);
            if (!string.IsNullOrWhiteSpace(details?.Cast)) credits.Add(Tr.T("Avec : ", "Starring: ") + details.Cast);
            CreditsText.Text = string.Join("\n", credits);
            CreditsText.Visibility = credits.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            Poster.Url = Cover;
            Backdrop.Url = details?.Backdrop ?? Cover;
        }

        void ShowSeason(CategoryItem s, bool focusFirst)
        {
            if (details == null || !details.Seasons.TryGetValue(s.Season, out var list)) return;
            if (currentSeason != null) currentSeason.IsCurrent = false;
            currentSeason = s;
            s.IsCurrent = true;
            episodes = list.Select(e => new EpisodeItem(e, Cover)).ToList();
            ApplyMarks();
            Episodes.ItemsSource = episodes;
            SeasonTitle.Text = s.Name;
            SeasonCount.Text = Format.Count(episodes.Count, "épisode", "épisodes", "episode", "episodes", "episódio", "episódios");
            var target = next != null ? episodes.FirstOrDefault(x => x.Episode.Id == next.Value.Episode.Id) : null;
            if (target != null) Episodes.ScrollIntoView(target);
            if (focusFirst && episodes.Count > 0) _ = Tv.FocusItemAsync(Episodes, target ?? episodes[0]);
        }

        void ApplyMarks()
        {
            foreach (var item in episodes)
            {
                item.Progress = app.Library.Resume(item.Episode.Id)?.Fraction ?? 0;
                item.Watched = app.Library.IsWatched(item.Episode.Id);
            }
            UpdateSeasonWatched();
        }

        /// <summary>Tous les épisodes de la saison affichée sont vus.</summary>
        bool SeasonWatched() => episodes.Count > 0 && episodes.All(x => app.Library.IsWatched(x.Episode.Id));

        /// <summary>« Saison vue » : coche verte quand toute la saison est vue ; son action dite au Narrateur.</summary>
        void UpdateSeasonWatched()
        {
            SeasonWatchedButton.Visibility = episodes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            SeasonWatchedGlyph.Foreground = SeasonWatched() ? Tv.Brush(0xFF34D399) : Palette.Text;
            AutomationProperties.SetName(SeasonWatchedButton, SeasonWatchedAction());
        }

        /// <summary>
        /// Libellé de « Lecture » comme sur iPhone : « Reprendre S01E04 » (épisode commencé), « Lecture S01E01 » (rien vu),
        /// « Épisode suivant · S01E05 », ou « Revoir depuis le début » quand tout est vu.
        /// </summary>
        string PlayLabel()
        {
            if (next == null) return Tr.T("Revoir depuis le début", "Watch again from the start");
            var (ep, resume) = next.Value;
            if (resume != null) return Tr.T("Reprendre ", "Resume ") + ep.Label;
            var first = details?.AllEpisodes.FirstOrDefault();
            if (first != null && first.Id == ep.Id) return Tr.T("Lecture ", "Play ") + ep.Label;
            return Tr.T("Épisode suivant · ", "Next episode · ") + ep.Label;
        }

        void Refresh()
        {
            if (series == null) return;
            ApplyMarks();
            if (details != null)
            {
                next = app.Library.Data.NextEpisode(details.AllEpisodes);
                PlayText.Text = PlayLabel();
                AutomationProperties.SetName(PlayButton, PlayText.Text);
            }
            var fav = app.Library.IsFavorite(series.Id);
            FavoriteGlyph.Text = fav ? "" : "";
            FavoriteGlyph.Foreground = fav ? Palette.Gold : Palette.Text;
            // Narrateur : le bouton Favori n'a qu'une icône
            AutomationProperties.SetName(FavoriteButton, FavoriteAction());
            // Favori ajouté ou retiré, épisode à reprendre : les aides suivent
            UpdateHints();
        }

        // ───────────────────────────── Manette ─────────────────────────────

        void OnPlay(object sender, RoutedEventArgs e)
        {
            if (details == null) return;
            var all = details.AllEpisodes;
            if (all.Count == 0) return;
            var ep = next?.Episode ?? all[0];
            app.Play(ep, series, all, Cover, fromStart: next == null);
        }

        void OnFavorite(object sender, RoutedEventArgs e) => app.ToggleFavorite(series.Ref(group));

        /// <summary>« Saison vue » : toute la saison affichée vue, ou non vue si elle l'était déjà (un seul enregistrement).</summary>
        void OnSeasonWatched(object sender, RoutedEventArgs e)
        {
            if (currentSeason == null || episodes.Count == 0) return;
            var watched = !SeasonWatched();
            foreach (var item in episodes)
            {
                if (watched) app.Library.Data.MarkWatched(item.Episode.Id);
                else app.Library.Data.MarkUnwatched(item.Episode.Id);
            }
            app.Library.Flush();
            app.Library.NotifyChanged();
            app.Toast(watched
                ? currentSeason.Name + Tr.T(" : marquée comme vue", ": marked as watched")
                : currentSeason.Name + Tr.T(" : marquée comme non vue", ": marked as unwatched"));
        }

        void OnSeasonFocus(object sender, RoutedEventArgs e)
        {
            if (!(Tv.ItemOf(Seasons, e.OriginalSource) is CategoryItem s)) return;
            pendingSeason = s;
            seasonTimer.Stop();
            if (s != currentSeason) seasonTimer.Start();
        }

        void OnSeasonClick(object sender, ItemClickEventArgs e)
        {
            if (!(e.ClickedItem is CategoryItem s)) return;
            seasonTimer.Stop();
            ShowSeason(s, true);
        }

        void OnEpisodeClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is EpisodeItem item && details != null)
                app.Play(item.Episode, series, details.AllEpisodes, Cover);
        }

        /// <summary>
        /// Ⓨ ailleurs que sur un épisode : la série en favori, comme sur la fiche d'un film. Touche maintenue : une seule fois.
        /// </summary>
        void OnPageKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (series == null || !Keys.IsFavorite(e.Key)) return;
            e.Handled = true;
            if (!e.KeyStatus.WasKeyDown) OnFavorite(this, null);
        }

        /// <summary>
        /// Ⓨ (ou ☰) : épisode vu ou non vu ; Ⓧ : épisode commencé repris depuis le début ; ⧉ : son résumé en entier (la carte
        /// n'en montre que deux lignes).
        /// </summary>
        void OnEpisodeKeyDown(object sender, KeyRoutedEventArgs e)
        {
            var restart = Keys.IsX(e.Key);
            var summary = Keys.IsView(e.Key);
            if (!restart && !summary && !Keys.IsFavorite(e.Key) && !Keys.IsMenu(e.Key)) return;
            if (!(Tv.ItemOf(Episodes, e.OriginalSource) is EpisodeItem item)) return;
            if (summary)
            {
                if (!item.HasPlot) return;
                e.Handled = true;
                if (!e.KeyStatus.WasKeyDown) Reader.Show(item.Label + " · " + item.Title, item.Plot);
                return;
            }
            if (restart)
            {
                if (app.Library.Resume(item.Episode.Id) == null || details == null) return;
                e.Handled = true;
                if (!e.KeyStatus.WasKeyDown) app.Play(item.Episode, series, details.AllEpisodes, Cover, fromStart: true);
                return;
            }
            e.Handled = true;
            // Touche maintenue : une seule action, pas une rafale
            if (e.KeyStatus.WasKeyDown) return;
            var watched = !app.Library.IsWatched(item.Episode.Id);
            app.Library.SetWatched(item.Episode.Id, watched);
            app.Toast((watched ? Tr.T("Vu : ", "Watched: ") : Tr.T("Non vu : ", "Unwatched: ")) + item.Label);
        }

        /// <summary>Ⓧ sur « Reprendre S01E04 » : cet épisode depuis le début.</summary>
        void OnPlayKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (!Keys.IsX(e.Key) || details == null || next?.Resume == null) return;
            e.Handled = true;
            if (!e.KeyStatus.WasKeyDown) app.Play(next.Value.Episode, series, details.AllEpisodes, Cover, fromStart: true);
        }
    }
}
