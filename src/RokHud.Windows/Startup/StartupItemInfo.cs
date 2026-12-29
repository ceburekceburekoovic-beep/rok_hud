namespace RokHud.Windows.Startup;

public sealed record StartupItemInfo(
    string Name,
    string Command,
    bool IsEnabled)
{
    public string State => IsEnabled ? "Включена" : "Отключена";
}