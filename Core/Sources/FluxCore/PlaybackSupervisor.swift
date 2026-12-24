import Foundation

/**
 Surveille une lecture. VLC annonce « fin » aussi bien à la fin d'un film que quand le serveur ferme la connexion, et ne
 dit rien quand l'image se fige ou quand un serveur ne répond pas. Ici, on reconnaît la vraie fin, on rouvre le flux au
 même endroit après une coupure, et on s'arrête avec un message clair quand le serveur ne suit plus.

 Aucune horloge ici : chaque appel reçoit l'instant (les tests déroulent une heure de lecture en un éclair).
 */
struct PlaybackSupervisor: Equatable, Sendable {

    /// Ce que le moteur annonce.
    enum Signal { case playing, paused, ended, failed }

    /// Ce que le lecteur doit faire.
    enum Action: Equatable, Sendable {
        /// Rouvrir : au même endroit pour un film, dans l'autre format (MPEG-TS ↔ HLS) si demandé pour un direct.
        case reopen(at: Double?, otherFormat: Bool)
        /// Vraie fin du film ou de l'épisode.
        case finish
    }

    /// Ce que l'écran montre.
    enum Phase: Equatable, Sendable {
        /// Première ouverture.
        case opening
        case playing
        /// L'image n'avance plus depuis quelques secondes.
        case waiting
        case reconnecting
        case stopped(Failure)
    }

    enum Failure: Equatable, Sendable {
        /// Le serveur n'a jamais envoyé l'image.
        case noAnswer
        /// La lecture avait commencé.
        case interrupted
    }

    static let steadySeconds: TimeInterval = 30
    static let quietRetrySeconds: TimeInterval = 30
    static let waitingSeconds: TimeInterval = 3

    let isLive: Bool
    /// Vidéo fournie avec l'app : pas de serveur à attendre, et un direct de démonstration recommence au début.
    let isLocal: Bool

    private(set) var phase = Phase.opening
    /// Dernière position sûre, en secondes : celle à enregistrer, et où rouvrir après une coupure.
    private(set) var position: Double
    private(set) var duration: Double
    /// Durée connue d'avance (replay : celle du programme) : celle qu'annonce le moteur ne compte pas.
    private let knowsLength: Bool
    private(set) var isPaused = false
    /// Direct : l'image n'est venue que dans l'autre format. Il servira pour les chaînes suivantes.
    private(set) var needsOtherFormat = false

    /// Ouverture en cours.
    private var openedAt: Date
    private var usesOtherFormat = false
    /// Position demandée à l'ouverture (ou au dernier saut), pas encore atteinte.
    private var target: Double?
    private var lastTime: Double?
    private var movedAt: Date?
    private var steadySince: Date?
    private var hasPicture = false

    private var everPlayed = false
    /// Secondes d'image vues depuis le début.
    private(set) var played: Double = 0
    /// Réouvertures depuis la dernière lecture stable.
    private var attempts = 0
    private var retryAt: Date?
    /// Endroit du dernier arrêt avant la fin.
    private var earlyEnd: Double?
    /// Flux perdu pendant une pause : la pause tient, il sera rouvert à la reprise.
    private var lostWhilePaused = false
    private var awaySince: Date?

    init(isLive: Bool, isLocal: Bool = false, startAt: Double? = nil, length: Double? = nil, now: Date = Date()) {
        self.isLive = isLive
        self.isLocal = isLocal
        duration = length ?? 0
        knowsLength = length != nil
        openedAt = now
        position = startAt ?? 0
        target = startAt.flatMap { $0 > 5 ? $0 : nil }
    }

    var isAway: Bool { awaySince != nil }
    var failure: Failure? { if case .stopped(let f) = phase { return f } else { return nil } }

    // ───────────────────────────── Nouvelles du moteur ─────────────────────────────

    mutating func pictureAppeared() { hasPicture = true }

    /// Position annoncée par le moteur (plusieurs fois par seconde, tant que l'image avance).
    mutating func time(_ t: Double, duration d: Double = 0, now: Date = Date()) {
        guard retryAt == nil else { return }                        // flux perdu : dernières nouvelles en retard
        if d > 0, !knowsLength { duration = d }
        defer { lastTime = t }
        guard let last = lastTime, abs(t - last) > 0.02 else { return }
        if movedAt.map({ now.timeIntervalSince($0) > 5 }) ?? true { steadySince = now }
        if let m = movedAt { played += min(2, max(0, now.timeIntervalSince(m))) }
        movedAt = now
        if !everPlayed {
            everPlayed = true
            needsOtherFormat = usesOtherFormat
        }
        phase = .playing
        if attempts > 0, let s = steadySince, now.timeIntervalSince(s) >= Self.steadySeconds { attempts = 0; earlyEnd = nil }
        guard !isLive else { return }
        if let target {
            // Après une ouverture au milieu ou un saut, le moteur annonce d'abord l'ancienne position ou zéro
            if t < target - 15, let s = steadySince, now.timeIntervalSince(s) < 10 { return }
            self.target = nil
        }
        position = max(0, t)
    }

    mutating func signal(_ s: Signal, now: Date = Date()) -> Action? {
        switch s {
        case .playing: isPaused = false
        case .paused: if awaySince == nil { isPaused = true }      // app derrière une autre : pause du système, pas la sienne
        case .ended: return streamEnded(now)
        case .failed: return streamLost(now)
        }
        return nil
    }

    /// À appeler chaque seconde : image figée, serveur muet, réouverture prévue.
    mutating func tick(now: Date = Date()) -> Action? {
        guard !isPaused, awaySince == nil else { return nil }
        if let at = retryAt { return now >= at ? reopen(now) : nil }
        if failure != nil, movedAt == nil, !isLive { return nil }
        if let moved = movedAt {
            let still = now.timeIntervalSince(moved)
            if still >= (isLive ? 10 : 20), !isLocal { return streamLost(now, wait: false) }
            if still >= Self.waitingSeconds, phase == .playing { phase = .waiting }
        } else if !hasPicture || everPlayed, now.timeIntervalSince(openedAt) >= (isLive ? 15 : 30) {
            // (Image visible alors que l'heure n'a jamais avancé : flux sans horloge, on n'y touche pas)
            return streamLost(now, wait: false)
        }
        return nil
    }

    // ───────────────────────────── Gestes de l'utilisateur ─────────────────────────────

    mutating func pause() { isPaused = true }

    /// Lecture demandée après une pause : le flux est rouvert si le serveur l'a coupé entre-temps.
    mutating func resume(now: Date = Date()) -> Action? {
        isPaused = false
        if lostWhilePaused { return reopen(now) }
        if movedAt != nil { movedAt = now }
        openedAt = now
        return nil
    }

    mutating func seek(to t: Double, now: Date = Date()) {
        position = max(0, t)
        target = position
        steadySince = now
        if movedAt != nil { movedAt = now }
        earlyEnd = nil
    }

    /// « Réessayer » du message d'erreur.
    mutating func retry(now: Date = Date()) -> Action {
        attempts = 0
        phase = everPlayed ? .reconnecting : .opening
        return reopen(now)
    }

    /// L'app passe derrière une autre : le système la fige, rien à surveiller.
    mutating func leave(now: Date = Date()) { if awaySince == nil { awaySince = now } }

    /// Retour dans l'app. Un direct est rouvert (son flux est mort) ; un film reprend, surveillé à partir de maintenant.
    mutating func comeBack(now: Date = Date()) -> Action? {
        guard let since = awaySince else { return nil }
        awaySince = nil
        let long = now.timeIntervalSince(since) > 10
        if isPaused {
            if isLive, long, !isLocal { lostWhilePaused = true }
            return nil
        }
        if isLive, long, !isLocal, failure == nil {
            phase = everPlayed ? .reconnecting : .opening
            return reopen(now)
        }
        if movedAt != nil { movedAt = now }
        openedAt = now
        return nil
    }

    // ───────────────────────────── Décisions ─────────────────────────────

    private mutating func streamEnded(_ now: Date) -> Action? {
        if isLive {
            // La mire de la démonstration recommence au début, sans fin
            if isLocal, everPlayed { return reopen(now) }
            return streamLost(now)
        }
        if !isPaused, retryAt == nil, failure == nil {
            if isRealEnd { return .finish }
            earlyEnd = position
        }
        return streamLost(now)
    }

    /**
     « Fin » acceptée près de la fin : 5 % de la durée, ou deux minutes (un cinquième au plus d'une vidéo courte). Plus tôt,
     le serveur a coupé. Un second arrêt au même endroit dans les derniers instants : la durée annoncée était fausse.
     */
    private var isRealEnd: Bool {
        if isLocal { return true }
        guard duration > 0 else { return played >= 60 }
        if duration - position <= max(0.05 * duration, min(120, 0.2 * duration)) { return true }
        return earlyEnd.map { abs(position - $0) < 15 } == true && position >= 0.8 * duration
    }

    /// Flux perdu : nouvel essai bientôt (tout de suite si on attend déjà depuis dix secondes), ou message.
    private mutating func streamLost(_ now: Date, wait: Bool = true) -> Action? {
        if isPaused { lostWhilePaused = true; return nil }
        guard retryAt == nil else { return nil }                    // déjà prévu : le moteur annonce parfois deux fois
        movedAt = nil
        let limit = isLocal ? 0 : isLive ? (everPlayed ? 5 : 2) : 3
        if attempts >= limit || failure != nil {
            phase = .stopped(everPlayed ? .interrupted : .noAnswer)
            // Direct : la chaîne peut revenir. Un essai toutes les 30 s derrière le message
            retryAt = isLive && !isLocal ? now.addingTimeInterval(Self.quietRetrySeconds) : nil
            return nil
        }
        phase = everPlayed ? .reconnecting : .opening
        if !wait { return reopen(now) }
        let delays: [TimeInterval] = isLive ? [1, 2, 4, 8, 8] : [1, 3, 6]
        retryAt = now.addingTimeInterval(delays[min(attempts, delays.count - 1)])
        return nil
    }

    private mutating func reopen(_ now: Date) -> Action {
        if !(isLocal && isLive) { attempts += 1 }
        openedAt = now
        movedAt = nil; steadySince = nil; lastTime = nil
        hasPicture = false
        retryAt = nil
        lostWhilePaused = false
        // Certains serveurs n'envoient le direct que dans un format : l'autre est essayé une fois sur deux
        usesOtherFormat = isLive && (attempts > 0 && attempts % 2 == 0) != needsOtherFormat
        guard !isLive, position > 5 else { target = nil; return .reopen(at: nil, otherFormat: usesOtherFormat) }
        target = position
        return .reopen(at: position, otherFormat: false)
    }
}
