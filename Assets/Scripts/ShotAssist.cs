using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Gaze;

/// <summary>
/// Aim-and-release shooting. Put on each hand/controller interactor. When a ball is let go,
/// XR Interaction Toolkit asks this component for the throw velocity (IXRAimAssist).
///
/// The ball always flies on a natural arc in the direction the player aims (where the hand points,
/// or the direction of a throwing motion). If the aim is close enough to the hoop it is pulled into
/// the rim; if not, it misses by however far the aim was off. The allowed error shrinks at higher
/// levels, so skill still matters (dynamic difficulty). Added after headset testing, because a full
/// throwing motion felt uncomfortable and inaccurate.
/// </summary>
public class ShotAssist : MonoBehaviour, IXRAimAssist
{
    [Tooltip("How far (metres, at the rim) the aim may be off and still be pulled in, for levels 1, 2 and 3.")]
    [SerializeField] float[] toleranceByLevel = { 0.55f, 0.38f, 0.25f };
    [Tooltip("Tolerance in practice mode.")]
    [SerializeField] float practiceTolerance = 0.6f;
    [Tooltip("Hand speed (m/s) above which the throwing direction is used as the aim instead of where the hand points.")]
    [SerializeField] float throwSpeed = 1.2f;
    [Tooltip("Releases aimed further than this from the hoop are treated as drops or tosses, not shots.")]
    [SerializeField] float maxShotAngle = 60f;

    HoopScoreTrigger hoop;

    public Vector3 GetAssistedVelocity(in Vector3 source, in Vector3 velocity, float gravity) =>
        GetAssistedVelocity(source, velocity, gravity, maxShotAngle);

    public Vector3 GetAssistedVelocity(in Vector3 source, in Vector3 velocity, float gravity, float maxAngle) =>
        Plan(source, velocity, out _, out _);

    /// <summary>
    /// The launch velocity for a release at 'source'. onTarget says whether it will go in;
    /// isShot is false when the release is not aimed at the hoop at all (the physics throw is kept).
    /// </summary>
    public Vector3 Plan(Vector3 source, Vector3 handVelocity, out bool onTarget, out bool isShot)
    {
        onTarget = false;
        isShot = false;
        if (hoop == null)
            hoop = FindAnyObjectByType<HoopScoreTrigger>();
        if (hoop == null)
            return handVelocity;

        Vector3 aim = ShotMath.Flat(handVelocity).magnitude > throwSpeed ? ShotMath.Flat(handVelocity) : ShotMath.Flat(transform.forward);

        // The aim is judged against the hoop as the player sees it now (people aim at what they see), but the
        // ball is sent to where the hoop will be when it arrives: the assist leads a moving hoop for the player.
        // While the hoop is gliding to a new spot, the aim is judged against its destination instead.
        var difficulty = hoop.GetComponentInParent<HoopDifficulty>();
        Vector3 rimLater = ShotMath.RimAtArrival(hoop, source);
        Vector3 rimSeen = difficulty != null && difficulty.IsRelocating ? rimLater : ShotMath.RimCentre(hoop);
        Vector3 toSeen = ShotMath.Flat(rimSeen - source);
        if (aim.sqrMagnitude < 0.0001f || toSeen.sqrMagnitude < 0.01f || Vector3.Angle(aim, toSeen) > maxShotAngle)
            return handVelocity;
        isShot = true;

        // Where the aim line crosses the hoop's distance, and how far that is from the rim centre.
        Vector3 aimPoint = source + aim.normalized * toSeen.magnitude;
        Vector3 miss = ShotMath.Flat(aimPoint - rimSeen);
        float tolerance = CurrentTolerance();
        onTarget = miss.magnitude <= tolerance;

        // On target: drop through the rim (slightly past centre clears the near edge).
        // Off target: land off-centre by however much the aim was outside the tolerance.
        Vector3 toLater = ShotMath.Flat(rimLater - source).normalized;
        Vector3 rim = rimLater;
        Vector3 target = onTarget ? rim + toLater * 0.04f : rim + miss.normalized * (miss.magnitude - tolerance + 0.15f);
        target.y = rim.y;
        return ShotMath.ArcVelocity(source, target, out _);
    }

    float CurrentTolerance()
    {
        if (ScoreManager.Instance != null && ScoreManager.Instance.Mode == ScoreManager.GameMode.Practice)
            return practiceTolerance;
        if (ScoreManager.Instance != null && ScoreManager.Instance.Mode == ScoreManager.GameMode.AroundTheWorld)
            return toleranceByLevel[1];   // the challenge here is moving to the spots, so medium accuracy
        var difficulty = hoop.GetComponentInParent<HoopDifficulty>();
        int level = difficulty != null ? difficulty.Level : 1;
        return toleranceByLevel[Mathf.Clamp(level - 1, 0, toleranceByLevel.Length - 1)];
    }
}
