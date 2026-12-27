using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MV3Live
{
    internal sealed class Tray : IDisposable
    {
        private readonly Playlist list;
        private readonly ContextMenuStrip menu = new ContextMenuStrip { ShowCheckMargin = true };
        private readonly NotifyIcon icon;
        private readonly Icon artwork;
        private readonly ToolStripMenuItem title, auto, timing, pause, hide, slow, saver, all;
        private readonly Dictionary<Scene, ToolStripMenuItem> fixedRows = new Dictionary<Scene, ToolStripMenuItem>();
        private readonly Dictionary<Scene, ToolStripMenuItem> includes = new Dictionary<Scene, ToolStripMenuItem>();
        private readonly Dictionary<int, ToolStripMenuItem> intervals = new Dictionary<int, ToolStripMenuItem>();
        private bool failed;

        private static ToolStripMenuItem Row(ToolStripItemCollection items, string text, Action click = null)
        {
            var item = new ToolStripMenuItem(text);
            if (click != null) item.Click += (s, e) => click();
            items.Add(item);
            return item;
        }
        private static Bitmap Thumbnail(Scene scene)
        {
            float scale;
            using (var screen = Graphics.FromHwnd(IntPtr.Zero)) scale = screen.DpiX / 96f;
            int width = (int)Math.Round(58 * scale);
            int height = (int)Math.Round(width * 0.65);
            var frame = new Bitmap(width, height);
            using (var source = Image.FromFile(scene.Cover))
            using (var graphics = Graphics.FromImage(frame))
            {
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.DrawImage(source, 0, 0, width, height);
            }
            return frame;
        }
        public Tray(Playlist list, Action<Action> edit, Action reconnect, Action exit)
        {
            this.list = list;
            var items = menu.Items;
            title = Row(items, "MV3 Live");
            title.Enabled = false;
            auto = Row(items, "自动轮播", () => edit(() => list.Cycle(!list.Automatic)));
            timing = Row(items, "轮播设置");
            var options = timing.DropDownItems;
            Row(options, "切换间隔").Enabled = false;
            foreach (int seconds in Playlist.Intervals)
                intervals[seconds] = Row(options, "", () => edit(() => list.SetInterval(seconds)));
            options.Add(new ToolStripSeparator());
            Row(options, "参与轮播的壁纸 · 至少两张").Enabled = false;
            foreach (var scene in Scene.All)
                includes[scene] = Row(options, scene.Title, () => edit(() => list.Toggle(scene)));
            all = Row(options, "全部加入轮播", () => edit(list.IncludeAll));
            Row(items, "下一张壁纸", () => edit(() => list.Next(true)));
            items.Add(new ToolStripSeparator());
            Row(items, "点选一张，固定循环").Enabled = false;
            foreach (var scene in Scene.All)
            {
                var item = Row(items, scene.Title, () => edit(() => list.Fix(scene)));
                item.ImageScaling = ToolStripItemImageScaling.None;
                item.Image = Thumbnail(scene);
                item.Padding = new Padding(0, 2, 0, 2);
                fixedRows[scene] = item;
            }
            items.Add(new ToolStripSeparator());
            pause = Row(items, "", () => edit(() =>
            {
                list.Paused = !list.Paused;
                if (!list.Paused) list.Hidden = false;
            }));
            slow = Row(items, "半速播放", () => edit(() => list.Slow = !list.Slow));
            saver = Row(items, "", () => edit(() => list.RespectSaver = !list.RespectSaver));
            hide = Row(items, "", () => edit(() => list.Hidden = !list.Hidden));
            Row(items, "重新连接桌面", reconnect);
            items.Add(new ToolStripSeparator());
            Row(items, "退出并恢复原桌面", exit);
            menu.Opening += (s, e) => Update(failed);

            artwork = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            icon = new NotifyIcon { Icon = artwork ?? SystemIcons.Application,
                Text = "MV3 Live", ContextMenuStrip = menu, Visible = true };
            icon.MouseClick += (s, e) =>
            {
                if (e.Button == MouseButtons.Left) menu.Show(Cursor.Position);
            };
            Update(false);
        }
        public void Update(bool error)
        {
            failed = error;
            string state = !list.Connected ? "等待桌面" : error ? "静态预览" :
                list.Hidden ? "已隐藏" : list.Paused ? "已暂停" : list.OnHold ? "节能暂停" :
                list.Automatic ? "自动轮播" : "单张循环";
            icon.Text = title.Text = "MV3 Live  ·  " + list.Current.Title + "  ·  " + state;
            auto.Checked = list.Automatic;
            foreach (var pair in intervals)
            {
                pair.Value.Checked = pair.Key == list.Interval;
                pair.Value.Text = pair.Key == 0 ? "每段播完切换（" + (list.Slow ? "48" : "24") + " 秒）" :
                    pair.Key == 3600 ? "每小时" : "每 " + pair.Key / 60 + " 分钟";
            }
            timing.Text = "轮播设置  ·  " + intervals[list.Interval].Text;
            foreach (var scene in Scene.All)
            {
                bool current = scene == list.Current;
                var row = fixedRows[scene];
                row.Checked = current;
                row.Text = scene.Title + (current && list.Automatic ? "  ·  当前" : "");
                includes[scene].Checked = list.Includes(scene);
                includes[scene].Enabled = !list.Includes(scene) || list.Count > 2;
            }
            all.Enabled = list.Count < Scene.All.Length;
            pause.Text = list.Paused ? "继续播放" : "暂停播放";
            hide.Text = list.Hidden ? "显示动态壁纸" : "暂时隐藏壁纸";
            slow.Checked = list.Slow;
            saver.Checked = list.RespectSaver;
            saver.Text = list.OnHold ? "节能模式下暂停（生效中）" : "节能模式下暂停";
        }
        public void Warn(string message) => icon.ShowBalloonTip(6500, "MV3 Live", message, ToolTipIcon.Warning);
        public void Dispose()
        {
            icon.Visible = false;
            icon.Dispose();
            artwork?.Dispose();
            foreach (var row in fixedRows.Values) row.Image?.Dispose();
            menu.Dispose();
        }
    }
}
