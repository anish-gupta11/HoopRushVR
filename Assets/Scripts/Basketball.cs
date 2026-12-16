using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// A grabbable ball. On release it records whether the shot is a 3-pointer (measured from the hoop
/// at that moment), then reports a basket or a miss to the ScoreManager. It returns to the rack after
/// a shot or when knocked off, buzzes the controller on grab and on a basket, leaves a fire trail
/// while the player is On Fire, and shows a trajectory guide while held in practice mode.
/// </summary>
[RequireComponent(typeof(Rigidbody), typeof(XRGrabInteractable))]
public class Basketball : MonoBehaviour
{
    [Header("Reset")]
    [Tooltip("Return to the rack if the ball falls below this height (e.g. through the floor).")]
    [SerializeField] float resetBelowY = -2f;
    [Tooltip("Return to the rack this many seconds after being thrown.")]
    [SerializeField] float resetAfterThrowSeconds = 4f;
    [Tooltip("Return to the rack this many seconds after scoring (keeps the game moving).")]
    [SerializeField] float resetAfterScoreSeconds = 1.5f;
    [Tooltip("A ball this far (m) from its rack spot without being thrown counts as knocked off.")]
    [SerializeField] float knockedOffDistance = 0.5f;

    [Header("Audio")]
    [SerializeField] AudioSource bounceAudio;
    [Tooltip("Impact speed (m/s) that plays the bounce at full volume.")]
    [SerializeField] float fullVolumeImpactSpeed = 6f;

    [Header("Scoring")]
    [Tooltip("Ignore repeat triggers so one shot cannot score twice.")]
    [SerializeField] float scoreCooldown = 1f;

    [Header("Effects (optional)")]
    [SerializeField] TrailRenderer fireTrail;
    [SerializeField] ParticleSystem fireEffect;
    [SerializeField] LineRenderer guide;
    [SerializeField] Gradient guideOnTarget;
    [SerializeField] Gradient guideOffTarget;

    public Rigidbody Rb { get; private set; }
    public Vector3 ReleasePosition { get; private set; }
    public float ReleaseDistance { get; private set; }
    public bool IsThreePointer { get; private set; }
    public bool IsHeld => grab != null && grab.isSelected;

    /// <summary>Set when the ball goes up through the hoop from below. That throw can no longer score.</summary>
    public bool EnteredFromBelow { get; set; }

    XRGrabInteractable grab;
    XRBaseInputInteractor thrower;
    Vector3 spawnPosition;
    Quaternion spawnRotation;
    float releasedAt = -1f;
    float lastScoredAt = -999f;
    float resetAt = -1f;
    bool shotPending;
    Transform hoverHand;          // B/Y "call a ball": the ball floats in front of this hand until grabbed
    float hoverUntil;
    readonly Vector3[] guidePoints = new Vector3[40];

    void Awake()
    {
        Rb = GetComponent<Rigidbody>();
        grab = GetComponent<XRGrabInteractable>();
        spawnPosition = transform.position;
        spawnRotation = transform.rotation;
        ReleasePosition = spawnPosition;
        if (guide != null)
            guide.positionCount = 0;
    }

    void OnEnable()
    {
        grab.selectEntered.AddListener(OnGrabbed);
        grab.selectExited.AddListener(OnReleased);
    }

    void OnDisable()
    {
        grab.selectEntered.RemoveListener(OnGrabbed);
        grab.selectExited.RemoveListener(OnReleased);
    }

    void OnGrabbed(SelectEnterEventArgs args)
    {
        releasedAt = -1f;
        resetAt = -1f;
        EnteredFromBelow = false;
        thrower = args.interactorObject as XRBaseInputInteractor;
        hoverHand = null;
        Buzz(0.25f, 0.05f);
        SetRimCollision(false);   // a held ball can be pushed through the rim for a dunk
    }

    void OnReleased(SelectExitEventArgs args)
    {
        if (guide != null)
            guide.positionCount = 0;
        SetRimCollision(true);
        // XR Interaction Toolkit restores the physics settings from when the ball was grabbed; a called ball
        // was floating without gravity at that moment, so make sure it falls normally once released.
        Rb.useGravity = true;
        Rb.isKinematic = false;
        StartShot(transform.position);
    }

    void StartShot(Vector3 from)
    {
        ReleasePosition = from;
        releasedAt = Time.time;
        resetAt = -1f;
        EnteredFromBelow = false;
        var hoop = HoopScoreTrigger.Instance;
        ReleaseDistance = hoop != null ? ShotMath.HorizontalDistance(from, ShotMath.RimCentre(hoop)) : 0f;
        IsThreePointer = hoop != null && ReleaseDistance >= hoop.ThreePointDistance;
        shotPending = true;
    }

    /// <summary>Called by the hoop when this ball scores.</summary>
    public void OnScored(int points)
    {
        shotPending = false;
        resetAt = Time.time + resetAfterScoreSeconds;
        if (points > 0)
            Buzz(0.8f, 0.2f);
    }

    /// <summary>
    /// B/Y "call a ball": the ball flies to just in front of the hand and floats there for a few seconds so the
    /// player can grab it with the trigger. (Forcing it into the hand would not work on the headset: XR Interaction
    /// Toolkit drops a held object as soon as the trigger is not pressed.)
    /// </summary>
    public void FlyToHand(Transform hand, float seconds = 4f)
    {
        if (IsHeld)
            return;
        ResetToRack();
        hoverHand = hand;
        hoverUntil = Time.time + seconds;
        Rb.useGravity = false;
    }

    public bool IsFlyingToHand => hoverHand != null;

    void FixedUpdate()
    {
        if (hoverHand == null)
            return;
        if (IsHeld || Time.time > hoverUntil)
        {
            hoverHand = null;
            Rb.useGravity = true;
            return;
        }
        Vector3 target = hoverHand.position + hoverHand.forward * 0.15f;
        Rb.linearVelocity = Vector3.ClampMagnitude((target - Rb.position) * 12f, 12f);
        Rb.angularVelocity *= 0.9f;
    }

    void Update()
    {
        UpdateEffects();
        if (grab.isSelected)
            return;
        if (hoverHand != null)
        {
            releasedAt = -1f;   // not lost: it is waiting in front of the player's hand
            return;
        }

        // Knocked off the rack without being thrown: start the same return timer.
        if (releasedAt < 0f && Vector3.Distance(transform.position, spawnPosition) > knockedOffDistance)
            releasedAt = Time.time;

        bool fellOut = transform.position.y < resetBelowY;
        bool thrownLongAgo = releasedAt >= 0f && Time.time - releasedAt > resetAfterThrowSeconds;
        bool scoredAlready = resetAt >= 0f && Time.time > resetAt;
        if (fellOut || thrownLongAgo || scoredAlready)
            ResetToRack();
    }

    void UpdateEffects()
    {
        var game = ScoreManager.Instance;
        bool onFire = game != null && game.IsPlaying && game.OnFire;
        if (fireTrail != null)
            fireTrail.emitting = onFire && !grab.isSelected && Rb.linearVelocity.sqrMagnitude > 4f;
        if (fireEffect != null)
        {
            if (onFire && !fireEffect.isEmitting)
                fireEffect.Play();
            else if (!onFire && fireEffect.isEmitting)
                fireEffect.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        if (guide == null)
            return;
        bool show = grab.isSelected && game != null && game.ShowGuide;
        ShotAssist assist = show ? grab.interactorsSelecting[0].transform.GetComponent<ShotAssist>() : null;
        if (assist == null)
        {
            guide.positionCount = 0;
            return;
        }
        Vector3 start = Rb.position;
        Vector3 velocity = assist.Plan(start, Vector3.zero, out bool onTarget, out bool isShot);
        if (!isShot)
        {
            guide.positionCount = 0;
            return;
        }
        // Sample the arc until it falls below the floor.
        int count = 0;
        for (; count < guidePoints.Length; count++)
        {
            float t = count * 0.05f;
            guidePoints[count] = start + velocity * t + 0.5f * Physics.gravity * t * t;
            if (guidePoints[count].y < 0f)
                break;
        }
        guide.positionCount = Mathf.Min(count + 1, guidePoints.Length);
        guide.SetPositions(guidePoints);
        guide.colorGradient = onTarget ? guideOnTarget : guideOffTarget;
    }

    void SetRimCollision(bool collide)
    {
        var hoop = HoopScoreTrigger.Instance;
        var rim = hoop != null ? hoop.transform.parent.GetComponent<Collider>() : null;
        foreach (var c in GetComponentsInChildren<Collider>())
            if (rim != null)
                Physics.IgnoreCollision(c, rim, !collide);
    }

    void Buzz(float amplitude, float duration)
    {
        if (thrower != null)
            thrower.SendHapticImpulse(amplitude, duration);
    }

    /// <summary>Returns true at most once per cooldown window, so a single shot scores once.</summary>
    public bool TryConsumeScore()
    {
        if (Time.time - lastScoredAt < scoreCooldown)
            return false;
        lastScoredAt = Time.time;
        return true;
    }

    /// <summary>Throws the ball from a position as if the player had released it there (used by the tests and the K key).</summary>
    public void Launch(Vector3 from, Vector3 velocity)
    {
        MoveTo(from, transform.rotation);
        Rb.linearVelocity = velocity;
        Rb.angularVelocity = Vector3.zero;
        thrower = null;
        StartShot(from);
    }

    public void ResetToRack()
    {
        if (grab.isSelected)
            return;
        if (hoverHand != null)
        {
            hoverHand = null;
            Rb.useGravity = true;
        }
        ResolveAsMiss();
        Rb.linearVelocity = Vector3.zero;
        Rb.angularVelocity = Vector3.zero;
        MoveTo(spawnPosition, spawnRotation);
        ReleasePosition = spawnPosition;
        releasedAt = -1f;
        resetAt = -1f;
        EnteredFromBelow = false;
        if (fireTrail != null)
            fireTrail.Clear();
    }

    void ResolveAsMiss()
    {
        if (!shotPending)
            return;
        shotPending = false;
        if (ScoreManager.Instance != null)
        {
            var hoop = HoopScoreTrigger.Instance;
            var difficulty = hoop != null ? hoop.GetComponentInParent<HoopDifficulty>() : null;
            ScoreManager.Instance.RegisterMiss(ReleaseDistance, IsThreePointer, difficulty != null ? difficulty.Level : 1);
        }
    }

    // With interpolation on, setting only the Transform gets overwritten by the Rigidbody, so move both.
    void MoveTo(Vector3 position, Quaternion rotation)
    {
        Rb.position = position;
        Rb.rotation = rotation;
        transform.SetPositionAndRotation(position, rotation);
    }

    void OnCollisionEnter(Collision collision)
    {
        // A shot that reaches the floor without scoring is a miss.
        if (shotPending && collision.collider.CompareTag("Ground"))
            ResolveAsMiss();

        if (bounceAudio == null)
            return;
        float speed = collision.relativeVelocity.magnitude;
        if (speed < 0.5f)
            return;
        bounceAudio.volume = Mathf.Clamp01(speed / fullVolumeImpactSpeed);
        bounceAudio.pitch = Random.Range(0.95f, 1.05f);
        bounceAudio.Play();
    }
}
