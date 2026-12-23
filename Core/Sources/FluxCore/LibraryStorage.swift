import Foundation

/// Endroit où sont enregistrés favoris, reprises et historique.
protocol LibraryStorage: Sendable {
    func load() -> LibraryArchive
    func save(_ archive: LibraryArchive) throws
}

/// Mise en forme : JSON lisible, compressé quand la place compte.
enum LibraryCodec {
    static func encode(_ archive: LibraryArchive) throws -> Data {
        let enc = JSONEncoder()
        enc.dateEncodingStrategy = .secondsSince1970
        return try enc.encode(archive)
    }

    /// Nil si le contenu est illisible : un fichier abîmé ne doit pas passer pour une bibliothèque vide.
    static func decode(_ data: Data) -> LibraryArchive? {
        guard let json = unpack(data) else { return nil }
        let dec = JSONDecoder()
        dec.dateDecodingStrategy = .secondsSince1970
        return try? dec.decode(LibraryArchive.self, from: json)
    }

    private static let packedMark: UInt8 = 0x4C   // « L » ; un JSON commence par « { »

    static func pack(_ json: Data) -> Data {
        #if canImport(Darwin)
        if let small = try? (json as NSData).compressed(using: .lzfse) as Data, small.count + 1 < json.count { return Data([packedMark]) + small }
        #endif
        return json
    }

    private static func unpack(_ data: Data) -> Data? {
        guard data.first == packedMark else { return data }
        #if canImport(Darwin)
        return try? (Data(data.dropFirst()) as NSData).decompressed(using: .lzfse) as Data
        #else
        return nil
        #endif
    }

    /**
     Contenu à enregistrer sous une taille limite (Apple TV) : s'il dépasse, on oublie d'abord les sources les moins
     récemment utilisées, puis les plus anciens « vus ». Favoris et reprises de la source en place restent.
     */
    static func fitting(_ archive: LibraryArchive, maxBytes: Int) throws -> Data {
        var a = archive
        let current = a.used.max { $0.value < $1.value }?.key
        var data = pack(try encode(a))
        while data.count > maxBytes, a.dropOldest(except: current) { data = pack(try encode(a)) }
        for keep in [2000, 500, 0] {
            guard data.count > maxBytes, let id = current, var lib = a.sources[id] else { break }
            lib.watched.trim(to: keep)
            a.sources[id] = lib
            data = pack(try encode(a))
        }
        return data
    }
}

/**
 iPhone et iPad : un fichier, avec une copie de la version précédente (« .bak »). Une coupure pendant l'écriture ou un
 fichier abîmé ne fait plus perdre favoris, reprises et « vus » : la lecture se rabat sur la copie, et le fichier illisible
 est mis de côté au lieu d'être écrasé par une bibliothèque vide.
 */
struct LibraryFile: LibraryStorage {
    let url: URL
    /// Fichier de la version 1.2, relu une fois puis laissé en place (retour à l'ancienne version possible).
    var oldURL: URL?

    var backupURL: URL { url.appendingPathExtension("bak") }
    var damagedURL: URL { url.appendingPathExtension("illisible") }

    /// Dossier de l'app qui ne part pas quand le système fait de la place (sauf sur Apple TV : voir `LibraryDefaults`).
    static var directory: URL {
        let base = (try? FileManager.default.url(for: .applicationSupportDirectory, in: .userDomainMask, appropriateFor: nil, create: true))
            ?? URL(fileURLWithPath: NSTemporaryDirectory())
        return base.appendingPathComponent("FluxTV", isDirectory: true)
    }

    static var standard: LibraryFile {
        LibraryFile(url: directory.appendingPathComponent("library-v2.json"), oldURL: directory.appendingPathComponent("library.json"))
    }

    func load() -> LibraryArchive {
        if let data = try? Data(contentsOf: url) {
            if let archive = LibraryCodec.decode(data) { return archive }
            let fm = FileManager.default
            try? fm.removeItem(at: damagedURL)
            try? fm.moveItem(at: url, to: damagedURL)
        }
        for other in [backupURL, oldURL].compactMap({ $0 }) {
            if let data = try? Data(contentsOf: other), let archive = LibraryCodec.decode(data) { return archive }
        }
        return LibraryArchive()
    }

    func save(_ archive: LibraryArchive) throws {
        let data = try LibraryCodec.encode(archive)
        let fm = FileManager.default
        try fm.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        // La version en place, qui a été relue ou écrite par l'app, devient la copie de secours
        if fm.fileExists(atPath: url.path) {
            try? fm.removeItem(at: backupURL)
            try? fm.copyItem(at: url, to: backupURL)
        }
        try data.write(to: url, options: [.atomic])
    }
}

/**
 Apple TV : le système peut effacer à tout moment les fichiers d'une app. Seuls ses réglages (`UserDefaults`, 500 Ko au plus)
 sont durables : favoris et reprises y sont gardés, compressés. Une copie complète est tentée à côté.
 */
struct LibraryDefaults: LibraryStorage, @unchecked Sendable {
    static let key = "library.v2"

    let defaults: UserDefaults
    let copy: LibraryFile
    var maxBytes = 380_000

    func load() -> LibraryArchive {
        if let data = defaults.data(forKey: LibraryDefaults.key), let archive = LibraryCodec.decode(data) { return archive }
        return copy.load()
    }

    func save(_ archive: LibraryArchive) throws {
        defaults.set(try LibraryCodec.fitting(archive, maxBytes: maxBytes), forKey: LibraryDefaults.key)
        try? copy.save(archive)
    }
}
