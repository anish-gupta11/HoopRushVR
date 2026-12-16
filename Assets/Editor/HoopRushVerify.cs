using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Automated play-mode check of a full round: starts it, fires a sequence of close and long shots
/// through all three difficulty levels (static, relocating, swaying hoop), and checks the score,
/// the final level and that the hoop actually moved. Exits with code 0 on success, 1 on failure.
/// Batch mode: -executeMethod HoopRushVerify.Run (without -quit).
/// </summary>
[InitializeOnLoad]
public static class HoopRushVerify
{
    const string ActiveKey = "HoopRushVerify.Active";
    const float FirstShotAt = 1f;
    const float SecondsBetweenShots = 4.5f;

    // (release distance in metres, base points). After 3 baskets in a row the player is On Fire and points double:
    // running totals 2, 5, 7 (level 2), 11, 17 (level 3), 23, 27, 33.
    static readonly (float distance, int points)[] Shots =
    {
        (2.0f, 2), (3.8f, 3), (2.0f, 2), (2.5f, 2), (3.8f, 3), (3.8f, 3), (2.5f, 2), (3.2f, 3),
    };

    static float startTime;
    static int nextShot;
    static int expected;
    static int streak;
    static Vector3 hoopHome;

    static HoopRushVerify()
    {
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    [MenuItem("Hoop Rush/Run Scoring Check")]
    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Court.unity");
        SessionState.SetBool(ActiveKey, true);
        EditorApplication.EnterPlaymode();
    }

    static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(ActiveKey, false))
            return;
        SessionState.EraseBool(ActiveKey);
        startTime = Time.time;
        nextShot = 0;
        expected = 0;
        streak = 0;
        SaveRecords();
        EditorApplication.update += Tick;
    }

    // The tests play real rounds, which would overwrite the player's saved records; restore them afterwards.
    static readonly string[] RecordKeys = { "HoopRush.HighScore", "HoopRush.BestAroundTheWorld" };
    static string SavedRecords;

    static void SaveRecords() =>
        SavedRecords = string.Join(";", System.Array.ConvertAll(RecordKeys, k => PlayerPrefs.HasKey(k) ? PlayerPrefs.GetFloat(k, PlayerPrefs.GetInt(k, 0)).ToString(System.Globalization.CultureInfo.InvariantCulture) : ""));

    static void RestoreRecords()
    {
        var values = (SavedRecords ?? "").Split(';');
        for (int i = 0; i < RecordKeys.Length; i++)
        {
            PlayerPrefs.DeleteKey(RecordKeys[i]);
            if (i < values.Length && values[i] != "")
            {
                float v = float.Parse(values[i], System.Globalization.CultureInfo.InvariantCulture);
                if (RecordKeys[i] == "HoopRush.HighScore") PlayerPrefs.SetInt(RecordKeys[i], (int)v); else PlayerPrefs.SetFloat(RecordKeys[i], v);
            }
        }
        PlayerPrefs.Save();
    }

    static void Tick()
    {
        // Game time, not wall-clock time: physics can run slower than real time in batch mode.
        float t = Time.time - startTime;
        var score = ScoreManager.Instance;
        var tester = Object.FindAnyObjectByType<ShotTester>();
        var difficulty = Object.FindAnyObjectByType<HoopDifficulty>();

        if (score == null || tester == null || difficulty == null)
        {
            if (t > FirstShotAt)
                Finish(false, $"Setup missing (ScoreManager: {score != null}, ShotTester: {tester != null}, HoopDifficulty: {difficulty != null})");
            return;
        }

        float nextShotTime = FirstShotAt + nextShot * SecondsBetweenShots;
        if (nextShot < Shots.Length && t > nextShotTime)
        {
            if (nextShot == 0)
            {
                score.StartRound();
                hoopHome = difficulty.transform.position;
            }
            else
            {
                Debug.Log($"[HoopRushVerify] Score {score.Score} (expected {expected}), level {difficulty.Level}");
            }

            var (distance, points) = Shots[nextShot++];
            expected += streak >= 3 ? points * 2 : points;
            streak++;
            var ball = tester.Shoot(distance);
            Debug.Log($"[HoopRushVerify] Shot {nextShot} from {distance} m with {ball.name} at hoop {difficulty.transform.position}, expecting +{points}");
        }
        else if (nextShot == Shots.Length && t > nextShotTime)
        {
            float moved = Vector3.Distance(hoopHome, difficulty.transform.position);
            bool pass = score.Score == expected && difficulty.Level == 3 && moved > 0.5f;
            Finish(pass, $"Final score {score.Score} (expected {expected}), level {difficulty.Level} (expected 3), hoop moved {moved:F2} m");
        }
        else if (t > FirstShotAt + (Shots.Length + 3) * SecondsBetweenShots)
        {
            Finish(false, "Timed out");
        }
    }

    static void Finish(bool pass, string message)
    {
        EditorApplication.update -= Tick;
        RestoreRecords();
        Debug.Log($"[HoopRushVerify] {(pass ? "PASS" : "FAIL")}: {message}");
        if (Application.isBatchMode)
            EditorApplication.Exit(pass ? 0 : 1);
        else
            EditorApplication.ExitPlaymode();
    }
}
