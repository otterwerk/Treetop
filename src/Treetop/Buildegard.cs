using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Treetop;

/// <summary>
/// The gardener at the foot of the trunk. She climbs her ladder while programs start or stop, waters a young tree
/// while a build downloads, and rakes leaves the rest of the time.
/// </summary>
internal sealed partial class MainWindow
{
    private readonly Image _otter = new() { Name = "Buildegard", VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Dictionary<string, Bitmap> _poses = [];

    private void Pose()
    {
        var pose = _wizard is { } step ? step == 6 ? "glad" : "water" : _grove.Benches.Any(b => b.Busy) ? "ladder" : _grove.Benches.Any(b => b.Builds.Any(x => x.State == State.Downloading)) ? "water" : "rake";
        if (pose.Equals(_otter.Tag))
            return;
        if (!_poses.TryGetValue(pose, out var picture))
            _poses[pose] = picture = new(AssetLoader.Open(new Uri($"avares://Treetop/Assets/buildegard-{pose}.png")));
        // Each drawing has its own frame. These keep her the same size and in the same spot.
        (_otter.Height, _otter.Margin) = pose switch
        {
            "ladder" => (199d, new Avalonia.Thickness(20, 0, 0, 0)),
            "glad" => (165d, new Avalonia.Thickness(0)),
            "water" => (158d, new Avalonia.Thickness(-6, 0, 0, 0)),
            _ => (165d, new Avalonia.Thickness(-2, 0, 0, -7)),
        };
        (_otter.Source, _otter.Tag) = (picture, pose);
    }
}
