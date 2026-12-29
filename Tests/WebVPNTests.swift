import Foundation

@main
enum WebVPNTests {
    static func main() {
        let source = "https://xywzz.hfut.edu.cn:8443/Self/dashboard?q=%2F#test"
        let expected = "https://webvpn.hfut.edu.cn/https-8443/77726476706e69737468656265737421e8ee56863d7e60566b1cc7a99c406d36ee/Self/dashboard?q=%2F#test"
        precondition(WebVPN.convert(source)?.absoluteString == expected)
        for url in [source, "http://10.1.2.3/", "https://lib.hfut.edu.cn/a%20b//c"] {
            precondition(WebVPN.convert(url).flatMap { WebVPN.convert($0.absoluteString) }?.absoluteString == url)
        }
        for bad in ["file:///etc", "https://user@host", "https://webvpn.hfut.edu.cn/http/abc", "https://host:99999"] {
            precondition(WebVPN.convert(bad) == nil)
        }
    }
}
