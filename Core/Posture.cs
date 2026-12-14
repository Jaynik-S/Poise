namespace Plumb;

// Only these derived measurements are persisted. No pixels or landmark arrays.
public sealed record Posture(double EyeY, double Span, double Roll, double Pitch, double Turn,
    double? LeftGap, double? RightGap, double? ShoulderSlope, double? TrunkLean, double? TrunkHeight)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string Coverage => TrunkLean != null ? "Head, shoulders & torso"
        : ShoulderSlope != null ? "Head & shoulders"
        : LeftGap != null || RightGap != null ? "Head & one shoulder" : "Head only";

    public static Posture? Measure(Pose? pose)
    {
        if (pose?.Head is not { Valid: true } f) return null;
        double x = (f.LeftEye.X + f.RightEye.X) / 2, y = (f.LeftEye.Y + f.RightEye.Y) / 2;
        double span = f.EyeSpan;
        var roll = Math.Atan2(f.LeftEye.Y - f.RightEye.Y, f.LeftEye.X - f.RightEye.X);
        // Project onto axes attached to the head so roll does not look like a nod.
        double Vertical(Joint p) => (p.Y - y) * Math.Cos(roll) - (p.X - x) * Math.Sin(roll);
        var mouth = (Vertical(f.LeftMouth) + Vertical(f.RightMouth)) / 2;
        if (mouth < span * 0.35) return null;
        double pitch = Vertical(f.Nose) / mouth;
        double turn = ((f.Nose.X - x) * Math.Cos(roll) + (f.Nose.Y - y) * Math.Sin(roll)) / span;
        if (Math.Abs(turn) > 0.76 || pitch is < -0.15 or > 1.2) return null;

        double? Gap(Joint shoulder) => shoulder.Seen && shoulder.Y < 0.965
            && Math.Abs(shoulder.X - x) < 7 * span && (shoulder.Y - y) / span is > 0.7 and < 7
            ? (shoulder.Y - y) / span : null;
        var left = pose.LeftShoulder;
        var right = pose.RightShoulder;
        var leftGap = Gap(left);
        var rightGap = Gap(right);
        double? slope = null, lean = null, height = null;
        if (leftGap != null && rightGap != null && left.X - right.X > 1.4 * span)
        {
            slope = Math.Atan2(left.Y - right.Y, left.X - right.X);
            var a = pose.LeftHip;
            var b = pose.RightHip;
            double torso = (a.Y + b.Y - left.Y - right.Y) / 2;
            if (a.Seen && b.Seen && Math.Max(a.Y, b.Y) < 0.96 && a.X > b.X
                && torso > 2 * span && a.Y > left.Y && b.Y > right.Y)
            {
                lean = Math.Atan2((left.X + right.X - a.X - b.X) / 2, torso);
                height = torso / left.Distance(right);
            }
        }
        return new(y, span, roll, pitch, turn, leftGap, rightGap, slope, lean, height);
    }

    public Match? Compare(Posture current)
    {
        if (Math.Abs(Turn - current.Turn) > 0.32 || current.Span < Span * 0.55 || current.Span > Span * 2.2)
            return null;

        // Each difference has a jitter allowance and a scale for a clear drift.
        // Use the strongest deviation, with a small contribution from the next,
        // so a missing optional feature doesn't dilute or amplify the score.
        double worst = 0, second = 0;
        string cue = "You’re close to your baseline.";
        void Consider(double change, double noise, double scale, string hint)
        {
            double amount = (change - noise) / scale;
            if (amount > worst) { second = worst; worst = amount; cue = hint; }
            else if (amount > second) second = amount;
        }
        Consider((current.EyeY - EyeY) / Span, 0.12, 0.48, "Lift your head a little.");
        Consider(current.Span / Span - 1, 0.05, 0.18, "Ease back from the screen.");
        Consider(Math.Abs(current.Roll - Roll), 0.055, 0.21, "Bring your head level.");
        Consider(Math.Abs(current.Pitch - Pitch), 0.045, 0.135, "Return your chin to its usual angle.");
        double? l = LeftGap - current.LeftGap, r = RightGap - current.RightGap;
        if (l != null && r != null)
            Consider((l.Value + r.Value) / 2, 0.22, 0.66, "Relax your shoulders and sit tall.");
        else if ((l ?? r) is double gap)
            Consider(gap, 0.33, 0.95, "Check your head and shoulder position.");
        if (ShoulderSlope - current.ShoulderSlope is double slope)
            Consider(Math.Abs(slope), 0.05, 0.16, "Level your shoulders.");
        if (TrunkLean - current.TrunkLean is double lean)
            Consider(Math.Abs(lean), 0.05, 0.20, "Center your upper body.");
        if (current.TrunkHeight / TrunkHeight is double height)
            Consider(1 - height, 0.08, 0.20, "Sit a little taller.");
        return new(Math.Clamp(100 - 32 * (worst + 0.2 * second), 0, 100), cue);
    }
}

public sealed record Match(double Score, string Cue);
