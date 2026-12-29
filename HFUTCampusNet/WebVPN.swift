import Foundation
import CommonCrypto

enum WebVPN {
    static let gateway = "webvpn.hfut.edu.cn"
    static let login = URL(string: "https://webvpn.hfut.edu.cn/")!
    // Public protocol constants used by the HFUT gateway for hostname encoding.
    private static let key = Array("wrdvpnisthebest!".utf8)
    private static let prefix = key.map { String(format: "%02x", $0) }.joined()

    private static func transform(_ bytes: [UInt8], decode: Bool) -> [UInt8]? {
        var cryptor: CCCryptorRef?
        guard CCCryptorCreateWithMode(CCOperation(decode ? kCCDecrypt : kCCEncrypt),
            CCMode(kCCModeCFB), CCAlgorithm(kCCAlgorithmAES), CCPadding(ccNoPadding),
            key, key, key.count, nil, 0, 0, 0, &cryptor) == kCCSuccess,
            let cryptor else { return nil }
        defer { CCCryptorRelease(cryptor) }
        var out = [UInt8](repeating: 0, count: bytes.count)
        var count = 0
        guard CCCryptorUpdate(cryptor, bytes, bytes.count, &out, bytes.count, &count) == kCCSuccess,
              count == bytes.count else { return nil }
        return out
    }

    static func convert(_ input: String) -> URL? {
        let raw = input.trimmingCharacters(in: .whitespacesAndNewlines)
        guard var parts = URLComponents(string: raw),
              let scheme = parts.scheme?.lowercased(), ["http", "https"].contains(scheme),
              parts.user == nil, parts.password == nil,
              let host = parts.host?.lowercased(), valid(host),
              (1...65535).contains(parts.port ?? 1) else { return nil }
        if host == gateway {
            let path = parts.percentEncodedPath.dropFirst().split(separator: "/", maxSplits: 2, omittingEmptySubsequences: false)
            guard parts.port == nil, path.count >= 2 else { return nil }
            let proto = path[0].split(separator: "-", omittingEmptySubsequences: false)
            guard (1...2).contains(proto.count), ["http", "https"].contains(String(proto[0])) else { return nil }
            if proto.count == 2 {
                guard let port = Int(proto[1]), (1...65535).contains(port) else { return nil }
                parts.port = port
            }
            let hex = path[1].lowercased()
            guard hex.hasPrefix(prefix), (34...538).contains(hex.count), hex.count.isMultiple(of: 2),
                  hex.allSatisfy({ $0.isHexDigit }) else { return nil }
            var bytes = [UInt8]()
            var rest = hex.dropFirst(prefix.count)
            while !rest.isEmpty {
                guard let byte = UInt8(rest.prefix(2), radix: 16) else { return nil }
                bytes.append(byte)
                rest = rest.dropFirst(2)
            }
            guard let decoded = transform(bytes, decode: true),
                  let name = String(bytes: decoded, encoding: .ascii), valid(name) else { return nil }
            parts.scheme = String(proto[0])
            parts.host = name
            parts.percentEncodedPath = path.count == 3 ? "/" + path[2] : "/"
        } else {
            guard let data = transform(Array(host.utf8), decode: false) else { return nil }
            let port = parts.port.flatMap { $0 == (scheme == "https" ? 443 : 80) ? nil : "-\($0)" } ?? ""
            let token = prefix + data.map { String(format: "%02x", $0) }.joined()
            parts.scheme = "https"
            parts.host = gateway
            parts.port = nil
            let tail = parts.percentEncodedPath
            parts.percentEncodedPath = "/\(scheme)\(port)/\(token)" + (tail.isEmpty ? "/" : tail)
        }
        return parts.url
    }

    private static func valid(_ host: String) -> Bool {
        host.utf8.count <= 253 && host.split(separator: ".", omittingEmptySubsequences: false).allSatisfy {
            (1...63).contains($0.count) && $0.first != "-" && $0.last != "-" &&
            $0.allSatisfy { $0.isASCII && ($0.isLetter || $0.isNumber || $0 == "-") }
        }
    }
}
