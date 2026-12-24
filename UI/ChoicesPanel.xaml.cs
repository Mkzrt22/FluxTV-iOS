using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using FluxTV.Core;
using FluxTV.Services;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;

namespace FluxTV.UI
{
    /// <summary>Ligne de « Mes pays et catégories » : un pays à garder, une catégorie à ranger, ou le retour à l'état de départ.</summary>
    public sealed class ChoiceItem : Bindable
    {
        /// <summary>Code du pays ou identifiant de la catégorie ; null : « Tous les pays », « Remettre l’ordre du fournisseur ».</summary>
        public string Id { get; set; }
        public string Name { get; set; }
        public string Detail { get; set; }
        /// <summary>Pays : une case à cocher.</summary>
        public bool IsCheck { get; set; }
        public bool IsUndo { get; set; }
        public bool IsCategory => !IsCheck && !IsUndo;

        bool isKept;
        public bool IsKept { get => isKept; set => Set(ref isKept, value); }

        string rank;
        /// <summary>Catégorie : sa place, de 1 à la dernière.</summary>
        public string Rank { get => rank; set => Set(ref rank, value); }

        bool isMoving;
        public bool IsMoving { get => isMoving; set => Set(ref isMoving, value); }

        /// <summary>Nom lu par le Narrateur : place, nom, ce qu'il compte, coché ou en déplacement.</summary>
        public override string ToString() =>
            Spoken.Join(rank, Name, Detail, isKept ? Tr.T("coché", "checked") : null, isMoving ? Tr.T("en déplacement", "moving") : null);
    }

    /// <summary>
    /// « Mes pays et catégories » (<see cref="Modal"/>) : les pays gardés, puis l'ordre des catégories du direct, des films et des
    /// séries. Chaque choix est enregistré tout de suite ; les listes de l'app sont refaites à la fermeture.
    /// </summary>
    public sealed partial class ChoicesPanel : Modal
    {
        static readonly ContentKind[] Kinds = { ContentKind.Live, ContentKind.Movie, ContentKind.Series };

        readonly AppState app = AppState.Current;
        readonly CatalogChoices initial = AppState.Current.Choices;
        /// <summary>Onglet montré : les pays, puis les catégories de chaque genre (<see cref="Kinds"/>).</summary>
        int tab;
        int token;
        List<Countries.Count> found;
        ObservableCollection<ChoiceItem> items = new ObservableCollection<ChoiceItem>();
        ChoiceItem moving;
        /// <summary>Déplacement : Ⓐ appuyé une nouvelle fois ; relâché, il valide (celui qui l'a commencé ne compte pas).</summary>
        bool armed;

        /// <param name="sample">Captures automatiques : pays à montrer à la place de ceux de la source.</param>
        ChoicesPanel(List<Countries.Count> sample = null, int tab = 0)
        {
            InitializeComponent();
            found = sample;
            PreviewKeyDown += OnPanelPreviewKeyDown;
            PreviewKeyUp += OnPanelPreviewKeyUp;
            GotFocus += (s, e) => UpdateHints();
            ShowTab(tab);
        }

        public static void Show()
        {
            if (AppState.Current.Repo != null) new ChoicesPanel().Open();
        }

        protected override void FocusFirst()
        {
            if (!Tv.FocusIndex(List, 0)) CloseButton.Focus(FocusState.Keyboard);
        }

        protected override void OnBack()
        {
            if (moving != null) EndMove();
            else Close();
        }

        protected override void OnClosed()
        {
            token++;
            if (!ReferenceEquals(initial, app.Choices)) app.NotifyFilterChanged();
        }

        void OnClose(object sender, RoutedEventArgs e) => Close();

        // ───────────────────────────── Onglets ─────────────────────────────

        void OnTab(object sender, RoutedEventArgs e) => ShowTab(Tabs.Children.IndexOf((UIElement)sender));

        async void ShowTab(int index)
        {
            EndMove();
            tab = index;
            for (int i = 0; i < Tabs.Children.Count; i++)
            {
                var b = (Button)Tabs.Children[i];
                b.ClearValue(BackgroundProperty);
                b.ClearValue(ForegroundProperty);
                if (i != tab) continue;
                b.Background = Palette.AccentSoft;
                b.Foreground = Palette.Text;
            }
            IntroText.Text = tab == 0
                ? Tr.T("Garde les pays qui t’intéressent et range tes catégories\u00A0: listes, guide et zapping suivent.",
                       "Keep the countries you care about and arrange your categories: lists, guide and channel surfing follow.")
                : Tr.T("Monte ou descends une catégorie\u00A0: elle garde cette place partout dans l’app.",
                       "Move a category up or down: it keeps that place everywhere in the app.");
            // Le focus attend sur « Fermer » que la nouvelle liste soit là
            if (Tv.FocusedItem(List) != null) CloseButton.Focus(FocusState.Keyboard);
            List.ItemsSource = null;
            StateText.Text = "";
            Ring.IsActive = true;
            var mine = ++token;
            List<ChoiceItem> made = null;
            string nothing;
            try
            {
                made = tab == 0 ? await CountryRowsAsync() : await CategoryRowsAsync(Kinds[tab - 1]);
                nothing = tab == 0
                    ? Tr.T("Aucun pays reconnu dans les noms de tes chaînes\u00A0: tout reste affiché.", "No country found in your channel names: everything stays visible.")
                    : app.NothingForCountries() ?? Tr.T("Pas encore de catégories ici.", "No categories here yet.");
            }
            catch (Exception e)
            {
                nothing = FluxException.MessageOf(e);
            }
            // Autre onglet, ou panneau refermé entre-temps
            if (mine != token) return;
            Ring.IsActive = false;
            items = new ObservableCollection<ChoiceItem>(made ?? new List<ChoiceItem>());
            List.ItemsSource = items;
            StateText.Text = items.Count == 0 ? nothing : "";
            if (IsLoaded) FocusFirst();
            UpdateHints();
        }

        // ───────────────────────────── Pays ─────────────────────────────

        async Task<List<ChoiceItem>> CountryRowsAsync()
        {
            found = found ?? await app.CountriesAsync();
            var rows = new List<ChoiceItem>();
            if (found.All(c => c.Code == Countries.None)) return rows;
            rows.Add(new ChoiceItem { IsCheck = true, Name = Countries.Summary(new string[0]) });
            foreach (var c in found)
                rows.Add(new ChoiceItem
                {
                    Id = c.Code,
                    IsCheck = true,
                    Name = Countries.Name(c.Code),
                    Detail = c.Channels > 0 ? Format.Count(c.Channels, "chaîne", "chaînes", "channel", "channels", "canal", "canais")
                        : Format.Count(c.Categories, "catégorie", "catégories", "category", "categories", "categoria", "categorias"),
                });
            Mark(rows);
            return rows;
        }

        /// <summary>Cases cochées : « Tous les pays », ou ceux qui sont gardés.</summary>
        void Mark(IEnumerable<ChoiceItem> rows)
        {
            var choices = app.Choices;
            foreach (var r in rows) r.IsKept = r.Id == null ? choices.Countries.Count == 0 : choices.Has(r.Id);
        }

        void Toggle(ChoiceItem country)
        {
            app.Library.SetChoices(country.Id == null ? app.Choices.WithCountries(null) : app.Choices.Toggle(country.Id, found.Select(c => c.Code).ToList()));
            Mark(items);
        }

        // ───────────────────────────── Ordre des catégories ─────────────────────────────

        async Task<List<ChoiceItem>> CategoryRowsAsync(ContentKind kind)
        {
            var list = await app.ShownCategoriesAsync(kind);
            var rows = list.Select((c, i) => new ChoiceItem
            {
                Id = c.Id,
                Name = c.Name,
                Rank = (i + 1).ToString(),
                Detail = kind != ContentKind.Live ? null
                    : Format.Count(app.VisibleChannels(c.Id).Count, "chaîne", "chaînes", "channel", "channels", "canal", "canais"),
            }).ToList();
            if (rows.Count > 0 && app.Choices.HasOrder(kind)) rows.Insert(0, UndoRow());
            return rows;
        }

        static ChoiceItem UndoRow() => new ChoiceItem { IsUndo = true, Name = Tr.T("Remettre l’ordre du fournisseur", "Restore the provider’s order") };

        void StartMove(ChoiceItem item)
        {
            if (items.Count(i => i.IsCategory) < 2) return;
            moving = item;
            armed = false;
            item.IsMoving = true;
            UpdateHints();
        }

        /// <summary>
        /// Un cran plus haut ou plus bas. C'est la voisine qui change de place : la ligne déplacée garde son conteneur, et donc le
        /// focus (comme un favori du Direct).
        /// </summary>
        void MoveBy(int delta)
        {
            var i = items.IndexOf(moving);
            var j = i + delta;
            if (i < 0 || j < 0 || j >= items.Count || !items[j].IsCategory) return;
            var neighbor = items[j];
            items.RemoveAt(j);
            items.Insert(i, neighbor);
            Save();
            if (!ReferenceEquals(Tv.FocusedItem(List), moving)) Tv.FocusIndex(List, j);
            (List.ContainerFromItem(moving) as UIElement)?.StartBringIntoView();
        }

        void EndMove()
        {
            if (moving == null) return;
            moving.IsMoving = false;
            moving = null;
            ShowUndo();
            UpdateHints();
        }

        void MoveFirst(ChoiceItem item)
        {
            var first = items[0].IsCategory ? 0 : 1;
            var i = items.IndexOf(item);
            if (i <= first) return;
            items.RemoveAt(i);
            items.Insert(first, item);
            Save();
            ShowUndo();
            _ = Tv.FocusItemAsync(List, item);
        }

        /// <summary>Ordre à l'écran enregistré ; les places affichées suivent.</summary>
        void Save()
        {
            var shown = items.Where(i => i.IsCategory).ToList();
            for (int i = 0; i < shown.Count; i++) shown[i].Rank = (i + 1).ToString();
            app.Library.SetChoices(app.Choices.WithOrder(shown.Select(i => i.Id).ToList(), Kinds[tab - 1]));
        }

        /// <summary>« Remettre l’ordre du fournisseur » : en tête de liste dès qu'un ordre a été choisi.</summary>
        void ShowUndo()
        {
            if (tab > 0 && items.Count > 0 && !items[0].IsUndo && app.Choices.HasOrder(Kinds[tab - 1])) items.Insert(0, UndoRow());
        }

        // ───────────────────────────── Manette ─────────────────────────────

        void OnItemClick(object sender, ItemClickEventArgs e)
        {
            // Souris pendant un déplacement : il se termine
            if (moving != null) EndMove();
            else if (!(e.ClickedItem is ChoiceItem item)) return;
            else if (item.IsCheck) Toggle(item);
            else if (item.IsCategory) StartMove(item);
            else
            {
                app.Library.SetChoices(app.Choices.WithoutOrder(Kinds[tab - 1]));
                ShowTab(tab);
            }
        }

        void OnPanelPreviewKeyDown(object sender, KeyRoutedEventArgs e)
        {
            var k = e.Key;
            if (k == Windows.System.VirtualKey.GamepadB || k == Windows.System.VirtualKey.Escape) return;
            if (moving != null)
            {
                e.Handled = true;
                if (Keys.IsUp(k) || Keys.IsDown(k)) MoveBy(Keys.IsDown(k) ? 1 : -1);
                else if (Keys.IsAccept(k) && !e.KeyStatus.WasKeyDown) armed = true;
                return;
            }
            var previous = Keys.IsPreviousPage(k) || Keys.IsLeft(k);
            if (previous || Keys.IsNextPage(k) || Keys.IsRight(k))
            {
                e.Handled = true;
                var next = tab + (previous ? -1 : 1);
                if (!e.KeyStatus.WasKeyDown && next >= 0 && next < Tabs.Children.Count) ShowTab(next);
                return;
            }
            if (!Keys.IsX(k) || !(Tv.FocusedItem(List) is ChoiceItem item) || !item.IsCategory) return;
            e.Handled = true;
            if (!e.KeyStatus.WasKeyDown) MoveFirst(item);
        }

        void OnPanelPreviewKeyUp(object sender, KeyRoutedEventArgs e)
        {
            if (moving == null || !Keys.IsAccept(e.Key)) return;
            e.Handled = true;
            if (armed) EndMove();
        }

        void UpdateHints()
        {
            var item = Tv.FocusedItem(List) as ChoiceItem;
            var category = item?.IsCategory == true;
            Visibility When(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;
            MoveHint.Visibility = When(moving != null);
            AcceptHint.Text = moving != null ? Tr.T("Valider", "Done") : category ? Tr.T("Déplacer", "Move")
                : item == null ? Tr.T("Fermer", "Close") : Tr.T("Choisir", "Select");
            FirstHint.Visibility = When(moving == null && category);
            TabHint.Visibility = When(moving == null);
        }

        // ───────────────────────────── Captures automatiques ─────────────────────────────

        /// <summary>
        /// Pays d'un gros abonnement (la démonstration n'en a pas), dont deux gardés ; ou une catégorie du direct en déplacement.
        /// Rien n'est enregistré.
        /// </summary>
        public static async void ShowForTest(bool order)
        {
            var panel = new ChoicesPanel(new List<Countries.Count>
            {
                new Countries.Count { Code = "FR", Channels = 1312 }, new Countries.Count { Code = "BE", Channels = 214 },
                new Countries.Count { Code = "GB", Channels = 187 }, new Countries.Count { Code = "PT", Channels = 96 },
                new Countries.Count { Code = "BR", Channels = 64 }, new Countries.Count { Code = "AFR", Channels = 41 },
                new Countries.Count { Code = "IT", Categories = 12 }, new Countries.Count { Code = "", Channels = 58 },
            }, order ? 1 : 0);
            if (!panel.Open()) return;
            await Task.Delay(700);
            if (order)
            {
                if (panel.items.Count < 2) return;
                Tv.FocusIndex(panel.List, 1);
                panel.StartMove(panel.items[1]);
                return;
            }
            foreach (var c in panel.items) c.IsKept = c.Id == "FR" || c.Id == "BE";
            Tv.FocusIndex(panel.List, 2);
        }
    }
}
