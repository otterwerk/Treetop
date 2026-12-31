using System.Globalization;

namespace OtterKit;

/// <summary>Something that flies by. <paramref name="Along"/> runs from 0 to 1 across the scene.</summary>
public readonly record struct Visitor(double Along, bool WingsUp, double Height);

/// <summary>A pose, and how high he is above the ground: 0 to 1.</summary>
public readonly record struct Act(string Pose, double Up = 0);

public enum SmallWin { Goal, BackInPlus }

public enum DayOff { Vacation, Sick, Rest }

/// <summary>What an otter does and when. It gives names of poses for a moment in ms and knows nothing of screens or windows.</summary>
public static class Moves
{
    private static readonly Dictionary<string, (string Pose, int Ms)[]> _moves = new()
    {
        ["look"] = [("lookl", 900), ("sit", 260), ("lookr", 1000)],
        ["up"] = [("lookup", 1300)],
        ["blink2"] = [("blink", 140), ("sit", 160), ("blink", 140)],
        ["tail"] = [("tail", 200), ("sit", 180), ("tail", 200), ("sit", 180), ("tail", 260)],
        ["ear"] = [("ear", 140), ("sit", 120), ("ear", 140)],
        ["scratch"] = [("scratch0", 150), ("scratch1", 150), ("scratch0", 150), ("scratch1", 150), ("scratch0", 150), ("scratch1", 150)],
        ["yawn"] = [("blink", 280), ("yawn", 1100), ("blink", 260)],
        ["giggle"] = [("happy", 150), ("laugh", 150), ("happy", 150), ("laugh", 150), ("happy", 150), ("laugh", 150), ("happy", 300)],
        ["nod"] = [("lookd", 170), ("sit", 170), ("lookd", 170), ("sit", 170), ("lookd", 170)],
        ["sip"] = [("cup", 250), ("sip", 900), ("cup", 450)],
        ["left"] = [("lookl", 1100)], ["right"] = [("lookr", 1100)], ["down"] = [("lookd", 900)], ["above"] = [("lookup", 900)],
        ["hello"] = [("wave", 1300)],
    };

    private static readonly string[] _order = ["look", "tail", "up", "ear", "look", "scratch", "blink2", "tail", "yawn"], _late = ["yawn", "look", "yawn", "tail", "scratch"];

    /// <summary>The pose at <paramref name="ms"/> into a move, or null once it is over.</summary>
    public static string? During(string move, long ms)
    {
        if (ms < 0)
            return null;
        foreach (var (pose, time) in _moves[move])
        {
            if (ms < time)
                return pose;
            ms -= time;
        }
        return null;
    }

    /// <summary>Nobody needs him: he breathes slowly, blinks, and every five seconds or so does one small thing.</summary>
    public static string Idle(long ms, bool late = false)
    {
        var list = late ? _late : _order;
        var (slot, at) = (ms / 5400, ms % 5400);
        if (at > 2600 && During(list[(slot * 5 + (slot >> 2)) % list.Length], at - 2600) is { } pose)
            return pose;
        return at < 150 ? "blink" : ms % 2700 > 1700 ? "breath" : "sit";
    }

    public static string Asleep(long ms) => ms % 4800 < 2400 ? "sleep" : "sleep1";

    public static string Drinking(long ms) => ms % 5000 > 3200 ? During("sip", ms % 5000 - 3200) ?? "cup" : "cup";

    /// <summary>Now and then something passes by: a butterfly by day, a firefly in the evening. <paramref name="step"/> is how often it moves, in ms.</summary>
    public static Visitor? Passing(long ms, int step = 240)
    {
        var at = (ms + 13000) % 31000 / step * step;
        return at < 5600 ? new Visitor(at / 5600.0, at / 240 % 2 == 1, Math.Sin(at / 420.0) * 5) : null;
    }

    private static readonly (int X, int Y)[] _wings = [(-3, -2), (-2, -2), (2, -2), (3, -2), (-3, -1), (-2, -1), (-1, -1), (1, -1), (2, -1), (3, -1), (-2, 0), (-1, 0), (1, 0), (2, 0), (-2, 1), (2, 1)],
        _folded = [(-1, -3), (1, -3), (-1, -2), (1, -2), (-1, -1), (1, -1), (-1, 0), (1, 0)];

    /// <summary>Draws what flies by; returns where it is.</summary>
    public static int Draw(PixelSheet on, Visitor visitor, int y, bool evening)
    {
        var (x, top) = ((int)Math.Round(-4 + (on.Width + 8) * visitor.Along), (int)Math.Round(y + visitor.Height));
        if (evening)
        {
            if (visitor.WingsUp)
                foreach (var (i, j) in new[] { (0, -1), (-1, 0), (1, 0), (0, 1) })
                    on.Dot(x + i, top + j, 0x8CFFE26E);
            on.Dot(x, top, 0xFFFFF3A8);
            return x;
        }
        foreach (var (i, j) in visitor.WingsUp ? _wings : _folded)
            on.Dot(x + i, top + j, j < -1 ? 0xFFFFB03A : 0xFFFFFFFF);
        on.Dot(x, top - 1, 0xFF16333C);
        on.Dot(x, top, 0xFF16333C);
        return x;
    }

    /// <summary>The pose that looks at something <paramref name="dx"/> of his pixels to the right.</summary>
    public static string Toward(double dx) => dx < -7 ? "lookl" : dx > 7 ? "lookr" : "lookup";

    // ---- looking at something that moves ----

    /// <summary>The pose with the head turned by so many pixels and the eyes by so many. The eyes get there first.</summary>
    public static string LookAt(int headX, int headY, int eyesX, int eyesY, bool shut) =>
        string.Create(CultureInfo.InvariantCulture, $"@{headX},{headY},{eyesX},{eyesY},{(shut ? 1 : 0)}");

    /// <summary>From a distance in his own pixels to a direction, each from -1 to 1.</summary>
    public static (double X, double Y) Aim(double dx, double dy) => (Math.Tanh(dx / 50), Math.Tanh(dy / 38));

    /// <summary>Where an idle glance goes, for <see cref="Gaze"/>; null for poses that aren't one.</summary>
    public static (double X, double Y)? Glance(string pose) => pose switch { "lookl" => (-0.75, 0), "lookr" => (0.75, 0), "lookup" => (0, -0.9), _ => null };

    // ---- wins and days off ----

    private const int HopMs = 520;

    /// <summary>How high he is in one jump, from 0 to 1. He crouches a moment before each.</summary>
    public static double Hop(long ms)
    {
        var part = ms % HopMs / (double)HopMs;
        return ms < 0 || part is < 0.16 or > 0.9 ? 0 : Math.Sin(Math.PI * (part - 0.16) / 0.74);
    }

    /// <summary>Jumps with his arms up, so many times. Without jumps he only cheers for as long.</summary>
    public static Act? Cheer(long ms, int times = 4, bool jumps = true)
    {
        if (ms < 0 || ms >= times * HopMs)
            return null;
        var up = jumps ? Hop(ms) : 0;
        return new(up > 0 ? "cheer2" : "cheer", up);
    }

    /// <summary>A small win during the day, or null once it is over.</summary>
    public static Act? Win(SmallWin win, long ms, bool jumps = true)
    {
        if (ms is < 0 or > WinMs)
            return null;
        if (win == SmallWin.Goal)
            return Cheer(ms, 4, jumps) ?? new(ms % 700 < 450 ? "cheer" : "happy");
        return new(ms >= 2700 ? "wave" : ms / 190 % 2 == 1 ? "laugh" : "happy");
    }

    /// <summary>How long he is busy with a small win.</summary>
    public const int WinMs = 3300;

    /// <summary>After a long day: a stretch, a yawn, and he is happy that you are both done. Then he has a cup.</summary>
    public static string Stretch(long ms) => ms switch { < 500 => "sit", < 800 => "blink", < 2700 => "stretch", < 3500 => "stretch2", < 5200 => "happy", _ => Drinking(ms) };

    public static string Waving(long ms) => ms % 1400 < 1000 ? "wave" : "happy";

    public static string Walking(long ms) => ms / 130 % 2 == 0 ? "walk0" : "walk1";

    /// <summary>He brings a parcel. When it is ready he is glad.</summary>
    public static string Bringing(long ms, bool glad = false) => ms % 3900 < 150 ? "parcel2" : glad && ms % 3900 < 2400 ? "parcel3" : ms % 2700 > 1700 ? "parcel1" : "parcel";

    /// <summary>What he does on a day off, and what he wears.</summary>
    public static (string Pose, string? Hat) Off(DayOff day, long ms) => day switch
    {
        DayOff.Vacation => (ms % 5000 < 3000 ? "juice2" : "juice", Otter.SunHat),
        DayOff.Sick => (ms % 5000 > 3300 ? "tea2" : "tea", null),
        _ => (Asleep(ms), null),
    };

    /// <summary>Steam over the cup he holds in front of him. The point is the middle of the cup's rim.</summary>
    public static void Steam(PixelSheet on, long ms, int x, int y)
    {
        for (var i = 0; i < 3; i++)
        {
            var part = (ms / 1900.0 + i / 3.0) % 1;
            on.Fill(x + (i - 1) * 3 + (int)Math.Round(Math.Sin(part * 7 + i) * 2), y - (int)Math.Round(part * 9), 1, 2, (uint)(190 * (1 - part)) << 24 | 0xFFFFFF);
        }
    }

    /// <summary>Small crosses that fly up around him: like suns for a goal, green for the balance.</summary>
    public static void Sparkle(PixelSheet on, SmallWin win, long ms, int x, int y)
    {
        for (var i = 0; i < 7; i++)
        {
            var part = (ms - i * 210) / 1300.0;
            if (ms < 0 || part is < 0 or > 1)
                continue;
            var alpha = (uint)(255 * (part > 0.7 ? (1 - part) / 0.3 : 1));
            var color = alpha << 24 | (win == SmallWin.Goal ? i % 2 == 1 ? 0xFFD23Fu : 0xF59E0Bu : i % 2 == 1 ? 0x3FB877u : 0x9BE8BDu);
            var (cx, cy) = (x + (i * 5 % 7 - 3) * 9, (int)Math.Round(y - part * 44));
            on.Fill(cx - 1, cy, 3, 1, color);
            on.Dot(cx, cy - 1, color);
            on.Dot(cx, cy + 1, color);
        }
    }
}
