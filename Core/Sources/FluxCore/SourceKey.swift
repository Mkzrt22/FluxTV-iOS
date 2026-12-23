import Foundation

/**
 Empreinte d'une source : range à part les favoris, les reprises et l'historique de chaque abonnement
 (« live:123 » n'est pas la même chaîne chez un autre fournisseur). Même règle dans toutes les apps FluxTV.
 Jamais de mot de passe ni de jeton dedans.
 */
extension Source {
    var fingerprint: String {
        switch self {
        case .demo:
            return "demo"
        case .xtream(let a):
            return Hash.short(Source.host(of: a.server) + "\n" + a.username)
        case .playlist(let url, _):
            if let user = Source.parameter("username", of: url) { return Hash.short(Source.host(of: url) + "\n" + user) }
            return Hash.short(Source.host(of: url) + Source.path(of: url))
        }
    }

    /**
     Le même abonnement à une autre adresse (le fournisseur a changé de serveur) : même identifiant et même
     mot de passe, ou même chemin de playlist, assez long pour ne pas être une coïncidence. Les favoris et les
     reprises suivent alors, sans rien demander.
     */
    func isSameSubscription(as other: Source) -> Bool {
        if let a = credentials, let b = other.credentials { return a.user == b.user && a.password == b.password }
        guard case .playlist(let u1, _) = self, case .playlist(let u2, _) = other, credentials == nil, other.credentials == nil else { return false }
        let p1 = Source.path(of: u1), p2 = Source.path(of: u2)
        // « /playlist.m3u » ou « /tv/liste.m3u8 » se retrouvent partout ; « /u/8f3a91c2/liste.m3u » non
        let telling = p1.split(separator: "/").contains { part in
            let name = part.prefix { $0 != "." }            // sans l'extension : « m3u8 » a des lettres et des chiffres
            return name.count >= 6 && name.contains(where: \.isNumber) && name.contains(where: \.isLetter)
        }
        return p1 == p2 && telling
    }

    private var credentials: (user: String, password: String)? {
        switch self {
        case .xtream(let a): return (a.username, a.password)
        case .playlist(let url, _):
            guard let u = Source.parameter("username", of: url), let p = Source.parameter("password", of: url) else { return nil }
            return (u, p)
        case .demo: return nil
        }
    }

    /// « http://www.Mon-Serveur.com:8080/x » → « mon-serveur.com ».
    static func host(of address: String) -> String {
        var s = Substring(address.trimmingCharacters(in: .whitespacesAndNewlines))
        if let r = s.range(of: "://") { s = s[r.upperBound...] }
        s = s.prefix { $0 != "/" && $0 != "?" && $0 != "#" }
        if let at = s.lastIndex(of: "@") { s = s[s.index(after: at)...] }
        if s.first == "[" {                                             // IPv6 : [::1]:8080
            s = s.dropFirst().prefix { $0 != "]" }
        } else if let colon = s.firstIndex(of: ":") {
            s = s[..<colon]
        }
        let host = s.lowercased()
        return host.hasPrefix("www.") ? String(host.dropFirst(4)) : host
    }

    /// Chemin d'une adresse, sans ses paramètres (jetons) : « /dossier/liste.m3u ».
    static func path(of address: String) -> String {
        var s = Substring(address.trimmingCharacters(in: .whitespacesAndNewlines))
        if let r = s.range(of: "://") { s = s[r.upperBound...] }
        guard let slash = s.firstIndex(where: { $0 == "/" || $0 == "?" || $0 == "#" }), s[slash] == "/" else { return "" }
        return String(s[slash...].prefix { $0 != "?" && $0 != "#" })
    }

    private static func parameter(_ name: String, of address: String) -> String? {
        let value = URLComponents(string: address.trimmingCharacters(in: .whitespacesAndNewlines))?.queryItems?
            .first { $0.name.lowercased() == name }?.value
        return value?.isEmpty == false ? value : nil
    }
}

extension Hash {
    /// Empreinte courte (SHA-256, 12 premiers caractères hexadécimaux) : la même que dans l'app Android.
    static func short(_ s: String, length: Int = 12) -> String { String(sha256Hex(s).prefix(length)) }

    static func sha256Hex(_ s: String) -> String {
        sha256(Array(s.utf8)).map { b in
            let h = String(b, radix: 16)
            return h.count == 1 ? "0" + h : h
        }.joined()
    }

    /// SHA-256 (FIPS 180-4), sans dépendre d'une bibliothèque du système : mêmes tests sur Linux et sur Mac.
    static func sha256(_ message: [UInt8]) -> [UInt8] {
        let k: [UInt32] = [
            0x428a2f98, 0x71374491, 0xb5c0fbcf, 0xe9b5dba5, 0x3956c25b, 0x59f111f1, 0x923f82a4, 0xab1c5ed5,
            0xd807aa98, 0x12835b01, 0x243185be, 0x550c7dc3, 0x72be5d74, 0x80deb1fe, 0x9bdc06a7, 0xc19bf174,
            0xe49b69c1, 0xefbe4786, 0x0fc19dc6, 0x240ca1cc, 0x2de92c6f, 0x4a7484aa, 0x5cb0a9dc, 0x76f988da,
            0x983e5152, 0xa831c66d, 0xb00327c8, 0xbf597fc7, 0xc6e00bf3, 0xd5a79147, 0x06ca6351, 0x14292967,
            0x27b70a85, 0x2e1b2138, 0x4d2c6dfc, 0x53380d13, 0x650a7354, 0x766a0abb, 0x81c2c92e, 0x92722c85,
            0xa2bfe8a1, 0xa81a664b, 0xc24b8b70, 0xc76c51a3, 0xd192e819, 0xd6990624, 0xf40e3585, 0x106aa070,
            0x19a4c116, 0x1e376c08, 0x2748774c, 0x34b0bcb5, 0x391c0cb3, 0x4ed8aa4a, 0x5b9cca4f, 0x682e6ff3,
            0x748f82ee, 0x78a5636f, 0x84c87814, 0x8cc70208, 0x90befffa, 0xa4506ceb, 0xbef9a3f7, 0xc67178f2,
        ]
        func rotr(_ x: UInt32, _ n: UInt32) -> UInt32 { (x >> n) | (x << (32 - n)) }
        var h: [UInt32] = [0x6a09e667, 0xbb67ae85, 0x3c6ef372, 0xa54ff53a, 0x510e527f, 0x9b05688c, 0x1f83d9ab, 0x5be0cd19]
        var data = message
        data.append(0x80)
        while data.count % 64 != 56 { data.append(0) }
        let bits = UInt64(message.count) * 8
        for shift in stride(from: 56, through: 0, by: -8) { data.append(UInt8((bits >> UInt64(shift)) & 0xff)) }
        var w = [UInt32](repeating: 0, count: 64)
        for block in stride(from: 0, to: data.count, by: 64) {
            for i in 0..<16 {
                let j = block + i * 4
                w[i] = UInt32(data[j]) << 24 | UInt32(data[j + 1]) << 16 | UInt32(data[j + 2]) << 8 | UInt32(data[j + 3])
            }
            for i in 16..<64 {
                let s0 = rotr(w[i - 15], 7) ^ rotr(w[i - 15], 18) ^ (w[i - 15] >> 3)
                let s1 = rotr(w[i - 2], 17) ^ rotr(w[i - 2], 19) ^ (w[i - 2] >> 10)
                w[i] = w[i - 16] &+ s0 &+ w[i - 7] &+ s1
            }
            var a = h[0], b = h[1], c = h[2], d = h[3], e = h[4], f = h[5], g = h[6], q = h[7]
            for i in 0..<64 {
                let s1 = rotr(e, 6) ^ rotr(e, 11) ^ rotr(e, 25)
                let t1 = q &+ s1 &+ ((e & f) ^ (~e & g)) &+ k[i] &+ w[i]
                let s0 = rotr(a, 2) ^ rotr(a, 13) ^ rotr(a, 22)
                let t2 = s0 &+ ((a & b) ^ (a & c) ^ (b & c))
                q = g; g = f; f = e; e = d &+ t1; d = c; c = b; b = a; a = t1 &+ t2
            }
            h[0] = h[0] &+ a; h[1] = h[1] &+ b; h[2] = h[2] &+ c; h[3] = h[3] &+ d
            h[4] = h[4] &+ e; h[5] = h[5] &+ f; h[6] = h[6] &+ g; h[7] = h[7] &+ q
        }
        return h.flatMap { [UInt8($0 >> 24), UInt8(($0 >> 16) & 0xff), UInt8(($0 >> 8) & 0xff), UInt8($0 & 0xff)] }
    }
}
