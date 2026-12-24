; 小韩电脑修复工具 — Setup.exe 安装向导 (Inno Setup 6)
; 由 GitHub Actions windows-latest 构建：先 dotnet publish 自包含单文件到 installer\payload，
; 下载中文语言文件 ChineseSimplified.isl 到 Inno Setup 的 Languages 目录，再 ISCC 编译本脚本。
; 安装向导：选安装目录 / 桌面快捷方式（默认勾）/ 开机自启（可选，默认不勾）；
; 覆盖安装与卸载均保留数据：设置与快照索引在 %LocalAppData%\XiaohanXiufu，快照本体在用户所选位置，
; 本安装包不写入也不删除这些数据。
#define MyAppName "小韩电脑修复工具"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "韩晓寒"
#define MyAppExeName "XiaohanXiufu.exe"

[Setup]
AppId={{7C3A9E24-5B61-4D8F-A2C7-1E9F0B4D6A53}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\XiaohanXiufu
DefaultGroupName=小韩电脑修复工具
DisableProgramGroupPage=yes
OutputDir=..\dist
OutputBaseFilename=XiaohanXiufu-Setup-v{#MyAppVersion}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
MinVersion=10.0
UninstallDisplayName=小韩电脑修复工具 v{#MyAppVersion}
UninstallDisplayIcon={app}\app.ico
SetupIconFile=app.ico
InfoAfterFile=安装完成说明.txt
CloseApplications=yes
UsePreviousAppDir=yes
UsePreviousTasks=yes

[Languages]
Name: "chinesesimp"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加任务："; Flags: checkedonce
Name: "autostart"; Description: "开机自启（登录 Windows 后自动打开本工具）"; GroupDescription: "附加任务："; Flags: unchecked

[Files]
Source: "payload\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion
Source: "app.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "使用说明.txt"; DestDir: "{app}"; Flags: ignoreversion isreadme
Source: "安装完成说明.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\小韩电脑修复工具"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; IconFilename: "{app}\app.ico"
Name: "{group}\使用说明"; Filename: "{app}\使用说明.txt"
Name: "{group}\卸载小韩电脑修复工具"; Filename: "{uninstallexe}"
Name: "{autodesktop}\小韩电脑修复工具"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Tasks: desktopicon; IconFilename: "{app}\app.ico"
; 开机自启：当前用户启动文件夹快捷方式（勾选才创建，卸载时随之删除）
Name: "{userstartup}\小韩电脑修复工具"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Tasks: autostart; IconFilename: "{app}\app.ico"

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "立即打开小韩电脑修复工具（首次打开会引导先建快照）"; Flags: postinstall nowait skipifsilent

[Code]
procedure CurStepChanged(CurStep: TSetupStep);
var
  Info: String;
begin
  if CurStep = ssPostInstall then
  begin
    Info := '小韩电脑修复工具 v{#MyAppVersion}（安装向导版）' + #13#10 +
            '更新内容说明：v1.0.0 首个正式版 — 一键快照（系统还原点+注册表/配置备份）、电脑检测、一键修复、C盘一键瘦身、系统下载（官方页+SHA256 校验）。' + #13#10 +
            '数据保留：设置在 %LocalAppData%\XiaohanXiufu，快照在工具内所选位置（默认 D 盘/文档），覆盖安装与卸载均不删除。' + #13#10 +
            '作者: 韩晓寒 QQ:710013903' + #13#10;
    SaveStringToFile(ExpandConstant('{app}\版本信息.txt'), Info, False);
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
  begin
    if not UninstallSilent then
      MsgBox('卸载将删除程序文件与快捷方式（含开机自启项），但保留数据：' + #13#10 +
             '· 设置：%LocalAppData%\XiaohanXiufu' + #13#10 +
             '· 快照：工具内所选快照位置（默认 D 盘/文档）' + #13#10 +
             '· 系统还原点：由 Windows 管理，不受卸载影响' + #13#10 +
             '如需彻底清理，卸载后手动删除上述文件夹即可。', mbInformation, MB_OK);
  end;
end;
