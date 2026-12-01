using System;
using System.Collections.Generic;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;

namespace FluxTV.UI
{
    /// <summary>Rangée de cartes (accueil, recherche). Ⓐ ouvre la carte, Ⓨ l'ajoute aux favoris, ☰ ses options.</summary>
    public sealed partial class CardRow : UserControl
    {
        public event Action<CardItem> Invoked;
        public event Action<CardItem> FavoriteRequested;
        /// <summary>☰ sur une carte (sans abonné : comme Ⓨ).</summary>
        public event Action<CardItem> MenuRequested;
        /// <summary>Carte affichée à l'écran (chargement du programme d'une chaîne).</summary>
        public event Action<CardItem> Realized;

        public CardRow()
        {
            InitializeComponent();
            Visibility = Visibility.Collapsed;
        }

        public string Title
        {
            get => Header.Text;
            set => Header.Text = value ?? "";
        }

        public DataTemplate CardTemplate
        {
            get => Cards.ItemTemplate;
            set => Cards.ItemTemplate = value;
        }

        public bool ShowCount { get; set; }

        public IList<CardItem> Items { get; private set; } = new List<CardItem>();

        /// <summary>
        /// Remplace les cartes (rangée masquée si vide). Mêmes cartes dans le même ordre : celles affichées
        /// restent (le focus aussi), seules leurs valeurs qui changent (programme, avancement, vu) sont mises à jour.
        /// </summary>
        public void SetItems(IList<CardItem> items)
        {
            items = items ?? new List<CardItem>();
            if (Cards.ItemsSource != null && Same(Items, items))
            {
                for (int i = 0; i < items.Count; i++) Items[i].UpdateFrom(items[i]);
            }
            else
            {
                Items = items;
                Cards.ItemsSource = Items;
            }
            CountText.Text = ShowCount && Items.Count > 0 ? Items.Count.ToString() : "";
            Visibility = Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        static bool Same(IList<CardItem> a, IList<CardItem> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
                if (!a[i].SameCard(b[i])) return false;
            return true;
        }

        public ListView ListView => Cards;

        public bool FocusFirst() => Items.Count > 0 && Tv.FocusIndex(Cards, 0);

        public bool ContainsFocus => Tv.IsInside(FocusManager.GetFocusedElement() as DependencyObject, Cards);

        void OnItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is CardItem item) Invoked?.Invoke(item);
        }

        void OnKeyDown(object sender, KeyRoutedEventArgs e)
        {
            var favorite = Keys.IsFavorite(e.Key);
            if (!favorite && !Keys.IsMenu(e.Key)) return;
            if (Tv.ItemOf(Cards, e.OriginalSource) is CardItem item)
            {
                e.Handled = true;
                // Touche maintenue : une seule action, pas une rafale
                if (e.KeyStatus.WasKeyDown) return;
                if (!favorite && MenuRequested != null) MenuRequested(item);
                else FavoriteRequested?.Invoke(item);
            }
        }

        void OnContainerChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            // Modèles rendus par phases (x:Phase) : l'évènement revient à chaque phase, la carte n'est signalée qu'une fois
            if (args.InRecycleQueue || args.Phase != 0) return;
            if (args.Item is CardItem item) Realized?.Invoke(item);
        }
    }
}
