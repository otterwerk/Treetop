using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace OtterKit.Ui;

/// <summary>An otter who does something in a window. He is drawn only while he is on the screen.</summary>
/// <param name="does">What he does so many ms after he came.</param>
/// <param name="size">How large each of his pixels is.</param>
public sealed class OtterPlays : Control
{
    private readonly Func<long, Act> _does;
    private readonly Otter _who;
    private readonly double _size;
    private readonly Stopwatch _watch = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private Act _shown;

    public OtterPlays(Func<long, Act> does, double size = 2, Otter? who = null)
    {
        (_does, _size, _who, _shown) = (does, size, who ?? Otter.Helpmut, does(0));
        (Width, Height, IsHitTestVisible) = (62 * size, (Otter.Height + 6) * size, false);
        _timer.Tick += (_, _) =>
        {
            if (_does(_watch.ElapsedMilliseconds) is var now && now != _shown)
            {
                _shown = now;
                InvalidateVisual();
            }
        };
        AttachedToVisualTree += (_, _) => { _watch.Restart(); _timer.Start(); };
        DetachedFromVisualTree += (_, _) => _timer.Stop();
    }

    public override void Render(DrawingContext context) => OtterArt.Stand(context, _shown.Pose, 26 * _size, Height - _shown.Up * 6 * _size, _size, who: _who);
}
