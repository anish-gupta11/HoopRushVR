using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

/// <summary>
/// Development aid for testing without a headset:
/// - K throws a ball from the player's head in the direction they are facing (starting a round if none is running).
///   It only goes in when the player faces the hoop.
/// - Enter starts a round.
/// - World-space UI also accepts plain mouse clicks.
/// Removed from builds by the EditorOnly component on the same GameObject.
/// </summary>
public class ShotTester : MonoBehaviour
{
    [SerializeField] float releaseHeight = 1.6f;
    [Tooltip("K key: a shot counts as aimed at the hoop when the player faces within this angle of it. " +
             "Turning with the mouse in the simulator is not precise, so there is a little tolerance.")]
    [SerializeField] float aimToleranceDegrees = 8f;

    HoopScoreTrigger hoop;
    int nextBall;

    void Start()
    {
        // On the headset, UI is poked or pointed at with hands; in the Editor the mouse needs a normal raycaster too.
        foreach (var tracked in FindObjectsByType<TrackedDeviceGraphicRaycaster>(FindObjectsSortMode.None))
        {
            if (tracked.GetComponent<GraphicRaycaster>() == null)
                tracked.gameObject.AddComponent<GraphicRaycaster>();
        }
    }

    void Update()
    {
        var keyboard = Keyboard.current;
        if (keyboard == null)
            return;

        if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
            StartRound();

        if (keyboard.kKey.wasPressedThisFrame)
        {
            if (ScoreManager.Instance != null && !ScoreManager.Instance.IsPlaying)
                StartRound();
            ShootFromView();
        }
    }

    static void StartRound()
    {
        if (ScoreManager.Instance != null)
            ScoreManager.Instance.StartRound();
    }

    /// <summary>
    /// Throws the next ball from the camera in the direction the player is facing (left-right only),
    /// on the same natural arc as a real shot. Facing the hoop: it drops through the rim; otherwise it flies past.
    /// </summary>
    public Basketball ShootFromView()
    {
        var cam = Camera.main;
        if (!FindTargets(out var ball) || cam == null)
            return null;

        Vector3 facing = ShotMath.Flat(cam.transform.forward).normalized;
        if (facing == Vector3.zero)
            return null;   // looking straight up or down
        Vector3 from = cam.transform.position + facing * 0.3f;   // just in front of the face

        Vector3 rim = ShotMath.RimAtArrival(hoop, from);
        Vector3 toRim = ShotMath.Flat(rim - from);
        Vector3 direction = Vector3.Angle(facing, toRim) <= aimToleranceDegrees ? toRim.normalized : facing;
        Vector3 target = from + direction * (toRim.magnitude + 0.04f);
        target.y = rim.y;
        ball.Launch(from, ShotMath.ArcVelocity(from, target, out _));
        return ball;
    }

    /// <summary>Shoots the next ball from 'distance' metres in front of the hoop so it drops through the rim (used by the automated tests).</summary>
    public Basketball Shoot(float distance)
    {
        if (!FindTargets(out var ball))
            return null;

        // The release point depends on where the rim will be, which depends on the flight time: refine a few times.
        Vector3 rim = ShotMath.RimCentre(hoop), from = rim, towardsHoop = Vector3.forward;
        for (int i = 0; i < 4; i++)
        {
            towardsHoop = HoopDifficulty.FacingFor(rim);
            from = rim - towardsHoop * distance;
            from.y = releaseHeight;
            ShotMath.ArcVelocity(from, rim, out float t);
            rim = ShotMath.PredictRim(hoop, t);
        }
        ball.Launch(from, ShotMath.ArcVelocity(from, rim + towardsHoop * 0.04f, out _));
        return ball;
    }

    bool FindTargets(out Basketball ball)
    {
        ball = null;
        if (hoop == null)
            hoop = FindAnyObjectByType<HoopScoreTrigger>();
        var balls = FindObjectsByType<Basketball>(FindObjectsSortMode.InstanceID);
        if (hoop == null || balls.Length == 0)
            return false;
        ball = balls[nextBall++ % balls.Length];
        return true;
    }

}
