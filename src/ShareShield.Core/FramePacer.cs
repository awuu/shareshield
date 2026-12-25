namespace ShareShield.Core;

/// <summary>
/// Chooses how often the stage is redrawn. A slow computer gets fewer frames, never a blurrier picture.
/// </summary>
public sealed class FramePacer
{
    private static readonly double[] Intervals = [1000.0 / 30, 1000.0 / 20, 1000.0 / 12];
    private int _level;
    private double _average;
    private int _samples;

    public double IntervalMs => Intervals[_level];

    public void Report(double renderMs)
    {
        _average = _samples == 0 ? renderMs : _average * 0.9 + renderMs * 0.1;
        if (++_samples < 30) return;

        if (_average > IntervalMs * 0.6 && _level < Intervals.Length - 1) Move(+1);
        else if (_level > 0 && _average < Intervals[_level - 1] * 0.3) Move(-1);
    }

    private void Move(int step)
    {
        _level += step;
        _samples = 0;
    }
}
