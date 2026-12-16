using System.Collections;
using TMPro;
using UnityEngine;

/// <summary>
/// Procedural difficulty for the hoop. Put on the Hoop root (pole, backboard, rim and trigger are children).
/// Level 1: hoop stays put. Level 2: after each basket it glides to a new random spot.
/// Level 3: it also slides side to side, faster as the score rises.
/// The hoop turns to face the player, keeps clear of the scoreboard and ball rack, stops when the
/// buzzer goes, and stays still in practice mode.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class HoopDifficulty : MonoBehaviour
{
    [Header("Level thresholds (score)")]
    [SerializeField] int relocateFromScore = 6;
    [SerializeField] int moveFromScore = 14;

    [Header("Relocation area (metres from the start position)")]
    [SerializeField] Vector2 sideRange = new Vector2(-2f, 2f);
    [SerializeField] Vector2 level2DistanceRange = new Vector2(3.5f, 5.5f);
    [SerializeField] Vector2 level3DistanceRange = new Vector2(4f, 6.5f);
    [Tooltip("A new spot must be at least this far from the previous one, so the change is noticeable.")]
    [SerializeField] float minimumJump = 1f;
    [SerializeField] float glideSeconds = 0.8f;
    [Tooltip("Wait before relocating so the scoring ball can drop clear of the rim.")]
    [SerializeField] float relocateDelay = 0.6f;

    [Header("Keep clear of")]
    [Tooltip("The hoop never moves within keepClearDistance of these (scoreboard, ball rack).")]
    [SerializeField] Renderer[] keepClearOf;
    [Tooltip("Half the backboard width plus a gap.")]
    [SerializeField] float keepClearDistance = 1.1f;

    [Header("Level 3 side-to-side movement")]
    [SerializeField] float swayAmplitude = 0.8f;
    [SerializeField] float baseSwaySpeed = 0.6f;
    [Tooltip("Extra sway speed (radians/second) per point above the level 3 threshold.")]
    [SerializeField] float swaySpeedPerPoint = 0.05f;
    [SerializeField] float maxSwaySpeed = 1.6f;

    [Header("Facing the player")]
    [Tooltip("How fast (degrees/second) the hoop turns to follow the player.")]
    [SerializeField] float turnSpeed = 90f;

    [Header("UI")]
    [SerializeField] TMP_Text levelText;

    public int Level { get; private set; } = 1;

    /// <summary>True while the hoop is waiting to move or gliding to a new spot.</summary>
    public bool IsRelocating => relocation != null;

    /// <summary>Where the player stands (on the floor). The hoop faces this point.</summary>
    public static Vector3 PlayerPosition { get; private set; }

    Rigidbody body;
    Vector3 homePosition;
    Vector3 anchor;          // centre of the current spot; sway happens around it
    float swayPhaseStart;
    int lastScore;
    Coroutine relocation;
    Vector3 relocationTarget;     // where the current relocation is heading
    float relocationEndsAt;
    Quaternion facing;

    void Awake()
    {
        body = GetComponent<Rigidbody>();
        body.isKinematic = true;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        homePosition = transform.position;
        anchor = homePosition;
        PlayerPosition = Vector3.zero;
        facing = Quaternion.LookRotation(FacingFor(homePosition));
    }

    void Start()
    {
        if (ScoreManager.Instance != null)
        {
            ScoreManager.Instance.onScoreChanged.AddListener(OnScoreChanged);
            ScoreManager.Instance.onRoundStarted.AddListener(ResetHoop);
            ScoreManager.Instance.onRoundEnded.AddListener(Freeze);
        }
        UpdateLevelText();
    }

    void OnDestroy()
    {
        if (ScoreManager.Instance != null)
        {
            ScoreManager.Instance.onScoreChanged.RemoveListener(OnScoreChanged);
            ScoreManager.Instance.onRoundStarted.RemoveListener(ResetHoop);
            ScoreManager.Instance.onRoundEnded.RemoveListener(Freeze);
        }
    }

    /// <summary>At the buzzer the hoop stops exactly where it is.</summary>
    void Freeze()
    {
        if (relocation != null)
            StopCoroutine(relocation);
        relocation = null;
        anchor = transform.position;
    }

    void Update()
    {
        var cam = Camera.main;
        if (cam != null)
            PlayerPosition = new Vector3(cam.transform.position.x, 0f, cam.transform.position.z);
    }

    void FixedUpdate()
    {
        if (relocation != null)
            return;
        MoveTo(PositionAt(Time.time));
    }

    static bool Moving => ScoreManager.Instance == null
                          || (ScoreManager.Instance.IsPlaying && ScoreManager.Instance.Mode == ScoreManager.GameMode.Timed);

    /// <summary>Where the hoop will be at a given time, assuming no relocation happens before then.</summary>
    public Vector3 PositionAt(float time)
    {
        // During a relocation the hoop ends up at its destination (the glide is shorter than a shot's flight).
        Vector3 centre = relocation != null ? relocationTarget : anchor;
        float phaseStart = relocation != null ? relocationEndsAt : swayPhaseStart;
        if (Level < 3 || !Moving)
            return centre;
        float speed = Mathf.Min(maxSwaySpeed, baseSwaySpeed + swaySpeedPerPoint * (lastScore - moveFromScore));
        // Sway along the hoop's own left-right axis so it stays square to the player.
        Vector3 side = Vector3.Cross(Vector3.up, FacingFor(centre));
        return centre + side * (swayAmplitude * Mathf.Sin(Mathf.Max(0f, time - phaseStart) * speed));
    }

    void OnScoreChanged(int score)
    {
        bool scored = score > lastScore;
        lastScore = score;
        if (!Moving)
            return;   // practice mode: the hoop stays at level 1
        int newLevel = score >= moveFromScore ? 3 : score >= relocateFromScore ? 2 : 1;
        if (newLevel != Level)
        {
            Level = newLevel;
            UpdateLevelText();
        }
        if (scored && Level >= 2)
        {
            if (relocation != null)
                StopCoroutine(relocation);
            relocation = StartCoroutine(Relocate());
        }
    }

    void ResetHoop()
    {
        if (relocation != null)
            StopCoroutine(relocation);
        relocation = null;
        lastScore = 0;
        Level = 1;
        anchor = homePosition;
        MoveTo(homePosition);
        UpdateLevelText();
    }

    IEnumerator Relocate()
    {
        // Pick the destination straight away, so shots taken during the move can be aimed at it.
        Vector3 to = PickSpot(transform.position);
        relocationTarget = to;
        relocationEndsAt = Time.time + relocateDelay + glideSeconds;
        yield return new WaitForSeconds(relocateDelay);

        Vector3 from = transform.position;
        for (float t = 0f; t < glideSeconds; t += Time.fixedDeltaTime)
        {
            MoveTo(Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / glideSeconds)));
            yield return new WaitForFixedUpdate();
        }
        anchor = to;
        swayPhaseStart = Time.time;   // sway starts from the centre of the new spot, so there is no jump
        MoveTo(to);
        relocation = null;
    }

    Vector3 PickSpot(Vector3 current)
    {
        Vector2 distanceRange = Level >= 3 ? level3DistanceRange : level2DistanceRange;
        // At level 3 the hoop also sways, so it needs extra room on both sides.
        float clearance = keepClearDistance + (Level >= 3 ? swayAmplitude : 0f);
        Vector3 spot = current;
        for (int attempt = 0; attempt < 50; attempt++)
        {
            spot = new Vector3(homePosition.x + Random.Range(sideRange.x, sideRange.y), homePosition.y,
                               Random.Range(distanceRange.x, distanceRange.y));
            if (Vector3.Distance(spot, current) >= minimumJump && IsClear(spot, clearance))
                return spot;
        }
        return homePosition;   // fallback: the start spot is always clear
    }

    /// <summary>True if no keep-clear object is within 'clearance' metres of the spot (measured on the floor).</summary>
    bool IsClear(Vector3 spot, float clearance)
    {
        if (keepClearOf == null)
            return true;
        foreach (var r in keepClearOf)
        {
            if (r == null)
                continue;
            Bounds b = r.bounds;
            Vector3 closest = b.ClosestPoint(new Vector3(spot.x, b.center.y, spot.z));
            if (ShotMath.HorizontalDistance(closest, spot) < clearance)
                return false;
        }
        return true;
    }

    void MoveTo(Vector3 position)
    {
        Quaternion target = Quaternion.LookRotation(FacingFor(position), Vector3.up);
        facing = Quaternion.RotateTowards(facing, target, turnSpeed * Time.fixedDeltaTime);
        body.MovePosition(position);
        body.MoveRotation(facing);
    }

    /// <summary>The hoop's forward axis points away from the player.</summary>
    public static Vector3 FacingFor(Vector3 position)
    {
        Vector3 away = new Vector3(position.x - PlayerPosition.x, 0f, position.z - PlayerPosition.z);
        return away.sqrMagnitude > 0.25f ? away.normalized : Vector3.forward;
    }

    void UpdateLevelText()
    {
        if (levelText == null)
            return;
        bool timed = ScoreManager.Instance == null || ScoreManager.Instance.Mode == ScoreManager.GameMode.Timed;
        levelText.text = timed ? Level.ToString() : "-";
    }
}
