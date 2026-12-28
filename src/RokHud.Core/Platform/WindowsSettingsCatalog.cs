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
    Accessibility
}

/// <summary>
/// A curated, fixed Windows Settings destination. The URI is application-owned data,
/// never supplied as an arbitrary command by a user, manifest, or extension.
/// </summary>
public sealed record WindowsSettingsLink(
    string Id,
    string Title,
    string Description,
    WindowsSettingsCategory Category,
    string Uri,
    int MinimumBuild = 10240);

public static class WindowsSettingsCatalog
{
    private static readonly IReadOnlyList<WindowsSettingsLink> Links =
    [
        new("system-display", "Экран", "Разрешение, масштаб и несколько дисплеев.", WindowsSettingsCategory.System, "ms-settings:display"),
        new("system-sound", "Звук", "Устройства ввода и вывода звука.", WindowsSettingsCategory.System, "ms-settings:sound"),
        new("system-notifications", "Уведомления", "Управление уведомлениями приложений.", WindowsSettingsCategory.System, "ms-settings:notifications"),
        new("system-focus", "Фокусировка", "Режимы концентрации и уведомления.", WindowsSettingsCategory.System, "ms-settings:quiethours"),
        new("system-power", "Питание", "Параметры питания и режима энергопотребления.", WindowsSettingsCategory.System, "ms-settings:powersleep"),
        new("system-storage", "Память", "Диски, свободное место и временные файлы.", WindowsSettingsCategory.System, "ms-settings:storagesense"),
        new("system-about", "О системе", "Сведения об устройстве и Windows.", WindowsSettingsCategory.System, "ms-settings:about"),

        new("apps-installed", "Установленные приложения", "Просмотр и удаление приложений.", WindowsSettingsCategory.Apps, "ms-settings:appsfeatures"),
        new("apps-defaults", "Приложения по умолчанию", "Назначение приложений для типов файлов и ссылок.", WindowsSettingsCategory.Apps, "ms-settings:defaultapps"),
        new("apps-startup", "Автозагрузка", "Приложения, запускаемые вместе с Windows.", WindowsSettingsCategory.Apps, "ms-settings:startupapps"),
        new("apps-optional-features", "Дополнительные компоненты", "Управление компонентами Windows.", WindowsSettingsCategory.Apps, "ms-settings:optionalfeatures"),

        new("accounts-signin", "Варианты входа", "Параметры входа и блокировки устройства.", WindowsSettingsCategory.Accounts, "ms-settings:signinoptions"),
        new("accounts-other-users", "Другие пользователи", "Учетные записи на этом устройстве.", WindowsSettingsCategory.Accounts, "ms-settings:otherusers"),

        new("network-status", "Состояние сети", "Состояние подключения и диагностика.", WindowsSettingsCategory.Network, "ms-settings:network-status"),
        new("network-wifi", "Wi-Fi", "Беспроводные сети и известные подключения.", WindowsSettingsCategory.Network, "ms-settings:network-wifi"),
        new("network-ethernet", "Ethernet", "Проводное сетевое подключение.", WindowsSettingsCategory.Network, "ms-settings:network-ethernet"),
        new("network-vpn", "VPN", "VPN-подключения.", WindowsSettingsCategory.Network, "ms-settings:network-vpn"),
        new("network-proxy", "Прокси", "Параметры прокси-сервера.", WindowsSettingsCategory.Network, "ms-settings:network-proxy"),

        new("gaming-mode", "Игровой режим", "Настройки игрового режима Windows.", WindowsSettingsCategory.Gaming, "ms-settings:gaming-gamemode"),
        new("gaming-captures", "Запись игр", "Параметры записи и снимков экрана.", WindowsSettingsCategory.Gaming, "ms-settings:gaming-captures"),

        new("privacy-location", "Расположение", "Разрешения доступа к местоположению.", WindowsSettingsCategory.Privacy, "ms-settings:privacy-location"),
        new("privacy-camera", "Камера", "Разрешения доступа к камере.", WindowsSettingsCategory.Privacy, "ms-settings:privacy-webcam"),
        new("privacy-microphone", "Микрофон", "Разрешения доступа к микрофону.", WindowsSettingsCategory.Privacy, "ms-settings:privacy-microphone"),
        new("privacy-background-apps", "Фоновые приложения", "Разрешения фоновой активности, если поддерживаются сборкой.", WindowsSettingsCategory.Privacy, "ms-settings:privacy-backgroundapps"),

        new("maintenance-update", "Центр обновления Windows", "Обновления и история установки.", WindowsSettingsCategory.Maintenance, "ms-settings:windowsupdate"),
        new("maintenance-delivery", "Оптимизация доставки", "Параметры доставки обновлений.", WindowsSettingsCategory.Maintenance, "ms-settings:delivery-optimization"),
        new("maintenance-recovery", "Восстановление", "Средства восстановления Windows.", WindowsSettingsCategory.Maintenance, "ms-settings:recovery"),
        new("maintenance-troubleshoot", "Устранение неполадок", "Средства диагностики Windows.", WindowsSettingsCategory.Maintenance, "ms-settings:troubleshoot"),

        new("accessibility-visual-effects", "Визуальные эффекты", "Анимация и эффекты интерфейса; это системные параметры производительности и доступности.", WindowsSettingsCategory.Accessibility, "ms-settings:easeofaccess-visualeffects"),
        new("accessibility-display", "Специальные возможности: дисплей", "Параметры отображения и читаемости.", WindowsSettingsCategory.Accessibility, "ms-settings:easeofaccess-display")
    ];

    public static IReadOnlyList<WindowsSettingsLink> All => Links;

    public static WindowsSettingsLink? FindById(string id) =>
        Links.FirstOrDefault(link => string.Equals(link.Id, id, StringComparison.Ordinal));
}
