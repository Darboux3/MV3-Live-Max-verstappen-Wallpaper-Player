using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace MV3Live
{
    internal sealed class Scene
    {
        public readonly string Id, Title;
        private Scene(string id, string title) { Id = id; Title = title; }
        public static readonly Scene[] All =
        {
            new Scene("day", "银蓝晨光"), new Scene("night", "午夜蓝调"),
            new Scene("suzuka", "铃鹿春日"), new Scene("studio", "展厅掠影"),
            new Scene("rb22", "红胎风洞")
        };
        public string Movie => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Wallpapers", Id + ".mp4");
        public string Cover => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Covers", Id + ".jpg");
    }

    // All time values are *active* seconds, independent of decoder speed.
    // Only user choices are persisted. Lock, sleep, visibility and pause are transient.
    internal sealed class Playlist
    {
        public static readonly int[] Intervals = { 0, 60, 300, 900, 1800, 3600 };
        private readonly HashSet<Scene> included = new HashSet<Scene>(Scene.All);
        public Scene Current { get; private set; } = Scene.All[0];
        public bool Automatic { get; private set; } = true;
        public int Interval { get; private set; }
        public double Elapsed { get; private set; }
        public bool Slow { get; set; }
        public bool RespectSaver { get; set; } = true;
        public bool Paused { get; set; }
        public bool Hidden { get; set; }
        public bool Locked { get; set; }
        public bool Suspended { get; set; }
        public bool DisplayOff { get; set; }
        public bool EnergySaver { get; set; }
        public bool Connected { get; set; }
        public bool OnHold => EnergySaver && RespectSaver;
        public bool Visible => Connected && !Hidden && !Locked && !Suspended && !DisplayOff;
        public bool Running => Visible && !Paused && !OnHold;
        public int Count => included.Count;
        public bool Includes(Scene scene) => included.Contains(scene);

        private void Repair()
        {
            if (Count < 2) IncludeAll();
            if (Automatic && !Includes(Current)) Next();
        }
        public void Fix(Scene scene)
        {
            if (!Scene.All.Contains(scene)) throw new ArgumentException(nameof(scene));
            Current = scene;
            Automatic = false;
            Hidden = false;
            Elapsed = 0;
        }
        public void Cycle(bool value)
        {
            Automatic = value;
            Hidden = false;
            Elapsed = 0;
            Repair();
        }
        public void SetInterval(int seconds)
        {
            if (!Intervals.Contains(seconds)) throw new ArgumentOutOfRangeException(nameof(seconds));
            Interval = seconds;
            Cycle(true);
        }
        public void Toggle(Scene scene)
        {
            if (!Scene.All.Contains(scene)) throw new ArgumentException(nameof(scene));
            if (!Includes(scene)) included.Add(scene);
            else if (Count > 2) included.Remove(scene);
            Repair();
        }
        public void IncludeAll() => included.UnionWith(Scene.All);
        public void Next(bool manual = false)
        {
            if (manual) Hidden = false;
            int current = Array.IndexOf(Scene.All, Current);
            for (int step = 1; step <= Scene.All.Length; step++)
            {
                var candidate = Scene.All[(current + step) % Scene.All.Length];
                if (!Automatic || Includes(candidate))
                {
                    Current = candidate;
                    Elapsed = 0;
                    return;
                }
            }
        }
        public bool Ended()
        {
            if (!Running || !Automatic || Interval != 0) return false;
            Next();
            return true;
        }
        public bool Tick(double activeSeconds)
        {
            if (!Running || !Automatic || Interval == 0 ||
                !(activeSeconds > 0) || double.IsInfinity(activeSeconds)) return false;
            Elapsed += activeSeconds;
            if (Elapsed < Interval) return false;
            Next();
            return true;
        }

        public string Serialize()
        {
            return string.Join(Environment.NewLine, new[]
            {
                "theme=" + Current.Id, "cycle=" + Automatic,
                "seconds=" + Interval.ToString(CultureInfo.InvariantCulture),
                "list=" + string.Join(",", Scene.All.Where(Includes).Select(s => s.Id)),
                "slow=" + Slow, "saver=" + RespectSaver, ""
            });
        }
        public static Playlist Parse(IEnumerable<string> lines)
        {
            var result = new Playlist();
            foreach (var line in lines)
            {
                int sep = line.IndexOf('=');
                if (sep < 1) continue;
                string value = line.Substring(sep + 1).Trim();
                bool flag;
                switch (line.Substring(0, sep).Trim())
                {
                    case "theme":
                        result.Current = Scene.All.FirstOrDefault(s => s.Id == value) ?? Scene.All[0];
                        break;
                    case "cycle":
                        if (bool.TryParse(value, out flag)) result.Automatic = flag;
                        break;
                    case "seconds":
                        if (int.TryParse(value, out var seconds) && Intervals.Contains(seconds))
                            result.Interval = seconds;
                        break;
                    case "list":
                        result.included.Clear();
                        var names = value.Split(',');
                        result.included.UnionWith(Scene.All.Where(s => names.Contains(s.Id)));
                        break;
                    case "slow":
                        if (bool.TryParse(value, out flag)) result.Slow = flag;
                        break;
                    case "saver":
                        if (bool.TryParse(value, out flag)) result.RespectSaver = flag;
                        break;
                }
            }
            result.Repair();
            return result;
        }
        public static Playlist Load(string path)
        {
            try
            {
                if (File.Exists(path) && new FileInfo(path).Length < 4096)
                    return Parse(File.ReadAllLines(path));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return new Playlist();
        }
        public bool Save(string path)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string temp = path + ".tmp";
                File.WriteAllText(temp, Serialize(), new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
    }
}
