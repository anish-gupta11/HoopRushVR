using UnityEngine;

/// <summary>
/// Put this on a thin trigger collider just below the rim. A basket counts only when a ball
/// enters it moving downward, and not if that throw already came up through the hoop from below.
/// Whether it is worth 2 or 3 points is decided at release (see Basketball), so it always matches
/// the yellow line the player saw, even if the hoop moves while the ball is in the air.
/// </summary>
[RequireComponent(typeof(Collider))]
public class HoopScoreTrigger : MonoBehaviour
{
    public static HoopScoreTrigger Instance { get; private set; }

    [SerializeField] int closeShotPoints = 2;
    [SerializeField] int longShotPoints = 3;
    [Tooltip("Horizontal distance (m) from the hoop at release that counts as a long shot.")]
    [SerializeField] float threePointDistance = 3f;
    [Tooltip("A dunk (pushing the ball through the rim while holding it, after jumping with A).")]
    [SerializeField] int dunkPoints = 3;

    [Header("Feedback")]
    [SerializeField] AudioSource swishAudio;
    [SerializeField] AudioSource dunkAudio;
    [SerializeField] ParticleSystem scoreEffect;

    public float ThreePointDistance => threePointDistance;

    void Awake()
    {
        Instance = this;
    }

    void Reset()
    {
        GetComponent<Collider>().isTrigger = true;
    }

    void OnTriggerEnter(Collider other)
    {
        Basketball ball = other.attachedRigidbody != null
            ? other.attachedRigidbody.GetComponent<Basketball>()
            : null;
        if (ball == null)
            return;

        // A dunk: the player pushes the ball down through the rim while still holding it.
        bool dunk = ball.IsHeld;
        if (ball.Rb.linearVelocity.y >= 0f)
        {
            // A thrown ball coming up through the hoop can't score on its way back down. A held ball is exempt:
            // a player lifting the ball over the rim for a dunk often passes under it first.
            if (!dunk)
                ball.EnteredFromBelow = true;
            return;
        }
        if (ball.EnteredFromBelow || !ball.TryConsumeScore())
            return;

        bool three = !dunk && ball.IsThreePointer;
        int points = dunk ? dunkPoints : three ? longShotPoints : closeShotPoints;
        var difficulty = GetComponentInParent<HoopDifficulty>();
        Vector3 release = dunk ? ball.transform.position : ball.ReleasePosition;
        int awarded = ScoreManager.Instance != null
            ? ScoreManager.Instance.RegisterBasket(points, three, dunk ? 0f : ball.ReleaseDistance, difficulty != null ? difficulty.Level : 1, release, dunk)
            : 0;
        ball.OnScored(awarded);

        // The swish (or slam) is the sound of a real basket, so it always plays; the confetti celebrates points.
        if (dunk && dunkAudio != null)
            dunkAudio.Play();
        else if (swishAudio != null)
            swishAudio.Play();
        if (scoreEffect != null && awarded > 0)
            scoreEffect.Play();
    }
}
