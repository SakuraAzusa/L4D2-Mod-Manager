using System.Text;
using System.Windows;

namespace L4D2ModManager
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            // 注册 GBK 等代码页，用于读取非 UTF-8 的 addoninfo / cfg
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            base.OnStartup(e);
        }
    }
}
