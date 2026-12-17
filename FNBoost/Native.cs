using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace FNBoost
{
    internal static class Native
    {
        private const uint SPI_SETMOUSE = 0x0004;
        private const uint SPIF_UPDATEINIFILE = 0x01;
        private const uint SPIF_SENDCHANGE = 0x02;
        private const int ENUM_CURRENT_SETTINGS = -1;
        private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SystemParametersInfo(uint action, uint param, int[] vparam, uint winIni);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion;
            public short dmDriverVersion;
            public short dmSize;
            public short dmDriverExtra;
            public int dmFields;
            public int dmPositionX;
            public int dmPositionY;
            public int dmDisplayOrientation;
            public int dmDisplayFixedOutput;
            public short dmColor;
            public short dmDuplex;
            public short dmYResolution;
            public short dmTTOption;
            public short dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel;
            public int dmPelsWidth;
            public int dmPelsHeight;
            public int dmDisplayFlags;
            public int dmDisplayFrequency;
            public int dmICMMethod;
            public int dmICMIntent;
            public int dmMediaType;
            public int dmDitherType;
            public int dmReserved1;
            public int dmReserved2;
            public int dmPanningWidth;
            public int dmPanningHeight;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool EnumDisplaySettings(string deviceName, int modeNum, ref DEVMODE devMode);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        /// <summary>Applies mouse acceleration values (threshold1, threshold2, speed) to the running session.</summary>
        public static void SetMouseAcceleration(int threshold1, int threshold2, int speed)
        {
            SystemParametersInfo(SPI_SETMOUSE, 0, new[] { threshold1, threshold2, speed }, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
        }

        /// <summary>Re-reads HKCU\Control Panel\Mouse and pushes it into the live session (used after a restore).</summary>
        public static void ApplyMouseFromRegistry()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Mouse"))
            {
                if (key == null) return;
                int t1 = ParseInt(key.GetValue("MouseThreshold1"), 6);
                int t2 = ParseInt(key.GetValue("MouseThreshold2"), 10);
                int speed = ParseInt(key.GetValue("MouseSpeed"), 1);
                SetMouseAcceleration(t1, t2, speed);
            }
        }

        private static int ParseInt(object value, int fallback)
        {
            return value != null && int.TryParse(value.ToString(), out int v) ? v : fallback;
        }

        /// <summary>Highest refresh rate among the connected monitors (0 if unknown).</summary>
        public static int GetMaxRefreshRate()
        {
            int best = 0;
            foreach (var screen in Screen.AllScreens)
            {
                var dm = new DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)) };
                if (EnumDisplaySettings(screen.DeviceName, ENUM_CURRENT_SETTINGS, ref dm))
                    best = Math.Max(best, dm.dmDisplayFrequency);
            }
            return best;
        }

        /// <summary>Full exe path of a process; works for protected game processes too.</summary>
        public static string GetProcessPath(int pid)
        {
            IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(1024);
                int size = sb.Capacity;
                return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : null;
            }
            finally
            {
                CloseHandle(h);
            }
        }

        public static void UseDarkTitleBar(IntPtr hwnd)
        {
            try
            {
                int on = 1;
                if (DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int)) != 0)
                    DwmSetWindowAttribute(hwnd, 19, ref on, sizeof(int)); // older Windows 10 builds
            }
            catch
            {
                // Not supported on this Windows build: keep the default title bar.
            }
        }

        public static bool IsLaptop()
        {
            try
            {
                return (SystemInformation.PowerStatus.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) == 0;
            }
            catch
            {
                return false;
            }
        }
    }
}
