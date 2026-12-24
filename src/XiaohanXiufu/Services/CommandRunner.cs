using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Text;

namespace XiaohanXiufu.Services;

/// <summary>
/// 真实命令执行器：通过 cmd.exe 运行 Windows 自带命令，逐行回吐日志，可取消。
/// 输出按 GBK(936) 解码（中文 Windows 控制台默认代码页），避免 sfc/DISM 日志乱码。
/// </summary>
public static class CommandRunner
{
    private static Process? _current;

    public static bool IsRunning => _current is { HasExited: false };

    /// <summary>当前进程是否已是管理员权限。</summary>
    public static bool IsAdministrator()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// 以管理员身份重启本程序（触发 UAC）。成功启动新进程后返回 true，调用方应退出当前进程；
    /// 用户在 UAC 点「否」时返回 false 并给出原因。
    /// </summary>
    public static bool RelaunchAsAdministrator(out string error)
    {
        error = "";
        try
        {
            var exe = Environment.ProcessPath
                      ?? throw new InvalidOperationException("无法确定程序路径");
            var psi = new ProcessStartInfo(exe)
            {
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = AppContext.BaseDirectory
            };
            Process.Start(psi);
            return true;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) // 用户取消 UAC
        {
            error = "已取消管理员授权，程序继续以普通权限运行。";
            return false;
        }
        catch (Exception ex)
        {
            error = "以管理员身份重启失败：" + ex.Message;
            return false;
        }
    }

    /// <summary>
    /// 运行一条 cmd 命令并实时回吐输出。返回退出码；被取消返回 -999。
    /// command 只来自程序内写死的修复清单，不接受外部输入拼接。
    /// </summary>
    public static async Task<int> RunAsync(string command, Action<string> log, CancellationToken ct)
    {
        log($"> {command}");
        var gbk = Encoding.GetEncoding(936);
        var psi = new ProcessStartInfo("cmd.exe")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = gbk,
            StandardErrorEncoding = gbk
        };
        // 直接拼 Arguments 而非 ArgumentList：命令内含引号（如 reg export "路径"），
        // ArgumentList 的 \" 转义 cmd.exe 不认，会导致命令解析失败。
        psi.Arguments = "/c " + command;

        using var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
        _current = proc;
        proc.OutputDataReceived += (_, e) => { if (e.Data != null) log(e.Data); };
        proc.ErrorDataReceived += (_, e) => { if (e.Data != null) log(e.Data); };

        try
        {
            proc.Start();
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();
            await proc.WaitForExitAsync(ct).ConfigureAwait(false);
            // 等异步输出全部刷完，避免尾部日志丢失
            proc.WaitForExit();
            log($"[完成] 退出码 {proc.ExitCode}");
            return proc.ExitCode;
        }
        catch (OperationCanceledException)
        {
            try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); } catch { /* 已退出 */ }
            log("[已取消] 命令已被停止。注意：sfc/DISM 中途取消可能需要重新运行才能完成修复。");
            return -999;
        }
        finally
        {
            if (ReferenceEquals(_current, proc)) _current = null;
        }
    }

    /// <summary>用默认浏览器/关联程序打开链接或文件（UseShellExecute）。</summary>
    public static void OpenExternal(string target)
    {
        Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
    }

    /// <summary>在资源管理器中打开文件夹并选中文件（大文件定位用）。</summary>
    public static void RevealInExplorer(string filePath)
    {
        var psi = new ProcessStartInfo("explorer.exe", $"/select,\"{filePath}\"")
        {
            UseShellExecute = true
        };
        Process.Start(psi);
    }

    /// <summary>启动一个 Windows 自带工具（如 cleanmgr.exe），不等待退出。</summary>
    public static void StartTool(string exe, string arguments = "")
    {
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), exe);
        Process.Start(new ProcessStartInfo(path, arguments) { UseShellExecute = true });
    }
}
