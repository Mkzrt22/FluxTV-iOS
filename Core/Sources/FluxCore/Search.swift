import Foundation

/**
 Pertinence d'un nom pour une recherche (accents, majuscules et espaces en trop ignorés) : d'abord les noms égaux, puis
 ceux qui commencent par la recherche, puis ceux dont un mot commence par elle, enfin ceux qui la contiennent, ou qui
 contiennent tous ses mots dans n'importe quel ordre. Même règle que sur Xbox.
 */
enum SearchRank {
    static let equal = 0, startsWith = 1, wordStartsWith = 2, contains = 3

    /// nil : absent, ou recherche vide.
    static func of(_ name: String, _ query: String) -> Int? {
        let q = SearchQuery(query), n = key(name)
        return n.withUnsafeBufferPointer { q.rank($0) }
    }

    /// Texte plié, une seule espace entre les mots.
    static func key(_ s: String) -> [UInt8] {
        Array(TextTools.fold(s).split(whereSeparator: \.isWhitespace).joined(separator: " ").utf8)
    }
}

/// Recherche tapée, préparée une fois pour toute une liste.
struct SearchQuery: Sendable {
    private let whole: [UInt8]
    private let words: [[UInt8]]

    init(_ text: String) {
        whole = SearchRank.key(text)
        words = whole.split(separator: 0x20).map(Array.init)
    }

    var isEmpty: Bool { whole.isEmpty }

    func rank(_ name: UnsafeBufferPointer<UInt8>) -> Int? {
        guard !whole.isEmpty, !name.isEmpty else { return nil }
        if var at = Self.find(whole, in: name, from: 0) {
            if at == 0 { return name.count == whole.count ? SearchRank.equal : SearchRank.startsWith }
            // La recherche au début d'un mot (« man » dans « Spider-Man », « odyssee » dans « L’Odyssée »)
            while true {
                if !Self.endsWithLetter(name, before: at) { return SearchRank.wordStartsWith }
                guard let next = Self.find(whole, in: name, from: at + 1) else { return SearchRank.contains }
                at = next
            }
        }
        guard words.count > 1, words.allSatisfy({ Self.find($0, in: name, from: 0) != nil }) else { return nil }
        return SearchRank.contains
    }

    private static func find(_ what: [UInt8], in text: UnsafeBufferPointer<UInt8>, from start: Int) -> Int? {
        guard let first = what.first, text.count - start >= what.count else { return nil }
        for i in start...(text.count - what.count) where text[i] == first {
            var j = 1
            while j < what.count, text[i + j] == what[j] { j += 1 }
            if j == what.count { return i }
        }
        return nil
    }

    /// Lettre ou chiffre juste avant cette position (UTF-8 ; hors de l'ASCII, seule la ponctuation courante n'en est pas).
    private static func endsWithLetter(_ text: UnsafeBufferPointer<UInt8>, before end: Int) -> Bool {
        let b = text[end - 1]
        if b < 0x80 { return (0x30...0x39).contains(b) || (0x41...0x5A).contains(b) || (0x61...0x7A).contains(b) }
        var i = end - 1
        while i > 0, text[i] & 0xC0 == 0x80 { i -= 1 }
        return !(text[i] == 0xC2 || (text[i] == 0xE2 && i + 1 < end && text[i + 1] <= 0x81))       // « » · ’ – — …
    }
}

/// Liste prête à être cherchée à chaque lettre tapée : ses noms pliés tiennent dans un seul bloc (des dizaines de milliers).
struct SearchIndex<Item: Sendable>: Sendable {
    let items: [Item]
    private let text: [UInt8]
    /// Début de chaque nom dans `text`, et la fin du dernier.
    private let starts: [Int]

    init(_ items: [Item] = [], name: (Item) -> String = { _ in "" }) {
        self.items = items
        var text: [UInt8] = [], starts = [0]
        text.reserveCapacity(items.count * 24)
        starts.reserveCapacity(items.count + 1)
        for item in items {
            text += SearchRank.key(name(item))
            starts.append(text.count)
        }
        self.text = text
        self.starts = starts
    }

    /// Les meilleurs résultats : par rang, puis les noms les plus courts d'abord, puis dans l'ordre d'origine.
    func top(_ max: Int, _ query: SearchQuery) -> [Item] {
        guard !query.isEmpty, max > 0 else { return [] }
        var found: [(rank: Int, length: Int, index: Int)] = []
        text.withUnsafeBufferPointer { all in
            for i in items.indices {
                let name = UnsafeBufferPointer(rebasing: all[starts[i]..<starts[i + 1]])
                if let rank = query.rank(name) { found.append((rank, name.count, i)) }
            }
        }
        found.sort { ($0.rank, $0.length, $0.index) < ($1.rank, $1.length, $1.index) }
        return found.prefix(max).map { items[$0.index] }
    }
}

/// Dernières recherches, la plus récente d'abord. Accents et majuscules ne comptent pas : « Été » remplace « ete ».
enum RecentSearches {
    static let max = 8

    static func adding(_ text: String, to list: [String]) -> [String] {
        let q = text.split(whereSeparator: \.isWhitespace).joined(separator: " ")
        guard q.count >= 2 else { return list }
        return Array(([q] + removing(q, from: list)).prefix(max))
    }

    static func removing(_ text: String, from list: [String]) -> [String] {
        let key = SearchRank.key(text)
        return list.filter { SearchRank.key($0) != key }
    }
}
