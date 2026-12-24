import Foundation
#if canImport(FoundationNetworking)
import FoundationNetworking
#endif

/// Erreurs affichées à l'utilisateur, dans la langue de l'app.
enum FluxError: LocalizedError, Equatable {
    case badAddress
    case http(Int)
    case offline
    case timeout
    case network(String)
    case authRefused
    case accountInactive(status: String?, expiry: Date?)
    case unexpectedResponse
    case emptyPlaylist
    /// Contenu enregistré que la source ne propose plus.
    case gone

    var errorDescription: String? {
        switch self {
        case .badAddress: return T("Adresse invalide. Vérifie le serveur (exemple\u{A0}: http://mon-serveur.com:8080).",
                                   "Invalid address. Check the server (example: http://my-server.com:8080).")
        case .http(let code):
            switch code {
            case 401, 403: return T("Accès refusé par le serveur (code \(code)). Vérifie tes identifiants.",
                                    "Access denied by the server (code \(code)). Check your login details.",
                                    "Acesso negado pelo servidor (código \(code)). Verifique seus dados de acesso.")
            case 404: return T("Adresse introuvable sur le serveur (code 404).", "Address not found on the server (code 404).")
            case 500...599: return T("Le serveur du fournisseur ne répond pas correctement (code \(code)). Réessaie plus tard.",
                                     "The provider’s server isn’t responding properly (code \(code)). Try again later.",
                                     "O servidor do provedor não está respondendo direito (código \(code)). Tente de novo mais tarde.")
            default: return T("Le serveur a répondu avec le code \(code).", "The server responded with code \(code).",
                             "O servidor respondeu com o código \(code).")
            }
        case .offline: return T("Pas de connexion internet.", "No internet connection.")
        case .timeout: return T("Le serveur met trop de temps à répondre.", "The server is taking too long to respond.")
        case .network(let m): return T("Connexion impossible\u{A0}: \(m)", "Couldn’t connect: \(m)", "Falha na conexão: \(m)")
        case .authRefused: return T("Identifiants refusés par le serveur.", "The server rejected the login details.")
        case .accountInactive(let status, let expiry): return FluxError.accountMessage(status, expiry)
        case .unexpectedResponse: return T("Réponse inattendue du serveur. Vérifie l’adresse du serveur.",
                                           "Unexpected response from the server. Check the server address.")
        case .emptyPlaylist: return T("Cette playlist ne contient aucune chaîne ni aucun film.", "This playlist contains no channels and no movies.")
        case .gone: return T("Ce contenu n’est plus disponible.", "This content is no longer available.")
        }
    }

    /// Compte refusé : une phrase par état donné par le serveur (« Expired », « Banned »…), au lieu du mot brut.
    private static func accountMessage(_ status: String?, _ expiry: Date?) -> String {
        let raw = (status ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
        switch raw.lowercased() {
        case "expired":
            guard let expiry else { return T("Ton abonnement a expiré.", "Your subscription has expired.") }
            let day = Tr.date(expiry)
            return T("Ton abonnement a expiré le \(day).", "Your subscription expired on \(day).", "Sua assinatura expirou em \(day).")
        case "banned":
            return T("Ton compte a été banni par le fournisseur.", "Your account has been banned by the provider.")
        case "disabled":
            return T("Ton compte a été désactivé par le fournisseur.", "Your account has been disabled by the provider.")
        case "", "inactive":
            return T("Ton compte n’est pas actif chez le fournisseur.", "Your account isn’t active with the provider.")
        default:
            return T("Ton compte n’est pas actif chez le fournisseur (état\u{A0}: «\u{A0}\(raw)\u{A0}»).",
                     "Your account isn’t active with the provider (status: “\(raw)”).",
                     "Sua conta não está ativa no provedor (status: “\(raw)”).")
        }
    }

    /// Message lisible pour n'importe quelle erreur.
    static func message(_ error: Error) -> String { (error as? LocalizedError)?.errorDescription ?? error.localizedDescription }
}

/// Requêtes HTTP simples (API du fournisseur, playlists, guide TV, images).
final class HTTPClient: @unchecked Sendable {
    static let shared = HTTPClient()

    /// Navigateur ordinaire : certains serveurs refusent les clients inconnus.
    static let userAgent = "Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Mobile/15E148 Safari/604.1"

    let session: URLSession

    init(configuration: URLSessionConfiguration? = nil) {
        let cfg = configuration ?? {
            let c = URLSessionConfiguration.default
            c.timeoutIntervalForRequest = 30
            // Durée totale d'un transfert qui avance : une grande liste sur une connexion lente
            c.timeoutIntervalForResource = 20 * 60
            c.httpMaximumConnectionsPerHost = 6
            c.requestCachePolicy = .reloadIgnoringLocalCacheData
            // L'app garde elle-même ses listes (voir `DiskCache`)
            c.urlCache = nil
            c.httpAdditionalHeaders = ["User-Agent": HTTPClient.userAgent]
            return c
        }()
        session = URLSession(configuration: cfg)
    }

    func data(_ url: URL, timeout: TimeInterval = 30) async throws -> Data {
        var req = URLRequest(url: url, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: timeout)
        req.setValue(HTTPClient.userAgent, forHTTPHeaderField: "User-Agent")
        return try await withCheckedThrowingContinuation { cont in
            let task = session.dataTask(with: req) { data, response, error in
                if let error {
                    cont.resume(throwing: HTTPClient.map(error))
                    return
                }
                if let http = response as? HTTPURLResponse, !(200...299).contains(http.statusCode) {
                    cont.resume(throwing: FluxError.http(http.statusCode))
                    return
                }
                cont.resume(returning: data ?? Data())
            }
            task.resume()
        }
    }

    /// Télécharge dans un fichier, sans passer par la mémoire (un guide TV peut peser des centaines de Mo).
    func download(_ url: URL, to file: URL, timeout: TimeInterval = 60) async throws {
        try FileManager.default.createDirectory(at: file.deletingLastPathComponent(), withIntermediateDirectories: true)
        try? FileManager.default.removeItem(at: file)
        #if canImport(FoundationNetworking)
        try await data(url, timeout: timeout).write(to: file)             // tests sur Linux : le faux serveur ne sait pas remplir un fichier
        #else
        var req = URLRequest(url: url, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: timeout)
        req.setValue(HTTPClient.userAgent, forHTTPHeaderField: "User-Agent")
        try await withCheckedThrowingContinuation { (cont: CheckedContinuation<Void, Error>) in
            let task = session.downloadTask(with: req) { temporary, response, error in
                do {
                    if let error { throw HTTPClient.map(error) }
                    if let http = response as? HTTPURLResponse, !(200...299).contains(http.statusCode) { throw FluxError.http(http.statusCode) }
                    guard let temporary else { throw FluxError.unexpectedResponse }
                    try FileManager.default.moveItem(at: temporary, to: file)
                    cont.resume()
                } catch { cont.resume(throwing: error) }
            }
            task.resume()
        }
        #endif
    }

    static func map(_ error: Error) -> FluxError {
        let ns = error as NSError
        guard ns.domain == NSURLErrorDomain else { return .network(error.localizedDescription) }
        switch ns.code {
        case NSURLErrorNotConnectedToInternet, NSURLErrorNetworkConnectionLost, NSURLErrorDataNotAllowed: return .offline
        case NSURLErrorTimedOut: return .timeout
        case NSURLErrorBadURL, NSURLErrorUnsupportedURL: return .badAddress
        case NSURLErrorCannotFindHost, NSURLErrorDNSLookupFailed: return .network(T("serveur introuvable", "server not found"))
        case NSURLErrorCannotConnectToHost: return .network(T("le serveur refuse la connexion", "the server refuses the connection"))
        case NSURLErrorSecureConnectionFailed, NSURLErrorServerCertificateUntrusted, NSURLErrorServerCertificateHasBadDate:
            return .network(T("connexion sécurisée impossible (essaie avec http://)", "secure connection impossible (try with http://)"))
        case -1022: // NSURLErrorAppTransportSecurityRequiresSecureConnection
            return .network(T("le système refuse les connexions http de l’app", "the system blocks the app’s http connections"))
        default: return .network(ns.localizedDescription)
        }
    }
}

/// Décompression gzip (guides TV « .xml.gz »).
enum Gzip {
    static func isGzip(_ data: Data) -> Bool { data.count > 2 && data[data.startIndex] == 0x1f && data[data.startIndex + 1] == 0x8b }

    /// Données décompressées, ou nil si le format n'est pas pris en charge sur cette plateforme.
    static func decompress(_ data: Data) -> Data? {
        guard isGzip(data), data.count > 18 else { return nil }
        let bytes = [UInt8](data)
        let flags = bytes[3]
        var i = 10
        if flags & 0x04 != 0, i + 2 <= bytes.count { i += 2 + (Int(bytes[i]) | (Int(bytes[i + 1]) << 8)) } // FEXTRA
        if flags & 0x08 != 0 { while i < bytes.count, bytes[i] != 0 { i += 1 }; i += 1 }                    // FNAME
        if flags & 0x10 != 0 { while i < bytes.count, bytes[i] != 0 { i += 1 }; i += 1 }                    // FCOMMENT
        if flags & 0x02 != 0 { i += 2 }                                                                      // FHCRC
        guard i < bytes.count - 8 else { return nil }
        let deflate = Data(bytes[i..<(bytes.count - 8)])
        #if canImport(Darwin)
        return try? (deflate as NSData).decompressed(using: .zlib) as Data
        #else
        return nil
        #endif
    }
}
