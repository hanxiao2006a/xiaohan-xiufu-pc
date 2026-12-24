using System.IO;

namespace XiaohanXiufu.Services;

/// <summary>一项修复的定义。Danger=true 的操作界面会二次确认。</summary>
public sealed record RepairAction(
    string Id,
    string Title,
    string Description,
    bool NeedsAdmin,
    bool Danger,
    string ConfirmText);

/// <summary>
/// 一键修复清单：每项都调用 Windows 真实命令或真实文件清理，没有假按钮。
/// 命令均为写死字符串，不拼接任何用户输入。
/// </summary>
public static class RepairService
{
    public static readonly IReadOnlyList<RepairAction> Actions = new[]
    {
        new RepairAction("temp", "清理临时文件",
            "删除当前用户与系统临时目录内容（被占用文件自动跳过），释放空间、减少安装报错。",
            NeedsAdmin: false, Danger: false, ""),
        new RepairAction("dns", "刷新 DNS 缓存",
            "ipconfig /flushdns + /registerdns：网页打不开、域名解析异常时先试这个，无需重启。",
            NeedsAdmin: false, Danger: false, ""),
        new RepairAction("winsock", "重置 Winsock 网络目录",
            "netsh winsock reset：修复上不了网/代理残留。执行后必须重启电脑才生效。",
            NeedsAdmin: true, Danger: true,
            "重置 Winsock 会清除网络目录的第三方插件（部分杀毒/加速器需重装其网络组件），且必须重启电脑。确定继续？"),
        new RepairAction("ip-reset", "重置 TCP/IP 协议栈",
            "netsh int ip reset：修复 IP 配置损坏。执行后必须重启，静态 IP 设置会被清掉需重填。",
            NeedsAdmin: true, Danger: true,
            "重置 TCP/IP 会清除手动设置的静态 IP/DNS（自动获取的不受影响），且必须重启电脑。确定继续？"),
        new RepairAction("sfc", "系统文件修复（sfc）",
            "sfc /scannow：扫描并修复损坏的系统文件，通常 5~20 分钟，期间可正常用电脑。",
            NeedsAdmin: true, Danger: false, ""),
        new RepairAction("dism-check", "系统映像健康检查（DISM 快速）",
            "DISM /Online /Cleanup-Image /CheckHealth：快速判断系统映像是否损坏，约 1 分钟。",
            NeedsAdmin: true, Danger: false, ""),
        new RepairAction("dism-restore", "系统映像修复（DISM）",
            "DISM /Online /Cleanup-Image /RestoreHealth：联网下载官方组件修复映像，sfc 修不好时用，通常 10~30 分钟。",
            NeedsAdmin: true, Danger: false, ""),
        new RepairAction("disk-cleanup", "打开磁盘清理（cleanmgr）",
            "启动 Windows 自带磁盘清理，可勾选清理系统文件（含旧版 Windows 残留）。",
            NeedsAdmin: false, Danger: false, ""),
        new RepairAction("chkdsk-scan", "磁盘错误检查（chkdsk /scan）",
            "chkdsk C: /scan：在线扫描 C 盘文件系统错误，不重启、不锁盘。",
            NeedsAdmin: true, Danger: false, ""),
        new RepairAction("icon-cache", "重建图标缓存",
            "删除 iconcache/thumbnail 缓存并重启资源管理器：桌面图标变白、缩略图错乱时用。",
            NeedsAdmin: false, Danger: true,
            "重建图标缓存会重启资源管理器（桌面和任务栏会闪一下，打开的文件夹窗口会关闭）。确定继续？"),
        new RepairAction("update-cache", "清理 Windows 更新缓存",
            "停止更新服务、删除已下载的更新包缓存、再启动服务：更新卡住/反复失败时用。",
            NeedsAdmin: true, Danger: true,
            "将停止 Windows Update 与 BITS 服务并删除已下载未安装的更新缓存（之后更新会重新下载）。确定继续？"),
        new RepairAction("component-cleanup", "清理组件存储（WinSxS）",
            "DISM /Online /Cleanup-Image /StartComponentCleanup：删除被取代的旧组件，通常释放数 GB，耗时较长。",
            NeedsAdmin: true, Danger: true,
            "组件存储清理后，已安装的更新将无法卸载回退。过程可能需要十几分钟且不要关机。确定继续？"),
    };

    public static async Task ExecuteAsync(RepairAction action, Action<string> log, CancellationToken ct)
    {
        log($"══ 开始：{action.Title} ══");
        switch (action.Id)
        {
            case "temp":
                await Task.Run(() =>
                {
                    long total = 0;
                    total += FileCleaner.CleanDirectoryContents(Path.GetTempPath(), log).Bytes;
                    var winTemp = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp");
                    if (CommandRunner.IsAdministrator())
                        total += FileCleaner.CleanDirectoryContents(winTemp, log).Bytes;
                    else
                        log($"  {winTemp} 需要管理员权限，本次跳过（以管理员身份重启后可一并清理）。");
                    log($"[完成] 临时文件清理共释放 {FileCleaner.FormatSize(total)}");
                }, ct).ConfigureAwait(false);
                break;

            case "dns":
                await CommandRunner.RunAsync("ipconfig /flushdns", log, ct).ConfigureAwait(false);
                await CommandRunner.RunAsync("ipconfig /registerdns", log, ct).ConfigureAwait(false);
                break;

            case "winsock":
                await CommandRunner.RunAsync("netsh winsock reset", log, ct).ConfigureAwait(false);
                log("⚠ 请重启电脑使 Winsock 重置生效。");
                break;

            case "ip-reset":
                await CommandRunner.RunAsync("netsh int ip reset", log, ct).ConfigureAwait(false);
                log("⚠ 请重启电脑使 TCP/IP 重置生效；如原来是静态 IP，请重新填写。");
                break;

            case "sfc":
                await CommandRunner.RunAsync("sfc /scannow", log, ct).ConfigureAwait(false);
                break;

            case "dism-check":
                await CommandRunner.RunAsync("DISM /Online /Cleanup-Image /CheckHealth", log, ct).ConfigureAwait(false);
                break;

            case "dism-restore":
                await CommandRunner.RunAsync("DISM /Online /Cleanup-Image /RestoreHealth", log, ct).ConfigureAwait(false);
                log("提示：DISM 修复完成后，建议再运行一次「系统文件修复（sfc）」。");
                break;

            case "disk-cleanup":
                log("正在打开 Windows 磁盘清理（cleanmgr），请在弹出的窗口中勾选要清理的项目；" +
                    "点「清理系统文件」可处理旧版 Windows 残留。");
                CommandRunner.StartTool("cleanmgr.exe", "/d " +
                    (Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\").TrimEnd('\\'));
                log("[完成] 磁盘清理已启动。");
                break;

            case "chkdsk-scan":
                await CommandRunner.RunAsync("chkdsk C: /scan", log, ct).ConfigureAwait(false);
                break;

            case "icon-cache":
                await RebuildIconCacheAsync(log, ct).ConfigureAwait(false);
                break;

            case "update-cache":
                await CleanUpdateCacheAsync(log, ct).ConfigureAwait(false);
                break;

            case "component-cleanup":
                await CommandRunner.RunAsync(
                    "DISM /Online /Cleanup-Image /StartComponentCleanup", log, ct).ConfigureAwait(false);
                break;

            default:
                log($"未知修复项：{action.Id}");
                break;
        }
        log($"══ 结束：{action.Title} ══");
        log("");
    }

    private static async Task RebuildIconCacheAsync(Action<string> log, CancellationToken ct)
    {
        // 先停资源管理器再删缓存，否则缓存文件被占用删不掉；删完立即拉起。
        await CommandRunner.RunAsync("taskkill /f /im explorer.exe", log, ct).ConfigureAwait(false);
        try
        {
            await Task.Run(() =>
            {
                var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                long total = 0;
                total += FileCleaner.DeleteFilesByPattern(local, "IconCache.db", log);
                var explorerDir = Path.Combine(local, @"Microsoft\Windows\Explorer");
                total += FileCleaner.DeleteFilesByPattern(explorerDir, "iconcache*.db", log);
                total += FileCleaner.DeleteFilesByPattern(explorerDir, "thumbcache*.db", log);
                log($"[完成] 图标/缩略图缓存共删除 {FileCleaner.FormatSize(total)}，重启后自动重建。");
            }, ct).ConfigureAwait(false);
        }
        finally
        {
            // 无论删除成败都要把资源管理器拉回来，避免桌面消失
            CommandRunner.OpenExternal(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"));
            log("资源管理器已重新启动。");
        }
    }

    /// <summary>更新缓存清理（修复页与 C 盘瘦身共用）。返回释放字节数。</summary>
    public static async Task<long> CleanUpdateCacheAsync(Action<string> log, CancellationToken ct)
    {
        await CommandRunner.RunAsync("net stop wuauserv", log, ct).ConfigureAwait(false);
        await CommandRunner.RunAsync("net stop bits", log, ct).ConfigureAwait(false);
        long freed = 0;
        try
        {
            freed = await Task.Run(() =>
            {
                var download = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                    @"SoftwareDistribution\Download");
                return FileCleaner.CleanDirectoryContents(download, log).Bytes;
            }, ct).ConfigureAwait(false);
        }
        finally
        {
            await CommandRunner.RunAsync("net start bits", log, ct).ConfigureAwait(false);
            await CommandRunner.RunAsync("net start wuauserv", log, ct).ConfigureAwait(false);
        }
        log($"[完成] Windows 更新缓存清理释放 {FileCleaner.FormatSize(freed)}");
        return freed;
    }
}
