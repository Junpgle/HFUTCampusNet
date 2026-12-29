import Foundation

final class SettingsManager {
    static let shared = SettingsManager()
    var portalUsername = ""
    var casPassword = ""
    var casTgcCookie: String? = nil
}

private final class MockVPN: URLProtocol {
    override class func canInit(with request: URLRequest) -> Bool { true }
    override class func canonicalRequest(for request: URLRequest) -> URLRequest { request }
    override func stopLoading() {}
    override func startLoading() {
        let url = request.url!
        let original = WebVPN.convert(url.absoluteString)!
        precondition(url.host == WebVPN.gateway && original.host == "172.31.243.207")
        precondition(request.value(forHTTPHeaderField: "Cookie") == "vpn=fixture")
        if original.path == "/v1/messages" {
            precondition(request.value(forHTTPHeaderField: "x-api-key") == "test")
            precondition(original.query == "beta=true")
        } else {
            precondition(request.value(forHTTPHeaderField: "Authorization") == "Bearer test")
        }
        if request.httpMethod == "POST" {
            if let stream = request.httpBodyStream {
                stream.open()
                defer { stream.close() }
                var bytes = [UInt8](repeating: 0, count: 32)
                let size = stream.read(&bytes, maxLength: bytes.count)
                precondition(size == 2 && Data(bytes.prefix(size)) == Data("{}".utf8))
            } else { precondition(request.httpBody == Data("{}".utf8)) }
        }
        precondition(request.value(forHTTPHeaderField: "X-Leak") == nil)
        let stream = original.path == "/v1/chat/completions"
        let mime = stream ? "text/event-stream" : (original.path == "/v1/responses" ? "text/html" : "application/json")
        client?.urlProtocol(self, didReceive: HTTPURLResponse(url: url, statusCode: 200, httpVersion: nil,
            headerFields: ["Content-Type":mime, "Set-Cookie":"private=hidden"])!, cacheStoragePolicy: .notAllowed)
        if stream {
            client?.urlProtocol(self, didLoad: Data("data: first\n\n".utf8))
            DispatchQueue.global().asyncAfter(deadline: .now() + 1) {
                self.client?.urlProtocol(self, didLoad: Data("data: [DONE]\n\n".utf8))
                self.client?.urlProtocolDidFinishLoading(self)
            }
        } else {
            client?.urlProtocol(self, didLoad: Data("{}".utf8))
            client?.urlProtocolDidFinishLoading(self)
        }
    }
}

@main enum ProxyTest {
    @MainActor static func main() async throws {
        let config = URLSessionConfiguration.ephemeral
        config.protocolClasses = [MockVPN.self]
        let user = UserDefaults(suiteName: "fixture." + UUID().uuidString)!
        let query = WebVPNQuery()
        let proxy = AI4SLocalProxy(defaults: user, query: query, configuration: config)
        proxy.setEnabled(true)
        defer { proxy.setEnabled(false) }
        for _ in 0..<50 where !proxy.ready { try await Task.sleep(nanoseconds: 50_000_000) }
        guard proxy.ready else { print(proxy.error ?? "listener unavailable"); exit(1) }
        let base = proxy.endpoints.openAIBaseURL
        func request(_ path: String) -> URLRequest {
            var r = URLRequest(url: URL(string: base + path)!, timeoutInterval: 5)
            r.setValue("Bearer test", forHTTPHeaderField: "Authorization")
            r.setValue("should-not-pass", forHTTPHeaderField: "X-Leak")
            r.setValue("fake=client", forHTTPHeaderField: "Cookie")
            if path != "/models" {
                r.httpMethod = "POST"
                r.setValue("application/json", forHTTPHeaderField: "Content-Type")
                r.httpBody = Data("{}".utf8)
            }
            return r
        }
        func check(_ req: URLRequest, _ expected: Int) async throws {
            let (body, response) = try await URLSession.shared.data(for:req)
            let http = response as! HTTPURLResponse
            precondition(http.statusCode == expected, "status \(http.statusCode) expected \(expected) \(String(decoding:body,as:UTF8.self))")
            precondition(http.value(forHTTPHeaderField:"Set-Cookie") == nil)
        }
        try await check(request("/models"),503)
        query.update([HTTPCookie(properties:[.name:"vpn",.value:"fixture",.domain:WebVPN.gateway,.path:"/"])!])
        try await check(request("/models"),200)
        try await check(request("/admin"),404)
        var messages = request("/messages?beta=true")
        messages.setValue(nil,forHTTPHeaderField:"Authorization")
        messages.setValue("test",forHTTPHeaderField:"x-api-key")
        try await check(messages,200)
        var wrong = request("/models")
        wrong.url = URL(string:"http://127.0.0.1:18761/v1/models")
        try await check(wrong,404)
        try await check(request("/chat/completions?url=https://example.org"),404)
        try await check(request("/responses"),502)
        var bad = request("/models")
        bad.setValue("https://example.org",forHTTPHeaderField:"Origin")
        try await check(bad,403)
        bad = request("/models")
        bad.setValue(nil,forHTTPHeaderField:"Authorization")
        try await check(bad,401)
        let (bytes, _) = try await URLSession.shared.bytes(for: request("/chat/completions"))
        var times = [Date]()
        var events = [String]()
        for try await line in bytes.lines where !line.isEmpty {
            times.append(Date())
            events.append(line)
        }
        precondition(events == ["data: first","data: [DONE]"])
        precondition(times[1].timeIntervalSince(times[0]) > 0.5)
        print("Loopback, isolation, auth, JSON and streaming passed")
    }
}
