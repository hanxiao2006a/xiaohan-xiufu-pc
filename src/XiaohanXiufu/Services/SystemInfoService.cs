using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace XiaohanXiufu.Services;

/// <summary>
/// 电脑检测：全部读取本机真实信息（注册表/DriveInfo/NetworkInterface/PInvoke），
/// 不依赖 WMI 服务（WMI 损坏正是常见故障，检测工具不能先倒在它上面）。
/// </summary>
public static class SystemInfoService
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    public static string BuildReport()
    {
        var sb = new StringBuilder();
        sb.AppendLine("════════════════════════════════════════");
        sb.AppendLine($"{AppInfo.Name} v{AppInfo.Version} — 电脑检测报告");
        sb.AppendLine($"检测时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine($"运行权限：{(CommandRunner.IsAdministrator() ? "管理员" : "普通用户（部分修复项需管理员）")}");
        sb.AppendLine("════════════════════════════════════════");
        sb.AppendLine();

        AppendSystem(sb);
        AppendCpu(sb);
        AppendMemory(sb);
        AppendDisks(sb);
        AppendStartup(sb);
        AppendNetwork(sb);

        sb.AppendLine("报告结束。作者：韩晓寒 QQ：710013903");
        return sb.ToString();
    }

    private static string Reg(string keyPath, string name)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(keyPath);
            return key?.GetValue(name)?.ToString()?.Trim() ?? "";
        }
        catch { return ""; }
    }

    private static void AppendSystem(StringBuilder sb)
    {
        sb.AppendLine("【系统版本】");
        const string cv = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
        var product = Reg(cv, "ProductName");
        var display = Reg(cv, "DisplayVersion");
        var build = Reg(cv, "CurrentBuildNumber");
        var ubr = Reg(cv, "UBR");
        // Windows 11 的 ProductName 注册表仍写 Windows 10，按内部版本号 >=22000 纠正显示
        if (int.TryParse(build, out var buildNo) && buildNo >= 22000 && product.Contains("Windows 10"))
            product = product.Replace("Windows 10", "Windows 11");
        sb.AppendLine($"  操作系统：{(string.IsNullOrEmpty(product) ? Environment.OSVersion.VersionString : product)}" +
                      $"{(string.IsNullOrEmpty(display) ? "" : " " + display)}" +
                      $"{(string.IsNullOrEmpty(build) ? "" : $"（内部版本 {build}{(string.IsNullOrEmpty(ubr) ? "" : "." + ubr)}）")}");
        sb.AppendLine($"  系统架构：{(Environment.Is64BitOperatingSystem ? "64 位" : "32 位")}，本程序 {(Environment.Is64BitProcess ? "64 位" : "32 位")}");
        sb.AppendLine($"  计算机名：{Environment.MachineName}    当前用户：{Environment.UserName}");
        sb.AppendLine($"  系统目录：{Environment.GetFolderPath(Environment.SpecialFolder.Windows)}");
        var uptime = TimeSpan.FromMilliseconds(Environment.TickCount64);
        sb.AppendLine($"  本次开机已运行：{(int)uptime.TotalDays} 天 {uptime.Hours} 小时 {uptime.Minutes} 分钟" +
                      (uptime.TotalDays >= 7 ? "（长时间未重启，很多小故障重启即可解决）" : ""));
        sb.AppendLine();
    }

    private static void AppendCpu(StringBuilder sb)
    {
        sb.AppendLine("【CPU】");
        var name = Reg(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString");
        sb.AppendLine($"  型号：{(string.IsNullOrEmpty(name) ? "未能读取" : name)}");
        sb.AppendLine($"  逻辑处理器数：{Environment.ProcessorCount}");
        sb.AppendLine();
    }

    private static void AppendMemory(StringBuilder sb)
    {
        sb.AppendLine("【内存】");
        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (GlobalMemoryStatusEx(ref status))
        {
            long total = (long)status.TotalPhys;
            long avail = (long)status.AvailPhys;
            sb.AppendLine($"  物理内存：共 {FileCleaner.FormatSize(total)}，可用 {FileCleaner.FormatSize(avail)}，" +
                          $"已用 {FileCleaner.FormatSize(total - avail)}（{status.MemoryLoad}%）");
            if (status.MemoryLoad >= 90)
                sb.AppendLine("  ⚠ 内存占用很高：请关闭不用的程序，或考虑加内存条。");
        }
        else
        {
            sb.AppendLine("  未能读取内存状态。");
        }
        var pageFile = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\", "pagefile.sys");
        var pageSize = FileCleaner.FileSize(pageFile);
        if (pageSize > 0)
            sb.AppendLine($"  虚拟内存文件 pagefile.sys：{FileCleaner.FormatSize(pageSize)}（系统自动管理时属正常，不要手动删除）");
        sb.AppendLine();
    }

    private static void AppendDisks(StringBuilder sb)
    {
        sb.AppendLine("【磁盘】");
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (!drive.IsReady) continue;
                long total = drive.TotalSize, free = drive.AvailableFreeSpace;
                double freePct = total > 0 ? free * 100.0 / total : 0;
                sb.AppendLine($"  {drive.Name}（{drive.DriveFormat}）：共 {FileCleaner.FormatSize(total)}，" +
                              $"可用 {FileCleaner.FormatSize(free)}（{freePct:0.0}%）" +
                              (freePct < 10 ? "  ⚠ 空间不足，建议用本工具「C盘瘦身」清理" : ""));
            }
            catch { /* 光驱等跳过 */ }
        }
        sb.AppendLine();
    }

    private static void AppendStartup(StringBuilder sb)
    {
        sb.AppendLine("【开机启动项】（太多会拖慢开机；本工具只列出不擅自禁用）");
        int count = 0;
        count += AppendRunKey(sb, Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run", "当前用户");
        count += AppendRunKey(sb, Registry.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\Run", "所有用户");
        count += AppendRunKey(sb, Registry.LocalMachine, @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", "所有用户(32位)");

        try
        {
            var startupDir = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            foreach (var file in Directory.EnumerateFiles(startupDir))
            {
                sb.AppendLine($"  [启动文件夹] {Path.GetFileName(file)}");
                count++;
            }
        }
        catch { /* 忽略 */ }

        sb.AppendLine(count == 0 ? "  未发现注册表/启动文件夹启动项。" : $"  共 {count} 项。禁用方法：任务管理器 → 启动应用。");
        sb.AppendLine();
    }

    private static int AppendRunKey(StringBuilder sb, RegistryKey root, string path, string scope)
    {
        int count = 0;
        try
        {
            using var key = root.OpenSubKey(path);
            if (key == null) return 0;
            foreach (var name in key.GetValueNames())
            {
                sb.AppendLine($"  [{scope}] {name} = {key.GetValue(name)}");
                count++;
            }
        }
        catch { /* 无权限跳过 */ }
        return count;
    }

    private static void AppendNetwork(StringBuilder sb)
    {
        sb.AppendLine("【网络】");
        bool anyUp = false;
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up) continue;
            if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            anyUp = true;
            sb.AppendLine($"  网卡：{nic.Name}（{nic.Description}），速率 {nic.Speed / 1_000_000} Mbps");
            try
            {
                var props = nic.GetIPProperties();
                foreach (var addr in props.UnicastAddresses)
                {
                    if (addr.Address.AddressFamily == AddressFamily.InterNetwork)
                        sb.AppendLine($"    IPv4：{addr.Address}");
                }
                foreach (var gw in props.GatewayAddresses)
                    sb.AppendLine($"    网关：{gw.Address}");
                foreach (var dns in props.DnsAddresses)
                    sb.AppendLine($"    DNS：{dns}");
            }
            catch { /* 忽略单个网卡读取失败 */ }
        }
        if (!anyUp) sb.AppendLine("  ⚠ 未检测到已连接的网卡：请检查网线/Wi-Fi，或到「一键修复」重置网络。");
        sb.AppendLine($"  互联网连通性：{(NetworkInterface.GetIsNetworkAvailable() ? "系统报告可用（实际能否上网以打开网页为准）" : "系统报告不可用")}");
        try
        {
            var host = Dns.GetHostName();
            sb.AppendLine($"  本机主机名：{host}");
        }
        catch { /* 忽略 */ }
        sb.AppendLine();
    }

    /// <summary>C 盘可用空间（瘦身前后对比用）。</summary>
    public static long SystemDriveFreeBytes()
    {
        try
        {
            var root = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
            return new DriveInfo(root).AvailableFreeSpace;
        }
        catch { return -1; }
    }
}
