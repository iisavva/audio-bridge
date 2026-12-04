using System;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using Windows.Devices.Enumeration;
using Windows.Foundation;
using Windows.Media.Audio;
using Windows.Media.Devices;

[assembly: AssemblyTitle("Audio Bridge")]
[assembly: AssemblyProduct("Audio Bridge")]
[assembly: AssemblyDescription("Звук Android и ПК через выбранный аудиовыход Windows")]

namespace AudioBridge
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            using (var singleInstance = new Mutex(false, "Local\\AudioBridge"))
            {
                if (!singleInstance.WaitOne(0))
                {
                    MessageBox.Show("Приёмник уже запущен. Найди его окно или значок в области уведомлений.", "Audio Bridge");
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                try { Application.Run(new BridgeForm()); }
                finally { singleInstance.ReleaseMutex(); }
            }
        }
    }

    // Polling keeps this portable build independent of the Windows SDK and
    // preserves cancellation/timeout handling for native WinRT operations.
    static class NativeAsync
    {
        public static async Task<T> Result<T>(IAsyncOperation<T> operation, CancellationToken token)
        {
            var watch = Stopwatch.StartNew();
            try
            {
                while (operation.Status == AsyncStatus.Started)
                {
                    token.ThrowIfCancellationRequested();
                    if (watch.Elapsed.TotalSeconds > 25) throw new TimeoutException("Телефон не ответил за 25 секунд.");
                    await Task.Delay(100, token);
                }
                token.ThrowIfCancellationRequested();
                return operation.GetResults();
            }
            finally
            {
                Cleanup(operation);
            }
        }

        public static async Task Done(IAsyncAction operation, CancellationToken token)
        {
            var watch = Stopwatch.StartNew();
            try
            {
                while (operation.Status == AsyncStatus.Started)
                {
                    token.ThrowIfCancellationRequested();
                    if (watch.Elapsed.TotalSeconds > 25) throw new TimeoutException("Windows не ответила за 25 секунд.");
                    await Task.Delay(100, token);
                }
                token.ThrowIfCancellationRequested();
                operation.GetResults();
            }
            finally
            {
                Cleanup(operation);
            }
        }

        static void Cleanup(IAsyncInfo operation)
        {
            // Cancellation can complete asynchronously. Never close an operation
            // that is still Started, or mask its original exception in cleanup.
            try
            {
                if (operation.Status == AsyncStatus.Started) operation.Cancel();
                if (operation.Status != AsyncStatus.Started) operation.Close();
            }
            catch { }
        }
    }

    class PhoneItem
    {
        public DeviceInformation Device;
        public override string ToString() { return Device.Name; }
    }

    sealed class BridgeForm : Form
    {
        readonly ThemedCombo phones = new ThemedCombo();
        readonly FlatButton connect = new FlatButton();
        readonly FlatButton stop = new FlatButton();
        readonly FlatButton refresh = new FlatButton();
        readonly FlatButton themeButton = new FlatButton();
        readonly Label output = new Label();
        readonly StatusPill status = new StatusPill();
        readonly ToggleSwitch reconnect = new ToggleSwitch();
        readonly TextBox log = new TextBox();
        readonly VolumeSlider phoneVolume = new VolumeSlider();
        readonly Label phonePercent = new Label();
        readonly Label volumeHint = new Label();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer volumeTimer = new System.Windows.Forms.Timer();
        CancellationTokenSource cancellation = new CancellationTokenSource();
        readonly PhoneReceiver receiver;
        IPlaybackLink connection { get { return receiver.Current; } }
        string wantedId;
        bool busy;
        bool closing;
        bool exitRequested;
        bool wantConnection;
        int audioGeneration;
        bool checkingTick;
        bool suspended;
        DateTime nextVolumeCheck;
        string connectedOutputId;
        string lastAudioSummary;
        int? restorePhonePercent;
        string phoneSessionId;
        bool updatingVolumes;
        bool adjustingVolume;
        PhoneAmplifier amplifier;
        MixerSession volumeControl;
        bool volumePending;
        int requestedPhonePercent;
        DateTime lastVolumeEdit;

        public BridgeForm()
        {
            receiver = new PhoneReceiver(id => new WindowsPlaybackLink(id), Post, AddLog, () => DateTime.UtcNow);
            receiver.StateChanged += ReceiverStateChanged;
            DiagnosticLog.Write("Audio Bridge: запуск приёмника.");
            Theme.Load();
            Text = "Audio Bridge";
            Font = new Font(Theme.UiFont, 10F);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(720, 740);
            MinimumSize = new Size(660, 680);
            StartPosition = FormStartPosition.CenterScreen;
            Icon = AppIcon.Create(32);

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(20, 14, 20, 8), ColumnCount = 1, RowCount = 5 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 0; i < 4; i++) layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(layout);

            // Header: logo, name, route and the two window-level actions.
            var header = new TableLayoutPanel { Dock = DockStyle.Top, Height = 56, ColumnCount = 3, RowCount = 1, Margin = new Padding(0, 0, 0, 14) };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 60));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            header.Controls.Add(new LogoBox { Size = new Size(46, 46), Margin = new Padding(0, 5, 14, 5) }, 0, 0);
            var titles = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0) };
            titles.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            titles.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            titles.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var title = MakeLabel("Audio Bridge", 15, true, 32, null);
            title.Dock = DockStyle.Fill;
            title.TextAlign = ContentAlignment.BottomLeft;
            titles.Controls.Add(title, 0, 0);
            var route = MakeLabel("Android → Bluetooth → ПК → наушники или колонки", 9.5F, false, 22, "muted");
            route.Dock = DockStyle.Fill;
            titles.Controls.Add(route, 0, 1);
            header.Controls.Add(titles, 1, 0);
            var corner = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right, Margin = new Padding(0) };
            var help = new FlatButton { Kind = ButtonKind.Icon, Text = "", Font = new Font(Theme.IconFont, 12F), Size = new Size(36, 36), Margin = new Padding(0, 0, 4, 0), AccessibleName = "Как подключить телефон" };
            help.Click += delegate { using (var dialog = new HelpForm()) dialog.ShowDialog(this); };
            themeButton.Kind = ButtonKind.Icon;
            themeButton.Font = new Font(Theme.IconFont, 12F);
            themeButton.Size = new Size(36, 36);
            themeButton.Margin = new Padding(0);
            themeButton.Click += delegate { Theme.Toggle(); };
            var tips = new ToolTip();
            tips.SetToolTip(help, "Как подключить телефон");
            tips.SetToolTip(themeButton, "Светлая или тёмная тема");
            corner.Controls.Add(help);
            corner.Controls.Add(themeButton);
            header.Controls.Add(corner, 2, 0);
            layout.Controls.Add(header);

            // Output card.
            var outputCard = new Card { Dock = DockStyle.Top, AutoSize = true };
            outputCard.Controls.Add(Caption("ВЫХОД ЗВУКА"));
            output.AutoSize = false;
            output.Dock = DockStyle.Top;
            output.Height = 44;
            output.Margin = new Padding(0, 2, 0, 8);
            output.Text = "Выход Windows: проверяю…";
            outputCard.Controls.Add(output);
            var settings = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Dock = DockStyle.Top, Margin = new Padding(0) };
            settings.Controls.Add(LinkButton("Bluetooth Windows", delegate { Open("ms-settings:bluetooth"); }));
            settings.Controls.Add(LinkButton("Выход звука", delegate { Open("ms-settings:sound"); }));
            settings.Controls.Add(LinkButton("Звонки: Связь с телефоном", delegate { Open("ms-phone:"); }));
            outputCard.Controls.Add(settings);
            layout.Controls.Add(outputCard);

            // Phone card: source, actions and volume.
            var phoneCard = new Card { Dock = DockStyle.Top, AutoSize = true };
            phoneCard.Controls.Add(Caption("ТЕЛЕФОН"));
            var source = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 2, Margin = new Padding(0, 2, 0, 12) };
            source.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            source.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            phones.Dock = DockStyle.Fill;
            phones.Margin = new Padding(0, 0, 10, 0);
            phones.Placeholder = "Сопряжённых телефонов нет";
            phones.AccessibleName = "Телефон — источник звука";
            phones.SelectedIndexChanged += delegate { UpdateButtons(); };
            source.Controls.Add(phones, 0, 0);
            refresh.Text = "Обновить";
            refresh.Dock = DockStyle.Fill;
            refresh.Margin = new Padding(0);
            refresh.Click += async delegate { await Scan(); };
            source.Controls.Add(refresh, 1, 0);
            phoneCard.Controls.Add(source);

            var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Dock = DockStyle.Top, Margin = new Padding(0, 0, 0, 14) };
            connect.Kind = ButtonKind.Primary;
            connect.Font = new Font(Theme.BoldFont, 10F);
            connect.Text = "Принимать звук телефона";
            connect.AutoSize = true;
            connect.Click += async delegate
            {
                var item = phones.SelectedItem as PhoneItem;
                if (item == null) return;
                wantedId = item.Device.Id;
                wantConnection = true;
                await Connect(receiver.IsOpen);
            };
            stop.Text = "Остановить";
            stop.AutoSize = true;
            stop.Click += delegate { Disconnect(); };
            reconnect.Text = "Восстанавливать связь";
            reconnect.Checked = true;
            reconnect.AutoSize = true;
            reconnect.Margin = new Padding(8, 4, 0, 0);
            actions.Controls.Add(connect);
            actions.Controls.Add(stop);
            actions.Controls.Add(reconnect);
            phoneCard.Controls.Add(actions);

            var volumes = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, RowCount = 2, Margin = new Padding(0) };
            volumes.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));
            volumes.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            volumes.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 60));
            volumes.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            volumes.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            var volumeTitle = MakeLabel("Громкость", 10, true, 38, null);
            volumeTitle.Dock = DockStyle.Fill;
            volumeTitle.TextAlign = ContentAlignment.MiddleLeft;
            volumes.Controls.Add(volumeTitle, 0, 0);
            phoneVolume.Minimum = 0;
            phoneVolume.Maximum = 200;
            phoneVolume.LargeChange = 5;
            phoneVolume.SmallChange = 1;
            phoneVolume.Dock = DockStyle.Fill;
            phoneVolume.Enabled = false;
            phoneVolume.Margin = new Padding(0);
            phoneVolume.AccessibleName = "Громкость телефона";
            phoneVolume.ValueChanged += delegate
            {
                if (updatingVolumes) return;
                requestedPhonePercent = phoneVolume.Value;
                phonePercent.Text = requestedPhonePercent + "%";
                lastVolumeEdit = DateTime.UtcNow;
                volumePending = true;
                volumeTimer.Start();
            };
            // Keep thumb movement independent of COM enumeration/graph setup.
            // Coalesce changes and apply the latest value at most 25 times/sec.
            volumeTimer.Interval = 40;
            volumeTimer.Tick += async delegate
            {
                if (adjustingVolume) return;
                if (!volumePending || closing) { volumeTimer.Stop(); return; }
                volumePending = false;
                await ChangePhoneVolume();
                if (!volumePending) volumeTimer.Stop();
            };
            phonePercent.Dock = DockStyle.Fill;
            phonePercent.Margin = new Padding(0);
            phonePercent.TextAlign = ContentAlignment.MiddleRight;
            phonePercent.Font = new Font(Theme.BoldFont, 10F);
            phonePercent.Tag = "accent";
            phonePercent.Text = "—";
            volumes.Controls.Add(phoneVolume, 1, 0);
            volumes.Controls.Add(phonePercent, 2, 0);
            volumeHint.Text = "Включи воспроизведение на телефоне, чтобы появился его регулятор.";
            volumeHint.Dock = DockStyle.Fill;
            volumeHint.Margin = new Padding(0);
            volumeHint.Tag = "muted";
            volumeHint.Font = new Font(Theme.UiFont, 9F);
            volumes.Controls.Add(volumeHint, 0, 1);
            volumes.SetColumnSpan(volumeHint, 3);
            phoneCard.Controls.Add(volumes);
            layout.Controls.Add(phoneCard);

            status.Dock = DockStyle.Top;
            status.Margin = new Padding(0, 0, 0, 12);
            status.Font = new Font(Theme.BoldFont, 10F);
            status.Text = "Ищу сопряжённые телефоны…";
            layout.Controls.Add(status);

            var logCard = new Card { Dock = DockStyle.Fill, RowCount = 2 };
            logCard.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            logCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            logCard.Controls.Add(Caption("ЖУРНАЛ"));
            log.Multiline = true;
            log.ReadOnly = true;
            log.BorderStyle = BorderStyle.None;
            log.ScrollBars = ScrollBars.Vertical;
            log.Dock = DockStyle.Fill;
            log.Margin = new Padding(0, 2, 0, 0);
            log.Font = new Font("Consolas", 9.5F);
            log.AccessibleName = "Журнал подключения";
            log.HandleCreated += delegate { Theme.ApplyScrollbars(log); };
            var logMenu = MenuRenderer.Menu();
            logMenu.Items.Add("Открыть файл журнала", null, delegate { Open(DiagnosticLog.Path); });
            log.ContextMenuStrip = logMenu;
            logCard.Controls.Add(log);
            layout.Controls.Add(logCard);

            var menu = MenuRenderer.Menu();
            menu.Items.Add("Открыть", null, delegate { ShowWindow(); });
            menu.Items.Add("Остановить приём", null, delegate { Disconnect(); });
            menu.Items.Add("Журнал подключения", null, delegate { Open(DiagnosticLog.Path); });
            menu.Items.Add("Выйти", null, delegate { exitRequested = true; Close(); });
            tray.Icon = AppIcon.Create(SystemInformation.SmallIconSize.Width);
            tray.Text = "Audio Bridge";
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += delegate { ShowWindow(); };
            tray.Visible = true;
            Theme.Changed += ApplyTheme;
            ApplyTheme();
            Resize += delegate { if (WindowState == FormWindowState.Minimized) Hide(); };
            Shown += async delegate { await Scan(); };
            FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                if (!exitRequested && e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    Hide();
                    return;
                }
                closing = true;
                Theme.Changed -= ApplyTheme;
                SystemEvents.PowerModeChanged -= PowerChanged;
                timer.Stop();
                volumeTimer.Stop();
                cancellation.Cancel();
                ReleaseConnection();
                tray.Visible = false;
                tray.Dispose();
            };
            SystemEvents.PowerModeChanged += PowerChanged;
            timer.Interval = 1000;
            timer.Tick += async delegate { await Tick(); };
            timer.Start();
            UpdateButtons();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.ApplyWindow(this);
        }

        // Tag picks the text role: "muted", "accent" or default body text.
        static Label MakeLabel(string text, float size, bool bold, int height, string role)
        {
            return new Label { Text = text, Height = height, Dock = DockStyle.Top, Font = new Font(bold ? Theme.BoldFont : Theme.UiFont, size), Margin = new Padding(0), Tag = role };
        }

        static Label Caption(string text)
        {
            return MakeLabel(text, 8.25F, true, 22, "muted");
        }

        static FlatButton LinkButton(string text, EventHandler action)
        {
            var button = new FlatButton { Text = text, AutoSize = true, Font = new Font(Theme.UiFont, 9.5F) };
            button.Click += action;
            return button;
        }

        void ApplyTheme()
        {
            if (closing || IsDisposed) return;
            var p = Theme.Current;
            BackColor = p.Window;
            ForeColor = p.Text;
            Recolor(this, p);
            log.BackColor = p.Card;
            log.ForeColor = Theme.Blend(p.Text, p.Muted, 0.45F);
            phones.BackColor = p.Input;
            phones.ForeColor = p.Text;
            themeButton.Text = p.Dark ? "" : "";
            themeButton.AccessibleName = p.Dark ? "Включить светлую тему" : "Включить тёмную тему";
            Theme.ApplyWindow(this);
            Theme.ApplyScrollbars(log);
            Invalidate(true);
        }

        static void Recolor(Control parent, Palette p)
        {
            foreach (Control child in parent.Controls)
            {
                if (child is Card) child.BackColor = p.Card;
                var label = child as Label;
                if (label != null)
                {
                    string role = label.Tag as string;
                    label.ForeColor = role == "muted" ? p.Muted : role == "accent" ? p.AccentText : p.Text;
                }
                Recolor(child, p);
            }
        }

        void Open(string uri)
        {
            try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); }
            catch (Exception ex) { SetStatus("Не удалось открыть настройки: " + ex.Message, true); }
        }

        void ShowWindow() { Show(); WindowState = FormWindowState.Normal; Activate(); }

        void Post(Action action)
        {
            if (closing || IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(action); }
            catch (InvalidOperationException) { }
        }

        void PowerChanged(object sender, PowerModeChangedEventArgs args)
        {
            Post(delegate
            {
                if (closing || !wantConnection) return;
                AddLog("Питание Windows: " + args.Mode + ".");
                if (args.Mode == PowerModes.Suspend || args.Mode == PowerModes.Resume)
                {
                    suspended = args.Mode == PowerModes.Suspend;
                    cancellation.Cancel();
                    ReleaseConnection();
                    SetStatus(suspended ? "Windows переходит в спящий режим." : "Windows вышла из сна. "
                        + (reconnect.Checked ? "Восстанавливаю связь с телефоном…" : "Нажми «Повторить подключение»."), false);
                }
            });
        }

        void ReceiverStateChanged(bool opened)
        {
            if (closing) return;
            if (!opened) ReleaseAudio();
            else
            {
                connectedOutputId = MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Default);
                AddLog("Аудиовыход при открытии: " + connectedOutputId);
            }
            SetStatus(opened ? "Bluetooth подключён. Запусти звук на Android.\r\nЕсли звука нет, нажми «Восстановить звук»."
                : "Связь с телефоном прервалась. " + (reconnect.Checked ? "Восстанавливаю автоматически…" : "Нажми «Повторить подключение»."), !opened);
            UpdateVolumes();
            UpdateButtons();
        }

        void UpdateButtons()
        {
            connect.Enabled = !busy && !suspended && phones.SelectedItem != null;
            connect.Text = receiver.IsOpen ? "Восстановить звук" : wantConnection ? "Повторить подключение" : "Принимать звук телефона";
            refresh.Enabled = !busy && !wantConnection;
            phones.Enabled = !busy && !wantConnection;
            stop.Enabled = wantConnection || connection != null;
        }

        void SetStatus(string message, bool error)
        {
            if (closing) return;
            status.Text = message;
            status.Error = error;
            AddLog(message);
        }

        void AddLog(string message)
        {
            DiagnosticLog.Write(message);
            if (closing) return;
            if (log.TextLength > 15000) log.Clear();
            log.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + message.Replace("\r\n", " ") + Environment.NewLine);
        }

        async Task Scan()
        {
            if (busy || closing) return;
            busy = true;
            UpdateButtons();
            try
            {
                await CheckOutput();
                var items = await NativeAsync.Result(DeviceInformation.FindAllAsync(AudioPlaybackConnection.GetDeviceSelector()), cancellation.Token);
                if (closing) return;
                var previous = phones.SelectedItem as PhoneItem;
                string selectedId = previous == null ? wantedId : previous.Device.Id;
                phones.Items.Clear();
                foreach (var device in items)
                {
                    var item = new PhoneItem { Device = device };
                    phones.Items.Add(item);
                    if (device.Id == selectedId) phones.SelectedItem = item;
                }
                if (phones.SelectedIndex < 0 && phones.Items.Count > 0) phones.SelectedIndex = 0;
                UpdateVolumes();
                if (connection == null && !wantConnection)
                    SetStatus(items.Count > 0 ? "Телефон найден. Нажми «Принимать звук телефона»." : "Телефоны не найдены. Выполни сопряжение и нажми «Обновить».", items.Count == 0);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { SetStatus("Не удалось проверить устройства: " + ex.Message, true); }
            finally { FinishOperation(); }
        }

        async Task CheckOutput()
        {
            try
            {
                string id = MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Default);
                if (String.IsNullOrEmpty(id)) { output.Text = "В Windows не выбран выход звука."; return; }
                var device = await NativeAsync.Result(DeviceInformation.CreateFromIdAsync(id), cancellation.Token);
                if (closing) return;
                output.Text = device != null
                    ? "Выход Windows: устройство по умолчанию.\r\nЗвук ПК и входящий звук телефона направляются в этот выход."
                    : "Выход звука недоступен. Выбери устройство в настройках Windows.";
            }
            catch (OperationCanceledException) { throw; }
            catch { output.Text = "Выход Windows: проверь выбранное устройство в настройках звука."; }
        }

        async Task Connect(bool restart = false)
        {
            if (busy || closing || suspended || !wantConnection) return;
            busy = true;
            cancellation.Cancel();
            cancellation.Dispose();
            cancellation = new CancellationTokenSource();
            var token = cancellation.Token;
            UpdateButtons();
            try
            {
                if (restart)
                {
                    restorePhonePercent = phoneVolume.Enabled ? phoneVolume.Value : (restorePhonePercent ?? 100);
                    LogAudioRoute("Перед восстановлением звука");
                    ReleaseAudio();
                    connectedOutputId = null;
                }
                SetStatus(restart ? "Восстанавливаю звуковой поток телефона…" : "Открываю аудиосоединение с телефоном…", false);
                bool opened = await receiver.Open(wantedId, token, restart);
                token.ThrowIfCancellationRequested();
                if (!opened)
                {
                    int seconds = Math.Max(0, (int)Math.Ceiling((receiver.NextAttempt - DateTime.UtcNow).TotalSeconds));
                    SetStatus("Телефон пока не подключился. " + (reconnect.Checked ? "Повтор через " + seconds + " с." : "Нажми «Повторить подключение».")
                        + "\r\nПроверь «Мультимедиа» для этого ПК на Android.", true);
                    return;
                }
                await CheckOutput();
                UpdateVolumes();
            }
            catch (OperationCanceledException) { if (!closing && !wantConnection) SetStatus("Приём остановлен.", false); }
            catch (Exception ex)
            {
                ReleaseConnection();
                SetStatus(ex.Message, true);
            }
            finally
            {
                FinishOperation();
            }
        }

        void FinishOperation()
        {
            busy = false;
            if (closing) return;
            if (cancellation.IsCancellationRequested)
            {
                cancellation.Dispose();
                cancellation = new CancellationTokenSource();
            }
            UpdateButtons();
        }

        void ReleaseConnection()
        {
            ReleaseAudio();
            receiver.Dispose();
            connectedOutputId = null;
        }

        void ReleaseAudio()
        {
            audioGeneration++;
            lastAudioSummary = null;
            volumePending = false;
            volumeTimer.Stop();
            StopAmplifier();
            if (volumeControl != null) { volumeControl.Dispose(); volumeControl = null; }
            phoneSessionId = null;
            phoneVolume.Enabled = false;
        }

        void Disconnect()
        {
            wantConnection = false;
            restorePhonePercent = null;
            cancellation.Cancel();
            // Also release during a device refresh; stopping must never leave
            // the receiver open merely because another operation was in flight.
            ReleaseConnection();
            phoneSessionId = null;
            phoneVolume.Enabled = false;
            SetStatus("Приём остановлен. Сопряжение телефона сохранено.", false);
            UpdateButtons();
            if (!busy) { cancellation.Dispose(); cancellation = new CancellationTokenSource(); }
        }

        async Task Tick()
        {
            if (busy || closing || suspended || checkingTick) return;
            checkingTick = true;
            try
            {
                receiver.Poll();
                string currentOutputId = MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Default);
                if (receiver.IsOpen && !String.IsNullOrEmpty(currentOutputId)
                    && !String.IsNullOrEmpty(connectedOutputId) && currentOutputId != connectedOutputId)
                {
                    AddLog("Выход звука Windows изменился; обновляю маршрут телефона.");
                    if (wantConnection && reconnect.Checked) await Connect(true);
                    else
                    {
                        connectedOutputId = currentOutputId;
                        SetStatus("Выход звука Windows изменился. Нажми «Восстановить звук».", true);
                    }
                }
                else if (wantConnection && reconnect.Checked && receiver.RetryDue)
                    await Connect();
                if (DateTime.UtcNow >= nextVolumeCheck)
                {
                    nextVolumeCheck = DateTime.UtcNow.AddSeconds(4);
                    UpdateVolumes();
                }
                UpdateButtons();
            }
            catch (Exception ex) { ReleaseConnection(); SetStatus("Связь прервалась: " + ex.Message, true); }
            finally { checkingTick = false; }
        }

        void UpdateVolumes()
        {
            if (closing || adjustingVolume || volumePending || phoneVolume.Capture
                || (DateTime.UtcNow - lastVolumeEdit).TotalMilliseconds < 300) return;
            updatingVolumes = true;
            try
            {
                phoneSessionId = null;
                phoneVolume.Enabled = false;
                phonePercent.Text = "—";
                var phone = phones.SelectedItem as PhoneItem;
                if (!receiver.IsOpen || phone == null)
                {
                    volumeHint.Text = "Приём должен быть включён; затем запусти звук на телефоне.";
                    return;
                }
                if (amplifier != null)
                {
                    if (amplifier.Error != null || amplifier.OutputDeviceId != MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Default))
                    {
                        string reason = amplifier.Error ?? "Аудиовыход изменился. Усиление отключено.";
                        StopAmplifier();
                        SetStatus(reason, true);
                    }
                    else
                    {
                        phoneSessionId = amplifier.SourceSessionId;
                        phoneVolume.Value = amplifier.Percent;
                        phonePercent.Text = amplifier.Percent + "%";
                        phoneVolume.Enabled = true;
                        volumeHint.Text = phoneVolume.Value > 100
                            ? "101–200%: усиление телефона; возможны искажения громких записей."
                            : "Громкость телефона: 0–200%. Уровни Windows и приложений ПК не меняются.";
                        return;
                    }
                }
                var sessions = AudioMixer.Sessions();
                try
                {
                    MixerSession found = null;
                    int matches = 0;
                    foreach (var session in sessions)
                    {
                        // Match the phone's own A2DP sink, never a shared service
                        // process ID or an unrelated desktop application's audio.
                        if (session.State != 2 && AudioMixer.IsPhoneSource(session.Name, phone.Device.Name))
                        { found = session; matches++; }
                    }
                    if (matches == 1)
                    {
                        string summary = "Аудиопоток телефона: state=" + found.State + "; volume=" + Percent(found.Volume)
                            + "%; muted=" + found.Muted + "; session=" + found.Id;
                        if (summary != lastAudioSummary) { AddLog(summary); lastAudioSummary = summary; }
                        phoneSessionId = found.Id;
                        phoneVolume.Value = Percent(found.Volume);
                        phonePercent.Text = phoneVolume.Value + "%";
                        phoneVolume.Enabled = true;
                        volumeHint.Text = found.Muted ? "Звук телефона выключен. Нажми «Восстановить звук»."
                            : "Громкость телефона: 0–200%. Уровни Windows и приложений ПК не меняются.";
                        if (restorePhonePercent.HasValue)
                        {
                            int restored = restorePhonePercent.Value;
                            restorePhonePercent = null;
                            if (restored > 0 && found.Muted) found.Muted = false;
                            phoneVolume.Value = restored;
                            phonePercent.Text = restored + "%";
                            requestedPhonePercent = restored;
                            lastVolumeEdit = DateTime.UtcNow;
                            volumePending = true;
                            volumeTimer.Start();
                        }
                    }
                    else
                    {
                        string summary = "Аудиопоток телефона: найдено сессий=" + matches + ".";
                        if (summary != lastAudioSummary) { AddLog(summary); lastAudioSummary = summary; }
                        volumeHint.Text = matches > 1 ? "Несколько потоков телефона. Нажми «Восстановить звук»." : "Запусти звук на телефоне. При тишине нажми «Восстановить звук».";
                    }
                }
                finally { foreach (var session in sessions) session.Dispose(); }
            }
            catch { volumeHint.Text = "Поток телефона пока недоступен. Проверь воспроизведение и подключение."; }
            finally { updatingVolumes = false; }
        }

        static int Percent(float value) { return Math.Max(0, Math.Min(100, (int)Math.Round(value * 100))); }

        void LogAudioRoute(string reason)
        {
            AddLog(reason + ": Bluetooth=" + (receiver.IsOpen ? "Opened" : "Closed")
                + "; output=" + MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Default)
                + "; amplifier=" + (amplifier == null ? "off" : amplifier.Percent + "%") + ".");
            try
            {
                var phone = phones.SelectedItem as PhoneItem;
                var sessions = AudioMixer.Sessions();
                try
                {
                    int count = 0;
                    foreach (var session in sessions)
                    {
                        if (phone == null || !AudioMixer.IsPhoneSource(session.Name, phone.Device.Name)) continue;
                        count++;
                        float? peak = session.Peak;
                        AddLog("Диагностика потока: state=" + session.State + "; volume=" + Percent(session.Volume)
                            + "%; muted=" + session.Muted + "; peak=" + (peak.HasValue ? peak.Value.ToString("F4") : "unavailable")
                            + "; session=" + session.Id);
                    }
                    if (count == 0) AddLog("Диагностика потока: аудиосессия телефона на текущем выходе отсутствует.");
                }
                finally { foreach (var session in sessions) session.Dispose(); }
            }
            catch (Exception ex) { AddLog("Диагностика потока недоступна: " + ex.Message); }
        }

        void StopAmplifier()
        {
            var old = amplifier;
            amplifier = null;
            if (old != null) old.Dispose();
        }

        async Task ChangePhoneVolume()
        {
            if (phoneSessionId == null || closing || adjustingVolume) return;
            int requested = requestedPhonePercent;
            var phone = phones.SelectedItem as PhoneItem;
            var currentConnection = connection;
            int generation = audioGeneration;
            var token = cancellation.Token;
            adjustingVolume = true;
            try
            {
                if (amplifier != null)
                {
                    amplifier.Percent = requested;
                    volumeHint.Text = requested > 100
                        ? "101–200%: усиление телефона; возможны искажения громких записей."
                        : "Громкость телефона: 0–200%. Уровни Windows и приложений ПК не меняются.";
                    return;
                }
                if (requested > 100)
                {
                    volumeHint.Text = "Подключаю усиление звука телефона…";
                    var created = await PhoneAmplifier.Create(phone.Device.Name, phoneSessionId, requested, token);
                    if (closing || token.IsCancellationRequested || generation != audioGeneration || !receiver.IsOpen || !Object.ReferenceEquals(connection, currentConnection))
                    { created.Dispose(); return; }
                    amplifier = created;
                    // The user may have dragged again while the graph opened.
                    amplifier.Percent = requestedPhonePercent;
                    volumeHint.Text = "Громкость телефона: 0–200%. Уровни Windows и приложений ПК не меняются.";
                    return;
                }
                if (volumeControl == null || volumeControl.Id != phoneSessionId)
                {
                    if (volumeControl != null) volumeControl.Dispose();
                    volumeControl = AudioMixer.OpenSession(phoneSessionId);
                }
                volumeControl.Volume = requested / 100F;
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                StopAmplifier();
                if (volumeControl != null) { volumeControl.Dispose(); volumeControl = null; }
                SetStatus("Не удалось изменить громкость телефона: " + ex.Message, true);
            }
            finally { adjustingVolume = false; }
        }
    }
}
