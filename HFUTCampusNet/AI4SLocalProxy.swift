import Foundation
import Network

// A narrow HTTP/1.1 adapter for local SDKs, not a general-purpose proxy.
// One request per connection. Never accept a client-specified upstream.
final class AI4SLocalProxy: ObservableObject {
    static let shared = AI4SLocalProxy()
    static let port: UInt16 = 18761
    static let host = "127.0.0.1:\(port)"
    private let defaults: UserDefaults
    private let route: String
    private let query: WebVPNQuery
    private let configuration: URLSessionConfiguration
    private var listener: NWListener?
    private var clients: [UUID: AI4SConnection] = [:]
    @Published private(set) var enabled = false
    @Published private(set) var ready = false
    @Published private(set) var error: String?
    var endpoints: AI4SEndpoints { AI4SEndpoints(inference: "http://\(Self.host)\(route)") }

    init(defaults: UserDefaults = .standard, query: WebVPNQuery = .shared,
         configuration: URLSessionConfiguration = .ephemeral) {
        self.defaults = defaults
        self.query = query
        self.configuration = configuration
        configuration.httpCookieStorage = nil
        configuration.httpShouldSetCookies = false
        configuration.urlCredentialStorage = nil
        configuration.urlCache = nil
        configuration.timeoutIntervalForRequest = 120
        configuration.timeoutIntervalForResource = 600
        let id = defaults.string(forKey: "ai4sProxyPath") ?? UUID().uuidString.lowercased()
        defaults.set(id, forKey: "ai4sProxyPath")
        route = "/ai4s/" + id
    }

    func restore() {
        if defaults.bool(forKey: "ai4sProxyEnabled") { setEnabled(true) }
    }

    func setEnabled(_ value: Bool) {
        error = nil
        enabled = value
        defaults.set(value, forKey: "ai4sProxyEnabled")
        if !value {
            listener?.cancel()
            listener = nil
            ready = false
            for client in Array(clients.values) { client.close() }
            return
        }
        guard listener == nil else { return }
        do {
            let parameters = NWParameters.tcp
            parameters.requiredLocalEndpoint = .hostPort(host: "127.0.0.1", port: NWEndpoint.Port(rawValue: Self.port)!)
            let server = try NWListener(using: parameters)
            listener = server
            server.stateUpdateHandler = { [weak self, weak server] state in
                guard let self, let server, self.listener === server else { return }
                switch state {
                case .ready: self.ready = true
                case .failed, .waiting: self.failed()
                default: break
                }
            }
            server.newConnectionHandler = { [weak self, weak server] connection in
                guard let self, self.listener === server, self.enabled, self.clients.count < 16,
                      case .hostPort(let host, _) = connection.endpoint,
                      case .ipv4(let ip) = host, ip == IPv4Address.loopback else {
                    connection.cancel()
                    return
                }
                let id = UUID()
                let client = AI4SConnection(connection, route: self.route, query: self.query,
                                             configuration: self.configuration) { [weak self] in
                    self?.clients[id] = nil
                }
                self.clients[id] = client
                client.start()
            }
            server.start(queue: .main)
        } catch { failed() }
    }

    private func failed() {
        setEnabled(false)
        error = "无法启动 WebVPN 本地代理，请检查端口 \(Self.port) 是否被占用。"
    }
}

private final class AI4SConnection: NSObject, URLSessionDataDelegate, @unchecked Sendable {
    private let connection: NWConnection
    private let route: String
    private let query: WebVPNQuery
    private let configuration: URLSessionConfiguration
    private let onClose: () -> Void
    private var input = Data()
    private var bodySize: Int?
    private var request: URLRequest?
    private var session: URLSession?
    private var closed = false
    private var responding = false
    private var started = false
    private var sentHeaders = false
    private static let maxBody = 16 * 1024 * 1024

    init(_ connection: NWConnection, route: String, query: WebVPNQuery,
         configuration: URLSessionConfiguration, onClose: @escaping () -> Void) {
        self.connection = connection
        self.route = route
        self.query = query
        self.configuration = configuration
        self.onClose = onClose
    }

    func start() {
        connection.stateUpdateHandler = { [weak self] state in
            switch state {
            case .failed, .cancelled: self?.close()
            default: break
            }
        }
        connection.start(queue: .main)
        DispatchQueue.main.asyncAfter(deadline: .now() + 20) { [weak self] in
            if let self, !self.started { self.close() }
        }
        receive()
    }

    func close() {
        guard !closed else { return }
        closed = true
        connection.cancel()
        session?.invalidateAndCancel()
        session = nil
        if started { query.endActivity() }
        onClose()
    }

    private func receive() {
        connection.receive(minimumIncompleteLength: 1, maximumLength: 65536) { [weak self] data, _, eof, error in
            guard let self, !self.closed else { return }
            guard error == nil, let data, !data.isEmpty else { self.close(); return }
            self.input.append(data)
            if self.bodySize == nil {
                if let split = self.input.range(of: Data("\r\n\r\n".utf8)) {
                    guard split.lowerBound <= 16384, let head = String(data: self.input[..<split.lowerBound], encoding: .utf8)
                    else { self.fail(400, "请求头无效"); return }
                    self.input.removeSubrange(..<split.upperBound)
                    guard self.parse(head) else { return }
                } else if self.input.count > 16384 { self.fail(431, "请求头过大"); return }
            }
            if let size = self.bodySize, self.input.count >= size {
                guard self.input.count == size else { self.fail(400, "请求长度无效"); return }
                self.forward()
            } else if eof { self.close() } else { self.receive() }
        }
    }

    private func parse(_ head: String) -> Bool {
        let lines = head.components(separatedBy: "\r\n")
        let parts = lines[0].components(separatedBy: " ")
        guard parts.count == 3, ["HTTP/1.1", "HTTP/1.0"].contains(parts[2]),
              parts[1].hasPrefix(route + "/v1/") else { fail(404, "请使用应用提供的代理地址"); return false }
        let path = String(parts[1].dropFirst(route.count))
        let reads = parts[0] == "GET" && path == "/v1/models"
        let posts = ["/v1/chat/completions", "/v1/responses", "/v1/embeddings", "/v1/rerank",
                     "/v1/messages", "/v1/messages?beta=true", "/v1/messages/count_tokens",
                     "/v1/messages/count_tokens?beta=true", "/v1/completions"]
        guard reads || (parts[0] == "POST" && posts.contains(path)),
              let url = URL(string: AI4SEndpoints.defaultOrigin + path) else { fail(404, "不支持此接口"); return false }
        var fields = [String: String]()
        for line in lines.dropFirst() {
            guard let colon = line.firstIndex(of: ":"), !line.contains("\n"), !line.contains("\r"),
                  !line.utf8.contains(0) else { fail(400, "请求头无效"); return false }
            let name = line[..<colon].lowercased()
            guard !name.isEmpty, name.allSatisfy({ $0.isASCII && ($0.isLetter || $0.isNumber || $0 == "-" || $0 == "_") }),
                  fields[name] == nil else { fail(400, "请求头无效"); return false }
            fields[name] = String(line[line.index(after: colon)...]).trimmingCharacters(in: .whitespaces)
        }
        guard fields["host"] == AI4SLocalProxy.host, fields["origin"] == nil, fields["sec-fetch-site"] == nil,
              fields["transfer-encoding"] == nil, fields["content-encoding"] == nil else {
            fail(403, "仅支持本机 SDK 的非分块请求"); return false
        }
        let length = fields["content-length"] ?? (reads ? "0" : "")
        guard let size = Int(length), size >= 0, size <= Self.maxBody, reads ? size == 0 : size > 0 else {
            fail(400, "请提供有效的 Content-Length，最大 16 MiB"); return false
        }
        guard reads || fields["content-type"]?.lowercased().split(separator: ";").first == "application/json"
        else { fail(415, "仅支持 JSON"); return false }
        var req = URLRequest(url: url)
        req.httpMethod = parts[0]
        if let bearer = fields["authorization"], bearer.lowercased().hasPrefix("bearer "), bearer.count > 7 {
            req.setValue(bearer, forHTTPHeaderField: "Authorization")
        } else if let key = fields["x-api-key"], !key.isEmpty {
            req.setValue(key, forHTTPHeaderField: "x-api-key")
        } else { fail(401, "请提供 AI4S API Key"); return false }
        for name in ["accept", "anthropic-version", "anthropic-beta", "openai-beta"] {
            req.setValue(fields[name], forHTTPHeaderField: name)
        }
        if !reads { req.setValue("application/json", forHTTPHeaderField: "Content-Type") }
        request = req
        bodySize = size
        if fields["expect"]?.lowercased() == "100-continue" { send(Data("HTTP/1.1 100 Continue\r\n\r\n".utf8)) }
        return true
    }

    private func forward() {
        guard let request, var upstream = query.routed(request) else {
            fail(503, "请在 HFUTCampusNet 偏好设置中登录 WebVPN"); return
        }
        if !input.isEmpty { upstream.httpBody = input }
        input = Data()
        started = true
        query.beginActivity()
        let session = URLSession(configuration: configuration, delegate: self, delegateQueue: .main)
        self.session = session
        session.dataTask(with: upstream).resume()
        // A second request is not allowed on this connection. Stop generation on disconnect.
        connection.receive(minimumIncompleteLength: 1, maximumLength: 1) { [weak self] _, _, _, _ in self?.close() }
    }

    private func send(_ data: Data, final: Bool = false) {
        connection.send(content: data, completion: .contentProcessed { [weak self] error in
            if final || error != nil { self?.close() }
        })
    }

    private func fail(_ code: Int, _ reason: String) {
        guard !closed, !responding else { return }
        responding = true
        let body = (try? JSONSerialization.data(withJSONObject: ["error": ["message": reason, "type": "local_proxy_error"]])) ?? Data()
        send(Data("HTTP/1.1 \(code) Error\r\nContent-Type: application/json\r\nContent-Length: \(body.count)\r\nConnection: close\r\n\r\n".utf8) + body, final: true)
    }

    func urlSession(_ session: URLSession, task: URLSessionTask, willPerformHTTPRedirection response: HTTPURLResponse,
                    newRequest request: URLRequest, completionHandler: @escaping (URLRequest?) -> Void) {
        completionHandler(nil)
    }

    func urlSession(_ session: URLSession, dataTask: URLSessionDataTask, didReceive response: URLResponse,
                    completionHandler: @escaping (URLSession.ResponseDisposition) -> Void) {
        guard let http = response as? HTTPURLResponse, http.url?.host == WebVPN.gateway,
              !(300..<400).contains(http.statusCode),
              let mime = http.mimeType, ["application/json", "text/event-stream", "application/problem+json"].contains(mime) else {
            fail(502, "WebVPN 未返回 API 数据，请检查会话及 AI4S 权限")
            completionHandler(.cancel)
            return
        }
        sentHeaders = true
        send(Data("HTTP/1.1 \(http.statusCode) Response\r\nContent-Type: \(mime); charset=utf-8\r\nTransfer-Encoding: chunked\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n".utf8))
        completionHandler(.allow)
    }

    func urlSession(_ session: URLSession, dataTask: URLSessionDataTask, didReceive data: Data) {
        guard sentHeaders, !closed, !data.isEmpty else { return }
        dataTask.suspend()
        let frame = Data("\(String(data.count, radix: 16))\r\n".utf8) + data + Data("\r\n".utf8)
        connection.send(content: frame, completion: .contentProcessed { [weak self] error in
            if error != nil { self?.close() } else { dataTask.resume() }
        })
    }

    func urlSession(_ session: URLSession, task: URLSessionTask, didCompleteWithError error: Error?) {
        guard !closed, !responding else { return }
        guard sentHeaders else { fail(502, "无法连接 WebVPN，请检查网络或重新登录"); return }
        if error != nil { close(); return }
        send(Data("0\r\n\r\n".utf8), final: true)
    }
}
