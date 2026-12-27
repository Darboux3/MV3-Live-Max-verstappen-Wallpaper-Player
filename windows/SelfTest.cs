using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;

namespace MV3Live
{
    // Optional Windows smoke test. Mount the real host without showing it or
    // writing preferences. Exercise the packaged decoder and all five clips.
    internal static class SelfTest
    {
        public static int Run(Application app)
        {
            using (var desktop = new Desktop())
            {
                Stage stage = null;
                var poll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
                var elapsed = new Stopwatch();
                int index = 0;
                bool stopped = false;
                void Finish(int code)
                {
                    if (stopped) return;
                    stopped = true;
                    poll.Stop();
                    stage?.Dispose();
                    desktop.Dispose();
                    app.Shutdown(code);
                }
                void Play()
                {
                    elapsed.Restart();
                    stage.Choose(Scene.All[index], true, index % 2 != 0, false);
                }
                app.Startup += (s, e) =>
                {
                    if (!desktop.Attach()) { Finish(3); return; }
                    stage = new Stage(desktop.Canvas);
                    stage.Error = reason => Finish(10 + index);
                    poll.Tick += (sender, args) =>
                    {
                        if (!desktop.Healthy) { Finish(3); return; }
                        if (elapsed.Elapsed.TotalSeconds > 15) { Finish(20 + index); return; }
                        if (!stage.Ready || stage.Position.TotalSeconds < 0.35) return;
                        if (!stage.ValidMedia) { Finish(30 + index); return; }
                        stage.Playback(false, false);
                        if (++index == Scene.All.Length) Finish(0);
                        else Play();
                    };
                    poll.Start();
                    Play();
                };
                return app.Run();
            }
        }
    }
}
