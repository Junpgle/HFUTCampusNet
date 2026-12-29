import Foundation

// Standalone fixture, no account data or real network access.
final class SettingsManager {
    static let shared = SettingsManager()
    var portalUsername = ""
    var casPassword = ""
    var casTgcCookie: String? = "account-a"
}

private final class MockNetwork: URLProtocol {
    static var direct = 0
    static var retry = 0
    static var directCode = 200
    static var gatewayCode = 200
    override class func canInit(with request: URLRequest) -> Bool { true }
    override class func canonicalRequest(for request: URLRequest) -> URLRequest { request }
    override func stopLoading() {}
    override func startLoading() {
        let url = request.url!
        let gateway = url.host == WebVPN.gateway
        if gateway {
            Self.retry += 1
            let cookie = request.value(forHTTPHeaderField: "Cookie") ?? ""
            precondition(cookie.contains("SESSION=test") && cookie.contains("vpn=fake"))
            precondition(request.httpMethod == "POST")
            precondition(request.value(forHTTPHeaderField: "synjones-auth") == "sample")
            precondition(WebVPN.convert(url.absoluteString)?.host == "121.251.19.62")
        } else {
            Self.direct += 1
            precondition(request.value(forHTTPHeaderField: "Cookie") == "SESSION=test")
            if Self.directCode == 0 {
                client?.urlProtocol(self, didFailWithError: URLError(.timedOut))
                return
            }
        }
        let status = gateway ? Self.gatewayCode : Self.directCode
        client?.urlProtocol(self, didReceive: HTTPURLResponse(url: url, statusCode: status, httpVersion: nil, headerFields: nil)!, cacheStoragePolicy: .notAllowed)
        client?.urlProtocol(self, didLoad: Data("{}".utf8))
        client?.urlProtocolDidFinishLoading(self)
    }
}

@main
enum WebVPNQueryTests {
    static func main() {
        precondition(!WebVPNQuery.authenticatedPage(WebVPN.login, text: "访问被拒绝"))
        precondition(!WebVPNQuery.authenticatedPage(WebVPN.login.appendingPathComponent("login"), text: "资源列表"))
        precondition(!WebVPNQuery.authenticatedPage(WebVPN.login, text: "password-form"))
        precondition(WebVPNQuery.authenticatedPage(WebVPN.login, text: "退出登录"))
        precondition(WebVPNQuery.authenticatedPage(WebVPN.login.appendingPathComponent("portal"), text: "合工大"))
        let directory = "合肥工业大学WEBVPN系统 校内资源 校内系统 图书馆资源 信息门户"
        precondition(WebVPNQuery.authenticatedPage(WebVPN.login, text: directory))
        precondition(!WebVPNQuery.authenticatedPage(WebVPN.login, text: "合肥工业大学WEBVPN系统"))
        precondition(!WebVPNQuery.authenticatedPage(WebVPN.login, text: directory + " password-form"))
        precondition(!WebVPNQuery.authenticatedPage(WebVPN.login.appendingPathComponent("login"), text: directory))
        let actualCAS = URL(string: "https://webvpn.hfut.edu.cn/http/77726476706e69737468656265737421f3f652d22f367d44300d8db9d6562d/cas/login?service=example")!
        precondition(WebVPNWindow.isPortalLogin(actualCAS))
        precondition(!WebVPNWindow.isPortalLogin(WebVPN.login.appendingPathComponent("login")))
        precondition(!WebVPNWindow.isPortalLogin(URL(string: "http://cas.hfut.edu.cn/cas/login")!))
        let casLogin = "https://cas.hfut.edu.cn/cas/login?service=example"
        precondition(WebVPNWindow.isPortalLogin(URL(string: casLogin)!))
        precondition(WebVPNWindow.isPortalLogin(WebVPN.convert(casLogin)!))
        precondition(!WebVPNWindow.isPortalLogin(WebVPN.convert("https://example.org/cas/login")!))
        precondition(!WebVPNWindow.isPortalLogin(URL(string: "http://webvpn.hfut.edu.cn/login")!))
        precondition(!WebVPNWindow.isPortalLogin(URL(string: "https://webvpn.hfut.edu.cn.example.org/login")!))
        precondition(!WebVPNQuery.authenticatedPage(WebVPN.convert(casLogin)!, text: "统一身份认证"))
        let config = URLSessionConfiguration.ephemeral
        config.protocolClasses = [MockNetwork.self]
        config.httpCookieStorage = nil
        let session = URLSession(configuration: config)
        let client = WebVPNQuery(gateway: session)
        client.update([HTTPCookie(properties: [.name:"vpn", .value:"fake", .domain:WebVPN.gateway, .path:"/"])!])
        var req = URLRequest(url: URL(string:"http://121.251.19.62/charge/feeitem/getThirdData")!)
        req.httpMethod = "POST"
        req.httpBody = Data("query=test".utf8)
        req.setValue("SESSION=test", forHTTPHeaderField: "Cookie")
        req.setValue("sample", forHTTPHeaderField: "synjones-auth")
        precondition(client.routed(req)?.httpBody == req.httpBody)
        for (code, gateway, count) in [(200,200,0),(401,200,0),(403,200,0),(500,200,0),(0,200,1),(503,200,1),(504,502,1),(502,302,1)] {
            MockNetwork.directCode = code
            MockNetwork.gatewayCode = gateway
            MockNetwork.direct = 0
            MockNetwork.retry = 0
            let done = DispatchSemaphore(value: 0)
            client.task(session, req) { data, response, error in
                if gateway == 302 { precondition(error != nil && data == nil) }
                else { precondition((response as? HTTPURLResponse)?.statusCode == (count == 0 ? code : gateway)) }
                done.signal()
            }.resume()
            precondition(done.wait(timeout: .now() + 5) == .success)
            precondition(MockNetwork.direct == 1 && MockNetwork.retry == count)
        }
        for url in ["https://lib.hfut.edu.cn/svc/circulate/readerBooking/insert", "https://cas.hfut.edu.cn/cas/login", "http://121.251.19.62/berserker-auth/oauth/token"] {
            req.url = URL(string:url)
            precondition(!WebVPNQuery.eligible(req))
        }
        for url in ["http://jxglstu.hfut.edu.cn/eams5-student/for-std/course-table/get-data", "https://jwglapp.hfut.edu.cn/eams-micro-server/api/v1/grade/student/grades"] {
            precondition(WebVPNQuery.eligible(URLRequest(url: URL(string:url)!)))
        }
        req.url = URL(string:"http://172.31.243.207/v1/chat/completions")
        req.setValue("Bearer test", forHTTPHeaderField: "Authorization")
        precondition(client.routed(req)?.value(forHTTPHeaderField: "Authorization") == "Bearer test")
        precondition(!WebVPNQuery.eligible(req))
        for code in [URLError.cancelled, .serverCertificateUntrusted, .secureConnectionFailed] {
            precondition(!WebVPNQuery.unreachable(nil, URLError(code)))
        }
        SettingsManager.shared.casTgcCookie = "account-b"
        precondition(client.routed(req) == nil)
        print("WebVPN query tests passed")
    }
}
