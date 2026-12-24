using System.IO;

namespace XiaohanXiufu.Services;

/// <summary>
/// 目录大小统计与安全删除。只删调用方明确给出的缓存/临时目录内容，
/// 跳过被占用文件并计数汇报，绝不跟随目录联接（junction/symlink）防止误删到别处。
/// </summary>
public static class FileCleaner
{
    public static string FormatSize(long bytes)
    {
        if (bytes < 0) return "未知";
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        double size = bytes;
        int i = 0;
        while (size >= 1024 && i < units.Length - 1) { size /= 1024; i++; }
        return i == 0 ? $"{bytes} B" : $"{size:0.00} {units[i]}";
    }

    /// <summary>递归统计目录大小；无权限/不存在返回 0。联接目录不深入。</summary>
    public static long DirectorySize(string path)
    {
        long total = 0;
        try
        {
            if (!Directory.Exists(path)) return 0;
            foreach (var file in EnumerateFilesSafe(path))
            {
                try { total += new FileInfo(file).Length; } catch { /* 文件刚被删 */ }
            }
        }
        catch { /* 整体无权限时按 0 处理，界面会注明需管理员 */ }
        return total;
    }

    public static long FileSize(string path)
    {
        try { return File.Exists(path) ? new FileInfo(path).Length : 0; }
        catch { return 0; }
    }

    /// <summary>
    /// 删除目录内全部内容（保留目录本身）。返回 (删除字节数, 删除文件数, 跳过数)。
    /// 被占用/无权限的文件跳过不报错，符合临时文件清理的真实行为。
    /// </summary>
    public static (long Bytes, int Files, int Skipped) CleanDirectoryContents(
        string path, Action<string>? log = null)
    {
        long bytes = 0;
        int files = 0, skipped = 0;
        if (!Directory.Exists(path)) return (0, 0, 0);

        foreach (var file in EnumerateFilesSafe(path))
        {
            try
            {
                var len = new FileInfo(file).Length;
                File.SetAttributes(file, FileAttributes.Normal);
                File.Delete(file);
                bytes += len;
                files++;
            }
            catch { skipped++; }
        }
        // 自底向上删空子目录（联接目录只删联接本身，不动目标）
        try
        {
            foreach (var dir in Directory.EnumerateDirectories(path, "*", SearchOption.AllDirectories)
                         .OrderByDescending(d => d.Length))
            {
                try
                {
                    if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0)
                        Directory.Delete(dir, recursive: false);
                    else if (!Directory.EnumerateFileSystemEntries(dir).Any())
                        Directory.Delete(dir, recursive: false);
                }
                catch { /* 非空或被占用，保留 */ }
            }
        }
        catch { /* 忽略 */ }

        log?.Invoke($"  {path}：删除 {files} 个文件，释放 {FormatSize(bytes)}，跳过被占用/无权限 {skipped} 个");
        return (bytes, files, skipped);
    }

    /// <summary>删除匹配通配符的文件（如 iconcache*.db），返回释放字节数。</summary>
    public static long DeleteFilesByPattern(string directory, string pattern, Action<string>? log = null)
    {
        long bytes = 0;
        if (!Directory.Exists(directory)) return 0;
        foreach (var file in Directory.EnumerateFiles(directory, pattern))
        {
            try
            {
                var len = new FileInfo(file).Length;
                File.SetAttributes(file, FileAttributes.Normal);
                File.Delete(file);
                bytes += len;
                log?.Invoke($"  已删除 {Path.GetFileName(file)}（{FormatSize(len)}）");
            }
            catch (Exception ex)
            {
                log?.Invoke($"  跳过 {Path.GetFileName(file)}：{ex.Message}");
            }
        }
        return bytes;
    }

    private static IEnumerable<string> EnumerateFilesSafe(string root)
    {
        var stack = new Stack<string>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var dir = stack.Pop();
            string[] files;
            try { files = Directory.GetFiles(dir); } catch { continue; }
            foreach (var f in files) yield return f;

            string[] subDirs;
            try { subDirs = Directory.GetDirectories(dir); } catch { continue; }
            foreach (var sub in subDirs)
            {
                try
                {
                    // 不深入联接/符号链接目录，避免清理范围越界
                    if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) != 0) continue;
                }
                catch { continue; }
                stack.Push(sub);
            }
        }
    }
}
