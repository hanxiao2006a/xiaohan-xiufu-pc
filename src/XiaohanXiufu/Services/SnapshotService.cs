using System.IO;
using System.Text;
using System.Text.Json;

namespace XiaohanXiufu.Services;

/// <summary>一个快照的清单（存快照文件夹内 manifest.json）。</summary>
public sealed class SnapshotInfo
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public string Folder { get; set; } = "";
    /// <summary>对应的 Windows 系统还原点序号；0 = 未能创建/未取得。</summary>
    public int RestorePointSequence { get; set; }
    public bool RegistryBackedUp { get; set; }
    public string Note { get; set; } = "";
    public long SizeBytes { get; set; }

    public string Display =>
        $"{CreatedAt:yyyy-MM-dd HH:mm}  {Name}" +
        $"{(RestorePointSequence > 0 ? $"（系统还原点 #{RestorePointSequence}）" : "（无系统还原点）")}" +
        $"  备份大小 {FileCleaner.FormatSize(SizeBytes)}";
}

/// <summary>
/// 一键快照（还原精灵式，但走 Windows 正规机制，不装驱动、不改引导）：
///  1) 系统还原点：PowerShell Enable-ComputerRestore + Checkpoint-Computer（需管理员）；
///  2) 注册表/关键配置备份：reg.exe export 关键键 + 复制 hosts 等配置文件到快照文件夹；
///  3) 还原：Restore-Computer 还原系统还原点（会重启），或 reg import + 配置文件写回；
///  4) 删除：只删本工具的备份文件夹。单个系统还原点没有受支持的删除 API，
///     由 Windows 自动管理空间，如实告知，不假装能删。
/// 已知限制（如实写进界面）：Windows 默认 24 小时内只允许创建一次还原点，
/// 本工具会把 SystemRestorePointCreationFrequency 设为 0 解除该限制（需管理员，会在日志说明）；
/// 系统还原未开启的机器会先尝试开启 C 盘保护。
/// </summary>
public static class SnapshotService
{
    // 备份的注册表键：启动项/资源管理器/网络/环境变量等最常被改坏、也最值得回滚的配置。
    // 不导出整个 HKLM/HKCU（体积大且还原风险高），范围在界面与日志中明示。
    private static readonly (string Key, string File)[] RegistryKeys =
    {
        (@"HKCU\Software\Microsoft\Windows\CurrentVersion\Run", "HKCU-Run.reg"),
        (@"HKLM\Software\Microsoft\Windows\CurrentVersion\Run", "HKLM-Run.reg"),
        (@"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer", "HKCU-Explorer.reg"),
        (@"HKCU\Software\Microsoft\Windows\CurrentVersion\Internet Settings", "HKCU-InternetSettings.reg"),
        (@"HKLM\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters", "HKLM-TcpipParameters.reg"),
        (@"HKCU\Environment", "HKCU-Environment.reg"),
        (@"HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Environment", "HKLM-Environment.reg"),
    };

    private static IEnumerable<(string Source, string FileName)> ConfigFiles()
    {
        var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        yield return (Path.Combine(win, @"System32\drivers\etc\hosts"), "hosts");
    }

    /// <summary>列出快照位置下的全部快照（按时间倒序）。</summary>
    public static List<SnapshotInfo> ListSnapshots(string snapshotRoot)
    {
        var list = new List<SnapshotInfo>();
        try
        {
            if (!Directory.Exists(snapshotRoot)) return list;
            foreach (var dir in Directory.EnumerateDirectories(snapshotRoot))
            {
                var manifest = Path.Combine(dir, "manifest.json");
                if (!File.Exists(manifest)) continue;
                try
                {
                    var info = JsonSerializer.Deserialize<SnapshotInfo>(File.ReadAllText(manifest));
                    if (info == null) continue;
                    info.Folder = dir;
                    info.SizeBytes = FileCleaner.DirectorySize(dir);
                    list.Add(info);
                }
                catch { /* 损坏的快照跳过 */ }
            }
        }
        catch { /* 位置不可读时返回空表，界面提示 */ }
        return list.OrderByDescending(s => s.CreatedAt).ToList();
    }

    /// <summary>
    /// 创建快照：建文件夹 → 备份注册表/配置 → 创建系统还原点 → 写清单。
    /// 注册表/配置备份普通权限即可；系统还原点需要管理员（无管理员时跳过并在清单注明）。
    /// </summary>
    public static async Task<SnapshotInfo> CreateAsync(
        string snapshotRoot, string name, Action<string> log, CancellationToken ct)
    {
        var now = DateTime.Now;
        var id = now.ToString("yyyyMMdd-HHmmss");
        var folder = Path.Combine(snapshotRoot, "snapshot-" + id);
        Directory.CreateDirectory(folder);
        log($"快照文件夹：{folder}");

        var info = new SnapshotInfo
        {
            Id = id,
            Name = string.IsNullOrWhiteSpace(name) ? "手动快照" : name.Trim(),
            CreatedAt = now,
            Folder = folder
        };

        // 1) 注册表备份（reg.exe export，真实导出）
        int regOk = 0;
        foreach (var (key, file) in RegistryKeys)
        {
            var target = Path.Combine(folder, file);
            int code = await CommandRunner.RunAsync(
                $"reg export \"{key}\" \"{target}\" /y", _ => { }, ct).ConfigureAwait(false);
            if (code == 0 && File.Exists(target)) { regOk++; log($"  已备份注册表：{key}"); }
            else log($"  跳过注册表（不存在或无权限）：{key}");
        }
        info.RegistryBackedUp = regOk > 0;

        // 2) 关键配置文件
        foreach (var (source, fileName) in ConfigFiles())
        {
            try
            {
                if (File.Exists(source))
                {
                    File.Copy(source, Path.Combine(folder, fileName), overwrite: true);
                    log($"  已备份配置文件：{source}");
                }
            }
            catch (Exception ex) { log($"  配置文件备份失败 {source}：{ex.Message}"); }
        }

        // 3) 系统还原点（需管理员）
        if (CommandRunner.IsAdministrator())
        {
            info.RestorePointSequence = await CreateRestorePointAsync(info.Name, log, ct)
                .ConfigureAwait(false);
            if (info.RestorePointSequence == 0)
                info.Note = "系统还原点创建失败（见日志），仅有注册表/配置备份。";
        }
        else
        {
            info.Note = "创建时非管理员，未建系统还原点，仅有注册表/配置备份。";
            log("⚠ 当前非管理员：跳过系统还原点，只做注册表/配置备份。" +
                "建议以管理员身份重启后再建一次完整快照。");
        }

        File.WriteAllText(Path.Combine(folder, "manifest.json"),
            JsonSerializer.Serialize(info, new JsonSerializerOptions { WriteIndented = true }),
            Encoding.UTF8);
        info.SizeBytes = FileCleaner.DirectorySize(folder);
        log($"[完成] 快照「{info.Name}」创建完成，备份大小 {FileCleaner.FormatSize(info.SizeBytes)}" +
            (info.RestorePointSequence > 0 ? $"，系统还原点 #{info.RestorePointSequence}" : "（无系统还原点）"));
        return info;
    }

    private static async Task<int> CreateRestorePointAsync(
        string name, Action<string> log, CancellationToken ct)
    {
        // 解除「24 小时只能建一次还原点」的默认限制（官方注册表开关），否则一天内第二次建快照必失败。
        await CommandRunner.RunAsync(
            @"reg add ""HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore"" " +
            "/v SystemRestorePointCreationFrequency /t REG_DWORD /d 0 /f",
            _ => { }, ct).ConfigureAwait(false);
        log("已解除系统还原点 24 小时创建间隔限制（SystemRestorePointCreationFrequency=0）。");

        var systemDrive = (Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\").TrimEnd('\\');
        // 先确保系统盘还原保护已开启，再创建还原点；描述里带工具名便于在系统界面辨认。
        var description = $"{AppInfo.Name}快照-{name}".Replace("'", "''");
        var ps =
            $"Enable-ComputerRestore -Drive '{systemDrive}\\' -ErrorAction SilentlyContinue; " +
            $"Checkpoint-Computer -Description '{description}' -RestorePointType 'MODIFY_SETTINGS'";
        int code = await CommandRunner.RunAsync(
            $"powershell -NoProfile -ExecutionPolicy Bypass -Command \"{ps}\"", log, ct)
            .ConfigureAwait(false);
        if (code != 0)
        {
            log("⚠ 系统还原点创建失败：常见原因是系统还原被组策略禁用或磁盘空间不足。" +
                "可打开「系统属性 → 系统保护」检查。注册表/配置备份不受影响。");
            return 0;
        }

        // 取最新还原点序号记入清单，还原时按序号 Restore-Computer
        int sequence = 0;
        await CommandRunner.RunAsync(
            "powershell -NoProfile -ExecutionPolicy Bypass -Command " +
            "\"(Get-ComputerRestorePoint | Sort-Object SequenceNumber | Select-Object -Last 1).SequenceNumber\"",
            line =>
            {
                if (int.TryParse(line.Trim(), out var n)) sequence = n;
            }, ct).ConfigureAwait(false);
        return sequence;
    }

    /// <summary>
    /// 还原注册表/配置备份（reg import + 配置文件写回）。需管理员写 HKLM/hosts。
    /// 系统还原点本身的还原走 RestoreSystemAsync（会重启），两者分开由用户选择。
    /// </summary>
    public static async Task RestoreRegistryAsync(
        SnapshotInfo snapshot, Action<string> log, CancellationToken ct)
    {
        foreach (var (_, file) in RegistryKeys)
        {
            var path = Path.Combine(snapshot.Folder, file);
            if (!File.Exists(path)) continue;
            int code = await CommandRunner.RunAsync($"reg import \"{path}\"", log, ct)
                .ConfigureAwait(false);
            log(code == 0 ? $"  已还原注册表备份：{file}" : $"  还原失败（可能需管理员）：{file}");
        }
        foreach (var (target, fileName) in ConfigFiles())
        {
            var backup = Path.Combine(snapshot.Folder, fileName);
            if (!File.Exists(backup)) continue;
            try
            {
                File.Copy(backup, target, overwrite: true);
                log($"  已写回配置文件：{target}");
            }
            catch (Exception ex)
            {
                log($"  写回失败 {target}：{ex.Message}（hosts 写回需要管理员权限）");
            }
        }
        log("[完成] 注册表/配置还原结束。部分设置需重启资源管理器或重启电脑才生效。");
    }

    /// <summary>
    /// 还原到系统还原点：Restore-Computer 执行后系统将重启并回滚系统文件/注册表，
    /// 个人文档不受影响。调用前界面必须二次确认并提醒保存工作。
    /// </summary>
    public static async Task RestoreSystemAsync(
        SnapshotInfo snapshot, Action<string> log, CancellationToken ct)
    {
        if (snapshot.RestorePointSequence <= 0)
        {
            log("该快照没有系统还原点，无法做系统还原；可改用「还原注册表/配置」。");
            return;
        }
        log($"正在还原到系统还原点 #{snapshot.RestorePointSequence}，系统即将重启，请勿关机……");
        await CommandRunner.RunAsync(
            "powershell -NoProfile -ExecutionPolicy Bypass -Command " +
            $"\"Restore-Computer -RestorePoint {snapshot.RestorePointSequence} -Confirm:$false\"",
            log, ct).ConfigureAwait(false);
    }

    /// <summary>打开 Windows 自带系统还原界面（rstrui.exe），供用户查看/选择全部还原点。</summary>
    public static void OpenSystemRestoreUi() => CommandRunner.StartTool("rstrui.exe");

    /// <summary>
    /// 删除快照备份文件夹。系统还原点本身无法用受支持的 API 单独删除，
    /// 由 Windows 按空间自动清理——界面必须如实告知这一点。
    /// </summary>
    public static void DeleteSnapshot(SnapshotInfo snapshot, Action<string> log)
    {
        if (Directory.Exists(snapshot.Folder))
        {
            Directory.Delete(snapshot.Folder, recursive: true);
            log($"已删除快照备份文件夹：{snapshot.Folder}");
        }
        if (snapshot.RestorePointSequence > 0)
            log($"注意：系统还原点 #{snapshot.RestorePointSequence} 仍保留在 Windows 中" +
                "（系统不提供单独删除还原点的正规方法，会随空间不足自动清理）。" +
                "可在「系统属性 → 系统保护 → 配置」中删除全部还原点。");
    }
}
