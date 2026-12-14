using System;
using System.Drawing;
using System.Windows.Forms;

namespace XzitWifiConnect
{
    internal sealed class SettingsForm : Form
    {
        private readonly TextBox _studentId = new TextBox();
        private readonly TextBox _password = new TextBox();
        private readonly ComboBox _carrier = new ComboBox();
        private readonly Label _message = new Label();

        public SettingsForm()
        {
            Text = "账号设置";
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(440, 420);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = UiColors.Page;
            ForeColor = UiColors.Ink;
            Font = new Font("Microsoft YaHei UI", 9f);

            SurfacePanel formCard = new SurfacePanel { Bounds = new Rectangle(16, 14, 408, 390), FillColor = UiColors.Surface, BorderColor = UiColors.Line, CornerRadius = 20 };
            Label eyebrow = new Label { Text = "ACCOUNT SETTINGS", Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), AutoSize = true, Left = 24, Top = 16, ForeColor = UiColors.Teal };
            Label title = new Label { Text = "账号与运营商", Font = new Font("Microsoft YaHei UI", 15f, FontStyle.Bold), AutoSize = true, Left = 24, Top = 36, ForeColor = UiColors.Ink };
            Label hint = new Label { Text = "信息会加密保存在当前 Windows 账户中。", AutoSize = true, Left = 26, Top = 70, ForeColor = UiColors.Muted };
            Label idLabel = new Label { Text = "学号", AutoSize = true, Left = 28, Top = 124, ForeColor = UiColors.Muted };
            _studentId.SetBounds(126, 116, 254, 32);
            _studentId.BorderStyle = BorderStyle.FixedSingle;
            _studentId.BackColor = UiColors.Field;
            _studentId.ForeColor = UiColors.Ink;
            _studentId.Font = new Font("Microsoft YaHei UI", 9.5f);
            _studentId.MaxLength = 24;
            Label passwordLabel = new Label { Text = "密码", AutoSize = true, Left = 28, Top = 176, ForeColor = UiColors.Muted };
            _password.SetBounds(126, 168, 254, 32);
            _password.BorderStyle = BorderStyle.FixedSingle;
            _password.BackColor = UiColors.Field;
            _password.ForeColor = UiColors.Ink;
            _password.Font = new Font("Microsoft YaHei UI", 9.5f);
            _password.UseSystemPasswordChar = true;
            Label carrierLabel = new Label { Text = "运营商", AutoSize = true, Left = 28, Top = 228, ForeColor = UiColors.Muted };
            _carrier.SetBounds(126, 220, 254, 32);
            _carrier.DropDownStyle = ComboBoxStyle.DropDownList;
            _carrier.FlatStyle = FlatStyle.Flat;
            _carrier.BackColor = UiColors.Field;
            _carrier.ForeColor = UiColors.Ink;
            _carrier.Items.Add("中国移动");
            _carrier.Items.Add("中国联通");
            _carrier.Items.Add("中国电信");
            _carrier.SelectedIndex = -1;

            string id, password;
            Carrier carrier;
            if (CredentialStore.TryLoad(out id, out password, out carrier))
            {
                _studentId.Text = id;
                _password.Text = password;
                _carrier.SelectedIndex = (int)carrier;
            }

            ModernButton save = CreateButton("保存", true);
            save.SetBounds(126, 274, 254, 42);
            save.Click += SaveClicked;
            ModernButton clear = CreateButton("清除本机保存信息", false);
            clear.SetBounds(126, 328, 160, 38);
            clear.Click += ClearClicked;
            ModernButton close = CreateButton("关闭", false);
            close.SetBounds(294, 328, 86, 38);
            close.Click += delegate { Close(); };
            _message.SetBounds(24, 365, 356, 20);
            _message.ForeColor = UiColors.Green;
            _message.AutoSize = false;

            formCard.Controls.AddRange(new Control[] { eyebrow, title, hint, idLabel, _studentId, passwordLabel, _password, carrierLabel, _carrier, save, clear, close, _message });
            Controls.Add(formCard);
        }

        private static ModernButton CreateButton(string text, bool primary)
        {
            ModernButton button = new ModernButton();
            button.Text = text;
            button.Primary = primary;
            button.BackColor = UiColors.Surface;
            button.ForeColor = primary ? Color.White : UiColors.Ink;
            button.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
            return button;
        }

        private void SaveClicked(object sender, EventArgs e)
        {
            if (String.IsNullOrWhiteSpace(_studentId.Text))
            {
                _message.ForeColor = UiColors.Red;
                _message.Text = "请填写学号。";
                return;
            }
            if (String.IsNullOrEmpty(_password.Text))
            {
                _message.ForeColor = UiColors.Red;
                _message.Text = "请填写校园网密码。";
                return;
            }
            if (_carrier.SelectedIndex < 0)
            {
                _message.ForeColor = UiColors.Red;
                _message.Text = "请选择运营商。";
                return;
            }
            if (!CredentialStore.TrySave(_studentId.Text.Trim(), _password.Text, (Carrier)_carrier.SelectedIndex))
            {
                _message.ForeColor = UiColors.Red;
                _message.Text = "保存失败，请检查当前 Windows 账户权限。";
                return;
            }
            _message.ForeColor = UiColors.Green;
            _message.Text = "账号设置已加密保存。";
        }

        private void ClearClicked(object sender, EventArgs e)
        {
            if (!CredentialStore.TryClear())
            {
                _message.ForeColor = UiColors.Red;
                _message.Text = "清除失败，请检查文件权限。";
                return;
            }
            _studentId.Clear();
            _password.Clear();
            _carrier.SelectedIndex = -1;
            _message.ForeColor = UiColors.Green;
            _message.Text = "本机保存的信息已清除。";
        }
    }
}
