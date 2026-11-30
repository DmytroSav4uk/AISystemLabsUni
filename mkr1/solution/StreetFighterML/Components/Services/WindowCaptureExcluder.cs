#if WINDOWS
using System.Runtime.InteropServices;
using WinRT.Interop;
using MauiWindow = Microsoft.Maui.Controls.Window;
using WinUiWindow = Microsoft.UI.Xaml.Window;

namespace StreetFighterML.Views;

internal static class WindowCaptureExcluder
{
    
    private const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

    public static void ExcludeFromScreenCapture(MauiWindow mauiWindow)
    {
        if (mauiWindow?.Handler?.PlatformView is WinUiWindow nativeWindow)
        {
            IntPtr hwnd = WindowNative.GetWindowHandle(nativeWindow);
            if (hwnd != IntPtr.Zero)
            {
                SetWindowDisplayAffinity(hwnd, WDA_EXCLUDEFROMCAPTURE);
            }
        }
    }
}
#endif