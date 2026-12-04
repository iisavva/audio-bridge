using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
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
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]

namespace AudioBridge
{
    static class Program
    {
        const string ShowSignal = "Local\\AudioBridge.Show";
        const string ExitSignal = "Local\\AudioBridge.Exit";

        // --tray  start hidden in the notification area (used by autostart)
        // --exit  ask the running instance to quit cleanly, then return
        [STAThread]
        static void Main(string[] args)
        {
            bool startHidden = Array.IndexOf(args, "--tray") >= 0;
            bool exitOnly = Array.IndexOf(args, "--exit") >= 0;
            using (var singleInstance = new Mutex(false, "Local\\AudioBridge"))
            {
                bool owned;
                try { owned = singleInstance.WaitOne(0); }
                catch (AbandonedMutexException) { owned = true; }
                if (!owned)
                {
                    // Already running: bring that window forward (or stop it) instead of a second copy.
                    try
                    {
                        using (var signal = EventWaitHandle.OpenExisting(exitOnly ? ExitSignal : ShowSignal)) signal.Set();
                    }
                    catch { }
                    return;
                }
                try
                {
                    if (exitOnly) return;
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Settings.Load();
                    L.Load();
                    Theme.Load();
                    Theme.InitScale();
                    using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSignal))
                    using (var exit = new EventWaitHandle(false, EventResetMode.AutoReset, ExitSignal))
                    {
                        var form = new BridgeForm(startHidden);
                        var showWait = ThreadPool.RegisterWaitForSingleObject(show, delegate { form.Post(form.ShowWindow); }, null, -1, false);
                        var exitWait = ThreadPool.RegisterWaitForSingleObject(exit, delegate { form.Post(form.Quit); }, null, -1, false);
                        try { Application.Run(form); }
                        finally
                        {
                            showWait.Unregister(null);
                            exitWait.Unregister(null);
                        }
                    }
                }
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
                    if (watch.Elapsed.TotalSeconds > 25) throw new TimeoutException(L.T("Телефон не ответил за 25 секунд."));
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
                    if (watch.Elapsed.TotalSeconds > 25) throw new TimeoutException(L.T("Windows не ответила за 25 секунд."));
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
        readonly FlatButton helpButton = new FlatButton();
        readonly FlatButton settingsButton = new FlatButton();
        readonly FlatButton logToggle = new FlatButton();
        readonly Label output = new Label();
        readonly StatusPill status = new StatusPill();
        readonly ToggleSwitch reconnect = new ToggleSwitch();
        readonly TextBox log = new TextBox();
        readonly VolumeSlider phoneVolume = new VolumeSlider();
        readonly LevelMeter meter = new LevelMeter();
        readonly Label phonePercent = new Label();
        readonly Label volumeHint = new Label();
        readonly TableLayoutPanel layout = new TableLayoutPanel();
        readonly Card logCard = new Card();
        readonly ToolTip tips = new ToolTip();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly Icon[] trayIcons = new Icon[4];
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer volumeTimer = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer meterTimer = new System.Windows.Forms.Timer();
        // Static texts with their Russian source, re-applied when the language changes.
        readonly List<KeyValuePair<object, string>> texts = new List<KeyValuePair<object, string>>();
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
        bool startHidden;
        bool started;
        bool lastStatusError;
        bool notifiedOpen;
        TrayState trayState = TrayState.Idle;
        MixerSession meterSession;
        DateTime meterRetry;
        bool logCollapsed;
        Size expandedMinimum;
        int expandedHeight;
        int outputState;

        static string T(string russian) { return L.T(russian); }

        public BridgeForm(bool startHidden)
        {
            this.startHidden = startHidden;
            receiver = new PhoneReceiver(id => new WindowsPlaybackLink(id), Post, AddLog, () => DateTime.UtcNow);
            receiver.StateChanged += ReceiverStateChanged;
            DiagnosticLog.Write("Audio Bridge: запуск приёмника.");
            wantedId = Settings.PhoneId;

            // Layout below is written for 100% scale; WinForms rescales it on ResumeLayout.
            SuspendLayout();
            AutoScaleDimensions = Theme.BaseDpi;
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "Audio Bridge";
            Font = Theme.Font(Theme.UiFont, 10F);
            ClientSize = new Size(720, 740);
            MinimumSize = new Size(660, 680);
            StartPosition = FormStartPosition.CenterScreen;
            Icon = AppIcon.Create(32);

            layout.Dock = DockStyle.Fill;
            layout.Padding = new Padding(20, 14, 20, 8);
            layout.ColumnCount = 1;
            layout.RowCount = 5;
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 0; i < 4; i++) layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(layout);

            // Header: logo, name, route and the window-level actions.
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
            var title = MakeLabel(15, true, 32, null);
            title.Text = "Audio Bridge";
            title.Dock = DockStyle.Fill;
            title.TextAlign = ContentAlignment.BottomLeft;
            titles.Controls.Add(title, 0, 0);
            var route = Localize(MakeLabel(9.5F, false, 22, "muted"), "Android → Bluetooth → ПК → наушники или колонки");
            route.Dock = DockStyle.Fill;
            titles.Controls.Add(route, 0, 1);
            header.Controls.Add(titles, 1, 0);
            var corner = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right, Margin = new Padding(0) };
            SetupIconButton(helpButton, "");
            helpButton.Click += delegate { using (var dialog = new HelpForm()) dialog.ShowDialog(this); };
            SetupIconButton(settingsButton, "");
            settingsButton.Click += delegate { OpenSettings(); };
            SetupIconButton(themeButton, "");
            themeButton.Margin = new Padding(0);
            themeButton.Click += delegate { Theme.Toggle(); };
            corner.Controls.Add(helpButton);
            corner.Controls.Add(settingsButton);
            corner.Controls.Add(themeButton);
            header.Controls.Add(corner, 2, 0);
            layout.Controls.Add(header);

            // Output card.
            // Fixed-height rows are absolute so screen scaling is applied exactly once.
            var outputCard = new Card { Dock = DockStyle.Top, AutoSize = true, RowCount = 3 };
            outputCard.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            outputCard.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
            outputCard.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            outputCard.Controls.Add(Caption("ВЫХОД ЗВУКА"));
            output.AutoSize = false;
            output.Dock = DockStyle.Fill;
            output.Margin = new Padding(0, 2, 0, 8);
            outputCard.Controls.Add(output);
            var links = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Dock = DockStyle.Top, Margin = new Padding(0) };
            links.Controls.Add(LinkButton("Bluetooth Windows", delegate { Open("ms-settings:bluetooth"); }));
            links.Controls.Add(LinkButton("Выход звука", delegate { Open("ms-settings:sound"); }));
            links.Controls.Add(LinkButton("Звонки: Связь с телефоном", delegate { Open("ms-phone:"); }));
            outputCard.Controls.Add(links);
            layout.Controls.Add(outputCard);

            // Phone card: source, actions, volume and live level.
            var phoneCard = new Card { Dock = DockStyle.Top, AutoSize = true };
            phoneCard.Controls.Add(Caption("ТЕЛЕФОН"));
            var source = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 2, Margin = new Padding(0, 2, 0, 12) };
            source.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            source.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            source.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            phones.Dock = DockStyle.Fill;
            phones.Margin = new Padding(0, 0, 10, 0);
            phones.SelectedIndexChanged += delegate { UpdateButtons(); };
            source.Controls.Add(phones, 0, 0);
            Localize(refresh, "Обновить");
            refresh.Dock = DockStyle.Fill;
            refresh.Margin = new Padding(0);
            refresh.Click += async delegate { await Scan(); };
            source.Controls.Add(refresh, 1, 0);
            phoneCard.Controls.Add(source);

            var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Dock = DockStyle.Top, Margin = new Padding(0, 0, 0, 14) };
            connect.Kind = ButtonKind.Primary;
            connect.Font = Theme.Font(Theme.BoldFont, 10F);
            connect.AutoSize = true;
            connect.Click += async delegate { await StartReceiving(); };
            Localize(stop, "Остановить");
            stop.AutoSize = true;
            stop.Click += delegate { Disconnect(); };
            Localize(reconnect, "Восстанавливать связь");
            reconnect.Checked = Settings.Reconnect;
            reconnect.AutoSize = true;
            reconnect.Margin = new Padding(8, 4, 0, 0);
            reconnect.CheckedChanged += delegate { Settings.Reconnect = reconnect.Checked; Settings.Save(); };
            actions.Controls.Add(connect);
            actions.Controls.Add(stop);
            actions.Controls.Add(reconnect);
            phoneCard.Controls.Add(actions);

            var volumes = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, RowCount = 3, Margin = new Padding(0) };
            volumes.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));
            volumes.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            volumes.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 60));
            volumes.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            volumes.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
            volumes.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            var volumeTitle = Localize(MakeLabel(10, true, 38, null), "Громкость");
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
            phoneVolume.ValueChanged += delegate
            {
                if (updatingVolumes) return;
                requestedPhonePercent = phoneVolume.Value;
                phonePercent.Text = requestedPhonePercent + "%";
                lastVolumeEdit = DateTime.UtcNow;
                volumePending = true;
                volumeTimer.Start();
                // Remembered for the next connection; written by the 1 s tick.
                Settings.Volume = requestedPhonePercent;
                Settings.MarkDirty();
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
            phonePercent.Font = Theme.Font(Theme.BoldFont, 10F);
            phonePercent.Tag = "accent";
            phonePercent.Text = "—";
            volumes.Controls.Add(phoneVolume, 1, 0);
            volumes.Controls.Add(phonePercent, 2, 0);
            var meterTitle = Localize(MakeLabel(9, false, 22, "muted"), "Сигнал");
            meterTitle.Dock = DockStyle.Fill;
            meterTitle.TextAlign = ContentAlignment.MiddleLeft;
            volumes.Controls.Add(meterTitle, 0, 1);
            meter.Dock = DockStyle.Fill;
            meter.Margin = new Padding(0);
            volumes.Controls.Add(meter, 1, 1);
            volumeHint.Dock = DockStyle.Fill;
            volumeHint.Margin = new Padding(0, 4, 0, 0);
            volumeHint.Tag = "muted";
            volumeHint.Font = Theme.Font(Theme.UiFont, 9F);
            volumeHint.AutoEllipsis = true;
            volumes.Controls.Add(volumeHint, 0, 2);
            volumes.SetColumnSpan(volumeHint, 3);
            phoneCard.Controls.Add(volumes);
            layout.Controls.Add(phoneCard);

            status.Dock = DockStyle.Top;
            status.Margin = new Padding(0, 0, 0, 12);
            status.Font = Theme.Font(Theme.BoldFont, 10F);
            layout.Controls.Add(status);

            // Log card; the body can be folded away to keep the window compact.
            logCard.Dock = DockStyle.Fill;
            logCard.RowCount = 2;
            logCard.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            logCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var logHeader = new TableLayoutPanel { Dock = DockStyle.Top, Height = 26, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
            logHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            logHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            logHeader.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var logCaption = Caption("ЖУРНАЛ");
            logCaption.Dock = DockStyle.Fill;
            logCaption.TextAlign = ContentAlignment.MiddleLeft;
            logHeader.Controls.Add(logCaption, 0, 0);
            logToggle.Kind = ButtonKind.Ghost;
            logToggle.Font = Theme.Font(Theme.UiFont, 9F);
            logToggle.AutoSize = true;
            logToggle.Anchor = AnchorStyles.Right;
            logToggle.Margin = new Padding(0);
            logToggle.Click += delegate { SetLogCollapsed(!logCollapsed, true); };
            logHeader.Controls.Add(logToggle, 1, 0);
            logCard.Controls.Add(logHeader);
            log.Multiline = true;
            log.ReadOnly = true;
            log.BorderStyle = BorderStyle.None;
            log.ScrollBars = ScrollBars.Vertical;
            log.Dock = DockStyle.Fill;
            log.Margin = new Padding(0, 4, 0, 0);
            log.Font = Theme.Font("Consolas", 9.5F);
            log.HandleCreated += delegate { Theme.ApplyScrollbars(log); };
            var logMenu = MenuRenderer.Menu();
            Localize(logMenu.Items.Add("", null, delegate { Open(DiagnosticLog.Path); }), "Открыть файл журнала");
            log.ContextMenuStrip = logMenu;
            logCard.Controls.Add(log);
            layout.Controls.Add(logCard);

            var menu = MenuRenderer.Menu();
            Localize(menu.Items.Add("", null, delegate { ShowWindow(); }), "Открыть");
            Localize(menu.Items.Add("", null, delegate { Disconnect(); }), "Остановить приём");
            Localize(menu.Items.Add("", null, delegate { Open(DiagnosticLog.Path); }), "Журнал подключения");
            Localize(menu.Items.Add("", null, delegate { Quit(); }), "Выйти");
            int traySize = SystemInformation.SmallIconSize.Width;
            for (int i = 0; i < trayIcons.Length; i++) trayIcons[i] = AppIcon.Create(traySize, (TrayState)i);
            tray.Icon = trayIcons[0];
            tray.Text = "Audio Bridge";
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += delegate { ShowWindow(); };
            tray.Visible = true;

            ResumeLayout(false);
            PerformLayout();
            expandedMinimum = MinimumSize;
            expandedHeight = Height;

            Theme.Changed += ApplyTheme;
            Settings.Changed += SettingsChanged;
            ApplyTheme();
            ApplyLanguage(false);
            output.Text = T("Выход Windows: проверяю…");
            status.Text = T("Ищу сопряжённые телефоны…");
            // Small or heavily scaled screens: fold the log rather than open a window that does not fit.
            int room = Screen.PrimaryScreen.WorkingArea.Height;
            if (Settings.LogCollapsed || expandedMinimum.Height > room) SetLogCollapsed(true, false);
            else if (Height > room) Height = room;

            Resize += delegate { if (WindowState == FormWindowState.Minimized) Hide(); };
            Shown += delegate { Startup(); };
            VisibleChanged += delegate { if (!Visible) meter.Reset(); };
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
                Settings.Changed -= SettingsChanged;
                SystemEvents.PowerModeChanged -= PowerChanged;
                timer.Stop();
                volumeTimer.Stop();
                meterTimer.Stop();
                Settings.Flush();
                cancellation.Cancel();
                ReleaseConnection();
                tray.Visible = false;
                tray.Dispose();
            };
            SystemEvents.PowerModeChanged += PowerChanged;
            timer.Interval = 1000;
            timer.Tick += async delegate { await Tick(); };
            timer.Start();
            meterTimer.Interval = 60;
            meterTimer.Tick += delegate { MeterTick(); };
            meterTimer.Start();
            UpdateButtons();
        }

        // Autostart: Application.Run would show the window; keep it in the tray instead.
        protected override void SetVisibleCore(bool value)
        {
            if (startHidden)
            {
                startHidden = false;
                if (!IsHandleCreated) CreateHandle();
                base.SetVisibleCore(false);
                BeginInvoke((Action)Startup);
                return;
            }
            base.SetVisibleCore(value);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.ApplyWindow(this);
            UpdateHotkeys();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            for (int id = 1; id <= 3; id++) UnregisterHotKey(Handle, id);
            base.OnHandleDestroyed(e);
        }

        async void Startup()
        {
            if (started || closing) return;
            started = true;
            await Scan();
            await AutoConnect();
        }

        // Resume receiving from the phone used last time, if it is still paired.
        async Task AutoConnect()
        {
            if (closing || wantConnection || !Settings.AutoConnect || Settings.PhoneId == null) return;
            foreach (object entry in phones.Items)
            {
                var item = entry as PhoneItem;
                if (item == null || item.Device.Id != Settings.PhoneId) continue;
                phones.SelectedItem = item;
                AddLog(T("Автоподключение к последнему телефону."));
                wantedId = item.Device.Id;
                wantConnection = true;
                await Connect(false);
                return;
            }
        }

        async Task StartReceiving()
        {
            var item = phones.SelectedItem as PhoneItem;
            if (item == null) return;
            wantedId = item.Device.Id;
            wantConnection = true;
            if (Settings.PhoneId != wantedId) { Settings.PhoneId = wantedId; Settings.Save(); }
            await Connect(receiver.IsOpen);
        }

        // Tag picks the text role: "muted", "accent" or default body text.
        static Label MakeLabel(float size, bool bold, int height, string role)
        {
            return new Label { Height = height, Dock = DockStyle.Top, Font = Theme.Font(bold ? Theme.BoldFont : Theme.UiFont, size), Margin = new Padding(0), Tag = role };
        }

        Label Caption(string text)
        {
            return Localize(MakeLabel(8.25F, true, 22, "muted"), text);
        }

        FlatButton LinkButton(string text, EventHandler action)
        {
            var button = new FlatButton { AutoSize = true, Font = Theme.Font(Theme.UiFont, 9.5F) };
            button.Click += action;
            return Localize(button, text);
        }

        static void SetupIconButton(FlatButton button, string glyph)
        {
            button.Kind = ButtonKind.Icon;
            button.Text = glyph;
            button.Font = Theme.Font(Theme.IconFont, 12F);
            button.Size = new Size(36, 36);
            button.Margin = new Padding(0, 0, 4, 0);
        }

        TControl Localize<TControl>(TControl control, string russian) where TControl : Control
        {
            texts.Add(new KeyValuePair<object, string>(control, russian));
            control.Text = T(russian);
            return control;
        }

        void Localize(ToolStripItem item, string russian)
        {
            texts.Add(new KeyValuePair<object, string>(item, russian));
            item.Text = T(russian);
        }

        void ApplyLanguage(bool refreshState)
        {
            foreach (var entry in texts)
            {
                var control = entry.Key as Control;
                if (control != null) control.Text = T(entry.Value);
                var item = entry.Key as ToolStripItem;
                if (item != null) item.Text = T(entry.Value);
            }
            phones.Placeholder = T("Сопряжённых телефонов нет");
            phones.AccessibleName = T("Телефон — источник звука");
            phoneVolume.AccessibleName = T("Громкость телефона");
            meter.AccessibleName = T("Уровень сигнала телефона");
            log.AccessibleName = T("Журнал подключения");
            helpButton.AccessibleName = T("Как подключить телефон");
            settingsButton.AccessibleName = T("Настройки");
            themeButton.AccessibleName = Theme.Current.Dark ? T("Включить светлую тему") : T("Включить тёмную тему");
            tips.SetToolTip(helpButton, T("Как подключить телефон"));
            tips.SetToolTip(settingsButton, T("Настройки"));
            tips.SetToolTip(themeButton, T("Светлая или тёмная тема"));
            logToggle.Text = T(logCollapsed ? "Показать" : "Скрыть");
            phones.Invalidate();
            if (!refreshState) return;
            ShowOutputState();
            UpdateButtons();
            UpdateVolumes();
            UpdateTray(true);
            if (receiver.IsOpen) SetStatus(T("Bluetooth подключён. Запусти звук на Android.") + "\r\n" + T("Если звука нет, нажми «Восстановить звук»."), false);
            else if (!wantConnection && !busy) { var ignored = Scan(); }
        }

        void SettingsChanged()
        {
            if (closing) return;
            bool english = L.English;
            UpdateHotkeys();
            if (english != shownEnglish) ApplyLanguage(true);
            shownEnglish = english;
        }

        bool shownEnglish = L.English;

        void OpenSettings()
        {
            bool again;
            do
            {
                using (var dialog = new SettingsForm())
                {
                    dialog.ShowDialog(this);
                    again = dialog.Reopen;
                }
            }
            while (again && !closing);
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
            themeButton.AccessibleName = p.Dark ? T("Включить светлую тему") : T("Включить тёмную тему");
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

        void SetLogCollapsed(bool collapsed, bool save)
        {
            if (collapsed == logCollapsed) return;
            if (collapsed && WindowState == FormWindowState.Normal) expandedHeight = Height;
            logCollapsed = collapsed;
            log.Visible = !collapsed;
            logToggle.Text = T(collapsed ? "Показать" : "Скрыть");
            layout.RowStyles[4].SizeType = collapsed ? SizeType.AutoSize : SizeType.Percent;
            logCard.RowStyles[1].SizeType = collapsed ? SizeType.AutoSize : SizeType.Percent;
            logCard.AutoSize = collapsed;
            logCard.Dock = collapsed ? DockStyle.Top : DockStyle.Fill;
            if (collapsed)
            {
                int chrome = Height - ClientSize.Height;
                int height = layout.GetPreferredSize(new Size(ClientSize.Width, 0)).Height + chrome;
                MinimumSize = new Size(expandedMinimum.Width, height);
                if (WindowState == FormWindowState.Normal) Height = height;
            }
            else
            {
                MinimumSize = expandedMinimum;
                if (WindowState == FormWindowState.Normal) Height = Math.Max(expandedHeight, expandedMinimum.Height);
            }
            if (save) { Settings.LogCollapsed = collapsed; Settings.Save(); }
        }

        [DllImport("user32.dll")]
        static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

        [DllImport("user32.dll")]
        static extern bool UnregisterHotKey(IntPtr window, int id);

        void UpdateHotkeys()
        {
            if (!IsHandleCreated) return;
            for (int id = 1; id <= 3; id++) UnregisterHotKey(Handle, id);
            if (!Settings.Hotkeys) return;
            const uint ControlAlt = 0x0001 | 0x0002, NoRepeat = 0x4000;
            bool up = RegisterHotKey(Handle, 1, ControlAlt, 0x26);
            bool down = RegisterHotKey(Handle, 2, ControlAlt, 0x28);
            bool toggle = RegisterHotKey(Handle, 3, ControlAlt | NoRepeat, 0x4D);
            if (!up || !down || !toggle) AddLog(T("Часть горячих клавиш занята другой программой и не работает."));
        }

        protected override void WndProc(ref Message m)
        {
            const int WmHotkey = 0x0312;
            if (m.Msg == WmHotkey && !closing)
            {
                int id = m.WParam.ToInt32();
                if (id == 1 && phoneVolume.Enabled) phoneVolume.Value += phoneVolume.LargeChange;
                else if (id == 2 && phoneVolume.Enabled) phoneVolume.Value -= phoneVolume.LargeChange;
                else if (id == 3)
                {
                    if (wantConnection || connection != null) Disconnect();
                    else if (connect.Enabled) { var ignored = StartReceiving(); }
                }
                return;
            }
            base.WndProc(ref m);
        }

        void Open(string uri)
        {
            try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); }
            catch (Exception ex) { SetStatus(T("Не удалось открыть настройки: ") + ex.Message, true); }
        }

        internal void ShowWindow()
        {
            if (closing) return;
            Show();
            WindowState = FormWindowState.Normal;
            // Asked for by another launch of the app: come to the front.
            TopMost = true;
            TopMost = false;
            Activate();
        }

        internal void Quit()
        {
            exitRequested = true;
            Close();
        }

        internal void Post(Action action)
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
                AddLog(T("Питание Windows: ") + args.Mode + ".");
                if (args.Mode == PowerModes.Suspend || args.Mode == PowerModes.Resume)
                {
                    suspended = args.Mode == PowerModes.Suspend;
                    cancellation.Cancel();
                    ReleaseConnection();
                    SetStatus(suspended ? T("Windows переходит в спящий режим.") : T("Windows вышла из сна. ")
                        + (reconnect.Checked ? T("Восстанавливаю связь с телефоном…") : T("Нажми «Повторить подключение».")), false);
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
                AddLog(T("Аудиовыход при открытии: ") + connectedOutputId);
            }
            SetStatus(opened ? T("Bluetooth подключён. Запусти звук на Android.") + "\r\n" + T("Если звука нет, нажми «Восстановить звук».")
                : T("Связь с телефоном прервалась. ") + (reconnect.Checked ? T("Восстанавливаю автоматически…") : T("Нажми «Повторить подключение».")), !opened);
            Notify(opened);
            UpdateVolumes();
            UpdateButtons();
        }

        // Balloon only for real transitions while the window is out of sight.
        void Notify(bool opened)
        {
            if (opened == notifiedOpen) return;
            // A manual stop or a "restore sound" restart is not news.
            if (!opened && (!wantConnection || busy)) { notifiedOpen = false; return; }
            notifiedOpen = opened;
            if (!Settings.Notifications || Visible) return;
            try
            {
                tray.ShowBalloonTip(5000, "Audio Bridge",
                    opened ? T("Телефон подключён, звук принимается.") : T("Связь с телефоном прервалась."),
                    opened ? ToolTipIcon.Info : ToolTipIcon.Warning);
            }
            catch { }
        }

        void UpdateButtons()
        {
            connect.Enabled = !busy && !suspended && phones.SelectedItem != null;
            connect.Text = receiver.IsOpen ? T("Восстановить звук") : wantConnection ? T("Повторить подключение") : T("Принимать звук телефона");
            refresh.Enabled = !busy && !wantConnection;
            phones.Enabled = !busy && !wantConnection;
            stop.Enabled = wantConnection || connection != null;
            UpdateTray(false);
        }

        void UpdateTray(bool force)
        {
            TrayState next = receiver.IsOpen ? TrayState.Connected
                : wantConnection ? TrayState.Waiting
                : lastStatusError ? TrayState.Error : TrayState.Idle;
            if (next == trayState && !force) return;
            trayState = next;
            try
            {
                tray.Icon = trayIcons[(int)next];
                tray.Text = "Audio Bridge — " + (next == TrayState.Connected ? T("подключено")
                    : next == TrayState.Waiting ? T("подключение…")
                    : next == TrayState.Error ? T("ошибка") : T("приём выключен"));
            }
            catch { }
        }

        void SetStatus(string message, bool error)
        {
            if (closing) return;
            status.Text = message;
            status.Error = error;
            lastStatusError = error;
            UpdateTray(false);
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
                phones.Invalidate();
                UpdateVolumes();
                if (connection == null && !wantConnection)
                    SetStatus(items.Count > 0 ? T("Телефон найден. Нажми «Принимать звук телефона».") : T("Телефоны не найдены. Выполни сопряжение и нажми «Обновить»."), items.Count == 0);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { SetStatus(T("Не удалось проверить устройства: ") + ex.Message, true); }
            finally { FinishOperation(); }
        }

        // 0 unknown, 1 default device ready, 2 none selected, 3 unavailable, 4 check failed
        void ShowOutputState()
        {
            output.Text = outputState == 1 ? T("Выход Windows: устройство по умолчанию.") + "\r\n" + T("Звук ПК и входящий звук телефона направляются в этот выход.")
                : outputState == 2 ? T("В Windows не выбран выход звука.")
                : outputState == 3 ? T("Выход звука недоступен. Выбери устройство в настройках Windows.")
                : outputState == 4 ? T("Выход Windows: проверь выбранное устройство в настройках звука.")
                : T("Выход Windows: проверяю…");
        }

        async Task CheckOutput()
        {
            try
            {
                string id = MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Default);
                if (String.IsNullOrEmpty(id)) { outputState = 2; ShowOutputState(); return; }
                var device = await NativeAsync.Result(DeviceInformation.CreateFromIdAsync(id), cancellation.Token);
                if (closing) return;
                outputState = device != null ? 1 : 3;
            }
            catch (OperationCanceledException) { throw; }
            catch { outputState = 4; }
            ShowOutputState();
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
                    LogAudioRoute(T("Перед восстановлением звука"));
                    ReleaseAudio();
                    connectedOutputId = null;
                }
                else if (!restorePhonePercent.HasValue && Settings.Volume >= 0)
                {
                    // Bring back the level chosen last time once the stream appears.
                    restorePhonePercent = Settings.Volume;
                }
                SetStatus(restart ? T("Восстанавливаю звуковой поток телефона…") : T("Открываю аудиосоединение с телефоном…"), false);
                bool opened = await receiver.Open(wantedId, token, restart);
                token.ThrowIfCancellationRequested();
                if (!opened)
                {
                    int seconds = Math.Max(0, (int)Math.Ceiling((receiver.NextAttempt - DateTime.UtcNow).TotalSeconds));
                    SetStatus(T("Телефон пока не подключился. ") + (reconnect.Checked ? T("Повтор через ") + seconds + T(" с.") : T("Нажми «Повторить подключение»."))
                        + "\r\n" + T("Проверь «Мультимедиа» для этого ПК на Android."), true);
                    return;
                }
                await CheckOutput();
                UpdateVolumes();
            }
            catch (OperationCanceledException) { if (!closing && !wantConnection) SetStatus(T("Приём остановлен."), false); }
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
            ReleaseMeter();
            phoneSessionId = null;
            phoneVolume.Enabled = false;
        }

        void ReleaseMeter()
        {
            if (meterSession != null) { meterSession.Dispose(); meterSession = null; }
            meter.Reset();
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
            notifiedOpen = false;
            SetStatus(T("Приём остановлен. Сопряжение телефона сохранено."), false);
            UpdateButtons();
            if (!busy) { cancellation.Dispose(); cancellation = new CancellationTokenSource(); }
        }

        async Task Tick()
        {
            Settings.Flush();
            if (busy || closing || suspended || checkingTick) return;
            checkingTick = true;
            try
            {
                receiver.Poll();
                string currentOutputId = MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Default);
                if (receiver.IsOpen && !String.IsNullOrEmpty(currentOutputId)
                    && !String.IsNullOrEmpty(connectedOutputId) && currentOutputId != connectedOutputId)
                {
                    AddLog(T("Выход звука Windows изменился; обновляю маршрут телефона."));
                    if (wantConnection && reconnect.Checked) await Connect(true);
                    else
                    {
                        connectedOutputId = currentOutputId;
                        SetStatus(T("Выход звука Windows изменился. Нажми «Восстановить звук»."), true);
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
            catch (Exception ex) { ReleaseConnection(); SetStatus(T("Связь прервалась: ") + ex.Message, true); }
            finally { checkingTick = false; }
        }

        // Reads the current level of the phone stream ~16 times a second.
        void MeterTick()
        {
            if (closing || !Visible || !receiver.IsOpen || phoneSessionId == null) { meter.Reset(); return; }
            float value = 0;
            try
            {
                if (amplifier != null && amplifier.Percent > 100)
                {
                    // The original stream is muted while amplified: use the captured signal.
                    value = amplifier.Peak * amplifier.Percent / 100F;
                }
                else
                {
                    if (meterSession == null || meterSession.Id != phoneSessionId)
                    {
                        if (DateTime.UtcNow < meterRetry) return;
                        meterRetry = DateTime.UtcNow.AddSeconds(2);
                        if (meterSession != null) { meterSession.Dispose(); meterSession = null; }
                        meterSession = AudioMixer.OpenSession(phoneSessionId);
                    }
                    float? peak = meterSession.Peak;
                    value = peak ?? 0;
                }
            }
            catch
            {
                if (meterSession != null) { try { meterSession.Dispose(); } catch { } meterSession = null; }
            }
            meter.Level = value;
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
                    volumeHint.Text = T("Приём должен быть включён; затем запусти звук на телефоне.");
                    return;
                }
                if (amplifier != null)
                {
                    if (amplifier.Error != null || amplifier.OutputDeviceId != MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Default))
                    {
                        string reason = amplifier.Error ?? T("Аудиовыход изменился. Усиление отключено.");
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
                            ? T("101–200%: усиление телефона; возможны искажения громких записей.")
                            : T("Громкость телефона: 0–200%. Уровни Windows и приложений ПК не меняются.");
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
                        string summary = T("Аудиопоток телефона: ") + "state=" + found.State + "; volume=" + Percent(found.Volume)
                            + "%; muted=" + found.Muted + "; session=" + found.Id;
                        if (summary != lastAudioSummary) { AddLog(summary); lastAudioSummary = summary; }
                        phoneSessionId = found.Id;
                        phoneVolume.Value = Percent(found.Volume);
                        phonePercent.Text = phoneVolume.Value + "%";
                        phoneVolume.Enabled = true;
                        volumeHint.Text = found.Muted ? T("Звук телефона выключен. Нажми «Восстановить звук».")
                            : T("Громкость телефона: 0–200%. Уровни Windows и приложений ПК не меняются.");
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
                        string summary = T("Аудиопоток телефона: найдено сессий=") + matches + ".";
                        if (summary != lastAudioSummary) { AddLog(summary); lastAudioSummary = summary; }
                        volumeHint.Text = matches > 1 ? T("Несколько потоков телефона. Нажми «Восстановить звук».") : T("Запусти звук на телефоне. При тишине нажми «Восстановить звук».");
                    }
                }
                finally { foreach (var session in sessions) session.Dispose(); }
            }
            catch { volumeHint.Text = T("Поток телефона пока недоступен. Проверь воспроизведение и подключение."); }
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
                        AddLog(T("Диагностика потока: ") + "state=" + session.State + "; volume=" + Percent(session.Volume)
                            + "%; muted=" + session.Muted + "; peak=" + (peak.HasValue ? peak.Value.ToString("F4") : "unavailable")
                            + "; session=" + session.Id);
                    }
                    if (count == 0) AddLog(T("Диагностика потока: аудиосессия телефона на текущем выходе отсутствует."));
                }
                finally { foreach (var session in sessions) session.Dispose(); }
            }
            catch (Exception ex) { AddLog(T("Диагностика потока недоступна: ") + ex.Message); }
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
                        ? T("101–200%: усиление телефона; возможны искажения громких записей.")
                        : T("Громкость телефона: 0–200%. Уровни Windows и приложений ПК не меняются.");
                    return;
                }
                if (requested > 100)
                {
                    volumeHint.Text = T("Подключаю усиление звука телефона…");
                    var created = await PhoneAmplifier.Create(phone.Device.Name, phoneSessionId, requested, token);
                    if (closing || token.IsCancellationRequested || generation != audioGeneration || !receiver.IsOpen || !Object.ReferenceEquals(connection, currentConnection))
                    { created.Dispose(); return; }
                    amplifier = created;
                    // The user may have dragged again while the graph opened.
                    amplifier.Percent = requestedPhonePercent;
                    volumeHint.Text = T("Громкость телефона: 0–200%. Уровни Windows и приложений ПК не меняются.");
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
                SetStatus(T("Не удалось изменить громкость телефона: ") + ex.Message, true);
            }
            finally { adjustingVolume = false; }
        }
    }
}
