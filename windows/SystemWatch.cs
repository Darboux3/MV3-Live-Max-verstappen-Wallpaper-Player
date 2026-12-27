using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;

namespace MV3Live
{
    // A non-visible top-level message sink receives display power and Explorer
    // notifications even when the wallpaper window is hidden or being rebuilt.
    internal sealed class SystemWatch : IDisposable
    {
        private static readonly Guid DisplayState = new Guid("6fe69556-704a-47a0-8f24-c28d936fda47");
        private readonly HwndSource messages;
        private readonly IntPtr powerToken;
        private readonly uint taskbar;
        private readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
        private readonly Action<bool> session, suspension, display;
        private readonly Action reconnect, resize, energy;
        private bool disposed;

        [StructLayout(LayoutKind.Sequential)]
        private struct PowerStatus
        {
            public byte AC, BatteryFlags, BatteryPercent, Saver;
            public uint Remaining, Full;
        }
        [DllImport("kernel32.dll")]
        private static extern bool GetSystemPowerStatus(out PowerStatus data);
        [DllImport("user32.dll")]
        private static extern IntPtr RegisterPowerSettingNotification(IntPtr hwnd, ref Guid setting, uint flags);
        [DllImport("user32.dll")]
        private static extern bool UnregisterPowerSettingNotification(IntPtr handle);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern uint RegisterWindowMessage(string name);

        public static bool Saving => GetSystemPowerStatus(out var status) && status.Saver == 1;

        public SystemWatch(Action<bool> session, Action<bool> suspension, Action<bool> display,
            Action reconnect, Action resize, Action energy)
        {
            this.session = session;
            this.suspension = suspension;
            this.display = display;
            this.reconnect = reconnect;
            this.resize = resize;
            this.energy = energy;
            taskbar = RegisterWindowMessage("TaskbarCreated");
            var options = new HwndSourceParameters("MV3 Live Events", 0, 0)
            {
                WindowStyle = 0, ExtendedWindowStyle = 0x08000080
            };
            messages = new HwndSource(options);
            messages.AddHook(Receive);
            Guid key = DisplayState;
            powerToken = RegisterPowerSettingNotification(messages.Handle, ref key, 0);
            SystemEvents.SessionSwitch += SessionChanged;
            SystemEvents.PowerModeChanged += PowerChanged;
        }
        private void Post(Action action)
        {
            if (disposed || dispatcher.HasShutdownStarted) return;
            dispatcher.BeginInvoke(new Action(() => { if (!disposed) action(); }));
        }
        private IntPtr Receive(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == 0x007E) Post(resize); // WM_DISPLAYCHANGE
            if (taskbar != 0 && msg == taskbar) Post(reconnect);
            if (msg == 0x0218 && wParam.ToInt64() == 0x8013 && lParam != IntPtr.Zero &&
                Marshal.PtrToStructure<Guid>(lParam) == DisplayState && Marshal.ReadInt32(lParam, 16) == 4)
            {
                bool off = Marshal.ReadInt32(lParam, 20) == 0;
                Post(() => display(off));
            }
            return IntPtr.Zero;
        }
        private void SessionChanged(object sender, SessionSwitchEventArgs args)
        {
            switch (args.Reason)
            {
                case SessionSwitchReason.SessionLock:
                case SessionSwitchReason.ConsoleDisconnect:
                case SessionSwitchReason.RemoteDisconnect:
                    Post(() => session(true)); break;
                case SessionSwitchReason.SessionUnlock:
                case SessionSwitchReason.ConsoleConnect:
                case SessionSwitchReason.RemoteConnect:
                    Post(() => session(false)); break;
            }
        }
        private void PowerChanged(object sender, PowerModeChangedEventArgs args)
        {
            if (args.Mode == PowerModes.Suspend) Post(() => suspension(true));
            if (args.Mode == PowerModes.Resume) Post(() => suspension(false));
            Post(energy);
        }
        public void Dispose()
        {
            disposed = true;
            SystemEvents.SessionSwitch -= SessionChanged;
            SystemEvents.PowerModeChanged -= PowerChanged;
            if (powerToken != IntPtr.Zero) UnregisterPowerSettingNotification(powerToken);
            messages.RemoveHook(Receive);
            messages.Dispose();
        }
    }
}
