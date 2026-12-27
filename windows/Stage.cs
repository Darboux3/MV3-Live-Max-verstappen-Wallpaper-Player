using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MV3Live
{
    // Keep a still under the video until the decoder has a frame. Only one
    // extra, paused player may be retained for a short transition.
    internal sealed class Stage : IDisposable
    {
        private sealed class Layer
        {
            internal readonly Grid Root = new Grid { ClipToBounds = true, IsHitTestVisible = false };
            internal readonly Image Poster = new Image { Stretch = Stretch.UniformToFill };
            internal readonly MediaElement Video = new MediaElement
            {
                LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual,
                Stretch = Stretch.UniformToFill, ScrubbingEnabled = true,
                IsMuted = true, Volume = 0, Opacity = 0
            };
            internal readonly Scene Scene;
            internal Layer(Scene scene)
            {
                Scene = scene;
                var bitmap = new BitmapImage();
                using (var stream = File.OpenRead(scene.Cover))
                {
                    bitmap.BeginInit();
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.StreamSource = stream;
                    bitmap.EndInit();
                }
                bitmap.Freeze();
                Poster.Source = bitmap;
                Root.Children.Add(Poster);
                Root.Children.Add(Video);
            }
        }

        private readonly Grid canvas;
        private readonly DispatcherTimer retire = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(940) };
        private readonly DispatcherTimer reveal = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        private readonly DispatcherTimer timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12) };
        private Layer active, outgoing;
        private bool playing, failed, slow, opened;
        public Scene Current => active?.Scene;
        public bool Opened => opened;
        public bool Ready => opened && !failed;
        public TimeSpan Position => active?.Video.Position ?? TimeSpan.Zero;
        public bool ValidMedia => Ready && active.Video.NaturalVideoWidth == 2560 &&
            active.Video.NaturalVideoHeight == 1664 && active.Video.NaturalDuration.HasTimeSpan &&
            Math.Abs(active.Video.NaturalDuration.TimeSpan.TotalSeconds - 24) < 0.01 && active.Video.IsMuted;
        public Action Ended;
        public Action<string> Error;

        public Stage(Grid canvas)
        {
            this.canvas = canvas;
            retire.Tick += (s, e) => ClearOld();
            timeout.Tick += (s, e) => Fail("视频打开超时，请检查媒体组件。");
            reveal.Tick += (s, e) =>
            {
                if (!Ready || !playing) { reveal.Stop(); return; }
                if (Position <= TimeSpan.Zero) return;
                reveal.Stop();
                timeout.Stop();
                active.Video.Opacity = 1;
                active.Poster.Source = null;
            };
        }

        public void Choose(Scene scene, bool run, bool half, bool animate)
        {
            if (Current == scene) { Playback(run, half); return; }
            var next = new Layer(scene);
            ClearOld();
            reveal.Stop();
            timeout.Stop();
            outgoing = active;
            if (outgoing != null)
            {
                Unhook(outgoing);
                outgoing.Video.Pause();
                outgoing.Root.BeginAnimation(UIElement.OpacityProperty, null);
            }
            active = next;
            playing = run;
            slow = half;
            failed = opened = false;
            canvas.Children.Add(active.Root);
            if (outgoing != null && animate && SystemParameters.ClientAreaAnimation)
            {
                var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(860))
                {
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
                    FillBehavior = FillBehavior.Stop
                };
                active.Root.BeginAnimation(UIElement.OpacityProperty, fade);
                retire.Start();
            }
            else ClearOld();

            var video = active.Video;
            video.MediaOpened += OnOpened;
            video.MediaEnded += OnEnded;
            video.MediaFailed += OnFailed;
            video.Source = new Uri(scene.Movie, UriKind.Absolute);
            ApplyPlayback();
        }

        private void OnOpened(object sender, RoutedEventArgs args)
        {
            if (active?.Video != sender || failed) return;
            opened = true;
            ApplyPlayback();
        }
        private void OnEnded(object sender, RoutedEventArgs args)
        {
            // Avoid destroying an element from inside its own media callback.
            canvas.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (active?.Video != sender || failed) return;
                active.Video.Position = TimeSpan.Zero;
                if (playing) Ended?.Invoke();
                if (active?.Video == sender) ApplyPlayback();
            }));
        }
        private void OnFailed(object sender, ExceptionRoutedEventArgs args)
        {
            if (active?.Video == sender) Fail("无法解码视频，请检查 Windows 媒体组件和完整的 Wallpapers 文件夹。");
        }
        private void Fail(string reason)
        {
            if (failed || active == null) return;
            failed = true;
            reveal.Stop();
            timeout.Stop();
            Unhook(active);
            // A decoder can also fail *after* it has displayed frames.
            if (active.Poster.Source == null && File.Exists(active.Scene.Cover))
                active.Poster.Source = new BitmapImage(new Uri(active.Scene.Cover));
            active.Video.Opacity = 0;
            active.Video.Close();
            Error?.Invoke(reason);
        }

        public void Playback(bool run, bool half)
        {
            if (active == null || failed || (playing == run && slow == half)) return;
            playing = run;
            slow = half;
            ApplyPlayback();
        }
        private void ApplyPlayback()
        {
            if (failed || active == null) return;
            if (playing)
            {
                active.Video.Play();
                active.Video.SpeedRatio = slow ? 0.5 : 1.0;
                if (active.Video.Opacity == 0)
                {
                    timeout.Start();
                    if (opened) reveal.Start();
                }
            }
            else
            {
                reveal.Stop();
                timeout.Stop();
                active.Video.Pause();
            }
        }
        private void Unhook(Layer layer)
        {
            layer.Video.MediaOpened -= OnOpened;
            layer.Video.MediaEnded -= OnEnded;
            layer.Video.MediaFailed -= OnFailed;
        }
        private void Remove(Layer layer)
        {
            if (layer == null) return;
            Unhook(layer);
            layer.Root.BeginAnimation(UIElement.OpacityProperty, null);
            layer.Video.Close();
            layer.Poster.Source = null;
            canvas.Children.Remove(layer.Root);
        }
        private void ClearOld()
        {
            retire.Stop();
            Remove(outgoing);
            outgoing = null;
        }
        public void Dispose()
        {
            timeout.Stop();
            reveal.Stop();
            ClearOld();
            Remove(active);
            active = null;
            Ended = null;
            Error = null;
        }
    }
}
