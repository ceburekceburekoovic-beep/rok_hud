using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace RokHud.Windows.Appearance;

public sealed class WallpaperProvider
{
    private const uint SpiGetDesktopWallpaper = 0x0073;
    private const uint SpiSetDesktopWallpaper = 0x0014;
    private const uint SpifUpdateIniFile = 0x01;
    private const uint SpifSendChange = 0x02;
    private const int WallpaperPathCapacity = 32_768;

    private static readonly HashSet<string> SupportedExtensions =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ".jpg", ".jpeg", ".png", ".bmp", ".tif", ".tiff"
        };

    public string? GetCurrentWallpaper()
    {
        var buffer = new StringBuilder(WallpaperPathCapacity);
        if (!SystemParametersInfo(
            SpiGetDesktopWallpaper,
            (uint)buffer.Capacity,
            buffer,
            0))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        var path = buffer.ToString();
        return string.IsNullOrWhiteSpace(path) ? null : path;
    }

    public void SetWallpaper(string imagePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(imagePath);

        var fullPath = Path.GetFullPath(imagePath);
        if (!File.Exists(fullPath))
            throw new FileNotFoundException("Файл изображения не найден.", fullPath);

        var extension = Path.GetExtension(fullPath);
        if (!SupportedExtensions.Contains(extension))
            throw new ArgumentException("Поддерживаются JPG, PNG, BMP и TIFF.", nameof(imagePath));

        if (!SystemParametersInfo(
            SpiSetDesktopWallpaper,
            0,
            fullPath,
            SpifUpdateIniFile | SpifSendChange))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
    }

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW",
        CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(
        uint action,
        uint parameter,
        StringBuilder value,
        uint flags);

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW",
        CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(
        uint action,
        uint parameter,
        string value,
        uint flags);
}
