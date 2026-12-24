#if os(tvOS)
import Foundation
import Network

/**
 Sert la page du téléphone (`PhoneLink`) sur le réseau de la maison, le temps d'un écran : elle se ferme en le quittant, au bout
 de 15 minutes, ou après trop de mauvais codes. Tout se passe sur le fil de l'interface.
 */
@MainActor
final class PhoneLinkServer: ObservableObject {
    enum Step: Equatable { case starting, waiting, connecting, failed(String), noNetwork, cannotOpen, tooManyCodes, expired }

    @Published private(set) var step = Step.starting
    /// Adresse du QR code.
    @Published private(set) var address = ""
    /// Le téléphone ne s'est pas montré : la raison la plus courante est affichée.
    @Published private(set) var showsHint = false

    let purpose: PhoneLink.Purpose
    /// Source envoyée par le téléphone.
    var onSource: ((Source) -> Void)?
    /// Sauvegarde à télécharger, et sauvegarde reçue (nombre d'éléments restaurés).
    var export: () -> Data? = { nil }
    var restore: (Data) -> Int? = { _ in nil }

    private var link: PhoneLink
    private var listener: NWListener?
    private var clients: [ObjectIdentifier: Client] = [:]
    private var expiry: Task<Void, Never>?

    private static let port: NWEndpoint.Port = 8765
    private static let lifetime: UInt64 = 15 * 60, silence: TimeInterval = 8, maxClients = 8

    init(_ purpose: PhoneLink.Purpose) {
        self.purpose = purpose
        link = PhoneLink(purpose)
    }

    /// Page ouverte : on peut scanner le QR code.
    var isOpen: Bool {
        switch step {
        case .waiting, .connecting, .failed: return true
        default: return false
        }
    }

    // ───────────────────────────── Ouverture, fermeture ─────────────────────────────

    /// Ouvre la page, avec un nouveau code.
    func start() {
        stop()
        step = .starting
        guard let ip = Self.homeAddress() else { step = .noNetwork; return }
        link = PhoneLink(purpose)
        link.export = { [weak self] in self?.export() }
        link.restore = { [weak self] in self?.restore($0) }
        listen(ip, Self.port)
    }

    func stop() {
        expiry?.cancel()
        expiry = nil
        listener?.stateUpdateHandler = nil
        listener?.newConnectionHandler = nil
        listener?.cancel()
        listener = nil
        for c in clients.values { c.connection.cancel() }
        clients = [:]
        showsHint = false
    }

    /// App mise de côté : elle ne répondrait plus au téléphone.
    func pause() {
        stop()
        step = .starting
    }

    /// Le téléphone a le temps d'afficher « C'est fait ».
    func stopSoon() {
        Task {
            try? await Task.sleep(nanoseconds: 12_000_000_000)
            stop()
        }
    }

    /// Résultat de la connexion à la source reçue ; `error` : le téléphone propose de corriger.
    func report(_ error: String?) {
        link.state = error.map(PhoneLink.State.failed) ?? .connected
        step = error.map(Step.failed) ?? step
    }

    private func listen(_ ip: String, _ port: NWEndpoint.Port) {
        let options = NWParameters.tcp
        options.allowLocalEndpointReuse = true
        (options.defaultProtocolStack.internetProtocol as? NWProtocolIP.Options)?.version = .v4
        guard let new = try? NWListener(using: options, on: port) else { step = .cannotOpen; return }
        listener = new
        new.stateUpdateHandler = { [weak self] state in MainActor.assumeIsolated { () -> Void in self?.changed(state, ip, port) } }
        new.newConnectionHandler = { [weak self] connection in MainActor.assumeIsolated { () -> Void in self?.accept(connection) } }
        new.start(queue: .main)
    }

    private func changed(_ state: NWListener.State, _ ip: String, _ port: NWEndpoint.Port) {
        switch state {
        case .ready:
            guard step == .starting, let open = listener?.port else { return }
            address = link.open(host: ip, port: Int(open.rawValue))
            step = .waiting
            watchTime()
        case .failed:
            listener?.cancel()
            listener = nil
            // Port déjà pris par une autre app : le système en choisit un libre
            if step == .starting, port == Self.port { listen(ip, .any) } else { stop(); step = .cannotOpen }
        default:
            break
        }
    }

    private func watchTime() {
        expiry = Task {
            try? await Task.sleep(nanoseconds: 45_000_000_000)
            if Task.isCancelled { return }
            if !link.visited, step == .waiting { showsHint = true }
            try? await Task.sleep(nanoseconds: (Self.lifetime - 45) * 1_000_000_000)
            // Connexion en cours : le téléphone voit d'abord son résultat
            while step == .connecting, !Task.isCancelled { try? await Task.sleep(nanoseconds: 5_000_000_000) }
            if Task.isCancelled { return }
            stop()
            step = .expired
        }
    }

    // ───────────────────────────── Requêtes ─────────────────────────────

    @MainActor private final class Client {
        let connection: NWConnection
        let ip: String
        var received = Data()
        var head: HTTPHead?
        var heard = Date()
        init(_ connection: NWConnection, _ ip: String) { self.connection = connection; self.ip = ip }
    }

    private func accept(_ connection: NWConnection) {
        // Un appareil de la maison, et pas trop à la fois
        guard clients.count < Self.maxClients, case .hostPort(host: .ipv4(let address), port: _) = connection.endpoint else { return connection.cancel() }
        let ip = address.rawValue.map { String($0) }.joined(separator: ".")
        guard PhoneLink.isHome(ip) else { return connection.cancel() }
        let client = Client(connection, ip), id = ObjectIdentifier(client)
        clients[id] = client
        connection.stateUpdateHandler = { [weak self] state in
            MainActor.assumeIsolated { () -> Void in
                switch state {
                case .failed, .cancelled: self?.clients[id] = nil
                default: break
                }
            }
        }
        connection.start(queue: .main)
        read(client)
        // Téléphone muet : la place est rendue
        Task { [weak self] in
            while self?.clients[id] != nil {
                try? await Task.sleep(nanoseconds: 1_000_000_000)
                if Date().timeIntervalSince(client.heard) > Self.silence { self?.close(client) }
            }
        }
    }

    private func close(_ client: Client) {
        client.connection.cancel()
        clients[ObjectIdentifier(client)] = nil
    }

    private func read(_ client: Client) {
        client.connection.receive(minimumIncompleteLength: 1, maximumLength: 64 * 1024) { [weak self] data, _, done, error in
            MainActor.assumeIsolated { () -> Void in
                guard let self, self.clients[ObjectIdentifier(client)] != nil else { return }
                if let data { client.received.append(data) }
                client.heard = Date()
                do {
                    if client.head == nil { client.head = try MiniHTTP.head(client.received, maxBody: self.link.maxBody) }
                } catch {
                    return self.send(PhoneLink.unreadable, to: client)
                }
                if let head = client.head, client.received.count >= head.length + head.bodyLength {
                    return self.answer(client, head)
                }
                if done || error != nil { self.close(client) } else { self.read(client) }
            }
        }
    }

    private func answer(_ client: Client, _ head: HTTPHead) {
        let body = Data(client.received.dropFirst(head.length).prefix(head.bodyLength))
        let (response, source) = link.answer(head, body, from: client.ip)
        send(response, to: client)
        if let source {
            step = .connecting
            onSource?(source)
        }
        if link.visited { showsHint = false }
        if link.closed {
            stop()
            step = .tooManyCodes
        }
    }

    private func send(_ response: Data, to client: Client) {
        client.connection.send(content: response, contentContext: .finalMessage, isComplete: true, completion: .contentProcessed { [weak self] _ in
            MainActor.assumeIsolated { () -> Void in self?.close(client) }
        })
    }

    // ───────────────────────────── Adresse ─────────────────────────────

    /// Adresse de l'Apple TV sur le réseau de la maison, câble (en0) avant Wi-Fi (en1) ; nil s'il n'y en a pas.
    private static func homeAddress() -> String? {
        var list: UnsafeMutablePointer<ifaddrs>?
        guard getifaddrs(&list) == 0, let first = list else { return nil }
        defer { freeifaddrs(first) }
        let up = UInt32(IFF_UP | IFF_RUNNING)
        var found: [(name: String, ip: String)] = []
        for i in sequence(first: first, next: { $0.pointee.ifa_next }) {
            guard let address = i.pointee.ifa_addr, address.pointee.sa_family == UInt8(AF_INET), i.pointee.ifa_flags & up == up else { continue }
            let bytes = address.withMemoryRebound(to: sockaddr_in.self, capacity: 1) { withUnsafeBytes(of: $0.pointee.sin_addr.s_addr) { Array($0) } }
            found.append((String(cString: i.pointee.ifa_name), bytes.map { String($0) }.joined(separator: ".")))
        }
        return found.filter { $0.name.hasPrefix("en") && PhoneLink.isHome($0.ip) }.min { $0.name < $1.name }?.ip
    }
}
#endif
