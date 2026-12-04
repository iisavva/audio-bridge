using System.Collections.Generic;

namespace AudioBridge
{
    // English interface text keyed by the Russian source string. A string that
    // is missing here is shown in Russian. Some entries are sentence fragments
    // that the code joins with numbers or system messages.
    static partial class L
    {
        static readonly Dictionary<string, string> Table = new Dictionary<string, string>
        {
            // Main window
            {"Android → Bluetooth → ПК → наушники или колонки", "Android → Bluetooth → PC → headphones or speakers"},
            {"ВЫХОД ЗВУКА", "SOUND OUTPUT"},
            {"Выход звука", "Sound output"},
            {"Звонки: Связь с телефоном", "Calls: Phone Link"},
            {"ТЕЛЕФОН", "PHONE"},
            {"Обновить", "Refresh"},
            {"Остановить", "Stop"},
            {"Восстанавливать связь", "Reconnect automatically"},
            {"Громкость", "Volume"},
            {"Сигнал", "Signal"},
            {"ЖУРНАЛ", "LOG"},
            {"Показать", "Show"},
            {"Скрыть", "Hide"},
            {"Открыть файл журнала", "Open log file"},
            {"Открыть", "Open"},
            {"Остановить приём", "Stop receiving"},
            {"Журнал подключения", "Connection log"},
            {"Выйти", "Exit"},
            {"Сопряжённых телефонов нет", "No paired phones"},
            {"Телефон — источник звука", "Phone — sound source"},
            {"Громкость телефона", "Phone volume"},
            {"Уровень сигнала телефона", "Phone signal level"},
            {"Как подключить телефон", "How to connect a phone"},
            {"Настройки", "Settings"},
            {"Включить светлую тему", "Switch to light theme"},
            {"Включить тёмную тему", "Switch to dark theme"},
            {"Светлая или тёмная тема", "Light or dark theme"},
            {"Восстановить звук", "Restore sound"},
            {"Повторить подключение", "Retry connection"},
            {"Принимать звук телефона", "Receive phone audio"},

            // Tray
            {"подключено", "connected"},
            {"подключение…", "connecting…"},
            {"ошибка", "error"},
            {"приём выключен", "receiving is off"},
            {"Телефон подключён, звук принимается.", "Phone connected, receiving audio."},
            {"Связь с телефоном прервалась.", "The connection to the phone was lost."},

            // Output
            {"Выход Windows: проверяю…", "Windows output: checking…"},
            {"Выход Windows: устройство по умолчанию.", "Windows output: the default device."},
            {"Звук ПК и входящий звук телефона направляются в этот выход.", "PC audio and incoming phone audio both go to this output."},
            {"В Windows не выбран выход звука.", "No sound output is selected in Windows."},
            {"Выход звука недоступен. Выбери устройство в настройках Windows.", "The sound output is unavailable. Choose a device in Windows settings."},
            {"Выход Windows: проверь выбранное устройство в настройках звука.", "Windows output: check the selected device in sound settings."},

            // Status line
            {"Ищу сопряжённые телефоны…", "Looking for paired phones…"},
            {"Автоподключение к последнему телефону.", "Connecting to the last used phone automatically."},
            {"Bluetooth подключён. Запусти звук на Android.", "Bluetooth connected. Start playback on Android."},
            {"Если звука нет, нажми «Восстановить звук».", "If there is no sound, press “Restore sound”."},
            {"Связь с телефоном прервалась. ", "The connection to the phone was lost. "},
            {"Восстанавливаю автоматически…", "Reconnecting automatically…"},
            {"Восстанавливаю связь с телефоном…", "Reconnecting to the phone…"},
            {"Нажми «Повторить подключение».", "Press “Retry connection”."},
            {"Телефон найден. Нажми «Принимать звук телефона».", "Phone found. Press “Receive phone audio”."},
            {"Телефоны не найдены. Выполни сопряжение и нажми «Обновить».", "No phones found. Pair the phone and press “Refresh”."},
            {"Не удалось проверить устройства: ", "Could not check devices: "},
            {"Не удалось открыть настройки: ", "Could not open settings: "},
            {"Восстанавливаю звуковой поток телефона…", "Restoring the phone audio stream…"},
            {"Открываю аудиосоединение с телефоном…", "Opening the audio connection to the phone…"},
            {"Телефон пока не подключился. ", "The phone has not connected yet. "},
            {"Повтор через ", "Retrying in "},
            {" с.", " s."},
            {"Проверь «Мультимедиа» для этого ПК на Android.", "Check “Media audio” for this PC on Android."},
            {"Приём остановлен.", "Receiving stopped."},
            {"Приём остановлен. Сопряжение телефона сохранено.", "Receiving stopped. The phone stays paired."},
            {"Связь прервалась: ", "Connection lost: "},
            {"Питание Windows: ", "Windows power: "},
            {"Windows переходит в спящий режим.", "Windows is going to sleep."},
            {"Windows вышла из сна. ", "Windows woke up. "},
            {"Выход звука Windows изменился; обновляю маршрут телефона.", "The Windows sound output changed; updating the phone route."},
            {"Выход звука Windows изменился. Нажми «Восстановить звук».", "The Windows sound output changed. Press “Restore sound”."},
            {"Часть горячих клавиш занята другой программой и не работает.", "Some hotkeys are taken by another program and will not work."},

            // Volume
            {"Приём должен быть включён; затем запусти звук на телефоне.", "Turn receiving on, then start playback on the phone."},
            {"Аудиовыход изменился. Усиление отключено.", "The audio output changed. Amplification is off."},
            {"101–200%: усиление телефона; возможны искажения громких записей.", "101–200%: phone amplification; loud recordings may distort."},
            {"Громкость телефона: 0–200%. Уровни Windows и приложений ПК не меняются.", "Phone volume: 0–200%. Windows and PC app levels are not changed."},
            {"Звук телефона выключен. Нажми «Восстановить звук».", "The phone stream is muted. Press “Restore sound”."},
            {"Несколько потоков телефона. Нажми «Восстановить звук».", "Several phone streams found. Press “Restore sound”."},
            {"Запусти звук на телефоне. При тишине нажми «Восстановить звук».", "Start playback on the phone. If it stays silent, press “Restore sound”."},
            {"Поток телефона пока недоступен. Проверь воспроизведение и подключение.", "The phone stream is not available yet. Check playback and the connection."},
            {"Подключаю усиление звука телефона…", "Starting phone amplification…"},
            {"Не удалось изменить громкость телефона: ", "Could not change the phone volume: "},

            // Log and diagnostics
            {"Аудиовыход при открытии: ", "Audio output at open: "},
            {"Перед восстановлением звука", "Before restoring sound"},
            {"Аудиопоток телефона: ", "Phone audio stream: "},
            {"Аудиопоток телефона: найдено сессий=", "Phone audio stream: sessions found="},
            {"Диагностика потока: ", "Stream diagnostics: "},
            {"Диагностика потока: аудиосессия телефона на текущем выходе отсутствует.", "Stream diagnostics: no phone audio session on the current output."},
            {"Диагностика потока недоступна: ", "Stream diagnostics unavailable: "},
            {"Телефон не ответил за 25 секунд.", "The phone did not respond within 25 seconds."},
            {"Windows не ответила за 25 секунд.", "Windows did not respond within 25 seconds."},

            // Receiver
            {"Источник недоступен. Проверь Bluetooth и сопряжение телефона.", "The source is unavailable. Check Bluetooth and phone pairing."},
            {"Bluetooth: полностью перезапускаю аудиоприёмник по запросу восстановления звука.", "Bluetooth: fully restarting the audio receiver for a sound restore."},
            {"Источник Bluetooth пока недоступен.", "The Bluetooth source is not available yet."},
            {"Bluetooth: включаю приёмник (StartAsync).", "Bluetooth: starting the receiver (StartAsync)."},
            {"Bluetooth: попытка OpenAsync.", "Bluetooth: trying OpenAsync."},
            {"Bluetooth: соединение открыто за ", "Bluetooth: connection opened in "},
            {"Соединение закрылось во время подключения.", "The connection closed while connecting."},
            {"; длительность ", "; duration "},
            {"Bluetooth: обновлю регистрацию приёмника перед следующей попыткой после трёх неудач.", "Bluetooth: will renew the receiver registration before the next attempt after three failures."},
            {"Bluetooth: состояние недоступно; HRESULT=0x", "Bluetooth: state unavailable; HRESULT=0x"},
            {"Bluetooth: состояние ", "Bluetooth: state "},
            {"Bluetooth: следующая попытка через ", "Bluetooth: next attempt in "},
            {" с; приёмник ", " s; the receiver "},
            {"остаётся включён", "stays on"},
            {"будет создан заново", "will be recreated"},

            // Amplifier and capture
            {"Аудиопоток телефона больше недоступен.", "The phone audio stream is no longer available."},
            {"Windows не предоставила отдельный A2DP-вход телефона для усиления. Доступна громкость до 100%.", "Windows did not expose a separate A2DP input for the phone. Volume up to 100% is available."},
            {"Найдено несколько A2DP-входов телефона. Нельзя однозначно выбрать поток для усиления.", "Several A2DP inputs found for the phone. The stream to amplify cannot be chosen unambiguously."},
            {"Не выбран аудиовыход Windows.", "No Windows audio output is selected."},
            {"Не удалось создать усилитель: ", "Could not create the amplifier: "},
            {"Усилитель остановлен: ", "Amplifier stopped: "},
            {"Не удалось открыть выход усилителя: ", "Could not open the amplifier output: "},
            {"Недостаточный аудиобуфер.", "The audio buffer is too small."},
            {"Недопустимый идентификатор A2DP-входа.", "Invalid A2DP input identifier."},
            {"Windows не подготовила A2DP-вход за 10 секунд.", "Windows did not prepare the A2DP input within 10 seconds."},
            {"Не удалось открыть A2DP-вход: ", "Could not open the A2DP input: "},
            {"A2DP-вход телефона неактивен.", "The phone's A2DP input is inactive."},
            {"Неподдерживаемый формат A2DP-входа: ", "Unsupported A2DP input format: "},
            {"A2DP-захват уже запущен.", "A2DP capture is already running."},
            {"A2DP-захват остановлен: ", "A2DP capture stopped: "},

            // Help dialog
            {"Выбери наушники или колонки как выход звука Windows.", "Choose headphones or speakers as the Windows sound output."},
            {"На Android выбери этот ПК для «Мультимедиа» в настройках Bluetooth.", "On Android, enable “Media audio” for this PC in Bluetooth settings."},
            {"Запусти звук на телефоне и на ПК.", "Start playback on the phone and on the PC."},
            {"Принимается звук, который Android отправляет как мультимедиа.", "The app receives the audio that Android sends as media."},
            {"Звонки идут через «Связь с телефоном». Часть сигналов Android может звучать только на телефоне.", "Calls go through Phone Link. Some Android sounds may play only on the phone."},
            {"Понятно", "Got it"},

            // Settings dialog
            {"ЯЗЫК", "LANGUAGE"},
            {"Русский", "Русский"},
            {"ПОВЕДЕНИЕ", "BEHAVIOUR"},
            {"Запускать вместе с Windows", "Start with Windows"},
            {"Приложение стартует свёрнутым в трей рядом с часами.", "The app starts hidden in the tray next to the clock."},
            {"Подключаться к последнему телефону при запуске", "Connect to the last used phone on start"},
            {"Приём включается сам, если телефон уже выбирался раньше.", "Receiving turns on by itself if a phone was chosen before."},
            {"Уведомления об обрыве и восстановлении связи", "Notify when the connection drops or returns"},
            {"Показываются, только когда окно скрыто.", "Shown only while the window is hidden."},
            {"Горячие клавиши", "Hotkeys"},
            {"Ctrl+Alt+↑ / ↓ — громкость, Ctrl+Alt+M — приём вкл./выкл.", "Ctrl+Alt+↑ / ↓ — volume, Ctrl+Alt+M — receiving on/off."},
            {"Готово", "Done"}
        };
    }
}
