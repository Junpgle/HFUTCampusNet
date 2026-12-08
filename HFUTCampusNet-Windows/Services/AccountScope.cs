using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace HFUTCampusNet;

/// <summary>
/// 缓存归属标记。与 macOS 上游的 AccountScoped*Cache（AccountScopedAcademicCache /
/// AccountScopedCampusCardCache / AccountScopedLibraryBorrowCache）等价，
/// 但落在「旁挂标记文件」而非改写缓存结构，避免动到所有序列化模型。
///
/// 目的：账号 A 的学业成绩 / 校园卡余额 / 借阅记录，在切到账号 B 后绝不能被读到。
/// 原先靠「切号时删缓存」保证，但只要有一条路径漏删（例如直接改 settings.json、
/// 崩溃后残留、未来新增的入口），就会串号展示别人的成绩与消费。
/// 读取前校验归属，是把正确性从「记得删」变成「结构上不可能读错」。
/// </summary>
public static class AccountScope
{
    private const string Suffix = ".account";

    /// <summary>由学号派生稳定的归属键；学号为空时不匹配任何缓存。</summary>
    public static string ComputeKey(string? username)
    {
        var normalized = (username ?? string.Empty).Trim().ToUpperInvariant();
        var identity = normalized.Length == 0 ? "UNCONFIGURED" : normalized;
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes("portal-username:" + identity));
        return Convert.ToHexString(digest).ToLowerInvariant();
    }

    public static string CurrentKey => ComputeKey(SettingsManager.Shared.PortalUsername);

    /// <summary>
    /// 校验缓存路径是否属于当前账号。
    /// 返回值 true 表示可以使用该缓存文件。
    /// </summary>
    /// <remarks>
    /// 若标记文件缺失但缓存文件存在，说明是升级前的旧缓存。Windows 端切号路径都会删除缓存，
    /// 因此旧缓存一定由当前账号产生，此时补写标记并认作有效，避免升级后所有缓存白拉一次。
    /// </remarks>
    public static bool IsOwnedByCurrentAccount(string cachePath)
    {
        try
        {
            if (!File.Exists(cachePath)) return false;

            var markerPath = cachePath + Suffix;
            var current = CurrentKey;
            var username = (SettingsManager.Shared.PortalUsername ?? string.Empty).Trim();
            // 没配学号时无从判断归属，按「不属于任何账号」处理，避免读到上一个用户的残留
            if (username.Length == 0) return false;

            if (File.Exists(markerPath))
            {
                var recorded = File.ReadAllText(markerPath, Encoding.UTF8).Trim();
                return string.Equals(recorded, current, StringComparison.Ordinal);
            }

            // 旧缓存迁移：补写当前归属
            AtomicFile.TryWriteAllText(markerPath, current, Encoding.UTF8);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>写入缓存后调用，标记该缓存归当前账号所有。</summary>
    public static void Stamp(string cachePath)
    {
        try
        {
            AtomicFile.TryWriteAllText(cachePath + Suffix, CurrentKey, Encoding.UTF8);
        }
        catch
        {
            // 标记失败不影响缓存本体
        }
    }

    /// <summary>删除缓存时一并删除归属标记。</summary>
    public static void Clear(string cachePath)
    {
        try
        {
            if (File.Exists(cachePath)) File.Delete(cachePath);
            var markerPath = cachePath + Suffix;
            if (File.Exists(markerPath)) File.Delete(markerPath);
        }
        catch
        {
            // 忽略
        }
    }
}
