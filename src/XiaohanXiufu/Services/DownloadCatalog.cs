using System.IO;
using System.Security.Cryptography;

namespace XiaohanXiufu.Services;

/// <summary>一个系统下载入口。Url 为空表示官方已停供，只给官方说明页。</summary>
public sealed record SystemDownload(
    string Id, string Title, string Url, string Note, bool OfficialIsoAvailable);

/// <summary>
/// 系统下载清单：只放微软官方页面，不放第三方镜像/网盘链接（防捆绑与后门）。
/// Windows 7/XP 微软官方早已停止提供 ISO 下载，如实说明并给出官方生命周期页，
/// 提醒用户若从其他渠道取得镜像必须校验 SHA256。
/// </summary>
public static class DownloadCatalog
{
    public static readonly IReadOnlyList<SystemDownload> Items = new[]
    {
        new SystemDownload("win11", "Windows 11 官方下载",
            "https://www.microsoft.com/zh-cn/software-download/windows11",
            "微软官方页：可选「安装助手」「创建安装媒体（U盘）」或直接下载 ISO。装机前核对版本与语言。",
            OfficialIsoAvailable: true),
        new SystemDownload("win10", "Windows 10 官方下载",
            "https://www.microsoft.com/zh-cn/software-download/windows10",
            "微软官方页：下载 Media Creation Tool 创建安装 U 盘或 ISO。注意 Windows 10 已于 2025-10-14 结束主流支持，新装优先考虑 Windows 11。",
            OfficialIsoAvailable: true),
        new SystemDownload("win7", "Windows 7（官方已停供 ISO）",
            "https://learn.microsoft.com/zh-cn/lifecycle/products/windows-7",
            "微软官方已停止提供 Windows 7 ISO 下载，按钮打开的是微软生命周期官方说明页。" +
            "如确需重装老机器，请用自己正版光盘/原厂恢复分区；从其他渠道取得的镜像务必先用下方 SHA256 校验工具核对哈希，来源不明不要装。",
            OfficialIsoAvailable: false),
        new SystemDownload("winxp", "Windows XP（官方已停供 ISO）",
            "https://learn.microsoft.com/zh-cn/lifecycle/products/windows-xp",
            "微软官方已停止提供 Windows XP ISO 下载，按钮打开的是微软生命周期官方说明页。" +
            "XP 已无安全更新，联网使用风险很高，仅建议老设备离线专用；镜像来源不明不要装，取得后先校验 SHA256。",
            OfficialIsoAvailable: false),
    };

    /// <summary>计算文件 SHA256（流式读取，大 ISO 不占内存）。</summary>
    public static async Task<string> ComputeSha256Async(
        string filePath, IProgress<double>? progress, CancellationToken ct)
    {
        using var sha = SHA256.Create();
        await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read,
            FileShare.Read, bufferSize: 1024 * 1024, useAsync: true);
        var buffer = new byte[1024 * 1024];
        long total = stream.Length, readTotal = 0;
        int read;
        while ((read = await stream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            sha.TransformBlock(buffer, 0, read, null, 0);
            readTotal += read;
            if (total > 0) progress?.Report(readTotal * 100.0 / total);
        }
        sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        return Convert.ToHexString(sha.Hash!).ToLowerInvariant();
    }
}
