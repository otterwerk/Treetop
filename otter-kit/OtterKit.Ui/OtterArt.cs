using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace OtterKit.Ui;

/// <summary>Where an otter is drawn: the top left corner of his 56 × 56 pixels, and how large each one is.</summary>
public readonly record struct OtterSpot(double X, double Y, double Size)
{
    public static OtterSpot Between(OtterSpot a, OtterSpot b, double share, double hop)
    {
        // His middle and his feet move, not the corner, as he shrinks on the way.
        const double middle = 25, feet = Otter.Height;
        double Mix(double from, double to) => from + (to - from) * share;
        var size = Mix(a.Size, b.Size);
        return new OtterSpot(Mix(a.X + middle * a.Size, b.X + middle * b.Size) - middle * size, Mix(a.Y + feet * a.Size, b.Y + feet * b.Size) - hop - feet * size, size);
    }
}

/// <summary>Draws an otter in a window, Helpmut unless told otherwise: at full size, as pixels, and while he turns from one into the other.</summary>
public static class OtterArt
{
    // How long each part of the change takes, in ms.
    private const int Hello = 1300, Melt = 1300, Sweep = 900, Rest = 450, Jump = 800;

    /// <summary>When he has arrived, and when he is done with everything but the jump.</summary>
    public const int Changed = Hello + Melt + Sweep + Rest, Arrived = Changed + Jump;

    private static readonly int[] Blocks = [200, 150, 115, 90, 74, 60];
    private static readonly Dictionary<string, Bitmap> Pictures = [];
    private static readonly Dictionary<(string, int), Bitmap> Coarse = [];
    private static readonly List<(PixelSheet Sheet, Bitmap Picture)> Recent = [];

    /// <summary>One of the drawings, such as "helpmut-sit" or "tribe-frido".</summary>
    public static Bitmap Picture(string name)
    {
        if (!Pictures.TryGetValue(name, out var picture))
        {
            using var stream = typeof(OtterArt).Assembly.GetManifestResourceStream($"otter.{name}.png")!;
            Pictures[name] = picture = new Bitmap(stream);
        }
        return picture;
    }

    /// <summary>Pixels as a picture, four times as large: scaled to any size afterwards, they all stay equally wide.</summary>
    public static Bitmap ToBitmap(PixelSheet sheet)
    {
        foreach (var known in Recent)
        {
            if (ReferenceEquals(known.Sheet, sheet))
                return known.Picture;
        }
        const int times = 4;
        var row = new int[sheet.Width * times];
        var picture = new WriteableBitmap(new PixelSize(sheet.Width * times, sheet.Height * times), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Unpremul);
        using (var target = picture.Lock())
        {
            for (var y = 0; y < sheet.Height * times; y++)
            {
                for (var x = 0; x < row.Length; x++)
                    row[x] = unchecked((int)sheet.Pixels[y / times * sheet.Width + x / times]);
                Marshal.Copy(row, 0, target.Address + y * target.RowBytes, row.Length);
            }
        }
        if (Recent.Count > 24)
            Recent.RemoveAt(0);
        Recent.Add((sheet, picture));
        return picture;
    }

    public static void Draw(DrawingContext context, PixelSheet sheet, double x, double y, double size)
    {
        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.MediumQuality }))
            context.DrawImage(ToBitmap(sheet), new Rect(x, y, sheet.Width * size, sheet.Height * size));
    }

    /// <summary>He in one pose, standing on a point.</summary>
    public static void Stand(DrawingContext context, string pose, double x, double feet, double size, string? hat = null, bool left = false, Otter? who = null)
    {
        var sheet = (who ?? Otter.Helpmut).Picture(pose, out var middle, hat, left);
        Draw(context, sheet, x - middle * size, feet - sheet.Height * size, size);
    }

    private static void Stand(DrawingContext context, string pose, OtterSpot at, Otter? who) => Stand(context, pose, at.X + 25 * at.Size, at.Y + Otter.Height * at.Size, at.Size, who: who);

    // The drawings are 60 of his pixels wide and lie a little around the 56 he has.
    private static Rect FullAt(OtterSpot at) => new(at.X - 2.4 * at.Size, at.Y - 0.28 * at.Size, 60 * at.Size, 60 * at.Size);

    public static void DrawFull(DrawingContext context, string name, OtterSpot at)
    {
        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
            context.DrawImage(Picture(name), FullAt(at));
    }

    /// <summary>At full size he breathes, blinks and waves now and then. <paramref name="stands"/>: Helpmut is on his feet, for beside an otter who always is.</summary>
    public static void DrawFull(DrawingContext context, long ms, OtterSpot at, Otter? who = null, bool stands = false) =>
        DrawFull(context, (stands ? OnFeet(who, ms) : null) ?? Full(who, ms % 5200 is > 700 and < 1700 ? "wave" : ms % 2600 > 2440 ? "blink" : "sit"), at with { Y = at.Y + Math.Sin(ms / 900.0) * 1.2 });

    private static string? OnFeet(Otter? who, long ms) => (who ?? Otter.Helpmut) != Otter.Helpmut ? null
        : ms % 5200 is > 700 and < 1700 ? "helpmut-standwave" : ms % 2600 > 2440 ? "helpmut-standblink" : "helpmut-stand";

    private static string Full(Otter? who, string pose) => $"{(who ?? Otter.Helpmut).Name}-{pose}";

    private static void DrawBlocks(DrawingContext context, OtterSpot at, int blocks, Otter? who)
    {
        if (!Coarse.TryGetValue((Full(who, "sit"), blocks), out var picture))
            Coarse[(Full(who, "sit"), blocks)] = picture = InBlocks(Full(who, "sit"), blocks);
        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.None }))
            context.DrawImage(picture, FullAt(at));
    }

    /// <summary>The drawing in so many blocks across, each either there or not, so that its outline is blocky too.</summary>
    private static WriteableBitmap InBlocks(string name, int blocks)
    {
        var size = new PixelSize(blocks, blocks);
        using var small = Picture(name).CreateScaledBitmap(size, BitmapInterpolationMode.HighQuality);
        var made = new WriteableBitmap(size, new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var target = made.Lock();
        small.CopyPixels(new PixelRect(size), target.Address, target.RowBytes * blocks, target.RowBytes);
        var swapped = small.Format == PixelFormat.Rgba8888;
        var row = new byte[blocks * 4];
        for (var y = 0; y < blocks; y++)
        {
            Marshal.Copy(target.Address + y * target.RowBytes, row, 0, row.Length);
            for (var i = 0; i < row.Length; i += 4)
            {
                var alpha = row[i + 3];
                for (var c = 0; c < 3; c++)
                    row[i + c] = alpha > 110 ? (byte)Math.Min(255, row[i + c] * 255 / alpha) : (byte)0;
                row[i + 3] = alpha > 110 ? (byte)255 : (byte)0;
                if (swapped)
                    (row[i], row[i + 2]) = (row[i + 2], row[i]);
            }
            Marshal.Copy(row, 0, target.Address + y * target.RowBytes, row.Length);
        }
        return made;
    }

    /// <summary>He waves at full size, gets blocky, snaps into his pixels from the feet up and hops from one place to the other.</summary>
    public static void DrawChange(DrawingContext context, long ms, OtterSpot from, OtterSpot to, Otter? who = null)
    {
        if (ms < Hello)
        {
            DrawFull(context, Full(who, ms is > 250 and < 1000 ? "wave" : "sit"), from);
            return;
        }
        ms -= Hello;
        if (ms < Melt)
        {
            DrawBlocks(context, from, Blocks[Math.Min(5, ms * 6 / Melt)], who);
            return;
        }
        ms -= Melt;
        if (ms < Sweep)
        {
            var row = (int)Math.Round(Otter.Height * (1 - ms / (double)Sweep));
            var line = from.Y + row * from.Size;
            var (left, width) = (from.X - 9 * from.Size, 75 * from.Size);
            using (context.PushClip(new Rect(left, from.Y - 5 * from.Size, width, (row + 5) * from.Size)))
                DrawBlocks(context, from, 60, who);
            using (context.PushClip(new Rect(left, line, width, (Otter.Height - row) * from.Size)))
                Stand(context, "sit", from, who);
            var spark = new SolidColorBrush(Color.FromRgb(0xFF, 0xD7, 0x66));
            for (var i = 0; i < 9; i++)
                context.FillRectangle(spark, new Rect(from.X + ((i * 37 + ms / 90 * 13) % 58 - 2) * from.Size, line - (1 + i % 3) * from.Size, from.Size, from.Size));
            return;
        }
        ms -= Sweep;
        if (ms < Rest)
            Stand(context, ms < 300 ? "happy" : "sit", from, who);
        else
            DrawHop(context, (ms - Rest) / (double)Jump, from, to, who);
    }

    public static void DrawHop(DrawingContext context, double share, OtterSpot from, OtterSpot to, Otter? who = null)
    {
        share = Math.Clamp(share, 0, 1);
        Stand(context, share < 1 ? "alert" : "happy", OtterSpot.Between(from, to, share * share * (3 - 2 * share), Math.Sin(Math.PI * share) * 90), who);
    }
}
