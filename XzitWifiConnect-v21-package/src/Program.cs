using System;
using System.Windows.Forms;

namespace XzitWifiConnect
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool preview = args != null && Array.IndexOf(args, "--ui-preview") >= 0;
            Application.Run(new LoginForm(preview));
        }
    }
}
