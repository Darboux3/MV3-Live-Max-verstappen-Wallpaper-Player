using System;
using System.IO;
using System.Linq;
using MV3Live;

internal static class PlaylistTests
{
    private static int checks;
    private static void Expect(bool ok, string name)
    {
        if (!ok) throw new InvalidOperationException("FAILED: " + name);
        checks++;
        Console.WriteLine("PASS " + name);
    }

    private static void Main(string[] args)
    {
        var p = new Playlist { Connected = true };
        var scenes = Scene.All;
        Expect(p.Automatic && p.Count == 5 && p.Running && p.Interval == 0, "default playlist");
        for (int i = 0; i < scenes.Length; i++)
        {
            Expect(p.Current == scenes[i] && p.Ended(), "advance from " + scenes[i].Title);
        }
        Expect(p.Current == scenes[0], "wrap to first");
        foreach (var scene in scenes)
        {
            p.Fix(scene);
            Expect(!p.Automatic && !p.Ended() && !p.Tick(3600) && p.Current == scene,
                "indefinite loop for " + scene.Title);
        }
        p.Hidden = true;
        p.Next(true);
        Expect(!p.Automatic && !p.Hidden && p.Current == scenes[0], "manual next preserves fixed mode");
        p.Cycle(true);
        p.Toggle(scenes[0]); p.Toggle(scenes[2]); p.Toggle(scenes[3]); p.Toggle(scenes[1]);
        Expect(p.Count == 2 && p.Current == scenes[1], "skip removed scene and enforce minimum");
        Expect(p.Ended() && p.Current == scenes[4], "filtered next");
        Expect(p.Ended() && p.Current == scenes[1], "filtered wrap");
        p.Fix(scenes[2]);
        Expect(p.Current == scenes[2] && !p.Includes(scenes[2]), "pin outside playlist");
        p.SetInterval(60);
        Expect(p.Current == scenes[4] && p.Automatic && !p.Ended(), "timed mode repairs selection");
        Expect(!p.Tick(27.25), "timer starts");
        Action<bool>[] holds = {
            value => p.Hidden = value, value => p.Locked = value,
            value => p.Suspended = value, value => p.DisplayOff = value,
            value => p.Paused = value, value => p.EnergySaver = value,
            value => p.Connected = !value
        };
        foreach (var hold in holds)
        {
            hold(true);
            Expect(!p.Running && !p.Tick(90) && !p.Ended() && p.Elapsed == 27.25, "suspend active time");
            hold(false);
        }
        p.EnergySaver = true;
        p.RespectSaver = false;
        p.Slow = true;
        Expect(p.Running && !p.Tick(32.5) && p.Tick(0.25) && p.Current == scenes[1],
            "resume remaining time at half speed with saver disabled");
        Expect(!p.Tick(double.NaN) && !p.Tick(double.PositiveInfinity) && !p.Tick(-2) && p.Elapsed == 0,
            "reject invalid deltas");
        p.Paused = true;
        p.Hidden = true;
        var recovered = Playlist.Parse(p.Serialize().Split('\n'));
        Expect(recovered.Serialize() == p.Serialize() && !recovered.Paused && !recovered.Hidden,
            "persist choices, clear transient states");
        var bad = Playlist.Parse(new[] { "theme=../", "seconds=-1", "list=studio,studio,invalid", "slow=foo", "" });
        Expect(bad.Current == scenes[0] && bad.Count == 5 && bad.Interval == 0 && !bad.Slow,
            "repair unknown themes, invalid delays and corrupt list");
        foreach (int interval in Playlist.Intervals.Skip(1))
        {
            recovered.Connected = true;
            recovered.SetInterval(interval);
            Expect(!recovered.Tick(interval - 0.5) && !recovered.Ended() && recovered.Tick(0.5),
                "exact interval " + interval);
        }
        string dir = Path.Combine(Path.GetTempPath(), "mv3-test-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(dir, "settings.ini");
        try
        {
            Expect(p.Save(file) && Playlist.Load(file).Serialize() == p.Serialize(), "first save");
            p.IncludeAll();
            p.Fix(scenes[4]);
            Expect(p.Save(file) && Playlist.Load(file).Serialize() == p.Serialize(), "replace saved settings");
            File.WriteAllText(file, new string('0', 8192));
            Expect(Playlist.Load(file).Automatic, "bound settings size");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
        Console.WriteLine("All " + checks + " playlist checks passed.");
        if (args.Contains("--windows")) Packages.Verify(Directory.GetCurrentDirectory(), false);
        if (args.Contains("--mac")) Packages.Verify(Directory.GetCurrentDirectory(), true);
    }
}
