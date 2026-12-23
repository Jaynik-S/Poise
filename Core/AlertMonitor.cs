namespace Poise;

public sealed record Reading(int Score, bool Below, double SecondsLeft, bool Notify, string Cue);

public sealed class AlertMonitor
{
    private double? last, belowSince, recoveredSince;
    private double nextAlert, average;
    private bool alerted, missing;

    public void Reset()
    {
        last = belowSince = recoveredSince = null;
        alerted = missing = false;
    }

    // All times are monotonic seconds. Camera stalls, looking away and missing
    // landmarks must never count as time spent below the requested threshold.
    public Reading? Update(double now, Match? match, int threshold, int grace, int cooldown = 60)
    {
        if (now - last > 1.6) Reset();
        if (match == null)
        {
            missing = true;
            recoveredSince = null;
            return null;
        }
        // Freeze through one short detection gap. A longer gap starts fresh.
        if (missing && last.HasValue) belowSince += now - last.Value;
        missing = false;
        average = last is double previous
            ? average + (match.Score - average) * (1 - Math.Exp(-(now - previous) / 0.8))
            : match.Score;
        last = now;
        int score = (int)Math.Round(average);
        if (score >= threshold)
        {
            belowSince = null;
            if (score >= threshold + 4)
            {
                recoveredSince ??= now;
                if (now - recoveredSince >= 2) alerted = false;
            }
            else recoveredSince = null;
            return new(score, false, 0, false, "You’re close to your baseline.");
        }

        recoveredSince = null;
        belowSince ??= now;
        double left = Math.Max(0, grace - (now - belowSince.Value));
        // A recent correction can beat the smoothed score. Never send a
        // reminder based on past drift while the current frame is on target.
        bool notify = !alerted && left <= 0 && now >= nextAlert && match.Score < threshold;
        if (notify)
        {
            nextAlert = now + Math.Max(1, cooldown);
            alerted = true;
        }
        return new(score, true, left, notify, match.Score < threshold ? match.Cue : "Returning to your baseline…");
    }
}
