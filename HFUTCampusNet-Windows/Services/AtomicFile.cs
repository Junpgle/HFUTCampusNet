using System.IO;
using System.Text;

namespace HFUTCampusNet;

/// <summary>
/// 缓存与设置的原子写。与 macOS 上游统一使用的 Data.write(options: .atomic) 等价。
///
/// 原先全用 File.WriteAllText 直接覆盖目标文件：进程在写入过程中被杀、蓝屏、断电，
/// 或磁盘写满，都会留下半截 JSON，下次启动反序列化失败后缓存被整体丢弃
/// （严重时设置文件损坏会连带丢掉学号/宿舍/预算）。
///
/// 这里改为「写临时文件 → 刷盘 → 原子替换」：任何时刻目标文件要么是旧的完整内容，要么是新的完整内容。
/// </summary>
public static class AtomicFile
{
    public static void WriteAllText(string path, string content, Encoding encoding)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        var tempPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            // Flush(true)：把数据真正落到磁盘，避免 replace 后内容还在系统写缓存里就断电
            using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream, encoding))
            {
                writer.Write(content);
                writer.Flush();
                stream.Flush(true);
            }

            if (File.Exists(path))
            {
                // File.Replace 在 Windows 上是原子替换，并保留原文件属性
                File.Replace(tempPath, path, null, ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(tempPath, path);
            }
        }
        catch
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
            throw;
        }
    }

    /// <summary>写入失败时不抛出，用于缓存这类「丢了大不了重拉」的场景。</summary>
    public static bool TryWriteAllText(string path, string content, Encoding encoding)
    {
        try
        {
            WriteAllText(path, content, encoding);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>把已存在的旧格式文件备份为 path + suffix，只备份一次，便于迁移出问题时回滚。</summary>
    public static void BackupOnce(string path, string suffix)
    {
        try
        {
            if (!File.Exists(path)) return;
            var backupPath = path + suffix;
            if (File.Exists(backupPath)) return;
            File.Copy(path, backupPath, overwrite: false);
        }
        catch
        {
            // 备份失败不应阻断主流程
        }
    }
}
