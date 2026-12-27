using System;
using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace MV3Live
{
    // Host only inside Explorer's wallpaper plane. If the shell changes, keep
    // the tray controls alive and wait for a valid host instead of showing a
    // normal full-screen window. No changes to the system wallpaper or icons.
    internal sealed class Desktop : IDisposable
    {
        private const int Child = 0x40000000, Visible = 0x10000000, ClipChildren = 0x02000000;
        private const int ClipSiblings = 0x04000000, Disabled = 0x08000000;
        private const int NoActivate = 0x08000000, Layered = 0x80000, Transparent = 0x20;
        private const uint NoFocus = 0x10, NoZOrder = 0x4;
        private IntPtr parent, host, belowIcons, wallpaper;
        private HwndSource source;
        private bool shown;
        public Grid Canvas { get; private set; }
        public bool Raised => belowIcons != IntPtr.Zero;
        public bool Healthy => host != IntPtr.Zero && IsWindow(host) && IsWindow(parent)
            && GetParent(host) == parent && source != null && !source.IsDisposed
            && IsWindow(source.Handle) && GetParent(source.Handle) == host
            && (!Raised || (GetParent(belowIcons) == parent && GetParent(wallpaper) == parent));

        [StructLayout(LayoutKind.Sequential)]
        private struct Point { public int X, Y; }
        private delegate bool WindowCallback(IntPtr window, IntPtr state);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string className, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string title);
        [DllImport("user32.dll")]
        private static extern bool EnumWindows(WindowCallback callback, IntPtr state);
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr wParam,
            IntPtr lParam, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateWindowEx(int exStyle, string className, string title, int style,
            int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
        [DllImport("user32.dll")]
        private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, uint flags);
        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hwnd, int command);
        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y,
            int width, int height, uint flags);
        [DllImport("user32.dll")]
        private static extern bool DestroyWindow(IntPtr window);
        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr window);
        [DllImport("user32.dll")]
        private static extern IntPtr GetParent(IntPtr window);
        [DllImport("user32.dll")]
        private static extern bool ScreenToClient(IntPtr hwnd, ref Point point);
        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int metric);

        private static IntPtr FindChild(IntPtr hwnd, string cls) =>
            FindWindowEx(hwnd, IntPtr.Zero, cls, null);

        private bool Locate(IntPtr progman)
        {
            GetWindowThreadProcessId(progman, out uint explorer);
            if (explorer == 0) return false;
            // Newer Windows 11 desktops put both the icon plane and the static
            // wallpaper inside Progman. Our own layered child belongs between them.
            var icons = FindChild(progman, "SHELLDLL_DefView");
            var worker = FindChild(progman, "WorkerW");
            if (icons != IntPtr.Zero && worker != IntPtr.Zero)
            {
                parent = progman;
                belowIcons = icons;
                wallpaper = worker;
                return true;
            }
            // Legacy layout: the wallpaper plane is a top-level WorkerW sibling
            // behind the top-level icon host, in the same Explorer process.
            EnumWindows((top, unused) =>
            {
                if (FindChild(top, "SHELLDLL_DefView") == IntPtr.Zero) return true;
                GetWindowThreadProcessId(top, out uint owner);
                if (owner != explorer) return true;
                var sibling = top;
                while ((sibling = FindWindowEx(IntPtr.Zero, sibling, "WorkerW", null)) != IntPtr.Zero)
                {
                    GetWindowThreadProcessId(sibling, out uint workerOwner);
                    if (workerOwner == explorer && FindChild(sibling, "SHELLDLL_DefView") == IntPtr.Zero)
                    {
                        parent = sibling;
                        return false;
                    }
                }
                return true;
            }, IntPtr.Zero);
            return parent != IntPtr.Zero;
        }

        public bool Attach()
        {
            Dispose();
            var progman = FindWindow("Progman", null);
            if (progman == IntPtr.Zero) return false;
            if (!Locate(progman))
            {
                // Explorer's undocumented split-desktop request. Both messages
                // have a timeout, so an unresponsive shell cannot trap the tray.
                SendMessageTimeout(progman, 0x052C, new IntPtr(13), IntPtr.Zero, 2, 600, out _);
                SendMessageTimeout(progman, 0x052C, new IntPtr(13), new IntPtr(1), 2, 600, out _);
                if (!Locate(progman))
                {
                    SendMessageTimeout(progman, 0x052C, IntPtr.Zero, IntPtr.Zero, 2, 600, out _);
                    if (!Locate(progman)) return false;
                }
            }
            // A native wrapper allows the raised desktop to composite the WPF
            // child via constant alpha. The wrapper never accepts input or focus.
            int extended = NoActivate | Transparent | (Raised ? Layered : 0);
            host = CreateWindowEx(extended, "Static", "", Child | Disabled | ClipChildren | ClipSiblings,
                0, 0, 1, 1, parent, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (host == IntPtr.Zero || (Raised && !SetLayeredWindowAttributes(host, 0, 255, 2)))
            {
                Dispose();
                return false;
            }
            var options = new HwndSourceParameters("MV3 Live", 1, 1)
            {
                ParentWindow = host, WindowStyle = Child | Visible | ClipSiblings,
                ExtendedWindowStyle = NoActivate
            };
            source = new HwndSource(options);
            source.SizeToContent = System.Windows.SizeToContent.Manual;
            Canvas = new Grid { Background = Brushes.Black, ClipToBounds = true, IsHitTestVisible = false };
            source.RootVisual = Canvas;
            if (Fit()) return true;
            Dispose();
            return false;
        }

        public bool Fit()
        {
            if (!Healthy) return false;
            var origin = new Point();
            int width = GetSystemMetrics(0), height = GetSystemMetrics(1);
            if (width < 1 || height < 1 || !ScreenToClient(parent, ref origin)) return false;
            return SetWindowPos(host, belowIcons, origin.X, origin.Y, width, height, NoFocus) &&
                   SetWindowPos(source.Handle, IntPtr.Zero, 0, 0, width, height, NoFocus | NoZOrder);
        }

        public void Show(bool value)
        {
            if (!Healthy || shown == value) return;
            if (value && !Fit()) return;
            ShowWindow(host, value ? 4 : 0); // SW_SHOWNOACTIVATE / SW_HIDE
            shown = value;
        }

        public void Dispose()
        {
            if (source != null && !source.IsDisposed)
            {
                source.RootVisual = null;
                source.Dispose();
            }
            source = null;
            Canvas = null;
            if (host != IntPtr.Zero && IsWindow(host) && GetParent(host) == parent) DestroyWindow(host);
            host = parent = belowIcons = wallpaper = IntPtr.Zero;
            shown = false;
        }
    }
}
