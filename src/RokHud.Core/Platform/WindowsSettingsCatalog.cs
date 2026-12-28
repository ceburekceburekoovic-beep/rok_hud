namespace RokHud.Core.Platform;

public enum WindowsSettingsCategory
{
    System,
    Apps,
    Accounts,
    Network,
    Gaming,
    Privacy,
    Maintenance,
}

/// <summary>
/// A curated, fixed Windows Settings destination. The URI is application-owned data,
/// never supplied as an arbitrary command by a user, manifest, or extension.
/// </summary>
/// <summary>A fixed Windows Settings destination.</summary>
/// <param name="MinimumBuild">
/// Earliest verified Windows build for this destination, or null when the
/// URI's minimum build is not established. A null value makes no availability claim.
/// </param>
public sealed record WindowsSettingsLink(
    string Id,
    string Title,
    string Description,
    WindowsSettingsCategory Category,
    string Uri,
    int? MinimumBuild = null);

public static class WindowsSettingsCatalog
{
    private static readonly IReadOnlyList<WindowsSettingsLink> Links =
        Array.AsReadOnly<WindowsSettingsLink>(
        [
        new("system-sound", "Звук", "Устройства ввода и вывода звука.", WindowsSettingsCategory.System, "ms-settings:sound"),
        new("system-notifications", "Уведомления", "Управление уведомлениями приложений.", WindowsSettingsCategory.System, "ms-settings:notifications"),
        new("system-focus", "Фокусировка", "Режимы концентрации и уведомления.", WindowsSettingsCategory.System, "ms-settings:quiethours"),
        new("system-power", "Питание", "Параметры питания и режима энергопотребления.", WindowsSettingsCategory.System, "ms-settings:powersleep"),
        new("system-storage", "Память", "Диски, свободное место и временные файлы.", WindowsSettingsCategory.System, "ms-settings:storagesense"),
        new("system-about", "О системе", "Сведения об устройстве и Windows.", WindowsSettingsCategory.System, "ms-settings:about"),
        new("system-multitasking", "Многозадачность", "Поведение окон и рабочих столов.", WindowsSettingsCategory.System, "ms-settings:multitasking"),
        new("system-shared-experiences", "Общие возможности", "Обмен возможностями между устройствами.", WindowsSettingsCategory.System, "ms-settings:crossdevice"),
        new("system-activation", "Активация", "Состояние активации Windows.", WindowsSettingsCategory.System, "ms-settings:activation"),

        new("apps-installed", "Установленные приложения", "Просмотр и удаление приложений.", WindowsSettingsCategory.Apps, "ms-settings:appsfeatures"),
        new("apps-defaults", "Приложения по умолчанию", "Назначение приложений для типов файлов и ссылок.", WindowsSettingsCategory.Apps, "ms-settings:defaultapps"),
        new("apps-startup", "Автозагрузка", "Приложения, запускаемые вместе с Windows.", WindowsSettingsCategory.Apps, "ms-settings:startupapps"),
        new("apps-optional-features", "Дополнительные компоненты", "Управление компонентами Windows.", WindowsSettingsCategory.Apps, "ms-settings:optionalfeatures"),

        new("accounts-signin", "Варианты входа", "Параметры входа и блокировки устройства.", WindowsSettingsCategory.Accounts, "ms-settings:signinoptions"),
        new("accounts-other-users", "Другие пользователи", "Учетные записи на этом устройстве.", WindowsSettingsCategory.Accounts, "ms-settings:otherusers"),
        new("accounts-workplace", "Работа или учебное заведение", "Подключённые рабочие и учебные учётные записи.", WindowsSettingsCategory.Accounts, "ms-settings:workplace"),

        new("network-status", "Состояние сети", "Состояние подключения и диагностика.", WindowsSettingsCategory.Network, "ms-settings:network-status"),
        new("network-advanced", "Дополнительные параметры сети", "Расширенные параметры сетевых подключений.", WindowsSettingsCategory.Network, "ms-settings:network-advancedsettings"),
        new("network-wifi", "Wi-Fi", "Беспроводные сети и известные подключения.", WindowsSettingsCategory.Network, "ms-settings:network-wifi"),
        new("network-ethernet", "Ethernet", "Проводное сетевое подключение.", WindowsSettingsCategory.Network, "ms-settings:network-ethernet"),
        new("network-vpn", "VPN", "VPN-подключения.", WindowsSettingsCategory.Network, "ms-settings:network-vpn"),
        new("network-proxy", "Прокси", "Параметры прокси-сервера.", WindowsSettingsCategory.Network, "ms-settings:network-proxy"),

        new("gaming-mode", "Игровой режим", "Настройки игрового режима Windows.", WindowsSettingsCategory.Gaming, "ms-settings:gaming-gamemode"),
        new("gaming-gamebar", "Игровая панель", "Настройки Xbox Game Bar.", WindowsSettingsCategory.Gaming, "ms-settings:gaming-gamebar"),
        new("gaming-recording", "Запись игр", "Параметры Game DVR и записи игрового процесса.", WindowsSettingsCategory.Gaming, "ms-settings:gaming-gamedvr"),

        new("privacy-location", "Расположение", "Разрешения доступа к местоположению.", WindowsSettingsCategory.Privacy, "ms-settings:privacy-location"),
        new("privacy-camera", "Камера", "Разрешения доступа к камере.", WindowsSettingsCategory.Privacy, "ms-settings:privacy-webcam"),
        new("privacy-microphone", "Микрофон", "Разрешения доступа к микрофону.", WindowsSettingsCategory.Privacy, "ms-settings:privacy-microphone"),
        new("privacy-diagnostics", "Диагностика и отзывы", "Параметры диагностических данных и отзывов.", WindowsSettingsCategory.Privacy, "ms-settings:privacy-feedback"),
        new("apps-background-permissions", "Фоновые разрешения приложений", "В Windows 11 откройте установленное приложение и перейдите в дополнительные параметры; доступность зависит от приложения.", WindowsSettingsCategory.Apps, "ms-settings:appsfeatures"),

        new("maintenance-update", "Центр обновления Windows", "Обновления и история установки.", WindowsSettingsCategory.Maintenance, "ms-settings:windowsupdate"),
        new("maintenance-delivery", "Оптимизация доставки", "Параметры доставки обновлений.", WindowsSettingsCategory.Maintenance, "ms-settings:delivery-optimization"),
        new("maintenance-recovery", "Восстановление", "Средства восстановления Windows.", WindowsSettingsCategory.Maintenance, "ms-settings:recovery"),
        new("maintenance-troubleshoot", "Устранение неполадок", "Средства диагностики Windows.", WindowsSettingsCategory.Maintenance, "ms-settings:troubleshoot"),
        new("maintenance-security", "Безопасность Windows", "Открыть центр безопасности Windows без изменения его параметров.", WindowsSettingsCategory.Maintenance, "ms-settings:windowsdefender")
        ]);

    public static IReadOnlyList<WindowsSettingsLink> All => Links;

    public static WindowsSettingsLink? FindById(string id) =>
        Links.FirstOrDefault(link => string.Equals(link.Id, id, StringComparison.Ordinal));
}
