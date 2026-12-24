using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using XiaohanXiufu.Services;

namespace XiaohanXiufu;

/// <summary>通用文本窗口：帮助 / 更新说明 / 开发者文档共用，支持复制与导出。</summary>
public sealed class TextWindow : Window
{
    public TextWindow(string title, string body, bool allowExport)
    {
        Title = title;
        Width = 760;
        Height = 620;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = (System.Windows.Media.Brush)FindResource("WindowBg");

        var grid = new Grid { Margin = new Thickness(16) };
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var box = new TextBox
        {
            Text = body,
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        Grid.SetRow(box, 0);
        grid.Children.Add(box);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0)
        };
        var copy = new Button { Content = "复制全部", Style = (Style)FindResource("GhostButton") };
        copy.Click += (_, _) => { Clipboard.SetText(box.Text); copy.Content = "已复制"; };
        buttons.Children.Add(copy);

        if (allowExport)
        {
            var export = new Button
            {
                Content = "导出为文件",
                Style = (Style)FindResource("GhostButton"),
                Margin = new Thickness(10, 0, 0, 0)
            };
            export.Click += (_, _) =>
            {
                var dlg = new SaveFileDialog
                {
                    Title = "导出",
                    Filter = "文本文件 (*.txt)|*.txt|Markdown (*.md)|*.md",
                    FileName = title.Replace(" ", "") + ".txt"
                };
                if (dlg.ShowDialog(this) == true)
                {
                    File.WriteAllText(dlg.FileName, box.Text);
                    MessageBox.Show(this, "已导出到：\n" + dlg.FileName, "导出完成");
                }
            };
            buttons.Children.Add(export);
        }

        var close = new Button
        {
            Content = "关闭",
            Style = (Style)FindResource("FxButton"),
            Margin = new Thickness(10, 0, 0, 0),
            IsCancel = true
        };
        close.Click += (_, _) => Close();
        buttons.Children.Add(close);

        Grid.SetRow(buttons, 1);
        grid.Children.Add(buttons);
        Content = grid;
    }
}

/// <summary>
/// 一键分享：PC 端没有各平台的统一发布 API，真实做法是「复制分享文案 + 打开平台网页」，
/// 界面如实说明，不假装能直发。微信/QQ 桌面端无网页发布入口，给复制文案粘贴发送。
/// </summary>
public sealed class ShareWindow : Window
{
    public ShareWindow()
    {
        Title = "一键分享";
        Width = 560;
        Height = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = (System.Windows.Media.Brush)FindResource("WindowBg");

        var shareText =
            $"{AppInfo.Name} v{AppInfo.Version}：一键快照、电脑检测、一键修复、C盘瘦身、系统官方下载，作者韩晓寒 QQ {AppInfo.AuthorQQ}" +
            (string.IsNullOrEmpty(AppInfo.RepoUrl) ? "" : $" {AppInfo.RepoUrl}");
        var encoded = Uri.EscapeDataString(shareText);

        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(new TextBlock
        {
            Text = "分享文案（点平台按钮会自动复制，并打开对应网页，粘贴即可发布）：",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8)
        });
        panel.Children.Add(new TextBox
        {
            Text = shareText,
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 14)
        });

        // (平台名, 打开的网址；为空表示只能复制粘贴)
        (string Name, string Url)[] platforms =
        {
            ("复制文案（微信/QQ 粘贴发送）", ""),
            ("QQ空间", $"https://sns.qzone.qq.com/cgi-bin/qzshare/cgi_qzshare_onekey?title={encoded}"),
            ("微博", $"https://service.weibo.com/share/share.php?title={encoded}"),
            ("今日头条（打开创作者中心）", "https://mp.toutiao.com/"),
            ("抖音（打开创作者中心）", "https://creator.douyin.com/"),
            ("快手（打开创作者中心）", "https://cp.kuaishou.com/"),
            ("小红书（打开创作者中心）", "https://creator.xiaohongshu.com/"),
            ("B站（打开投稿页）", "https://member.bilibili.com/platform/upload/video/frame"),
            ("百度网盘（打开网盘）", "https://pan.baidu.com/"),
        };

        foreach (var (name, url) in platforms)
        {
            var btn = new Button
            {
                Content = name,
                Style = (Style)FindResource("GhostButton"),
                Margin = new Thickness(0, 0, 0, 8),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            btn.Click += (_, _) =>
            {
                Clipboard.SetText(shareText);
                if (!string.IsNullOrEmpty(url))
                {
                    try { CommandRunner.OpenExternal(url); }
                    catch (Exception ex) { MessageBox.Show(this, "打开网页失败：" + ex.Message, "分享"); }
                }
                else
                {
                    MessageBox.Show(this, "分享文案已复制，去微信/QQ 粘贴发送即可。", "已复制");
                }
            };
            panel.Children.Add(btn);
        }

        panel.Children.Add(new TextBlock
        {
            Text = "说明：各平台未向个人软件开放直接发布接口，所以采用「复制文案 + 打开官方页面粘贴」的半自动方式；" +
                   "网盘类请把安装包上传后分享链接。",
            Style = (Style)FindResource("Muted"),
            Margin = new Thickness(0, 6, 0, 0)
        });

        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }
}

/// <summary>帮助与开发者文档正文（与 README/docs 同步维护）。</summary>
public static class HelpTexts
{
    public const string Help =
        "小韩电脑修复工具 v1.0.0 使用帮助\r\n" +
        "作者：韩晓寒  QQ：710013903（点右上角「联系作者」可复制 QQ 号）\r\n\r\n" +
        "【第一件事：先建快照】\r\n" +
        "打开工具先到「一键快照」新建快照（系统还原点 + 注册表/配置备份），修坏了能一键还原。\r\n" +
        "快照默认存 D 盘（无 D 盘存「文档」），不要存桌面——桌面在 C 盘，系统坏了快照也跟着没。\r\n" +
        "创建系统还原点需要管理员权限：点右上角「以管理员身份重启」。\r\n\r\n" +
        "【电脑检测】一键检测系统版本/CPU/内存/磁盘/启动项/网络，报告可导出 TXT 发给维修人员。\r\n\r\n" +
        "【一键修复】每项都是 Windows 真实命令：临时文件清理、DNS 刷新无需管理员；" +
        "Winsock/IP 重置、sfc、DISM、更新缓存清理等需要管理员，危险项会二次确认。" +
        "sfc/DISM 耗时较长，日志实时显示，可点「取消当前任务」停止。\r\n\r\n" +
        "【C盘一键瘦身】先点「扫描可释放空间」，勾选分类后点「清理勾选项」。" +
        "不删桌面/文档/下载等用户文件；大文件只列清单，点「打开所在位置」自己判断；" +
        "虚拟内存只提示不删；休眠文件关闭会失去快速启动，笔记本慎用；清空回收站不可恢复。" +
        "清理前后 C 盘可用空间对比会写进日志。\r\n\r\n" +
        "【系统下载】只打开微软官方下载页。Windows 7/XP 官方已停供 ISO，如实标注；" +
        "任何渠道取得的镜像，装机前用内置 SHA256 校验工具核对哈希。\r\n\r\n" +
        "【快捷键表】\r\n" +
        "  F1            打开帮助（本页）\r\n" +
        "  Alt+1~6       切换页面（快照/检测/修复/C盘瘦身/系统下载/帮助）\r\n" +
        "  Ctrl+N        新建快照（跳到快照页）\r\n" +
        "  F2            开始电脑检测\r\n" +
        "  F5            扫描 C 盘可释放空间\r\n" +
        "  Ctrl+E        导出检测报告\r\n" +
        "  Ctrl+L        清空当前日志\r\n" +
        "  Ctrl+Shift+A  以管理员身份重启\r\n" +
        "  Esc           取消正在运行的修复/清理任务\r\n\r\n" +
        "【常见问题】\r\n" +
        "  Q：点修复没反应？A：看日志区提示，多半是需要管理员权限或正在等待命令完成。\r\n" +
        "  Q：快照建不了系统还原点？A：需管理员 + 系统保护已开启；工具会自动尝试开启 C 盘保护，" +
        "被组策略禁用时请在「系统属性→系统保护」手动检查。\r\n" +
        "  Q：一天建两次快照？A：工具已解除 Windows 默认 24 小时一次的限制。\r\n" +
        "  Q：删除快照后还原点还在？A：Windows 不提供单独删除还原点的正规方法，" +
        "由系统按空间自动清理；可在「系统属性→系统保护→配置」删除全部。\r\n";

    public const string DeveloperDoc =
        "小韩电脑修复工具 — 开发者文档（kfzwd11）\r\n" +
        "打开方式：「联系作者」按钮上鼠标三击右键。\r\n\r\n" +
        "【开发进度】\r\n" +
        "  v1.0.0（2026-12-24）首个正式版：\r\n" +
        "    · 一键快照：首启弹窗引导、系统还原点（Checkpoint-Computer）+ 注册表/配置备份、\r\n" +
        "      位置可选默认 D 盘/文档、选桌面拦截提醒、列表创建/还原/删除、管理员提升；\r\n" +
        "    · 电脑检测：注册表/DriveInfo/NetworkInterface/PInvoke 读取，不依赖 WMI，报告导出；\r\n" +
        "    · 一键修复：12 项真实命令（temp/DNS/Winsock/IP/sfc/DISM×3/cleanmgr/chkdsk/图标缓存/更新缓存）；\r\n" +
        "    · C盘瘦身：12 分类扫描勾选清理、危险二次确认、大文件只列不删、空间对比日志；\r\n" +
        "    · 系统下载：微软官方页 + SHA256 校验；快捷键/帮助/分享/更新说明；\r\n" +
        "    · 按钮 8渐变流动+2流光边框+11扫光（WPF 动画）；Inno Setup 安装向导 + 绿色版 zip。\r\n\r\n" +
        "【技术】C# WPF .NET 8 单项目，GitHub Actions windows-latest 构建，\r\n" +
        "dotnet publish 自包含单文件 win-x64，Inno Setup 6 打包 Setup.exe。\r\n" +
        "【已知限制】系统还原点受 Windows 系统保护策略约束；单个还原点无正规删除 API；\r\n" +
        "Windows 7/XP 官方停供 ISO 只给官方说明页；分享为复制文案+打开平台页的半自动方式。\r\n" +
        "作者：韩晓寒 QQ：710013903";
}
