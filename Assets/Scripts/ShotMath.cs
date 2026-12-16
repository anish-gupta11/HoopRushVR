using UnityEngine;

/// <summary>
/// Shared maths for shots: where the rim will be (the hoop may be moving) and the launch velocity
/// for a natural basketball arc. Used by the aim assist, the trajectory guide and the keyboard test shots.
/// </summary>
public static class ShotMath
{
    public static float HorizontalDistance(Vector3 a, Vector3 b) =>
        Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

    public static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    public static Vector3 RimCentre(HoopScoreTrigger hoop) => hoop.transform.parent.position;

    /// <summary>
    /// Velocity for a realistic arc from 'from' to 'target'. The peak is 1 m above the higher end plus
    /// 15 cm per metre of distance, so the ball drops into the rim at a steep angle (about 55-70 degrees),
    /// like a real shot, instead of clipping the front of the rim.
    /// </summary>
    public static Vector3 ArcVelocity(Vector3 from, Vector3 target, out float flightTime)
    {
        float g = -Physics.gravity.y;
        float apex = Mathf.Max(from.y, target.y) + 1f + 0.15f * HorizontalDistance(from, target);
        float up = Mathf.Sqrt(2f * g * (apex - from.y));
        flightTime = up / g + Mathf.Sqrt(2f * (apex - target.y) / g);
        return Flat(target - from) / flightTime + Vector3.up * up;
    }

    /// <summary>Where the rim centre will be after flightTime seconds.</summary>
    public static Vector3 PredictRim(HoopScoreTrigger hoop, float flightTime)
    {
        Vector3 rimNow = RimCentre(hoop);
        var difficulty = hoop.GetComponentInParent<HoopDifficulty>();
        if (difficulty == null)
            return rimNow;
        Transform root = difficulty.transform;
        Vector3 rimLocal = Quaternion.Inverse(root.rotation) * (rimNow - root.position);
        Vector3 futureRoot = difficulty.PositionAt(Time.time + flightTime);
        return futureRoot + Quaternion.LookRotation(HoopDifficulty.FacingFor(futureRoot)) * rimLocal;
    }

    /// <summary>
    /// The rim position the ball will meet when thrown from 'from': the flight time depends on where the
    /// rim is, and where the rim is depends on the flight time, so refine the estimate a few times.
    /// </summary>
    public static Vector3 RimAtArrival(HoopScoreTrigger hoop, Vector3 from)
    {
        Vector3 rim = RimCentre(hoop);
        for (int i = 0; i < 3; i++)
        {
            ArcVelocity(from, rim, out float t);
            rim = PredictRim(hoop, t);
        }
        return rim;
    }
}
