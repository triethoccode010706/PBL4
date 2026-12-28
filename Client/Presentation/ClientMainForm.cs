using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using System.Drawing;
using System.Windows.Forms;
using Client.Application;

namespace Client.Presentation
{
    public sealed class ClientMainForm : Form
    {
        private readonly IClientAgent _agent;
        private readonly Label _lblStatus;
        private readonly Label _lblCode;
        private readonly Button _btnCopy;
        private readonly Button _btnNewCode;
        private readonly TextBox _txtServerIp;
        private readonly Button _btnReconnect;

        private CancellationTokenSource? _runCts;

        public ClientMainForm(IClientAgent agent)
        {
            _agent = agent;

            Text = "Hỗ Trợ Từ Xa";
            Size = new Size(420, 340);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.White;

            var lblTitle = new Label
            {
                Text = "MÃ GHÉP NỐI CỦA BẠN",
                Font = new Font("Segoe UI", 11, FontStyle.Bold),
                ForeColor = Color.FromArgb(80, 90, 100),
                TextAlign = ContentAlignment.MiddleCenter,
                Dock = DockStyle.Top,
                Height = 40,
                Padding = new Padding(0, 12, 0, 0)
            };

            _lblCode = new Label
            {
                Text = FormatCode(_agent.CurrentPairingCode),
                Font = new Font("Consolas", 36, FontStyle.Bold),
                ForeColor = Color.FromArgb(0, 102, 204),
                TextAlign = ContentAlignment.MiddleCenter,
                Dock = DockStyle.Top,
                Height = 75
            };

            var buttonPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 45,
                FlowDirection = FlowDirection.LeftToRight,
                Padding = new Padding(85, 4, 0, 0)
            };

            _btnCopy = new Button
            {
                Text = "Sao chép mã",
                Width = 115,
                Height = 32,
                BackColor = Color.FromArgb(0, 102, 204),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
            };
            _btnCopy.Click += (_, _) =>
            {
                Clipboard.SetText(_agent.CurrentPairingCode);
                _btnCopy.Text = "Đã sao chép!";
                Task.Delay(1500).ContinueWith(_ => SafeInvoke(() => _btnCopy.Text = "Sao chép mã"));
            };

            _btnNewCode = new Button
            {
                Text = "Đổi mã mới",
                Width = 105,
                Height = 32,
                Margin = new Padding(10, 0, 0, 0),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9.5f)
            };
            _btnNewCode.Click += (_, _) =>
            {
                _agent.RegeneratePairingCode();
                RestartAgentLoop();
            };

            buttonPanel.Controls.Add(_btnCopy);
            buttonPanel.Controls.Add(_btnNewCode);

            _lblStatus = new Label
            {
                Text = "Đang khởi tạo...",
                Font = new Font("Segoe UI", 10, FontStyle.Regular),
                ForeColor = Color.DarkOrange,
                TextAlign = ContentAlignment.MiddleCenter,
                Dock = DockStyle.Top,
                Height = 45
            };

            var advancedPanel = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 65,
                BackColor = Color.FromArgb(245, 247, 250),
                Padding = new Padding(15, 8, 15, 8)
            };

            var lblIp = new Label
            {
                Text = "IP Máy chủ (để trống nếu cùng Wi-Fi/LAN):",
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = Color.DimGray,
                Location = new Point(15, 6),
                AutoSize = true
            };

            _txtServerIp = new TextBox
            {
                PlaceholderText = "Tự động tìm trong mạng LAN",
                Location = new Point(15, 28),
                Width = 270,
                Font = new Font("Segoe UI", 9.5f)
            };

            _btnReconnect = new Button
            {
                Text = "Kết nối",
                Location = new Point(295, 27),
                Width = 90,
                Height = 26
            };
            _btnReconnect.Click += (_, _) => RestartAgentLoop();

            advancedPanel.Controls.Add(lblIp);
            advancedPanel.Controls.Add(_txtServerIp);
            advancedPanel.Controls.Add(_btnReconnect);

            Controls.Add(advancedPanel);
            Controls.Add(_lblStatus);
            Controls.Add(buttonPanel);
            Controls.Add(_lblCode);
            Controls.Add(lblTitle);

            BindAgentEvents();

            Load += (_, _) => RestartAgentLoop();
            FormClosing += (_, _) => _runCts?.Cancel();
        }

        private void BindAgentEvents()
        {
            _agent.PairingCodeChanged += code =>
                SafeInvoke(() => _lblCode.Text = FormatCode(code));

            _agent.StateChanged += (state, message) =>
                SafeInvoke(() =>
                {
                    _lblStatus.Text = message;
                    _lblStatus.ForeColor = state switch
                    {
                        ClientConnectionState.WaitingForPairing => Color.ForestGreen,
                        ClientConnectionState.Paired => Color.FromArgb(0, 102, 204),
                        ClientConnectionState.Disconnected => Color.Crimson,
                        _ => Color.DarkOrange
                    };
                });
        }

        private void RestartAgentLoop()
        {
            _runCts?.Cancel();
            _runCts?.Dispose();
            _runCts = new CancellationTokenSource();

            string manualIp = _txtServerIp.Text;
            _ = _agent.RunWithAutoDiscoveryAsync(manualIp, 5000, _runCts.Token);
        }

        private void SafeInvoke(Action action)
        {
            if (IsDisposed || !IsHandleCreated) return;
            BeginInvoke(action);
        }

        private static string FormatCode(string code) =>
            code.Length == 6 ? $"{code[..3]} {code[3..]}" : code;
    }
}