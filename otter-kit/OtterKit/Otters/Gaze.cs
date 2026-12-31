namespace OtterKit;

/// <summary>Follows a point softly: the eyes lead and the head comes after.</summary>
public sealed class Gaze
{
    private readonly int[] _at = new int[4];
    private double _headX, _headY, _eyesX, _eyesY;
    private long _last;

    /// <summary>True until he looks straight ahead again.</summary>
    public bool Busy { get; private set; }

    /// <param name="to">Where to look, or null for nowhere.</param>
    /// <returns>The pose, or null once he looks straight ahead.</returns>
    public string? Step(long now, (double X, double Y)? to)
    {
        var time = Math.Clamp(now - _last, 0, 60);
        _last = now;
        double head = 1 - Math.Exp(-time / 210.0), eye = 1 - Math.Exp(-time / 80.0);
        var (x, y) = to ?? (0, 0);
        _headX += (x * 3.3 - _headX) * head;
        _headY += (y * 2.4 - _headY) * head;
        _eyesX += (x * 3.4 - _eyesX) * eye;
        _eyesY += (y * 3 - _eyesY) * eye;
        static double Lead(double eyes, double head) => Math.Clamp(eyes, head - 1.4, head + 1.4);
        double[] wanted = [_headX, _headY, Lead(_eyesX, _headX), Lead(_eyesY, _headY)];
        for (var i = 0; i < 4; i++)
            if (Math.Abs(wanted[i] - _at[i]) > 0.62) // no flicker between two positions
                _at[i] = (int)Math.Round(wanted[i]);
        Busy = to is not null || _at.Any(v => v != 0) || Math.Abs(_headX) > 0.3;
        return Busy ? Moves.LookAt(_at[0], _at[1], _at[2], _at[3], now % 4100 < 130) : null;
    }
}
