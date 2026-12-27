using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace MV3Live
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            bool test = args.Contains("--self-test");
            try
            {
                var missing = Scene.All.FirstOrDefault(scene => !File.Exists(scene.Movie) || !File.Exists(scene.Cover));
                if (missing != null)
                {
                    if (!test) MessageBox.Show("缺少「" + missing.Title +
                        "」的资源。请先完整解压文件夹，保留 Covers 和 Wallpapers 两个子目录。",
                        "MV3 Live", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return 2;
                }
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                if (test) return SelfTest.Run(app);
                using (var single = new Mutex(true, @"Local\MV3Live.Wallpaper", out bool first))
                {
                    if (!first)
                    {
                        MessageBox.Show("MV3 Live 已在运行。请点击任务栏通知区域的 3 号图标。", "MV3 Live");
                        return 0;
                    }
                    System.Windows.Forms.Application.EnableVisualStyles();
                    using (var controller = new Controller(app))
                    {
                        app.Startup += (s, e) => controller.Start();
                        app.SessionEnding += (s, e) => controller.Dispose();
                        app.Exit += (s, e) => controller.Dispose();
                        return app.Run();
                    }
                }
            }
            catch (Exception error)
            {
                if (!test) MessageBox.Show("播放器无法启动或继续运行。\n" + error.Message,
                    "MV3 Live", MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
        }
    }

    internal sealed class Controller : IDisposable
    {
        private readonly Desktop desktop = new Desktop();
        private readonly string path = Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData), "MV3 Live", "settings.ini");
        private readonly DispatcherTimer check = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        private readonly DispatcherTimer timer = new DispatcherTimer();
        private readonly Stopwatch clock = new Stopwatch();
        private readonly Application app;
        private readonly Playlist list;
        private Tray tray;
        private Stage stage;
        private SystemWatch watch;
        private bool disposed, failed, warned, saveWarned, connecting;

        public Controller(Application app)
        {
            this.app = app;
            list = Playlist.Load(path);
            list.EnergySaver = SystemWatch.Saving;
            timer.Tick += (s, e) => { AccountTime(); Apply(); };
            check.Tick += (s, e) =>
            {
                if (disposed || connecting) return;
                CheckEnergy();
                if (!desktop.Healthy && !list.Suspended && !list.Locked && !list.DisplayOff) Connect();
            };
        }

        public void Start()
        {
            tray = new Tray(list, Edit, Connect, () => app.Shutdown());
            watch = new SystemWatch(
                value => Change(() => list.Locked = value),
                value => Change(() => list.Suspended = value),
                value => Change(() => list.DisplayOff = value),
                Connect, Resize, CheckEnergy);
            Connect();
            check.Start();
        }
        private void CheckEnergy()
        {
            bool saving = SystemWatch.Saving;
            if (list.EnergySaver != saving) Change(() => list.EnergySaver = saving);
        }
        private void Resize()
        {
            if (disposed) return;
            if (!desktop.Fit()) Connect();
        }

        private void Connect()
        {
            if (disposed || connecting) return;
            connecting = true;
            try
            {
                AccountTime();
                stage?.Dispose();
                stage = null;
                list.Connected = false;
                failed = false;
                try { list.Connected = desktop.Attach(); }
                catch (Exception ex) when (ex is InvalidOperationException ||
                    ex is System.ComponentModel.Win32Exception || ex is System.Runtime.InteropServices.COMException)
                {
                    desktop.Dispose();
                }
                if (list.Connected)
                {
                    warned = false;
                    stage = new Stage(desktop.Canvas);
                    stage.Ended = () =>
                    {
                        if (list.Ended()) Apply();
                    };
                    stage.Error = reason =>
                    {
                        failed = true;
                        timer.Stop();
                        clock.Reset();
                        tray.Update(true);
                        tray.Warn(reason + " 可在托盘菜单中重新连接桌面。");
                    };
                }
                else if (!warned)
                {
                    warned = true;
                    tray.Warn("暂未连接到 Windows 桌面。播放器会自动重试，也可从托盘菜单重新连接。");
                }
                Apply();
            }
            finally { connecting = false; }
        }

        // No periodic progress polling: a single timer counts only the remaining
        // active interval. Sleep, lock, hiding and power saving stop both clocks.
        private void AccountTime()
        {
            timer.Stop();
            if (clock.IsRunning) list.Tick(clock.Elapsed.TotalSeconds);
            clock.Reset();
        }
        private void Change(Action update)
        {
            if (disposed) return;
            AccountTime();
            update();
            Apply();
        }
        private void Edit(Action update)
        {
            Change(update);
            Save();
        }
        private void Apply()
        {
            if (disposed) return;
            if (stage != null && desktop.Healthy)
            {
                if (stage.Current != list.Current) failed = false;
                stage.Choose(list.Current, list.Running, list.Slow, list.Visible);
                desktop.Show(list.Visible);
            }
            if (list.Automatic && list.Interval > 0 && list.Running && !failed && desktop.Healthy)
            {
                timer.Interval = TimeSpan.FromSeconds(Math.Max(0.02, list.Interval - list.Elapsed));
                clock.Restart();
                timer.Start();
            }
            tray.Update(failed);
        }
        private void Save()
        {
            if (!list.Save(path) && !saveWarned)
            {
                tray?.Warn("暂时无法保存设置，本次播放不受影响。");
                saveWarned = true;
            }
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            check.Stop();
            timer.Stop();
            watch?.Dispose();
            stage?.Dispose();
            desktop.Dispose();
            if (tray != null) Save();
            tray?.Dispose();
        }
    }
}
