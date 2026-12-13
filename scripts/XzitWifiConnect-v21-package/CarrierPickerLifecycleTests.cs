using System;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using XzitWifiConnect;

internal static class CarrierPickerLifecycleTests
{
    private static Exception _threadException;
    private static Exception _failure;
    private static int _stage;
    private static int _completed;

    [STAThread]
    private static int Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
        {
            _threadException = e.Exception;
            Application.ExitThread();
        };

        using (Form form = new Form())
        using (CarrierPicker picker = new CarrierPicker())
        using (System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer())
        {
            form.Text = "CarrierPicker lifecycle regression";
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new System.Drawing.Point(120, 120);
            form.Size = new System.Drawing.Size(360, 150);
            form.TopMost = true;
            picker.SetBounds(24, 24, 280, 40);
            picker.Items.AddRange(new object[] { "请选择运营商", "中国移动", "中国联通", "中国电信" });
            picker.SelectedIndex = 0;
            form.Controls.Add(picker);

            timer.Interval = 350;
            timer.Tick += delegate
            {
                timer.Stop();
                if (_stage == 0)
                {
                    _stage = 1;
                    picker.SelectedIndex = 0;
                    typeof(CarrierPicker).GetMethod("ShowChoices", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(picker, null);
                    timer.Interval = 250;
                    timer.Start();
                }
                else if (_stage == 1)
                {
                    _stage = 2;
                    string keys = "{HOME}";
                    for (int i = 0; i < _completed; i++) keys += "{DOWN}";
                    keys += "{ENTER}";
                    SendKeys.SendWait(keys);
                    timer.Interval = 350;
                    timer.Start();
                }
                else
                {
                    if (picker.SelectedIndex != _completed + 1)
                    {
                        _failure = new Exception("Expected operator index " + (_completed + 1) + ", got " + picker.SelectedIndex + ".");
                        Application.ExitThread();
                        return;
                    }
                    _completed++;
                    if (_completed == 3) Application.ExitThread();
                    else { _stage = 0; timer.Start(); }
                }
            };

            form.Shown += delegate { timer.Start(); };
            Application.Run(form);

            if (_threadException != null)
            {
                Console.Error.WriteLine(_threadException.GetType().FullName + ": " + _threadException.Message);
                return 1;
            }
            if (_failure != null)
            {
                Console.Error.WriteLine(_failure.Message);
                return 1;
            }
        }

        Console.WriteLine("All three carrier choices survived repeated menu selection without an unhandled exception.");
        return 0;
    }
}
