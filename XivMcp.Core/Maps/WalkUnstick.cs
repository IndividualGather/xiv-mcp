using System;
using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;

namespace XivMcp.Maps;

/// <summary>What to do after a look at a walk another plugin drives.</summary>
public enum WalkStep
{
    /// <summary>Getting closer, or not walking: nothing to do.</summary>
    Walking,

    /// <summary>No closer for the window: jump, as a player would to get over a low obstacle (a counter, a step).</summary>
    Jump,

    /// <summary>Still no closer after the last jump: stop, the character cannot get past.</summary>
    GiveUp,
}

/// <summary>
/// Watches a walk another plugin drives (Satisfier walking with vnavmesh): a character that runs into a low obstacle keeps "walking"
/// on the spot forever, while a player would jump. Once the distance left (along the path where known) has not dropped by
/// <see cref="Approach.MinGain"/> yalms for the window, it says to jump; each jump gets the window again to show progress, and after
/// the last one it gives up. Progress starts over with all jumps; so does a walk that stopped (the path computed again, the
/// character at a vendor) or a distance that is not known.
/// </summary>
public sealed class WalkUnstick(TimeSpan window, int maxJumps)
{
    /// <summary>How long without getting closer counts as stuck.</summary>
    public static readonly TimeSpan DefaultWindow = TimeSpan.FromSeconds(3);

    /// <summary>Jumps at one spot before giving up.</summary>
    public const int DefaultMaxJumps = 3;

    private float? best;
    private DateTime bestAt;
    private DateTime checkFrom;
    private int jumpsHere;

    /// <summary>Jumps in this walk so far, at every spot.</summary>
    public int Jumps { get; private set; }

    /// <summary>Jumps at the current spot.</summary>
    public int JumpsHere => jumpsHere;

    public int MaxJumps => maxJumps;

    /// <summary>How long the walk has been no closer, from the last progress.</summary>
    public TimeSpan StuckFor(DateTime now) => best is null ? TimeSpan.Zero : now - bestAt;

    /// <summary>One look per poll: whether vnavmesh walks the character, and the distance left (null: not known).</summary>
    public WalkStep Observe(bool walking, float? left, DateTime now)
    {
        if (!walking || left is not { } distance)
        {
            best = null;
            jumpsHere = 0;
            return WalkStep.Walking;
        }
        if (best is null || distance < best.Value - Approach.MinGain)
        {
            best = distance;
            bestAt = checkFrom = now;
            jumpsHere = 0;
            return WalkStep.Walking;
        }
        if (now - checkFrom < window) return WalkStep.Walking;
        if (jumpsHere >= maxJumps) return WalkStep.GiveUp;
        jumpsHere++;
        Jumps++;
        checkFrom = now;
        return WalkStep.Jump;
    }

    private static readonly Regex Point = new(@"<\s*([-+0-9.,eE]+)\s*[;,]\s*([-+0-9.,eE]+)\s*[;,]\s*([-+0-9.,eE]+)\s*>");

    /// <summary>
    /// The point in a status like Satisfier's "Moving to &lt;-58.2132, -29.49734, -52.17065&gt;", written with the culture's numbers
    /// (a decimal comma comes with semicolons between the numbers), or null.
    /// </summary>
    public static Vector3? TargetIn(string? status)
    {
        if (string.IsNullOrEmpty(status)) return null;
        var m = Point.Match(status);
        if (!m.Success) return null;
        var comma = m.Value.Contains(';');
        float? Number(string s) =>
            float.TryParse(comma ? s.Replace(',', '.') : s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
        return Number(m.Groups[1].Value) is { } x && Number(m.Groups[2].Value) is { } y && Number(m.Groups[3].Value) is { } z
            ? new Vector3(x, y, z) : null;
    }

    /// <summary>The step's note for one jump.</summary>
    public static string Jumped(Vector3 at, TimeSpan stuckFor, Vector3? target, int jump, int maxJumps) =>
        $"Stuck at {Text(at)} for {Seconds(stuckFor)}s while walking{(target is { } t ? $" to {Text(t)}" : "")}: jumped ({jump} of {maxJumps}).";

    /// <summary>Why the walk was given up.</summary>
    public static string GaveUp(Vector3 at, TimeSpan stuckFor, Vector3? target, int jumps) =>
        $"The character is stuck at {Text(at)} while walking{(target is { } t ? $" to {Text(t)}" : "")}: no closer in {Seconds(stuckFor)}s, " +
        $"also after {jumps} jumps. Move it past the obstacle, then retry.";

    private static int Seconds(TimeSpan t) => (int)Math.Round(t.TotalSeconds);

    private static string Text(Vector3 v) =>
        string.Create(CultureInfo.InvariantCulture, $"<{v.X:0.0}, {v.Y:0.0}, {v.Z:0.0}>");
}
