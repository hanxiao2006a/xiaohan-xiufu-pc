using System.IO;
using System.Text.Json;

namespace XiaohanXiufu.Services;

/// <summary>程序设置，存 %LocalAppData%\XiaohanXiufu\settings.json（卸载保留数据，不随程序删除）。</summary>
public sealed class AppSettings
{
    /// <summary>是否已完成首启引导（快照提示）。</summary>
    public bool FirstRunDone { get; set; }
    /// <summary>用户勾选「不再提示」后，首启快照弹窗不再出现。</summary>
    public bool HideSnapshotPrompt { get; set; }
    /// <summary>快照保存位置（空 = 用默认位置）。</summary>
    public string SnapshotFolder { get; set; } = "";
}

public static class SettingsService
{
    public static string DataDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "XiaohanXiufu");

    private static string SettingsPath => Path.Combine(DataDir, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath))
                       ?? new AppSettings();
        }
        catch { /* 设置损坏时用默认值，不让程序起不来 */ }
        return new AppSettings();
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(DataDir);
            File.WriteAllText(SettingsPath,
                JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* 保存失败不阻断主功能 */ }
    }

    /// <summary>
    /// 快照默认位置：优先 D 盘（系统盘坏了快照还在），无 D 盘用「文档」。
    /// 默认绝不放桌面——桌面在 C 盘且容易被误删/清理软件扫掉。
    /// </summary>
    public static string DefaultSnapshotFolder()
    {
        try
        {
            var d = new DriveInfo("D");
            if (d.IsReady && d.DriveType == DriveType.Fixed)
                return @"D:\XiaohanXiufuSnapshots";
        }
        catch { /* 无 D 盘 */ }
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "小韩电脑修复工具快照");
    }

    public static string EffectiveSnapshotFolder(AppSettings settings) =>
        string.IsNullOrWhiteSpace(settings.SnapshotFolder)
            ? DefaultSnapshotFolder()
            : settings.SnapshotFolder;

    /// <summary>所选位置是否在桌面上（含桌面子文件夹）。</summary>
    public static bool IsOnDesktop(string path)
    {
        try
        {
            var desktop = Path.GetFullPath(
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            var full = Path.GetFullPath(path);
            return full.Equals(desktop, StringComparison.OrdinalIgnoreCase) ||
                   full.StartsWith(desktop.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }
}
