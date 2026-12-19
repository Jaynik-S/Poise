namespace Poise;

public sealed class Calibration(double start)
{
    private readonly List<(double Time, Posture Value)> samples = [];
    public double Progress { get; private set; }
    public bool Settling(double now) => now - start < 1;
    public bool Expired(double now) => now - start > 12;

    public Posture? Add(double now, Posture? posture)
    {
        if (Settling(now) || Expired(now)) return null;
        samples.RemoveAll(s => now - s.Time > 3);
        if (posture != null) samples.Add((now, posture));
        double duration = samples.Count == 0 ? 0 : samples[^1].Time - samples[0].Time;
        Progress = Math.Min(1, Math.Min(samples.Count / 10.0, duration / 2.4));
        if (Progress < 1 || posture == null) return null;

        double? Median(Func<Posture, double?> select)
        {
            var values = samples.Select(s => select(s.Value)).OfType<double>().Order().ToArray();
            if (values.Length < samples.Count * 0.6) return null;
            return (values[(values.Length - 1) / 2] + values[values.Length / 2]) / 2;
        }
        var result = new Posture(Median(p => p.EyeY)!.Value, Median(p => p.Span)!.Value,
            Median(p => p.Roll)!.Value, Median(p => p.Pitch)!.Value, Median(p => p.Turn)!.Value,
            Median(p => p.LeftGap), Median(p => p.RightGap), Median(p => p.ShoulderSlope),
            Median(p => p.TrunkLean), Median(p => p.TrunkHeight));
        int stable = samples.Count(s => Math.Abs(s.Value.EyeY - result.EyeY) < result.Span * 0.23
            && Math.Abs(s.Value.Span / result.Span - 1) < 0.1 && result.Compare(s.Value)?.Score >= 84);
        if (stable >= 0.8 * samples.Count) return result;
        samples.Clear();
        Progress = 0;
        return null;
    }
}
