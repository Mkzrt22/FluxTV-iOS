using System;
using System.Collections.Generic;
using System.Linq;

namespace FluxTV.Core
{
    /// <summary>
    /// « Mes pays et catégories » d'une source : pays gardés, et ordre des catégories. Les listes, le guide, la recherche et le
    /// zapping suivent ; un favori d'un autre pays reste là. Ne se modifie pas : chaque choix en donne un nouveau.
    /// </summary>
    public sealed class CatalogChoices
    {
        public static readonly CatalogChoices Default = new CatalogChoices(null, null);

        readonly HashSet<string> countries;
        /// <summary>Par genre (« live », « vod », « series ») : identifiants des catégories, de la première à la dernière.</summary>
        readonly Dictionary<string, List<string>> order;

        CatalogChoices(IEnumerable<string> countries, Dictionary<string, List<string>> order)
        {
            this.countries = new HashSet<string>(countries ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
            this.order = order ?? new Dictionary<string, List<string>>(StringComparer.Ordinal);
        }

        public bool IsEmpty => countries.Count == 0 && order.Count == 0;

        // ───────────────────────────── Pays ─────────────────────────────

        /// <summary>Pays gardés (<see cref="Core.Countries.None"/> : ce qui n'en précise pas) ; aucun : tous.</summary>
        public IReadOnlyCollection<string> Countries => countries;

        /// <summary>Contenu de ce pays montré dans les listes.</summary>
        public bool Keeps(string country) => countries.Count == 0 || countries.Contains(country ?? "");

        public bool Has(string country) => countries.Contains(country);

        /// <summary>
        /// Appui sur un pays. Depuis « Tous les pays », le premier pays choisi garde aussi ce qui n'en précise pas (case visible,
        /// à décocher si on veut) ; tout cocher, ou tout décocher, revient à « Tous les pays ».
        /// </summary>
        public CatalogChoices Toggle(string country, ICollection<string> known)
        {
            var next = new HashSet<string>(countries, StringComparer.Ordinal);
            if (next.Count == 0)
            {
                next.Add(country);
                if (country.Length > 0 && known.Contains(Core.Countries.None)) next.Add(Core.Countries.None);
            }
            else if (!next.Remove(country)) next.Add(country);
            return WithCountries(known.Count > 0 && next.IsSupersetOf(known) ? null : next);
        }

        /// <summary>Pays gardés ; null : tous.</summary>
        public CatalogChoices WithCountries(IEnumerable<string> kept) => new CatalogChoices(kept, order);

        // ───────────────────────────── Ordre des catégories ─────────────────────────────

        static string Family(ContentKind kind) => kind == ContentKind.Live ? "live" : kind == ContentKind.Movie ? "vod" : "series";

        public bool HasOrder(ContentKind kind) => order.ContainsKey(Family(kind));

        public bool HasAnyOrder => order.Count > 0;

        /// <summary>Ordre choisi : identifiants des catégories (null : celui du fournisseur).</summary>
        public IEnumerable<string> Order(ContentKind kind) => order.TryGetValue(Family(kind), out var ids) ? ids : null;

        /// <summary>Catégories dans l'ordre choisi ; celles apparues depuis suivent, dans l'ordre du fournisseur.</summary>
        public List<Category> Sorted(List<Category> categories, ContentKind kind)
        {
            if (!order.TryGetValue(Family(kind), out var chosen) || categories.Count < 2) return categories;
            var rank = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var id in chosen)
                if (!rank.ContainsKey(id)) rank[id] = rank.Count;
            // Tri stable : à rang égal, l'ordre du fournisseur
            return categories.OrderBy(c => rank.TryGetValue(c.Id ?? "", out var r) ? r : int.MaxValue).ToList();
        }

        /// <summary>
        /// Nouvel ordre des catégories affichées ; celles qui ne le sont pas en ce moment (autre pays, masquées) gardent le leur
        /// après elles.
        /// </summary>
        public CatalogChoices WithOrder(List<string> shown, ContentKind kind)
        {
            var family = Family(kind);
            var visible = new HashSet<string>(shown, StringComparer.Ordinal);
            var rest = order.TryGetValue(family, out var chosen) ? chosen.Where(id => !visible.Contains(id)) : Enumerable.Empty<string>();
            return WithFamily(family, shown.Concat(rest).ToList());
        }

        /// <summary>Retour à l'ordre du fournisseur.</summary>
        public CatalogChoices WithoutOrder(ContentKind kind) => WithFamily(Family(kind), null);

        CatalogChoices WithFamily(string family, List<string> ids)
        {
            var next = new Dictionary<string, List<string>>(order, StringComparer.Ordinal);
            if (ids == null || ids.Count == 0) next.Remove(family);
            else next[family] = ids;
            return new CatalogChoices(countries, next);
        }

        // ───────────────────────────── Enregistrement ─────────────────────────────

        /// <summary>Choix de deux adresses du même abonnement : ceux-ci d'abord, complétés par les autres.</summary>
        public CatalogChoices MergedWith(CatalogChoices more)
        {
            if (more.IsEmpty) return this;
            var next = new Dictionary<string, List<string>>(order, StringComparer.Ordinal);
            foreach (var o in more.order)
                if (!next.ContainsKey(o.Key)) next[o.Key] = o.Value;
            return new CatalogChoices(countries.Count > 0 ? countries : more.countries, next);
        }

        static string List(IEnumerable<string> items) => "[" + string.Join(",", items.Select(Json.Quote)) + "]";

        public string ToJson() =>
            "{\"countries\":" + List(countries.OrderBy(c => c, StringComparer.Ordinal)) + ",\"order\":{"
            + string.Join(",", order.OrderBy(o => o.Key, StringComparer.Ordinal).Select(o => Json.Quote(o.Key) + ":" + List(o.Value))) + "}}";

        /// <summary>Choix relus (null ou abîmés : aucun).</summary>
        public static CatalogChoices From(Dictionary<string, object> o)
        {
            if (o == null) return Default;
            var order = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var kv in o.Obj("order") ?? new Dictionary<string, object>())
                if (kv.Value is List<object> ids && ids.OfType<string>().Any()) order[kv.Key] = ids.OfType<string>().ToList();
            return new CatalogChoices((o.Arr("countries") ?? new List<object>()).OfType<string>(), order);
        }
    }

    /// <summary>
    /// Direct tel qu'il est montré : sans ce qui est masqué, dans les pays gardés, dans l'ordre choisi des catégories. Fait une
    /// fois pour toutes les listes (une source peut avoir 30 000 chaînes), et refait seulement si l'un de ces choix change.
    /// </summary>
    public sealed class ShownLive
    {
        static readonly List<LiveChannel> NoChannels = new List<LiveChannel>();

        readonly Dictionary<string, List<LiveChannel>> byCategory = new Dictionary<string, List<LiveChannel>>(StringComparer.Ordinal);
        readonly Dictionary<string, Category> known = new Dictionary<string, Category>(StringComparer.Ordinal);

        /// <summary>Catégories montrées ; avec un choix de pays, celles à qui il reste une chaîne.</summary>
        public List<Category> Categories { get; }
        /// <summary>Toutes les chaînes montrées ; elles suivent l'ordre choisi des catégories s'il y en a un.</summary>
        public List<LiveChannel> Channels { get; } = new List<LiveChannel>();

        /// <param name="hideAdult">Réglage « Masquer les contenus pour adultes ».</param>
        /// <param name="hidden">Catégorie masquée par le contrôle parental.</param>
        public ShownLive(LiveCatalog live, bool hideAdult, Func<string, bool> hidden, CatalogChoices choices)
        {
            var off = new HashSet<string>(StringComparer.Ordinal);
            foreach (var c in live.Categories)
            {
                if (!known.ContainsKey(c.Id)) known[c.Id] = c;
                if ((hideAdult && c.IsAdult) || hidden(c.Id)) off.Add(c.Id);
            }
            // « Autres » masquée : aussi les chaînes d'une catégorie inconnue, qui y sont rangées
            var unknownOff = off.Contains("");
            foreach (var ch in live.Channels)
            {
                if (off.Contains(ch.CategoryId) || (hideAdult && ch.IsAdult)) continue;
                if (!known.TryGetValue(ch.CategoryId, out var category) && unknownOff) continue;
                if (!choices.Keeps(Countries.Of(ch, category))) continue;
                Channels.Add(ch);
                if (!byCategory.TryGetValue(ch.CategoryId, out var list)) byCategory[ch.CategoryId] = list = new List<LiveChannel>();
                list.Add(ch);
            }
            var shown = live.Categories.Where(c => !off.Contains(c.Id) && (choices.Countries.Count == 0 || byCategory.ContainsKey(c.Id))).ToList();
            Categories = choices.Sorted(shown, ContentKind.Live);
            if (!choices.HasOrder(ContentKind.Live)) return;
            // « Toutes les chaînes » et le zapping suivent les catégories ; les chaînes sans catégorie connue viennent à la fin
            var ordered = new List<LiveChannel>(Channels.Count);
            foreach (var id in Categories.Select(c => c.Id).Distinct(StringComparer.Ordinal)) ordered.AddRange(Of(id));
            ordered.AddRange(Channels.Where(ch => !known.ContainsKey(ch.CategoryId)));
            Channels = ordered;
        }

        /// <summary>Chaînes montrées d'une catégorie (liste partagée : à ne pas modifier).</summary>
        public List<LiveChannel> Of(string categoryId) => byCategory.TryGetValue(categoryId ?? "", out var list) ? list : NoChannels;

        public Category CategoryOf(LiveChannel ch) => known.TryGetValue(ch.CategoryId, out var c) ? c : null;
    }
}
