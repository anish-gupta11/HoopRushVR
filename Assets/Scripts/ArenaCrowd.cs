using UnityEngine;

/// <summary>
/// The arena crowd. The spectators are a few combined meshes (cheap to draw on Quest); each section sways
/// gently while idle and jumps up when the crowd cheers. A looping murmur plays from the stands and a cheer
/// plays on baskets, louder for big moments (3-pointers, dunks, On Fire, finishing Around the World).
/// </summary>
public class ArenaCrowd : MonoBehaviour
{
    [SerializeField] Transform[] sections;
    [SerializeField] AudioSource murmur;
    [SerializeField] AudioSource cheer;
    [SerializeField] float idleSway = 0.02f;
    [SerializeField] float cheerJump = 0.25f;

    Vector3[] rest;
    float[] phase;
    float excitement;   // 0 = calm, 1 = on its feet

    void Awake()
    {
        rest = new Vector3[sections.Length];
        phase = new float[sections.Length];
        for (int i = 0; i < sections.Length; i++)
        {
            rest[i] = sections[i].localPosition;
            phase[i] = Random.Range(0f, 10f);
        }
    }

    void Start()
    {
        if (murmur != null)
            murmur.Play();
        if (ScoreManager.Instance != null)
            ScoreManager.Instance.onCheer.AddListener(Cheer);
    }

    void OnDestroy()
    {
        if (ScoreManager.Instance != null)
            ScoreManager.Instance.onCheer.RemoveListener(Cheer);
    }

    /// <summary>intensity: 1 = basket, 2 = big moment, 3 = huge (dunk, finished, high score).</summary>
    public void Cheer(int intensity)
    {
        excitement = Mathf.Max(excitement, Mathf.Clamp01(intensity / 3f));
        if (cheer != null)
        {
            cheer.volume = 0.35f + 0.22f * intensity;
            cheer.pitch = Random.Range(0.95f, 1.05f);
            cheer.Play();
        }
    }

    void Update()
    {
        excitement = Mathf.MoveTowards(excitement, 0f, Time.deltaTime * 0.5f);
        for (int i = 0; i < sections.Length; i++)
        {
            float t = Time.time * (1.5f + 6f * excitement) + phase[i];
            float bob = idleSway * Mathf.Sin(t) + cheerJump * excitement * Mathf.Abs(Mathf.Sin(t * 1.3f));
            sections[i].localPosition = rest[i] + Vector3.up * bob;
        }
        if (murmur != null)
            murmur.volume = 0.25f + 0.3f * excitement;
    }
}
