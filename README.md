# 小韩电脑修复工具 PC 版 v1.0.0

C# WPF .NET 8 单项目，GitHub Actions `windows-latest` 构建。
发布形式：**Setup.exe 安装向导版**（选目录 / 桌面快捷方式 / 可选开机自启 / 卸载保留数据）
+ **绿色版 zip**（额外提供，解压即用，与安装版共用设置/快照位置）。

作者：韩晓寒 QQ：710013903

## 更新内容说明（v1.0.0 首个正式版）

1. **一键快照（还原精灵式）**：首次打开弹窗引导先建快照；系统还原点
   （`Checkpoint-Computer`，自动开启系统盘保护、解除 24 小时一次限制）+
   注册表关键键导出（Run/Explorer/Internet Settings/Tcpip/环境变量）+ hosts 配置备份；
   快照位置可选，默认 D 盘（无 D 盘用「文档」），**选桌面拦截提醒**（二次确认才放行）；
   快照列表支持创建 / 一键还原系统（重启回滚）/ 还原注册表配置 / 删除 / 打开 Windows 系统还原。
   删除快照只删本工具备份文件夹——单个系统还原点无受支持删除 API，由 Windows 自动管理，界面如实说明。
2. **电脑检测**：系统版本（纠正 Win11 注册表 ProductName 显示）/CPU/内存/磁盘/启动项/网络，
   注册表 + DriveInfo + NetworkInterface + PInvoke 读取，不依赖 WMI；报告导出 TXT / 复制。
3. **一键修复**（12 项，全部真实命令）：清理临时文件、DNS 刷新、Winsock 重置、TCP/IP 重置、
   `sfc /scannow`、DISM CheckHealth/RestoreHealth/组件清理、`cleanmgr`、`chkdsk /scan`、
   图标缓存重建（重启资源管理器）、Windows 更新缓存清理。管理员提升、危险二次确认、日志实时、可取消。
4. **C盘一键瘦身**：12 分类扫描可释放空间（用户/系统临时、更新残留、缩略图图标缓存、
   Edge/Chrome 缓存、错误报告转储、传递优化、回收站、休眠文件、组件存储、Windows.old 提示、
   虚拟内存提示），勾选清理，危险项二次确认，**不删用户文档**，大文件（≥500MB）只列清单定位、
   永不自动删除，清理前后 C 盘空间对比写日志。
5. **系统下载**：Windows 11/10 微软官方下载页；Windows 7/XP 官方已停供 ISO，给微软生命周期
   官方页并注明校验；内置 SHA256 计算与官方哈希对比工具。
6. **快捷键**：F1 帮助、Alt+1~6 切页、Ctrl+N 新建快照、F2 检测、F5 瘦身扫描、Ctrl+E 导出报告、
   Ctrl+L 清空日志、Ctrl+Shift+A 管理员重启、Esc 取消任务（帮助页含快捷键表）。
7. 帮助、更新说明、一键分享（复制文案 + 打开平台官方页，半自动如实说明）、
   开发者文档（「联系作者」鼠标三击右键，kfzwd11，可导出）。
8. **按钮视觉**：8 号渐变流动 + 2 号流光边框 + 11 号扫光高光组合，WPF 动画实现
   （渐变停靠点/起止点/高光条位移动画；WPF 无 conic-gradient，流光边框用停靠点位移近似）。

## 目录结构

```
xiaohan-xiufu-pc/
├─ .github/workflows/build-windows.yml   # CI：publish + Inno Setup + 绿色版 zip + Release
├─ src/XiaohanXiufu/
│  ├─ XiaohanXiufu.csproj                # net8.0-windows WPF，版本 1.0.0
│  ├─ App.xaml / App.xaml.cs             # 主题 + FxButton（8+2+11 动画）
│  ├─ AppInfo.cs                         # 名称/版本/更新说明唯一信息源
│  ├─ MainWindow.xaml / .xaml.cs         # 六页 UI：快照/检测/修复/瘦身/下载/帮助
│  ├─ Dialogs.cs                         # 帮助/更新说明/开发者文档/分享窗口
│  ├─ app.manifest                       # asInvoker，程序内按需提升管理员
│  ├─ app.ico
│  └─ Services/
│     ├─ CommandRunner.cs                # 命令执行/日志/取消/管理员提升
│     ├─ SystemInfoService.cs            # 电脑检测报告
│     ├─ RepairService.cs                # 12 项修复清单与执行
│     ├─ SlimService.cs                  # C盘瘦身分类扫描/清理/大文件
│     ├─ SnapshotService.cs              # 快照创建/还原/删除
│     ├─ SettingsService.cs              # 设置与快照默认位置（非桌面）
│     ├─ DownloadCatalog.cs              # 官方下载清单 + SHA256
│     └─ FileCleaner.cs                  # 目录大小/安全删除（不跟随联接）
├─ installer/
│  ├─ xiaohan-xiufu.iss                  # Inno Setup 安装向导脚本
│  ├─ app.ico / 使用说明.txt / 安装完成说明.txt
│  └─ payload/                           # CI 生成（publish 产物，勿手工提交）
├─ docs/使用教程.md
├─ 上传清单.txt
└─ README.md
```

## 构建说明

- 本地（Windows + .NET 8 SDK）：`dotnet publish src/XiaohanXiufu/XiaohanXiufu.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o installer/payload`，
  再用 Inno Setup 6 编译 `installer/xiaohan-xiufu.iss`（需中文语言文件 ChineseSimplified.isl）。
- CI：推送 `v*` 标签或手动 `workflow_dispatch`，产物在 Actions Artifacts，
  标签构建同时发布 Release（Setup.exe + 绿色版 zip）。
- 数据保留：设置在 `%LocalAppData%\XiaohanXiufu`，快照在工具内所选位置，
  覆盖安装与卸载均不删除。

## 已知限制（如实说明）

- 系统还原点受 Windows 系统保护/组策略约束；被禁用时只能做注册表/配置备份，日志会说明。
- 单个系统还原点没有受支持的删除方法，由 Windows 按空间自动清理。
- Windows 7/XP 微软官方已停供 ISO，只给官方说明页，不提供第三方镜像。
- 一键分享为「复制文案 + 打开平台官方页」半自动方式（平台未开放个人发布 API）。
- 教程 MG + 文档教程待补（见上传清单），本版先交付程序本体。
