namespace Page_switching
{
    internal static class Program
    {
        // 临时屏蔽登录页；需要恢复账号验证时，将此开关改为 true。
        private static readonly bool LoginEnabled = false;

        // 先加载配置并确定用户。主窗体显示后才启动 ADS 通信。
        [STAThread]
        static void Main()
        {
            ApplicationConfiguration.Initialize();

            // 配置缺失或损坏时先提示实际路径，避免按默认参数连接设备。
            try
            {
                AppSettings.Initialize();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"{AppSettings.FilePath}\n\n{ex.Message}", "读取软件配置失败",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            // 页面使用统一浅色调，弹出菜单和日期选择器也采用同一主题。
            AntdUI.Config.Mode = AntdUI.TMode.Light;

            LoginUser? user = GetStartupUser();
            if (user is null)
            {
                // 用户取消登录，不创建主窗体，也不启动设备通信。
                return;
            }

            Application.Run(new Mainpage(user));
        }

        private static LoginUser? GetStartupUser()
        {
            if (!LoginEnabled)
            {
                // 临时身份只开放软件页面，不写入账号库，也不授予 PLC 控制权。
                return new LoginUser("临时免登录", UserRole.Administrator);
            }

            using var login = new LoginForm();
            if (login.ShowDialog() != DialogResult.OK)
            {
                return null;
            }

            return login.User;
        }
    }
}
