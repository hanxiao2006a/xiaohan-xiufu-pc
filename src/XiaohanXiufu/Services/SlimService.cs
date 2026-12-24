using System.IO;
using System.Runtime.InteropServices;

namespace XiaohanXiufu.Services;

/// <summary>C 盘瘦身的一个分类。Cleanable=false 的是只提示项（虚拟内存/大文件/旧系统），不提供删除按钮。</summary>
public sealed class SlimCategory
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public bool NeedsAdmin { get; init; }
    public bool Danger { get; init; }
    public string ConfirmText { get; init; } = "";
    public bool DefaultChecked { get; init; }
    public bool Cleanable { get; init; } = true;
    /// <summary>扫描得到的可释放字节数（-1 = 未扫描/无法统计）。</summary>
    public long SizeBytes { get; set; } = -1;
    public string Note { get; set; } = "";
}

/// <summary>大文件条目（只列出定位，永不自动删除——可能是用户文档）。</summary>
public sealed record LargeFile(string Path, long SizeBytes);

/// <summary>
/// C 盘一键瘦身：分类扫描 → 勾选 → 清理。
/// 安全边界：只清理明确的缓存/临时/残留目录；用户文档（桌面/文档/下载等）永不自动删除，
/// 大文件只列清单供用户自己判断；虚拟内存只提示不删；休眠文件通过 powercfg 正规关闭。
/// </summary>
public static class SlimService
{
    private static string WinDir => Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    private static string LocalAppData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private static string SystemRoot => Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";

    public static List<SlimCategory> CreateCategories() => new()
    {
        new() { Id = "user-temp", Title = "用户临时文件", DefaultChecked = true,
            Description = "%TEMP% 目录内容，程序运行产生的临时文件，可放心清理（被占用自动跳过）。" },
        new() { Id = "win-temp", Title = "Windows 临时文件", NeedsAdmin = true, DefaultChecked = true,
            Description = @"C:\Windows\Temp，系统与安装程序的临时文件。" },
        new() { Id = "update-cache", Title = "Windows 更新残留", NeedsAdmin = true, DefaultChecked = true,
            Description = "已下载未安装的更新包缓存（SoftwareDistribution\\Download），清理后更新会按需重新下载。" },
        new() { Id = "thumb-cache", Title = "缩略图/图标缓存", DefaultChecked = true,
            Description = "资源管理器缩略图与图标缓存，删除后自动重建（不重启资源管理器时个别文件可能被占用跳过）。" },
        new() { Id = "browser-cache", Title = "浏览器缓存（Edge/Chrome）", DefaultChecked = false,
            Description = "仅删 Cache/Code Cache/GPUCache 缓存目录，不动书签/密码/历史。清理前请先关闭浏览器，否则占用文件会跳过。" },
        new() { Id = "error-report", Title = "错误报告与崩溃转储", NeedsAdmin = true, DefaultChecked = true,
            Description = "Windows 错误报告存档、MEMORY.DMP 与 Minidump 崩溃转储，排查完蓝屏后可删。" },
        new() { Id = "delivery-opt", Title = "传递优化缓存", NeedsAdmin = true, DefaultChecked = true,
            Description = "Windows 更新点对点分发缓存（DeliveryOptimization），可放心清理。" },
        new() { Id = "recycle-bin", Title = "回收站", Danger = true, DefaultChecked = false,
            Description = "清空 C 盘回收站。清空后里面的文件无法再从回收站恢复！",
            ConfirmText = "清空回收站后，里面的文件将无法从回收站恢复。确定清空吗？" },
        new() { Id = "hibernate", Title = "休眠文件 hiberfil.sys", NeedsAdmin = true, Danger = true, DefaultChecked = false,
            Description = "关闭休眠可释放数 GB，但同时失去「休眠」和「快速启动」功能。台式机常用此招，笔记本慎用。",
            ConfirmText = "关闭休眠将删除 hiberfil.sys 并禁用快速启动（开机可能变慢几秒），笔记本合盖休眠也会失效。确定关闭吗？（之后可用 powercfg /hibernate on 恢复）" },
        new() { Id = "component-store", Title = "组件存储清理（WinSxS）", NeedsAdmin = true, Danger = true, DefaultChecked = false,
            Description = "DISM 清理被取代的旧组件，通常释放数 GB、耗时十几分钟；清理后已装更新不可卸载回退。大小需 DISM 分析，此处不预估。",
            ConfirmText = "组件存储清理后，已安装的更新将无法卸载回退，过程不要关机。确定继续吗？" },
        new() { Id = "windows-old", Title = "旧版 Windows 残留（Windows.old）", Cleanable = false,
            Description = "系统升级后保留的旧系统，可回退旧版用。不要手动强删：请用「一键修复 → 打开磁盘清理 → 清理系统文件」正规删除，删后不能回退旧系统。" },
        new() { Id = "pagefile", Title = "虚拟内存 pagefile.sys（仅提示）", Cleanable = false,
            Description = "虚拟内存文件不要手动删除。内存充足时可在系统设置里调小：点下方「打开虚拟内存设置」→ 高级 → 性能设置 → 高级 → 虚拟内存。改小后内存不足可能导致程序崩溃，请谨慎。" },
    };

    /// <summary>扫描各分类大小（耗时操作，放后台线程调用）。</summary>
    public static void Scan(List<SlimCategory> categories, Action<string> log)
    {
        foreach (var c in categories)
        {
            c.SizeBytes = c.Id switch
            {
                "user-temp" => FileCleaner.DirectorySize(Path.GetTempPath()),
                "win-temp" => FileCleaner.DirectorySize(Path.Combine(WinDir, "Temp")),
                "update-cache" => FileCleaner.DirectorySize(
                    Path.Combine(WinDir, @"SoftwareDistribution\Download")),
                "thumb-cache" => ThumbCacheSize(),
                "browser-cache" => BrowserCacheDirs().Sum(FileCleaner.DirectorySize),
                "error-report" => ErrorReportSize(),
                "delivery-opt" => FileCleaner.DirectorySize(
                    Path.Combine(WinDir, @"SoftwareDistribution\DeliveryOptimization")),
                "recycle-bin" => RecycleBinSize(),
                "hibernate" => FileCleaner.FileSize(Path.Combine(SystemRoot, "hiberfil.sys")),
                "component-store" => -1, // 需 DISM 分析，不预估、不编数字
                "windows-old" => FileCleaner.DirectorySize(Path.Combine(SystemRoot, "Windows.old")),
                "pagefile" => FileCleaner.FileSize(Path.Combine(SystemRoot, "pagefile.sys")),
                _ => 0
            };
            if (c.Id == "component-store") c.Note = "大小需 DISM 分析，勾选清理时实测释放量";
            if (c.NeedsAdmin && !CommandRunner.IsAdministrator() && c.SizeBytes == 0)
                c.Note = "当前非管理员，可能统计不全";
            log($"  {c.Title}：{(c.SizeBytes < 0 ? "待分析" : FileCleaner.FormatSize(c.SizeBytes))}");
        }
    }

    /// <summary>
    /// 清理勾选的分类。调用前界面已完成危险项二次确认与管理员检查。
    /// 返回实际释放字节合计（回收站/休眠/DISM 以清理前后差值或命令结果计）。
    /// </summary>
    public static async Task<long> CleanAsync(
        IEnumerable<SlimCategory> selected, Action<string> log, CancellationToken ct)
    {
        long freedTotal = 0;
        foreach (var c in selected.Where(x => x.Cleanable))
        {
            ct.ThrowIfCancellationRequested();
            log($"── 清理：{c.Title} ──");
            long freed = c.Id switch
            {
                "user-temp" => await Task.Run(() =>
                    FileCleaner.CleanDirectoryContents(Path.GetTempPath(), log).Bytes, ct).ConfigureAwait(false),
                "win-temp" => await Task.Run(() =>
                    FileCleaner.CleanDirectoryContents(Path.Combine(WinDir, "Temp"), log).Bytes, ct).ConfigureAwait(false),
                "update-cache" => await RepairService.CleanUpdateCacheAsync(log, ct).ConfigureAwait(false),
                "thumb-cache" => await Task.Run(CleanThumbCache, ct).ConfigureAwait(false),
                "browser-cache" => await Task.Run(() =>
                {
                    long sum = 0;
                    foreach (var dir in BrowserCacheDirs())
                        sum += FileCleaner.CleanDirectoryContents(dir, log).Bytes;
                    return sum;
                }, ct).ConfigureAwait(false),
                "error-report" => await Task.Run(() => CleanErrorReports(log), ct).ConfigureAwait(false),
                "delivery-opt" => await Task.Run(() => FileCleaner.CleanDirectoryContents(
                    Path.Combine(WinDir, @"SoftwareDistribution\DeliveryOptimization"), log).Bytes, ct).ConfigureAwait(false),
                "recycle-bin" => EmptyRecycleBin(log),
                "hibernate" => await DisableHibernateAsync(log, ct).ConfigureAwait(false),
                "component-store" => await ComponentCleanupAsync(log, ct).ConfigureAwait(false),
                _ => 0
            };
            freedTotal += freed;
            log($"  {c.Title} 释放 {FileCleaner.FormatSize(freed)}");
        }
        return freedTotal;
    }

    /// <summary>
    /// 扫描用户目录与 C 盘根目录的大文件（≥500MB，最多 30 个，按大小降序）。
    /// 只读扫描、只供定位查看，绝不删除——里面可能有用户重要文档。
    /// </summary>
    public static List<LargeFile> ScanLargeFiles(Action<string> log)
    {
        const long threshold = 500L * 1024 * 1024;
        var results = new List<LargeFile>();
        var roots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            SystemRoot
        };
        foreach (var root in roots.Distinct())
        {
            log($"  正在扫描大文件：{root}（跳过 Windows/Program Files 系统目录）");
            ScanLargeIn(root, threshold, results, depth: 0, isSystemRoot: root == SystemRoot);
        }
        return results.OrderByDescending(f => f.SizeBytes).Take(30).ToList();
    }

    private static void ScanLargeIn(string dir, long threshold, List<LargeFile> results, int depth, bool isSystemRoot)
    {
        if (depth > 6) return;
        try
        {
            foreach (var file in Directory.EnumerateFiles(dir))
            {
                try
                {
                    var len = new FileInfo(file).Length;
                    if (len >= threshold) results.Add(new LargeFile(file, len));
                }
                catch { /* 跳过 */ }
            }
            foreach (var sub in Directory.EnumerateDirectories(dir))
            {
                var name = Path.GetFileName(sub);
                // 系统目录不进：里面的大文件不该由用户手动删
                if (isSystemRoot && depth == 0 &&
                    (name.Equals("Windows", StringComparison.OrdinalIgnoreCase) ||
                     name.StartsWith("Program Files", StringComparison.OrdinalIgnoreCase) ||
                     name.Equals("ProgramData", StringComparison.OrdinalIgnoreCase)))
                    continue;
                try
                {
                    if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) != 0) continue;
                }
                catch { continue; }
                ScanLargeIn(sub, threshold, results, depth + 1, isSystemRoot);
            }
        }
        catch { /* 无权限目录跳过 */ }
    }

    // ── 各分类细节 ──────────────────────────────────────────────

    private static long ThumbCacheSize()
    {
        var dir = Path.Combine(LocalAppData, @"Microsoft\Windows\Explorer");
        long sum = 0;
        try
        {
            if (Directory.Exists(dir))
                foreach (var f in Directory.EnumerateFiles(dir, "thumbcache*.db")
                             .Concat(Directory.EnumerateFiles(dir, "iconcache*.db")))
                    sum += FileCleaner.FileSize(f);
        }
        catch { /* 忽略 */ }
        return sum + FileCleaner.FileSize(Path.Combine(LocalAppData, "IconCache.db"));
    }

    private static long CleanThumbCache()
    {
        var dir = Path.Combine(LocalAppData, @"Microsoft\Windows\Explorer");
        long sum = FileCleaner.DeleteFilesByPattern(dir, "thumbcache*.db");
        sum += FileCleaner.DeleteFilesByPattern(dir, "iconcache*.db");
        sum += FileCleaner.DeleteFilesByPattern(LocalAppData, "IconCache.db");
        return sum;
    }

    private static IEnumerable<string> BrowserCacheDirs()
    {
        // 只列缓存子目录，绝不碰书签/密码/历史所在的 Profile 根
        string[] profileRoots =
        {
            Path.Combine(LocalAppData, @"Microsoft\Edge\User Data"),
            Path.Combine(LocalAppData, @"Google\Chrome\User Data")
        };
        string[] cacheNames = { "Cache", "Code Cache", "GPUCache" };
        foreach (var root in profileRoots)
        {
            if (!Directory.Exists(root)) continue;
            IEnumerable<string> profiles;
            try { profiles = Directory.EnumerateDirectories(root); }
            catch { continue; }
            foreach (var profile in profiles)
                foreach (var name in cacheNames)
                {
                    var dir = Path.Combine(profile, name);
                    if (Directory.Exists(dir)) yield return dir;
                }
        }
    }

    private static long ErrorReportSize()
    {
        long sum = FileCleaner.FileSize(Path.Combine(WinDir, "MEMORY.DMP"));
        sum += FileCleaner.DirectorySize(Path.Combine(WinDir, "Minidump"));
        sum += FileCleaner.DirectorySize(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            @"Microsoft\Windows\WER"));
        return sum;
    }

    private static long CleanErrorReports(Action<string> log)
    {
        long sum = 0;
        var dump = Path.Combine(WinDir, "MEMORY.DMP");
        try
        {
            if (File.Exists(dump)) { sum += FileCleaner.FileSize(dump); File.Delete(dump); log($"  已删除 {dump}"); }
        }
        catch (Exception ex) { log($"  跳过 MEMORY.DMP：{ex.Message}"); }
        sum += FileCleaner.CleanDirectoryContents(Path.Combine(WinDir, "Minidump"), log).Bytes;
        sum += FileCleaner.CleanDirectoryContents(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            @"Microsoft\Windows\WER"), log).Bytes;
        return sum;
    }

    // 回收站：用 Shell 官方 API 查询大小与清空（SHQueryRecycleBin / SHEmptyRecycleBin）
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShQueryRbInfo
    {
        public int CbSize;
        public long I64Size;
        public long I64NumItems;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBin(string? rootPath, ref ShQueryRbInfo info);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHEmptyRecycleBin(IntPtr hwnd, string? rootPath, uint flags);

    private static long RecycleBinSize()
    {
        try
        {
            var info = new ShQueryRbInfo { CbSize = Marshal.SizeOf<ShQueryRbInfo>() };
            return SHQueryRecycleBin(SystemRoot, ref info) == 0 ? info.I64Size : 0;
        }
        catch { return 0; }
    }

    private static long EmptyRecycleBin(Action<string> log)
    {
        long before = RecycleBinSize();
        const uint noConfirmation = 0x00000001, noProgressUi = 0x00000002, noSound = 0x00000004;
        int hr = SHEmptyRecycleBin(IntPtr.Zero, SystemRoot,
            noConfirmation | noProgressUi | noSound);
        if (hr != 0) log($"  清空回收站返回代码 {hr}（可能本来就是空的）");
        return Math.Max(0, before - RecycleBinSize());
    }

    private static async Task<long> DisableHibernateAsync(Action<string> log, CancellationToken ct)
    {
        long before = FileCleaner.FileSize(Path.Combine(SystemRoot, "hiberfil.sys"));
        await CommandRunner.RunAsync("powercfg /hibernate off", log, ct).ConfigureAwait(false);
        long after = FileCleaner.FileSize(Path.Combine(SystemRoot, "hiberfil.sys"));
        log("提示：想恢复休眠/快速启动，以管理员运行 powercfg /hibernate on。");
        return Math.Max(0, before - after);
    }

    private static async Task<long> ComponentCleanupAsync(Action<string> log, CancellationToken ct)
    {
        long freeBefore = SystemInfoService.SystemDriveFreeBytes();
        await CommandRunner.RunAsync(
            "DISM /Online /Cleanup-Image /StartComponentCleanup", log, ct).ConfigureAwait(false);
        long freeAfter = SystemInfoService.SystemDriveFreeBytes();
        return freeBefore >= 0 && freeAfter > freeBefore ? freeAfter - freeBefore : 0;
    }
}
