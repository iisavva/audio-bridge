using System;
using System.Drawing;
using System.Windows.Forms;

namespace AudioBridge
{
    // Shared frame for the small themed dialogs: scaling, colours, title bar.
    abstract class ThemedDialog : Form
    {
        protected readonly TableLayoutPanel Root = new TableLayoutPanel();

        protected ThemedDialog(string title, Size clientSize)
        {
            var p = Theme.Current;
            SuspendLayout();
            AutoScaleDimensions = Theme.BaseDpi;
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = title;
            Font = Theme.Font(Theme.UiFont, 10F);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = clientSize;
            BackColor = p.Window;
            ForeColor = p.Text;
            Root.Dock = DockStyle.Fill;
            Root.Padding = new Padding(20, 18, 20, 18);
            Root.ColumnCount = 1;
            Root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Controls.Add(Root);
        }

        // Call at the end of the derived constructor: applies screen scaling.
        protected void Finish()
        {
            ResumeLayout(false);
            PerformLayout();
        }

        protected FlatButton CloseButton(string text)
        {
            var close = new FlatButton { Text = text, Kind = ButtonKind.Primary, AutoSize = true, Anchor = AnchorStyles.Right, Margin = new Padding(0), Font = Theme.Font(Theme.BoldFont, 10F) };
            close.Click += delegate { Close(); };
            AcceptButton = close;
            CancelButton = close;
            return close;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.ApplyWindow(this);
        }
    }

    // The connection steps live behind the "?" button instead of the main window.
    sealed class HelpForm : ThemedDialog
    {
        public HelpForm() : base(L.T("Как подключить телефон"), new Size(540, 350))
        {
            var p = Theme.Current;
            Root.RowCount = 3;
            Root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var steps = new Card { Dock = DockStyle.Top, AutoSize = true, BackColor = p.Card, ColumnCount = 2 };
            steps.ColumnStyles.Clear();
            steps.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 40));
            steps.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            string[] lines =
            {
                L.T("Выбери наушники или колонки как выход звука Windows."),
                L.T("На Android выбери этот ПК для «Мультимедиа» в настройках Bluetooth."),
                L.T("Запусти звук на телефоне и на ПК.")
            };
            for (int i = 0; i < lines.Length; i++)
            {
                steps.Controls.Add(new Label
                {
                    Text = (i + 1).ToString(), Dock = DockStyle.Fill, Height = 44, Margin = new Padding(0),
                    Font = Theme.Font(Theme.BoldFont, 15F), ForeColor = p.AccentText, TextAlign = ContentAlignment.MiddleLeft
                }, 0, i);
                steps.Controls.Add(new Label
                {
                    Text = lines[i], Dock = DockStyle.Fill, Height = 44, Margin = new Padding(0),
                    ForeColor = p.Text, TextAlign = ContentAlignment.MiddleLeft
                }, 1, i);
            }
            Root.Controls.Add(steps);

            Root.Controls.Add(new Label
            {
                Text = L.T("Принимается звук, который Android отправляет как мультимедиа.") + "\r\n\r\n"
                    + L.T("Звонки идут через «Связь с телефоном». Часть сигналов Android может звучать только на телефоне."),
                Dock = DockStyle.Fill, Margin = new Padding(2, 6, 2, 0), ForeColor = p.Muted, Font = Theme.Font(Theme.UiFont, 9.5F)
            });
            Root.Controls.Add(CloseButton(L.T("Понятно")));
            Finish();
        }
    }

    // Behaviour switches. Every change is applied and saved immediately.
    sealed class SettingsForm : ThemedDialog
    {
        // Language changed: the opener shows a fresh dialog in the new language.
        public bool Reopen;

        public SettingsForm() : base(L.T("Настройки"), new Size(540, 470))
        {
            var p = Theme.Current;
            Root.RowCount = 4;
            Root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var language = new Card { Dock = DockStyle.Top, AutoSize = true, BackColor = p.Card };
            language.Controls.Add(Caption(L.T("ЯЗЫК"), p));
            var languages = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Dock = DockStyle.Top, Margin = new Padding(0, 2, 0, 0) };
            languages.Controls.Add(LanguageButton("Русский", "ru"));
            languages.Controls.Add(LanguageButton("English", "en"));
            language.Controls.Add(languages);
            Root.Controls.Add(language);

            var behaviour = new Card { Dock = DockStyle.Top, AutoSize = true, BackColor = p.Card };
            behaviour.Controls.Add(Caption(L.T("ПОВЕДЕНИЕ"), p));
            var autostart = Toggle(L.T("Запускать вместе с Windows"), Autostart.Enabled);
            autostart.CheckedChanged += delegate
            {
                if (!Autostart.Set(autostart.Checked) && autostart.Checked) autostart.Checked = false;
            };
            behaviour.Controls.Add(autostart);
            behaviour.Controls.Add(Hint(L.T("Приложение стартует свёрнутым в трей рядом с часами."), p));

            var connect = Toggle(L.T("Подключаться к последнему телефону при запуске"), Settings.AutoConnect);
            connect.CheckedChanged += delegate { Settings.AutoConnect = connect.Checked; Settings.Apply(); };
            behaviour.Controls.Add(connect);
            behaviour.Controls.Add(Hint(L.T("Приём включается сам, если телефон уже выбирался раньше."), p));

            var notify = Toggle(L.T("Уведомления об обрыве и восстановлении связи"), Settings.Notifications);
            notify.CheckedChanged += delegate { Settings.Notifications = notify.Checked; Settings.Apply(); };
            behaviour.Controls.Add(notify);
            behaviour.Controls.Add(Hint(L.T("Показываются, только когда окно скрыто."), p));

            var hotkeys = Toggle(L.T("Горячие клавиши"), Settings.Hotkeys);
            hotkeys.CheckedChanged += delegate { Settings.Hotkeys = hotkeys.Checked; Settings.Apply(); };
            behaviour.Controls.Add(hotkeys);
            behaviour.Controls.Add(Hint(L.T("Ctrl+Alt+↑ / ↓ — громкость, Ctrl+Alt+M — приём вкл./выкл."), p));
            Root.Controls.Add(behaviour);

            Root.Controls.Add(new Label { Dock = DockStyle.Fill, Margin = new Padding(0) });
            Root.Controls.Add(CloseButton(L.T("Готово")));
            Finish();
        }

        static Label Caption(string text, Palette p)
        {
            return new Label { Text = text, Height = 22, Dock = DockStyle.Top, Margin = new Padding(0), Font = Theme.Font(Theme.BoldFont, 8.25F), ForeColor = p.Muted };
        }

        static Label Hint(string text, Palette p)
        {
            return new Label { Text = text, Height = 22, Dock = DockStyle.Top, Margin = new Padding(50, 0, 0, 8), Font = Theme.Font(Theme.UiFont, 9F), ForeColor = p.Muted, AutoEllipsis = true };
        }

        static ToggleSwitch Toggle(string text, bool value)
        {
            return new ToggleSwitch { Text = text, Checked = value, AutoSize = true, Margin = new Padding(0, 2, 0, 0) };
        }

        FlatButton LanguageButton(string text, string code)
        {
            bool active = L.English == (code == "en");
            var button = new FlatButton { Text = text, AutoSize = true, Kind = active ? ButtonKind.Primary : ButtonKind.Secondary };
            button.Click += delegate
            {
                if (L.English == (code == "en")) return;
                Settings.Language = code;
                L.Load();
                Settings.Apply();
                Reopen = true;
                Close();
            };
            return button;
        }
    }
}
