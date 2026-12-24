namespace XiaohanXiufu;

/// <summary>全程序唯一的名称/版本/作者信息源。升级时同步 csproj 与 installer 脚本。</summary>
public static class AppInfo
{
    public const string Name = "小韩电脑修复工具";
    public const string Version = "1.0.0";
    public const string Author = "韩晓寒";
    public const string AuthorQQ = "710013903";
    // 仓库地址待主会话上传 GitHub 后回填；为空时分享/更新说明不显示该行，绝不放假链接。
    public const string RepoUrl = "https://github.com/hanxiao2006a/xiaohan-xiufu-pc";

    public const string ChangelogV100 =
        "v1.0.0 更新内容说明（首个正式版）\r\n" +
        "1. 新增【一键快照】：首次打开弹窗引导先建快照；系统还原点 + 注册表/关键配置备份，" +
        "快照位置可选（默认 D 盘，无 D 盘用文档，选桌面会拦截提醒）；快照列表支持创建/还原/删除。\r\n" +
        "2. 新增【电脑检测】：系统版本/CPU/内存/磁盘/启动项/网络一键检测，报告可导出 TXT、复制到剪贴板。\r\n" +
        "3. 新增【一键修复】：清理临时文件、Winsock 重置、IP 重置、DNS 缓存刷新、sfc 系统文件修复、" +
        "DISM 映像检查/修复/组件清理、磁盘清理（cleanmgr）、磁盘检查、图标缓存重建、Windows 更新缓存清理，" +
        "全部调用 Windows 真实命令，日志实时显示，可中途取消。\r\n" +
        "4. 新增【C盘一键瘦身】：分类扫描临时/缓存/更新残留/回收站/休眠文件等可释放空间，勾选清理，" +
        "危险项二次确认，不删用户文档，大文件只列清单供定位，虚拟内存只提示，清理前后空间对比写日志。\r\n" +
        "5. 新增【系统下载】：Windows 11/10 微软官方下载页一键打开；Windows 7/XP 官方已停供 ISO，" +
        "给出微软生命周期官方页与校验提醒；内置 SHA256 文件校验工具，下载后先验哈希再装机。\r\n" +
        "6. 管理员权限提升：需要管理员的操作提示一键以管理员身份重启；危险操作二次确认。\r\n" +
        "7. 新增快捷键（F1 帮助、Alt+1~6 切页、Ctrl+N 新建快照、Ctrl+E 导出报告等）、帮助、更新说明、" +
        "一键分享、开发者文档（「联系作者」按钮上鼠标三击右键打开）。\r\n" +
        "8. 按钮视觉：8 号渐变流动 + 2 号流光边框 + 11 号扫光高光组合（WPF 动画实现）。\r\n" +
        "9. 发布形式：Setup.exe 安装向导版（选目录/桌面快捷方式/可选开机自启/卸载保留数据）+ 绿色版 zip 额外提供。";
}
