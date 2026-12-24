using System.Text;
using System.Windows;

namespace XiaohanXiufu;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // 让 GBK(936) 编码可用：中文 Windows 上 sfc/DISM/netsh 的控制台输出是 GBK。
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        base.OnStartup(e);
    }
}
