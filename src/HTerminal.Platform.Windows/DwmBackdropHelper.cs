// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using HTerminal.Core.Models;

namespace HTerminal.Platform.Windows;

/// <summary>
/// Applies Windows 11 DWM Mica/Acrylic, Rounded Corners, and Immersive Dark Mode
/// with strict runtime API checks and zero-crash graceful fallbacks.
/// </summary>
public static class DwmBackdropHelper
{
    public static bool ApplyWindowStyle(IntPtr hwnd, bool isDarkTheme, BackdropMaterial material)
    {
        if (hwnd == IntPtr.Zero || !OperatingSystem.IsWindows())
            return false;

        var caps = WindowsVersionCompatibility.Current;
        bool appliedAny = false;

        if (caps.SupportsImmersiveDarkMode)
        {
            int darkVal = isDarkTheme ? 1 : 0;
            int attr = caps.BuildNumber >= 19041
                ? NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE
                : NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE_PRE20H1;

            int hr = NativeMethods.DwmSetWindowAttribute(hwnd, attr, ref darkVal, sizeof(int));
            appliedAny |= hr == 0;
        }

        if (caps.SupportsRoundedCorners)
        {
            int corner = NativeMethods.DWMWCP_ROUND;
            int hr = NativeMethods.DwmSetWindowAttribute(
                hwnd,
                NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE,
                ref corner,
                sizeof(int));
            appliedAny |= hr == 0;
        }

        if (caps.SupportsSystemBackdropMica)
        {
            int backdropType = material switch
            {
                BackdropMaterial.Mica => NativeMethods.DWMSBT_MAINWINDOW,
                BackdropMaterial.MicaAlt => NativeMethods.DWMSBT_TABBEDWINDOW,
                BackdropMaterial.Acrylic => NativeMethods.DWMSBT_TRANSIENTWINDOW,
                _ => NativeMethods.DWMSBT_NONE
            };

            int hr = NativeMethods.DwmSetWindowAttribute(
                hwnd,
                NativeMethods.DWMWA_SYSTEMBACKDROP_TYPE,
                ref backdropType,
                sizeof(int));
            appliedAny |= hr == 0 && material != BackdropMaterial.None;
        }

        return appliedAny;
    }
}
