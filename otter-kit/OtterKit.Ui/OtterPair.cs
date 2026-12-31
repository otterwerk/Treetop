using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;

namespace OtterKit.Ui;

/// <summary>Two otters side by side, for the places where their apps are connected: the one at home on the left, its visitor on the right.</summary>
public sealed class OtterPair : Control
{
    private const int Each = 52; // how much room one takes, in his pixels
    private readonly Otter _home, _visitor;
    private readonly double _size;

    public OtterPair(Otter home, Otter visitor, double size = 1)
    {
        (_home, _visitor, _size) = (home, visitor, size);
        (Width, Height, IsHitTestVisible) = (2 * Each * size, (Otter.Height + 1) * size, false);
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw); // the text beside it says the same
    }

    public override void Render(DrawingContext context)
    {
        OtterArt.Stand(context, "sit", 24 * _size, Bounds.Height, _size, who: _home);
        OtterArt.Stand(context, "sit", Bounds.Width - 24 * _size, Bounds.Height, _size, left: true, who: _visitor);
    }
}
