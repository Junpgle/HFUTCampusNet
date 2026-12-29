using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace HFUTCampusNet;

internal static class WebVPN
{
    internal const string Login = "https://webvpn.hfut.edu.cn/";
    private static readonly byte[] Key = Encoding.ASCII.GetBytes("wrdvpnisthebest!");
    private static readonly string Prefix = Convert.ToHexString(Key).ToLowerInvariant();

    // The gateway uses CFB128 and truncates the last block to hostname length.
    private static byte[] Transform(byte[] bytes, bool decode)
    {
        using var aes = Aes.Create();
        aes.Key = Key;
        var padded = new byte[(bytes.Length + 15) / 16 * 16];
        bytes.CopyTo(padded, 0);
        var result = decode
            ? aes.DecryptCfb(padded, Key, PaddingMode.None, 128)
            : aes.EncryptCfb(padded, Key, PaddingMode.None, 128);
        return result[..bytes.Length];
    }

    internal static string? ConvertAddress(string input)
    {
        if (!Uri.TryCreate(input.Trim(), UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("http" or "https") || uri.UserInfo.Length != 0 ||
            uri.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4) ||
            uri.Port == 0 || uri.Host.Length > 253) return null;

        var tail = uri.Query + uri.Fragment;
        if (uri.Host != "webvpn.hfut.edu.cn")
        {
            var port = uri.IsDefaultPort ? "" : $"-{uri.Port}";
            var token = Convert.ToHexString(Transform(Encoding.ASCII.GetBytes(uri.IdnHost), false)).ToLowerInvariant();
            return $"{Login}{uri.Scheme}{port}/{Prefix}{token}{uri.AbsolutePath}{tail}";
        }

        var path = uri.AbsolutePath.Split('/', 4);
        if (!uri.IsDefaultPort || path.Length < 3) return null;
        var protocol = Regex.Match(path[1], @"\Ahttps?(?:-([0-9]{1,5}))?\z");
        if (!protocol.Success) return null;
        var portText = protocol.Groups[1].Value;
        if (portText.Length > 0 && int.Parse(portText) is < 1 or > 65535) return null;
        var hex = path[2].ToLowerInvariant();
        if (!hex.StartsWith(Prefix, StringComparison.Ordinal) ||
            !Regex.IsMatch(hex[Prefix.Length..], @"\A(?:[0-9a-f]{2}){1,253}\z")) return null;
        var name = Encoding.ASCII.GetString(Transform(Convert.FromHexString(hex[Prefix.Length..]), true));
        if (!Regex.IsMatch(name, @"\A[A-Za-z0-9.-]+\z") ||
            Uri.CheckHostName(name) == UriHostNameType.Unknown) return null;
        var authority = portText.Length == 0 ? name : $"{name}:{portText}";
        var suffix = path.Length == 4 ? path[3] : "";
        return $"{path[1].Split('-')[0]}://{authority}/{suffix}{tail}";
    }
}
