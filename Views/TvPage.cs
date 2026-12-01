using FluxTV.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Navigation;

namespace FluxTV.Views
{
    /// <summary>
    /// Page de l'app : au retour (Ⓑ), le focus revient sur l'élément d'où l'on était parti ; en revenant sur
    /// la page par le menu, sur le dernier élément choisi.
    /// </summary>
    public class TvPage : Page
    {
        object savedFocus;
        object savedItem;
        object lastFocus;
        object lastItem;
        bool restorePending;
        bool focusOnLoad;

        public TvPage()
        {
            Loaded += OnLoadedRestore;
            GotFocus += OnAnyGotFocus;
        }

        /// <summary>Dernier élément focalisé sur la page et, pour une carte de liste, l'élément qu'elle montrait.</summary>
        void OnAnyGotFocus(object sender, RoutedEventArgs e)
        {
            if (!(e.OriginalSource is Control c)) return;
            lastFocus = c;
            lastItem = ItemOf(c);
        }

        /// <summary>Élément d'une liste montré par une carte (null pour un autre élément).</summary>
        static object ItemOf(object element) =>
            element is SelectorItem c && ItemsControl.ItemsControlFromItemContainer(c) is ItemsControl owner ? owner.ItemFromContainer(c) : null;

        /// <summary>Focus actuel (et pour une carte de liste, l'élément qu'elle montre), à redonner avec <see cref="Refocus"/>.</summary>
        public static (object Element, object Item) CaptureFocus()
        {
            var element = FocusManager.GetFocusedElement();
            return (element, ItemOf(element));
        }

        /// <summary>
        /// Redonne un focus capturé (fermeture du lecteur) ; false s'il n'est plus là (la page choisit alors avec
        /// FocusDefault). Une page peut viser autre chose (le Direct : la chaîne regardée en dernier).
        /// </summary>
        public virtual bool Refocus((object Element, object Item) saved) => RestoreFocus(saved.Element, saved.Item);

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            savedFocus = FocusManager.GetFocusedElement();
            savedItem = ReferenceEquals(savedFocus, lastFocus) ? lastItem : null;
            base.OnNavigatedFrom(e);
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            restorePending = e.NavigationMode == NavigationMode.Back;
        }

        void OnLoadedRestore(object sender, RoutedEventArgs e)
        {
            if (restorePending)
            {
                restorePending = false;
                focusOnLoad = false;
                var target = savedFocus;
                var item = savedItem;
                Tv.Later(() =>
                {
                    if (!RestoreFocus(target, item)) FocusDefault();
                });
            }
            else if (focusOnLoad)
            {
                focusOnLoad = false;
                Tv.Later(FocusLast);
            }
        }

        /// <summary>
        /// Focus dès que la page est affichée : sur le dernier élément choisi (retour sur la page par le menu),
        /// sinon sur l'élément principal.
        /// </summary>
        public void RequestFocus()
        {
            if (IsLoaded) Tv.Later(FocusLast);
            else focusOnLoad = true;
        }

        void FocusLast()
        {
            if (!RestoreFocus(lastFocus, lastItem)) FocusDefault();
        }

        /// <summary>
        /// Remet le focus sur un élément mémorisé. Une carte de liste n'est reprise que si elle montre encore le
        /// même élément (les listes recyclent leurs cartes) ; sinon cet élément est cherché dans la liste.
        /// </summary>
        bool RestoreFocus(object element, object item)
        {
            if (!(element is SelectorItem container)) return Tv.FocusControl(element);
            var owner = ItemsControl.ItemsControlFromItemContainer(container);
            if (owner == null || item == null) return false;
            if (ReferenceEquals(owner.ItemFromContainer(container), item) && Tv.FocusControl(container)) return true;
            return Tv.FocusControl(owner.ContainerFromItem(item));
        }

        /// <summary>La page a de quoi recevoir le focus (contenu chargé) : l'intro peut s'effacer.</summary>
        public virtual bool CanTakeFocus => true;

        /// <summary>Élément qui prend le focus à l'arrivée sur la page.</summary>
        public virtual void FocusDefault() => Tv.FocusFirst(this);

        /// <summary>Ⓑ : true si la page l'a traité (fermeture d'un formulaire, d'un panneau…).</summary>
        public virtual bool HandleBack() => false;
    }
}
