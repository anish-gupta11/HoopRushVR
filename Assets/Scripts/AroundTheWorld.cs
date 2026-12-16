using TMPro;
using UnityEngine;

/// <summary>
/// "Around the World": a classic basketball drill. Shooting spots form an arc around the hoop; the player has to
/// move to each spot in turn (walk with the left stick or teleport) and score from it to unlock the next.
/// This gives locomotion a purpose in the game. Spots glow orange (current), green (done) or white (to come).
/// </summary>
public class AroundTheWorld : MonoBehaviour
{
    [SerializeField] Renderer[] spotRings;
    [SerializeField] TMP_Text[] spotNumbers;
    [Tooltip("How far (m, on the floor) the release point may be from the spot centre.")]
    [SerializeField] float spotRadius = 0.9f;
    [SerializeField] Color doneColor = new Color(0.2f, 0.9f, 0.35f);
    [SerializeField] Color currentColor = new Color(1f, 0.55f, 0.1f);
    [SerializeField] Color todoColor = new Color(1f, 1f, 1f, 0.6f);

    public int Count => spotRings.Length;
    public int Current { get; private set; }
    public bool Finished => Current >= Count;

    MaterialPropertyBlock block;

    void Awake()
    {
        block = new MaterialPropertyBlock();
        Show(false);
    }

    public void Show(bool visible)
    {
        foreach (var r in spotRings)
            r.gameObject.SetActive(visible);
        foreach (var n in spotNumbers)
            n.gameObject.SetActive(visible);
    }

    public void Begin()
    {
        Current = 0;
        Show(true);
    }

    public Vector3 SpotPosition(int index) => spotRings[Mathf.Clamp(index, 0, Count - 1)].transform.position;

    /// <summary>True if a shot released at 'release' was taken from the current spot.</summary>
    public bool IsAtCurrentSpot(Vector3 release) =>
        !Finished && ShotMath.HorizontalDistance(release, SpotPosition(Current)) <= spotRadius;

    public void Advance() => Current++;

    void Update()
    {
        if (spotRings.Length == 0 || !spotRings[0].gameObject.activeSelf)
            return;
        float pulse = 0.6f + 0.4f * Mathf.Sin(Time.time * 6f);
        for (int i = 0; i < Count; i++)
        {
            Color c = i < Current ? doneColor : i == Current ? currentColor * (0.7f + 0.5f * pulse) : todoColor;
            block.SetColor("_Color", c);
            block.SetColor("_EmissionColor", c * (i == Current ? 1.5f * pulse : 0.4f));
            spotRings[i].SetPropertyBlock(block);
            if (i < spotNumbers.Length)
                spotNumbers[i].color = i == Current ? currentColor : Color.white;
        }
    }
}
