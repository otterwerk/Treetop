using Avalonia;
using Avalonia.Media;

namespace OtterKit.Ui;

/// <summary>
/// The tribe at full size, close together: Dockmar in the middle, Helpmut and Frido at his sides, the others peeking out between them.
/// Each breathes, sways, blinks and waves at times of their own, and now and then a cheer goes through all of them.
/// </summary>
public static class OtterHuddle
{
    /// <summary>How wide and high it is, in the pixels the otters have in the apps.</summary>
    public const double Width = 136, Height = 84;

    private const int CheerEvery = 9000, Hop = 420;

    // From the back to the front: where they stand, how large they are, how they lean to the middle, and when they do something.
    private static readonly (string Name, double X, double Feet, double Size, double Lean, int Offset, int Every)[] Places =
    [
        ("grey", 67, 59, .84, 0, 3100, 5900), ("dark", 43, 70, .88, 3, 900, 6700), ("sand", 91, 70, .88, -3, 4700, 6100),
        ("helpmut", 28, 81, .96, 4, 0, 5200), ("frido", 107, 81, .96, -4, 2300, 5600), ("dockmar", 67, 83, 1.05, 0, 1500, 7300),
    ];

    /// <param name="at">Its upper left corner.</param>
    /// <param name="size">How large one of those pixels is.</param>
    public static void Draw(DrawingContext context, long ms, Point at, double size)
    {
        for (var i = 0; i < Places.Length; i++)
        {
            var o = Places[i];
            var own = ms + o.Offset;
            // The cheer starts in the middle and runs outwards.
            var cheer = ms % CheerEvery - 5000 - (long)(Math.Abs(o.X - 67) * 6);
            var cheers = cheer is >= 0 and < 3 * Hop;
            var up = cheers ? Math.Abs(Math.Sin(Math.PI * cheer / Hop)) * 3.2 : 0;
            var sway = Math.Sin(own / 700.0) * 1.6 + (cheers ? Math.Sin(cheer / 90.0) * 2 : 0);
            var breath = 1 + Math.Sin(own / 480.0) * .009;
            var (x, feet, each) = (at.X + o.X * size, at.Y + (o.Feet - up) * size, o.Size * size);
            // Around the feet, so that they stay on the ground.
            var move = Matrix.CreateTranslation(-x, -feet) * Matrix.CreateScale(1, breath) * Matrix.CreateRotation((o.Lean + sway) * Math.PI / 180) * Matrix.CreateTranslation(x, feet);
            using (context.PushTransform(move))
                OtterArt.DrawFull(context, Picture(o.Name, own % o.Every, own % 2700, cheers), new OtterSpot(x - 24 * each, feet - 56.2 * each, each));
        }
    }

    private static string Picture(string name, long ms, long blink, bool cheers)
    {
        var waves = ms < 1300;
        if (name == "dockmar") // always on his feet
            return cheers || waves ? "dockmar-wave" : blink > 2540 ? "dockmar-blink" : "dockmar-sit";
        return name + "-stand" + (cheers ? "happy" : waves ? "wave" : blink > 2540 ? "blink" : "");
    }
}
