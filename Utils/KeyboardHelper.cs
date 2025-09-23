using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

public static class KeyboardHelper
{
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    public static void ShowTouchKeyboard()
    {
        string tabTipPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles),
            @"Microsoft Shared\ink\TabTip.exe");

        // Nếu đã mở
        Process? existing = Process.GetProcessesByName("TabTip").FirstOrDefault();
        if (existing != null)
        {
            SetForegroundWindow(existing.MainWindowHandle);
            return;
        }

        // Mở mới
        ProcessStartInfo startInfo = new()
        {
            FileName = tabTipPath,
            UseShellExecute = true
        };

        try
        {
            Process.Start(startInfo);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Không mở được bàn phím ảo: {ex.Message}");
        }
    }
}
