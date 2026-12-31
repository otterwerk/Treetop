using System.Globalization;

namespace OtterKit;

/// <summary>A picture made of whole pixels, 0xAARRGGBB, row by row.</summary>
public sealed class PixelSheet(int width, int height)
{
    public int Width { get; } = width;
    public int Height { get; } = height;
    public uint[] Pixels { get; } = new uint[width * height];

    public void Dot(int x, int y, uint color)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height || color >> 24 == 0)
            return;
        var a = color >> 24;
        var (at, under) = (y * Width + x, Pixels[y * Width + x]);
        if (a == 255 || under >> 24 == 0)
        {
            Pixels[at] = color;
            return;
        }
        uint Mix(int shift) => (((color >> shift) & 255) * a + ((under >> shift) & 255) * (255 - a)) / 255 << shift;
        Pixels[at] = 0xFF000000 | Mix(16) | Mix(8) | Mix(0);
    }

    public void Fill(int x, int y, int width, int height, uint color)
    {
        for (var j = y; j < y + height; j++)
            for (var i = x; i < x + width; i++)
                Dot(i, j, color);
    }

    public void Stamp(PixelSheet other, int x, int y)
    {
        for (var j = 0; j < other.Height; j++)
            for (var i = 0; i < other.Width; i++)
                Dot(x + i, y + j, other.Pixels[j * other.Width + i]);
    }

    public static uint Color(string hex) => 0xFF000000 | uint.Parse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
}
