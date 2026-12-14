using System.ComponentModel;
using System.Globalization;

namespace WarpscoutGui;

public sealed class Strings : INotifyPropertyChanged
{
    public static Strings Instance { get; } = new();

    private bool _en;

    public bool IsEnglish => _en;

    public event PropertyChangedEventHandler? PropertyChanged;

    public void SetLanguage(string? lang)
    {
        bool next = string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase);
        if (_en == next) return;
        _en = next;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
    }

    private string T(string ru, string en) => _en ? en : ru;

    // Sidebar & Navigation
    public string TooltipCoreSettings => T("Открыть настройки ядра", "Open core settings");
    public string StatusChecking => T("Проверка...", "Checking...");
    public string TooltipToggleSidebar => T("Свернуть или развернуть меню", "Collapse or expand sidebar");
    public string NavScanner => T("Сканер", "Scanner");
    public string NavAdvanced => T("Продвинутый сканер", "Advanced Scanner");
    public string NavServers => T("Серверы", "Servers");
    public string NavSettings => T("Настройки", "Settings");

    // GitHub Star CTA & Toggles
    public string GithubStarText => T("Поставить звезду", "Star on GitHub");
    public string ToggleOn => T("Вкл.", "On");
    public string ToggleOff => T("Откл.", "Off");

    // Global Banners
    public string CoreDownloadTitle => T("Обновление / скачивание ядра warpscout.exe", "Updating / downloading warpscout.exe core");
    public string CoreDownloadLockNote => T("Действия заблокированы до завершения", "Actions locked until complete");
    public string CoreDownloadConnecting => T("Подключение к GitHub...", "Connecting to GitHub...");
    public string BtnRetry => T("Повторить", "Retry");
    public string BtnBrowse => T("Обзор...", "Browse...");
    public string BtnHide => T("Скрыть", "Dismiss");
    public string BtnStopSocks => T("Выключить прокси", "Stop Proxy");

    // Scanner Page
    public string ScannerTitle => T("Сканер серверов", "Server Scanner");
    public string AdvancedTitle => T("Продвинутый сканер", "Advanced Scanner");
    public string HeroReady => T("Готов к поиску оптимального сервера", "Ready to find the optimal server");
    public string HeroScanning => T("Идёт поиск рабочих серверов...", "Searching for working servers...");
    public string BtnFindServers => T("Найти серверы", "Find Servers");
    public string BtnStopScan => T("Остановить", "Stop");
    public string ScanPreparing => T("Подготовка...", "Preparing...");
    public string BtnShowLog => T("Показать лог", "Show log");
    public string BtnHideLog => T("Скрыть лог", "Hide log");

    // Best Server Card
    public string BtnBestDownload => T("Сохранить конфиг", "Save config");
    public string NativeProfile => T("Нативный профиль", "Native profile");
    public string InvalidProfile => T("Проверьте адрес сервера и параметры профиля.", "Check the server address and profile settings.");
    public string ProfileNeeded => T("Нужен профиль ядра. Повторите сканирование без -conf или с -conf-type native.", "Core profile required. Scan again without -conf or with -conf-type native.");
    public string ProfilePending => T("Профиль будет доступен после завершения сканирования.", "The profile will be available when the scan finishes.");
    public string ExportTableOff => T("При -table-off доступен только нативный профиль отдельного сервера.", "With -table-off, only single-server native profiles are available.");
    public string LegacyProfile => T("В истории нет параметров сканирования. Для точного совпадения повторите поиск.", "Scan settings are missing from history. Scan again to match the original profile.");
    public string ScanOutputError => T("Серверы найдены, но при сохранении произошла ошибка", "Servers found, but saving failed");
    public string ProtectedFile => T("Выберите другой файл, чтобы не перезаписать данные приложения.", "Choose another file to avoid overwriting application data.");
    public string BtnProxyStart => T("Прокси :1080", "Proxy :1080");
    public string BtnProxyStop => T("Выкл. прокси", "Stop proxy");
    public string BtnAllServers => T("Все серверы", "All servers");

    // Scan Parameters
    public string ScanParamsHeader => T("Параметры сканирования", "Scan Parameters");
    public string ProtoTitle => T("Протокол подключения", "Connection protocol");
    public string ProtoDesc => T("Выбор протокола туннеля для проверки узлов и создания конфигурации", "Tunnel protocol used to test nodes and generate config files");
    public string Awg31CardTitle => T("Параметры AmneziaWG 3.1", "AmneziaWG 3.1 Parameters");
    public string Awg31CardDefaultDesc => T(
        "Опционально — оставьте пустым для значений по умолчанию. Требуется клиент с поддержкой AmneziaWG 3.1",
        "Optional — leave blank for defaults. Requires a client with AmneziaWG 3.1 support");
    public string Awg31CardActiveDesc(string summary) => T(
        $"Активно: {summary} · Требуется клиент AmneziaWG 3.1",
        $"Active: {summary} · Requires AmneziaWG 3.1 client");
    public string Awg31PaddingTitle => T("Добавление паддинга", "Data packet padding");
    public string Awg31PaddingDesc => T(
        "Байты внутри пакета данных (N или MIN-MAX). С версии ядра 0.18 по умолчанию 16–128. Для отключения укажите 0.",
        "Bytes inside each data packet (N or MIN-MAX). Core 0.18+ defaults to 16–128. Enter 0 to disable.");
    public string Awg31PaddingPlaceholder => T("напр. 16-128", "e.g. 16-128");
    public string Awg31RandomTrailersTitle => T("Случайный хвост", "Random trailers");
    public string Awg31RandomTrailersDesc => T(
        "Добавлять случайные байты к пакетам рукопожатия и нули внутрь пакетов с данными",
        "Append random bytes to handshake packets and zeroes inside data packets");
    public string Awg31DisableCookiesTitle => T("Отключить cookie", "Disable cookies");
    public string Awg31DisableCookiesDesc => T(
        "Не отправлять cookie reply при активном пробинге",
        "Never send cookie replies under active probing");
    public string Awg31TimingsHeader => T("Тайминги рукопожатия (сек, N или MIN-MAX)", "Handshake timings (sec, N or MIN-MAX)");
    public string Awg31RekeyAfterLabel => T("Rekey после", "Rekey after");
    public string Awg31RekeyAfterPlaceholder => T("по умолч.: 120", "default: 120");
    public string Awg31RejectAfterLabel => T("Reject после", "Reject after");
    public string Awg31RejectAfterPlaceholder => T("по умолч.: 180", "default: 180");
    public string Awg31RejectAfterTooltip => T(
        "Не ставьте меньше rekey-after (по умолчанию 120), иначе ключи истекут раньше обновления",
        "Do not set below rekey-after (120 by default), or keys expire before rekey");
    public string Awg31RekeyTimeoutLabel => T("Таймаут rekey", "Rekey timeout");
    public string Awg31RekeyTimeoutPlaceholder => T("по умолч.: 5", "default: 5");
    public string Awg31KeepaliveTimeoutLabel => T("Таймаут keepalive", "Keepalive timeout");
    public string Awg31KeepaliveTimeoutPlaceholder => T("по умолч.: 10", "default: 10");
    public string Awg31MaxHandshakesLabel => T("Попытки рукопожатия", "Max handshakes");
    public string Awg31MaxHandshakesPlaceholder => T("по умолч.: 18", "default: 18");
    public string Awg31InvalidRangeErr(string flag, string val) => T(
        $"Неверный формат {flag} «{val}»: ожидается число N или диапазон MIN-MAX (MIN ≤ MAX)",
        $"Invalid {flag} value «{val}»: expected N or MIN-MAX (MIN ≤ MAX)");
    public string ExcludeNodeTitle => T("Исключить узел", "Exclude node");
    public string ExcludeNodeDesc => T("Исключать указанные узлы Cloudflare (например, DME, через запятую)", "Exclude specified Cloudflare nodes (e.g., DME, comma-separated)");
    public string ExcludeNodePlaceholder => "DME";
    public string ExcludeNodeMasqueTooltip => T(
        "Недоступно для MASQUE: в этом протоколе все эндпоинты выходят через один узел",
        "Unavailable for MASQUE: in this protocol all endpoints exit through the same node");
    public string TunPingTitle => T("Пинг внутри туннеля", "In-tunnel ping");
    public string TunPingDesc => T("Проверять реальную задержку и потери пакетов до 1.1.1.1 через поднятый туннель", "Measure real latency and packet loss to 1.1.1.1 through the active tunnel");
    public string FullScanTitle => T("Полное сканирование подсетей", "Full subnet scan");
    public string FullScanDesc => T("Перебирать все 256 адресов в каждой подсети вместо быстрой выборки", "Scan all 256 addresses in each subnet instead of quick sampling");
    public string SpeedTestTitle => T("Тест скорости", "Speed test");
    public string SpeedTestDesc => T("Замерять скорость скачивания у лучших найденных серверов после скана", "Measure download speed on the best discovered servers after scanning");

    // Advanced Scanner
    public string AdvFlagsTitle => T("Флаги запуска ядра (warpscout scan)", "Core CLI flags (warpscout scan)");
    public string AdvFlagsDesc => T(
        "Введённые флаги заменяют стандартные переключатели и передаются напрямую в warpscout scan (аргументы -stream-json и -a добавляются автоматически)",
        "Entered flags override standard toggles and pass directly to warpscout scan (-stream-json and -a are added automatically)");
    public string AdvFlagsPlaceholder => T("Например: -p awg -P -exclude-node DME -jt 20", "Example: -p awg -P -exclude-node DME -jt 20");
    public string AdvFlagsExamples => T(
        "Примеры: -p awg -P -exclude-node DME  |  -p awg31 -P -padding 16-128  |  -p masque -P  |  -p wg -f -speed -t 3",
        "Examples: -p awg -P -exclude-node DME  |  -p awg31 -P -padding 16-128  |  -p masque -P  |  -p wg -f -speed -t 3");

    // Servers Page
    public string ServersTitle => T("Рабочие серверы", "Working Servers");
    public string ServersSubtitle => T("Нажмите на эндпоинт, чтобы скопировать адрес в буфер обмена", "Click an endpoint to copy its address to clipboard");
    public string LastScanTime(DateTimeOffset scannedAt)
    {
        var local = scannedAt.ToLocalTime();
        return T(
            $"Сканирование: {local.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture)}",
            $"Scanned: {local.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}");
    }
    public string ColLocation => T("Локация", "Location");
    public string ColNode => T("Нода", "Node");
    public string ColEndpoint => T("Эндпоинт", "Endpoint");
    public string ColPing => T("Пинг", "Ping");
    public string ColLoss => T("Потери", "Loss");
    public string ColSpeed => T("Скорость", "Speed");
    public string ColActions => T("Действия", "Actions");
    public string BtnRowConf => T("Конфиг", "Config");
    public string SelectAllServers => T("Выбрать все", "Select all");
    public string ClearSelection => T("Снять выделение", "Clear selection");
    public string ExportSelected => T("Экспортировать ▾", "Export ▾");
    public string SelectedCount(int count) => T($"Выбрано {count}", $"{count} selected");
    public string CopyAddresses => T("Скопировать адреса", "Copy addresses");
    public string AddressesCopied(int count) => T($"Скопировано адресов — {count}", $"Copied {count} addresses");
    public string CopyError => T("Не удалось скопировать адреса", "Could not copy addresses");
    public string ExportPrivateKeys => T("Файл содержит закрытые ключи", "File contains private keys");
    public string EmptyTableInitial => T("Список пуст — запустите сканирование на вкладке «Сканер»", "List is empty — start a scan in the Scanner tab");
    public string BtnGoToScanner => T("Перейти в Сканер", "Go to Scanner");

    // Settings Page
    public string SettingsTitle => T("Настройки", "Settings");
    public string CoreSectionHeader => T("Ядро сканера", "Scanner Core");
    public string CoreBinaryTitle => T("Исполняемый файл ядра", "Core executable");
    public string CoreBinaryDesc => T("Укажите путь или имя файла вручную либо выберите кнопкой «Обзор...»", "Enter the file path manually or pick it with «Browse...»");
    public string CorePathPlaceholder => T("Автопоиск warpscout.exe", "Auto-detect warpscout.exe");
    public string CoreUpdateTitle => T("Обновление ядра с GitHub", "GitHub core updates");
    public string CoreVersionChecking => T("Текущая версия: проверка...", "Current version: checking...");
    public string BtnCheckUpdates => T("Проверить обновления", "Check updates");
    public string AccountSectionHeader => T("Аккаунт Cloudflare WARP", "Cloudflare WARP Account");
    public string AccountKeyTitle => T("Ключ устройства WARP", "WARP device key");
    public string AccountChecking => T("Проверка аккаунта...", "Checking account...");
    public string BtnRegenerateKey => T("Пересоздать ключ", "Regenerate key");
    public string AppSectionHeader => T("Приложение", "Application");
    public string LanguageTitle => T("Язык интерфейса", "Interface language");
    public string LanguageDesc => T("Переключение языка интерфейса приложения (RU / EN)", "Switch application UI language (RU / EN)");
    public string TrayTitle => T("Сворачивать в системный трей", "Minimize to system tray");
    public string TrayDesc => T("При нажатии на крестик всегда сворачивать приложение в трей вместо выхода", "Always minimize to system tray on close instead of exiting");
    public string TrayWithProxyTitle => T("Сворачивать в трей при активном SOCKS5", "Minimize to tray when SOCKS5 is active");
    public string TrayWithProxyDesc => T("При нажатии на крестик не закрывать приложение, пока работает прокси", "Keep the app in the system tray on close while the proxy is running");
    public string WarnExitTitle => T("Предупреждать при выходе с активным SOCKS5", "Warn on exit when SOCKS5 is active");
    public string WarnExitDesc => T("Показывать окно выбора перед завершением, если запущен прокси", "Ask before exiting if the local proxy is currently running");

    // Exit Warning Modal
    public string ExitModalTitle => T("Активен локальный SOCKS5-прокси", "Local SOCKS5 proxy is active");
    public string ExitModalBody => T(
        "Сейчас запущен прокси 127.0.0.1:1080. Свернуть окно в системный трей (прокси продолжит работать) или выключить его и выйти?",
        "Proxy 127.0.0.1:1080 is currently running. Minimize to system tray (proxy keeps running) or stop it and exit?");
    public string ExitRemember => T("Запомнить мой выбор", "Remember my choice");
    public string BtnCancel => T("Отмена", "Cancel");
    public string BtnExitAndStop => T("Выйти и выключить", "Stop & Exit");
    public string BtnMinimizeTray => T("Свернуть в трей", "Minimize to tray");

    // Table Row Units & Buttons (Models.cs)
    public string UnitMs => T("мс", "ms");
    public string UnitMbps => T("Мбит/с", "Mbps");
    public string RowProxyActive => T("Активен", "Active");
    public string RowProxyStart => T("Прокси :1080", "Proxy :1080");

    // Tray Menu
    public string TrayShow => T("Показать Warpscout", "Show Warpscout");
    public string TrayStopProxy => T("Выключить SOCKS5 прокси", "Stop SOCKS5 proxy");
    public string TrayMinimizeOption => T("Сворачивать в трей", "Minimize to tray");
    public string TrayExit => T("Выход", "Exit");
    public string TrayTooltip => "Warpscout — Cloudflare WARP";
    public string TrayMinimizedTitle => T("Warpscout свёрнут в трей", "Warpscout minimized to tray");
    public string TrayMinimizedProxyBody => T(
        "Приложение не закрыто и продолжает работать в трее, пока активен SOCKS5-прокси. Отключить это можно в настройках.",
        "App was minimized to the tray while SOCKS5 proxy is active. You can disable this in Settings.");
    public string TrayMinimizedBody => T(
        "Приложение не закрыто и продолжает работать в трее. Отключить это можно в настройках или в меню трея.",
        "App was minimized to the tray and keeps running. You can disable this in Settings or the tray menu.");

    // CoreService Messages
    public string SearchingGithubRelease => T("Поиск последнего релиза на GitHub...", "Checking latest release on GitHub...");
    public string GithubApiError(int code, string? reason) => T($"GitHub API вернул HTTP {code} ({reason})", $"GitHub API returned HTTP {code} ({reason})");
    public string CoreUpToDateStatus(string ver) => T($"Актуальная версия: {ver}", $"Up to date: {ver}");
    public string ArchiveNotFound(string arch, string tag) => T($"Архив {arch} не найден в релизе {tag}", $"Archive {arch} not found in release {tag}");
    public string DownloadingAsset(string label) => T($"Скачивание {label}...", $"Downloading {label}...");
    public string DownloadHttpError(int code) => T($"Ошибка скачивания архива: HTTP {code}", $"Archive download failed: HTTP {code}");
    public string DownloadProgressWithTotal(string tag, long read, long total) => T(
        $"Скачивание {tag}: {read / 1048576.0:0.1} / {total / 1048576.0:0.1} МБ ({100.0 * read / total:0}%)",
        $"Downloading {tag}: {read / 1048576.0:0.1} / {total / 1048576.0:0.1} MB ({100.0 * read / total:0}%)");
    public string DownloadProgressNoTotal(string tag, long read) => T(
        $"Скачивание {tag}: {read / 1048576.0:0.1} МБ...",
        $"Downloading {tag}: {read / 1048576.0:0.1} MB...");
    public string ExtractingCore => T("Распаковка warpscout.exe...", "Extracting warpscout.exe...");
    public string CoreNotFoundInArchive => T("В скачанном архиве не найден warpscout.exe", "warpscout.exe not found in downloaded archive");
    public string CoreInstalledStatus(string tag) => T($"Установлено: {tag}", $"Installed: {tag}");
    public string CoreNotFoundErr => T("Не найдено ядро warpscout.exe", "warpscout.exe core not found");
    public string RegisterStartErr => T("Не удалось запустить warpscout register", "Failed to start warpscout register");
    public string RegisterExitErr(int code) => T($"Ошибка регистрации (код {code})", $"Registration failed (exit code {code})");
    public string RegisterReadErr => T("Регистрация завершилась, но файл аккаунта не прочитан", "Registration completed, but account file could not be read");
    public string AccountMissingErr => T("Файл аккаунта WARP не найден", "WARP account file not found");
    public string MasqueMissingErr => T(
        "В файле аккаунта нет устройства MASQUE. Нажмите «Пересоздать ключ» в настройках.",
        "MASQUE device data missing in account file. Click «Regenerate key» in Settings.");

    // MainWindow Dynamic Strings
    public string CoreFoundFallback => T("найдено", "found");
    public string StatusPillReady(string ver) => T($"{ver} · Готов", $"{ver} · Ready");
    public string StatusPillNoKey(string ver) => T($"{ver} · Нет ключа", $"{ver} · No key");
    public string CoreVersionInstalled(string ver, string path) => T($"Текущая версия: {ver} ({path})", $"Current version: {ver} ({path})");
    public string AccountDetailsReady(string id, string ipv4) => $"ID: {id} (IPv4: {ipv4})";
    public string AccountWillAutoRegister => T("Будет зарегистрирован автоматически при первом скане или по кнопке", "Will be registered automatically on first scan or via button");
    public string StatusPillMissing => T("Ядро не найдено", "Core not found");
    public string CoreVersionMissing => T("Ядро не установлено — выберите файл через «Обзор...» или скачайте", "Core not installed — pick a file via «Browse...» or download");
    public string AccountRequiresCore => T("Требуется warpscout.exe для регистрации", "Requires warpscout.exe to register");
    public string CheckingGithubRelease => T("Проверка последнего релиза на GitHub...", "Checking latest release on GitHub...");
    public string CoreReadyTitle => T("Ядро готово к работе", "Core is ready");
    public string CoreReadyMsg(string path, string ver) => T($"Установлен {path} (версия: {ver}).", $"Installed {path} (version: {ver}).");
    public string CoreUpToDateTitle => T("Обновление не требуется", "Already up to date");
    public string CoreUpToDateMsg(string ver) => T($"Установлена актуальная версия ядра ({ver}).", $"Latest core version is already installed ({ver}).");
    public string CoreDownloadErrorTitle => T("Ошибка при скачивании / обновлении ядра", "Core download / update error");
    public string CoreDownloadErrorMsg(string msg) => T(
        $"{msg}\nВы можете повторить попытку или выбрать warpscout.exe вручную через «Обзор...».",
        $"{msg}\nPlease try again or select warpscout.exe manually via «Browse...».");
    public string BrowseCoreTitle => T("Выберите файл ядра warpscout.exe", "Select warpscout.exe core binary");
    public string BrowseCoreFilter => T(
        "Warpscout Core (warpscout.exe)|warpscout.exe|Исполняемые файлы (*.exe)|*.exe|Все файлы (*.*)|*.*",
        "Warpscout Core (warpscout.exe)|warpscout.exe|Executables (*.exe)|*.exe|All files (*.*)|*.*");
    public string CorePathMissingTitle => T("Указанный файл ядра не найден", "Specified core file not found");
    public string CorePathMissingMsg(string path) => T(
        $"Файл «{path}» не существует. Проверьте имя файла или выберите его кнопкой «Обзор...».",
        $"File «{path}» does not exist. Check the file path or choose it via «Browse...».");
    public string CoreNotSelectedTitle => T("Ядро не выбрано", "Core not selected");
    public string CoreNotSelectedMsg => T("Сначала скачайте или выберите warpscout.exe.", "Download or select warpscout.exe first.");
    public string RegisteringAccount => T("Регистрация аккаунта WARP...", "Registering WARP account...");
    public string AccountRegisteredTitle => T("Аккаунт WARP зарегистрирован", "WARP account registered");
    public string AccountRegisteredMsg(string id) => T($"Новый ключ сохранён (ID: {id}).", $"New key saved (ID: {id}).");
    public string RegisterErrorTitle => T("Ошибка регистрации аккаунта", "Account registration failed");

    public string HeroDefaultFlags => T("Флаги по умолчанию ядра warpscout", "Default warpscout core flags");
    public string HeroCustomFlags(string custom) => T($"Флаги: {custom}", $"Flags: {custom}");
    public string HeroProto(string protoLabel) => T($"Протокол {protoLabel}", $"Protocol: {protoLabel}");
    public string HeroExcludeNode(string node) => T($"Исключить узел: {node}", $"Exclude node: {node}");
    public string HeroPing => T("пинг внутри туннеля", "in-tunnel ping");
    public string HeroAwg31Configured(int count) => T($"параметры AWG 3.1 ({count})", $"AWG 3.1 options ({count})");
    public string HeroFullScan => T("Полный скан", "Full scan");
    public string HeroSpeed => T("Скорость", "Speed");

    public string StoppedByUserPhase(int count) => T($"Остановлено пользователем · Найдено: {count}", $"Stopped by user · Found: {count}");
    public string StoppedByUserLog => T("Остановлено пользователем.", "Stopped by user.");
    public string CoreMissingScanMsg => T("Скачайте ядро или укажите путь к warpscout.exe в Настройках.", "Download the core or set the warpscout.exe path in Settings.");
    public string TableScanning => T("Идёт сканирование...", "Scanning...");
    public string RegisteringNewAccount => T("Регистрация нового аккаунта WARP...", "Registering new WARP account...");
    public string AccountSavedLog(string path) => T($"Аккаунт сохранён: {path}", $"Account saved: {path}");
    public string ScanStartErr => T("Не удалось запустить warpscout scan", "Failed to start warpscout scan");
    public string PhaseSpeed => T("Замер скорости...", "Testing speed...");
    public string PhasePorts => T("Поиск открытых портов...", "Probing reachable ports...");
    public string PhaseTunnels => T("Проверка туннелей...", "Verifying tunnels...");
    public string PhaseProgress(string phaseName, int done, int total) => T(
        $"{phaseName} Проверено {done} из {total}",
        $"{phaseName} Checked {done} of {total}");
    public string LogPhaseStart(string phase, int total) => T(
        $"Фаза {phase}: старт (всего целей: {total})",
        $"Phase {phase}: started (total targets: {total})");
    public string LogPhaseProgress(string phase, int done, int total) => T(
        $"[{phase}] проверено {done}/{total}",
        $"[{phase}] checked {done}/{total}");
    public string LogEndpointFound(string ep, string country, string city, string node, double? ping, double? tunPing, double? loss, string speedPart)
    {
        var pingText = ping.HasValue ? $"{ping.Value:0}ms" : "—";
        var tunText = tunPing.HasValue ? $"{tunPing.Value:0}ms" : "—";
        var lossText = loss.HasValue ? $"{loss.Value:0}%" : "—";
        var loc = string.Join(' ', new[] { country, city }.Where(x => !string.IsNullOrWhiteSpace(x)));
        var locPart = string.IsNullOrEmpty(loc) ? node : $"{loc} ({node})";
        return T(
            $"+ НАЙДЕН {ep} | {locPart} | ping={pingText} tun={tunText} loss={lossText}{speedPart}",
            $"+ FOUND {ep} | {locPart} | ping={pingText} tun={tunText} loss={lossText}{speedPart}");
    }
    public string LogEndpointTorn(string ep, string node) => T(
        $"~ РАЗОРВАН {ep} ({node})",
        $"~ TORN {ep} ({node})");
    public string LogScanDone(int count, string best, int tornCount = 0)
    {
        var tornRu = tornCount > 0 ? $", разорвано: {tornCount}" : "";
        var tornEn = tornCount > 0 ? $", torn: {tornCount}" : "";
        return T(
            $"Готово: рабочих серверов {count}{tornRu}, лучший: {best}",
            $"Done: {count} working servers{tornEn}, best: {best}");
    }
    public string ScanErrorDefault => T("Ошибка сканирования", "Scan error");
    public string ProcessExitedCode(int code) => T($"Процесс завершился с кодом {code}", $"Process exited with code {code}");
    public string ScanDonePhase(int count) => T($"Готово · Найдено рабочих серверов: {count}", $"Done · Working servers found: {count}");
    public string EmptyTableAfterScan => T(
        "Рабочие серверы не найдены. Попробуйте отключить фильтр «Исключить узел» или сменить протокол.",
        "No working servers found. Try disabling «Exclude node» or switching protocol.");

    public string ScanFoundCount(int count) => T($"Найдено: {count}", $"Found: {count}");
    public string BestServerTitle(string badge, string loc, string node) => T(
        $"Лучший сервер · {badge} {loc} ({node})",
        $"Best server · {badge} {loc} ({node})");
    public string BestServerSubtitle(string ep, string ping, string loss) => T(
        $"{ep} · {ping} · Потери: {loss}",
        $"{ep} · {ping} · Loss: {loss}");
    public string ScanStoppedErrorPhase => T("Остановлено из-за ошибки", "Stopped due to error");
    public string LogErrorPrefix => T("ОШИБКА", "ERROR");
    public string CopiedEndpoint(string ep) => T($"Скопировано в буфер обмена: {ep}", $"Copied to clipboard: {ep}");
    public string ConfigSavedTitle => T("Конфиг сохранён", "Config saved");
    public string ConfigExportErrTitle => T("Ошибка экспорта конфига", "Config export failed");
    public string CoreMissingSocksMsg => T("Выберите или скачайте warpscout.exe.", "Select or download warpscout.exe.");
    public string SocksStartErr => T("Не удалось запустить SOCKS5", "Failed to start SOCKS5");
    public string SocksExitedCode(int code) => T($"SOCKS5 завершился с кодом {code}", $"SOCKS5 exited with code {code}");
    public string SocksBannerText(string ep, string proto) => T(
        $"SOCKS5 активен: 127.0.0.1:1080 → {ep} ({proto})",
        $"SOCKS5 active: 127.0.0.1:1080 → {ep} ({proto})");

    // GUI Auto-Update & Version Manager
    public string GuiBannerAvailable(string tag) => T(
        $"Доступна новая версия Warpscout GUI {tag}",
        $"New Warpscout GUI {tag} is available");
    public string GuiBannerDownloading(string tag, int pct) => T(
        $"Доступна новая версия Warpscout GUI {tag} · Скачивание ({pct}%)",
        $"New Warpscout GUI {tag} is available · Downloading ({pct}%)");
    public string GuiBannerReady(string tag) => T(
        $"Обновление Warpscout GUI {tag} готово к установке",
        $"Warpscout GUI {tag} update is ready to install");
    public string GuiBannerActionHint => T(
        "Нажмите, чтобы перейти в Настройки и посмотреть изменения",
        "Click to open Settings and view changelog");
    public string GuiBannerReadyHint => T(
        "Установится при выходе или нажмите, чтобы обновить сейчас",
        "Installs on exit, or click to update now");

    public string GuiUpdateSectionHeader => T("Обновление приложения", "Application Updates");
    public string GuiUpdateCurrentTitle(string ver, string variant) => $"Warpscout GUI v{ver} ({variant})";
    public string GuiUpdateStatusIdle => T("Проверка обновлений ещё не выполнялась", "Updates have not been checked yet");
    public string GuiUpdateStatusChecking => T("Проверка обновлений на GitHub...", "Checking GitHub for updates...");
    public string GuiUpdateStatusUpToDate => T("Установлена актуальная версия", "You are using the latest version");
    public string GuiUpdateStatusAvailable(string tag) => T($"Доступна новая версия {tag}", $"New version {tag} is available");
    public string GuiUpdateStatusDownloading(string tag, string progress) => T($"Скачивание {tag}: {progress}", $"Downloading {tag}: {progress}");
    public string GuiUpdateStatusReady(string tag, bool autoOnExit = true) => autoOnExit
        ? T(
            $"Версия {tag} скачана и готова к установке (по кнопке или при выходе)",
            $"Version {tag} is downloaded and ready to install (now or on exit)")
        : T(
            $"Версия {tag} скачана и готова к установке по кнопке",
            $"Version {tag} is downloaded and ready to install");
    public string GuiUpdateStatusError(string msg) => T($"Ошибка обновления: {msg}", $"Update error: {msg}");
    public string GuiUpdateAutoTitle => T("Автообновление приложения", "Automatic app updates");
    public string GuiUpdateAutoDesc => T(
        "Проверять обновления при запуске, скачивать в фоне и устанавливать при выходе или по кнопке",
        "Check for updates on startup, download in background, and install on exit or manually");
    public string BtnUpdateTo(string tag) => T($"Обновить до {tag}", $"Update to {tag}");
    public string BtnRestartAndUpdate => T("Перезапустить и обновить", "Restart & update");
    public string BtnInstallVersion => T("Обновить", "Update");
    public string BtnRollback => T("Откатиться", "Rollback");
    public string GuiVersionsTitle => T("Версии и список изменений", "Versions & Changelog");
    public string GuiVersionsSubtitle(int count) => count > 0
        ? T($"Доступно релизов: {count} — просмотр изменений, обновление и откат", $"Available releases: {count} — view changelogs, update, or rollback")
        : T("Нажмите «Проверить обновления», чтобы загрузить список релизов", "Click «Check updates» to load available releases");
    public string GuiVersionsEmpty => T("Список релизов пока пуст — нажмите «Проверить обновления»", "No releases loaded yet — click «Check updates»");
    public string GuiBadgeCurrent => T("Текущая", "Current");
    public string GuiBadgeLatest => T("Последняя", "Latest");
    public string GuiBadgeReady => T("Готово", "Ready");
    public string GuiViewOnly => T("Только просмотр", "View only");
    public string GuiViewOnlyTooltip => T(
        "Откат на версии ниже 0.5.0 отключён, так как в них нет встроенного автообновления",
        "Rollback below 0.5.0 is disabled because those builds do not include the built-in updater");
    public string GuiNoChangelog => T("Описание изменений отсутствует.", "No changelog notes available.");
    public string BtnShowChanges => T("Изменения", "Changes");
    public string BtnHideChanges => T("Скрыть", "Hide");
    public string GuiDevModeNotSupported => T(
        "Самообновление доступно только в собранном single-file .exe (не в режиме dotnet run / Debug).",
        "Self-update is only supported in published single-file .exe builds (not in dotnet run / Debug).");

    public string GuiConfirmUpdateTitle(string tag) => T($"Обновить Warpscout GUI до {tag}?", $"Update Warpscout GUI to {tag}?");
    public string GuiConfirmRollbackTitle(string tag) => T($"Откатить Warpscout GUI до {tag}?", $"Rollback Warpscout GUI to {tag}?");
    public string GuiConfirmBody(string currentTag, string targetTag) => T(
        $"Приложение перейдёт с {currentTag} на {targetTag} и перезапустится. Настройки, ключ WARP и ядро warpscout.exe сохранятся.",
        $"The application will switch from {currentTag} to {targetTag} and restart. Settings, WARP key, and warpscout.exe core are preserved.");
    public string GuiConfirmActiveProcesses => T(
        "Сейчас запущено сканирование или SOCKS5-прокси — перед перезапуском они будут остановлены.",
        "A scan or SOCKS5 proxy is currently running and will be stopped before restarting.");
    public string BtnApplyAndRestart => T("Установить и перезапустить", "Install & restart");

    public string GuiDownloadProgressWithTotal(long read, long total) => T(
        $"{read / 1048576.0:0.1} / {total / 1048576.0:0.1} МБ ({100.0 * read / total:0}%)",
        $"{read / 1048576.0:0.1} / {total / 1048576.0:0.1} MB ({100.0 * read / total:0}%)");
    public string GuiDownloadProgressNoTotal(long read) => T(
        $"{read / 1048576.0:0.1} МБ",
        $"{read / 1048576.0:0.1} MB");
    public string GuiAssetSizeMb(long bytes) => T($"{bytes / 1048576.0:0.1} МБ", $"{bytes / 1048576.0:0.1} MB");
    public string GuiReleaseDate(DateTimeOffset dt) =>
        dt.ToLocalTime().ToString(_en ? "yyyy-MM-dd" : "dd.MM.yyyy", CultureInfo.InvariantCulture);
    public string GuiErrInvalidExe => T(
        "Скачанный файл не является корректным исполняемым файлом Windows (.exe).",
        "Downloaded file is not a valid Windows executable (.exe).");
    public string GuiErrSizeMismatch(long actual, long expected) => T(
        $"Размер файла не совпадает ({actual} вместо {expected} байт).",
        $"Downloaded file size mismatch ({actual} vs {expected} bytes).");
    public string GuiErrHashMismatch => T(
        "Контрольная сумма SHA-256 скачанного файла не совпадает с релизом GitHub.",
        "Downloaded file SHA-256 checksum does not match the GitHub release.");
    public string GuiErrUacCancelled => T(
        "Обновление отменено (требуются права администратора для замены файла).",
        "Update cancelled (administrator rights are required to replace the executable).");
    public string GuiErrDownload(int code) => T(
        $"Ошибка скачивания обновления: HTTP {code}",
        $"Update download failed: HTTP {code}");
}
