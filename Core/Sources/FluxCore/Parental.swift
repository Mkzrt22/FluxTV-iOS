import Foundation
#if canImport(CommonCrypto)
import CommonCrypto
#endif

/**
 Code parental à 4 chiffres. Jamais enregistré en clair : on garde un sel tiré au hasard et l'empreinte du code
 (PBKDF2-HMAC-SHA256). Après 5 codes faux d'affilée, chaque nouvelle erreur impose une attente de plus en plus longue, qui
 tient même si l'app est relancée. Code oublié : le seul moyen est de retirer l'app.
 */
struct ParentalCode: Codable, Equatable, Sendable {
    static let length = 4
    /// Tours de calcul de l'empreinte (enregistrés avec elle : ils pourront augmenter).
    static let rounds = 20_000
    static let freeFailures = 5
    /// Attentes successives, en secondes.
    static let waits: [TimeInterval] = [30, 60, 120, 300, 900, 1800]

    enum Check: Equatable { case right, wrong(left: Int), locked(TimeInterval) }

    private var salt: String
    private var hash: String
    private var rounds: Int
    private(set) var failures = 0
    private(set) var lockedUntil: Date?

    /// Exactement 4 chiffres de 0 à 9.
    static func isValid(_ code: String) -> Bool { code.count == length && code.allSatisfy(\.isASCIIDigit) }

    /// Nouveau code, avec un sel neuf ; nil s'il est mal formé.
    init?(_ code: String, rounds: Int = ParentalCode.rounds) {
        guard ParentalCode.isValid(code) else { return nil }
        self.rounds = rounds
        salt = Data((0..<16).map { _ in UInt8.random(in: 0...255) }).base64EncodedString()
        hash = ""
        hash = digest(code)
    }

    private func digest(_ code: String) -> String {
        Data(Hash.pbkdf2(password: Array(code.utf8), salt: Array(salt.utf8), rounds: rounds)).base64EncodedString()
    }

    /// Attente imposée après `failures` codes faux d'affilée.
    static func wait(after failures: Int) -> TimeInterval {
        failures < freeFailures ? 0 : waits[min(failures - freeFailures, waits.count - 1)]
    }

    /// Attente qui reste. Horloge reculée entre-temps : jamais plus que l'attente prévue.
    func remaining(now: Date = Date()) -> TimeInterval {
        guard let lockedUntil else { return 0 }
        return min(max(0, lockedUntil.timeIntervalSince(now)), ParentalCode.wait(after: failures))
    }

    /// Vérifie un code tapé. À enregistrer ensuite : les erreurs comptent même après une relance de l'app.
    mutating func check(_ code: String, now: Date = Date()) -> Check {
        let left = remaining(now: now)
        guard left <= 0 else {
            lockedUntil = now.addingTimeInterval(left)
            return .locked(left)
        }
        guard ParentalCode.isValid(code), ParentalCode.same(digest(code), hash) else {
            failures += 1
            let wait = ParentalCode.wait(after: failures)
            lockedUntil = wait > 0 ? now.addingTimeInterval(wait) : nil
            return wait > 0 ? .locked(wait) : .wrong(left: ParentalCode.freeFailures - failures)
        }
        failures = 0
        lockedUntil = nil
        return .right
    }

    /// Comparaison qui dure toujours autant, quel que soit le nombre de caractères justes.
    private static func same(_ a: String, _ b: String) -> Bool {
        let x = Array(a.utf8), y = Array(b.utf8)
        guard x.count == y.count else { return false }
        return zip(x, y).reduce(UInt8(0)) { $0 | ($1.0 ^ $1.1) } == 0
    }
}

extension Hash {
    /// PBKDF2-HMAC-SHA256 (RFC 8018), un seul bloc de 32 octets.
    static func pbkdf2(password: [UInt8], salt: [UInt8], rounds: Int) -> [UInt8] {
        #if canImport(CommonCrypto)
        var out = [UInt8](repeating: 0, count: 32)
        let status = password.withUnsafeBytes { p in
            CCKeyDerivationPBKDF(CCPBKDFAlgorithm(kCCPBKDF2), p.bindMemory(to: CChar.self).baseAddress, password.count, salt, salt.count,
                                 CCPseudoRandomAlgorithm(kCCPRFHmacAlgSHA256), UInt32(rounds), &out, out.count)
        }
        if status == kCCSuccess { return out }
        #endif
        return pbkdf2Plain(password: password, salt: salt, rounds: rounds)
    }

    /// Le même calcul sans bibliothèque du système (tests sur Linux).
    static func pbkdf2Plain(password: [UInt8], salt: [UInt8], rounds: Int) -> [UInt8] {
        var u = hmac(key: password, salt + [0, 0, 0, 1]), out = u
        for _ in 1..<max(1, rounds) {
            u = hmac(key: password, u)
            for i in out.indices { out[i] ^= u[i] }
        }
        return out
    }

    static func hmac(key: [UInt8], _ message: [UInt8]) -> [UInt8] {
        var k = key.count > 64 ? sha256(key) : key
        k += [UInt8](repeating: 0, count: 64 - k.count)
        return sha256(k.map { $0 ^ 0x5c } + sha256(k.map { $0 ^ 0x36 } + message))
    }
}
