using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Plays through the game rules one at a time and logs PASS or FAIL for each.
/// Takes about 80 seconds. Batch mode: -executeMethod HoopRushRuleTests.Run (without -quit).
/// </summary>
[InitializeOnLoad]
public static class HoopRushRuleTests
{
    const string ActiveKey = "HoopRushRuleTests.Active";

    static IEnumerator<float> steps;   // each step yields how many seconds of game time to wait
    static float resumeAt;
    static int passed, failed;

    static HoopRushRuleTests()
    {
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    [MenuItem("Hoop Rush/Run Rule Tests")]
    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Court.unity");
        SessionState.SetBool(ActiveKey, true);
        EditorApplication.EnterPlaymode();
    }

    static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingPlayMode)
            EditorApplication.update -= Tick;
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(ActiveKey, false))
            return;
        SessionState.EraseBool(ActiveKey);
        passed = failed = 0;
        steps = Steps();
        resumeAt = Time.time + 1f;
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
        if (Time.time < resumeAt)
            return;
        if (steps.MoveNext())
        {
            resumeAt = Time.time + steps.Current;
            return;
        }
        EditorApplication.update -= Tick;
        RestoreRecords();
        Debug.Log($"[RuleTests] Finished: {passed} passed, {failed} failed");
        if (Application.isBatchMode)
            EditorApplication.Exit(failed == 0 ? 0 : 1);
        else
            EditorApplication.ExitPlaymode();
    }

    static IEnumerator<float> Steps()
    {
        var score = ScoreManager.Instance;
        var tester = Object.FindAnyObjectByType<ShotTester>();
        var difficulty = Object.FindAnyObjectByType<HoopDifficulty>();
        var trigger = Object.FindAnyObjectByType<HoopScoreTrigger>().transform;
        var balls = Object.FindObjectsByType<Basketball>(FindObjectsSortMode.InstanceID);
        Vector3 hoopHome = difficulty.transform.position;
        var rackSpot = new Dictionary<Basketball, Vector3>();
        foreach (var b in balls)
            rackSpot[b] = b.transform.position;

        tester.Shoot(2f);
        yield return 4f;
        Check("Basket before START does not count", score.Score, 0);

        score.StartRound();
        float roundStart = Time.time;
        tester.Shoot(2f);
        yield return 4f;
        Check("Close shot gives 2 points", score.Score, 2);

        int before = score.Score;
        tester.Shoot(3.8f);
        yield return 4f;
        Check("Long shot gives 3 points", score.Score - before, 3);

        // Straight up through the hoop from below, then it falls back down through it.
        before = score.Score;
        balls[0].Launch(trigger.position + Vector3.down * 0.8f, Vector3.up * 5.05f);
        yield return 3f;
        Check("Ball thrown up from under the hoop does not count", score.Score - before, 0);

        // Thrown well wide of the hoop.
        before = score.Score;
        balls[1].Launch(new Vector3(1.5f, 1.6f, 1.5f), new Vector3(0f, 5f, 1.5f));
        yield return 7f;
        Check("Missed shot gives 0 points", score.Score - before, 0);
        Check("Thrown ball returns to the rack", Vector3.Distance(balls[1].transform.position, rackSpot[balls[1]]) < 0.3f, true);

        // Knocked off the rack by accident: it was never grabbed or thrown.
        balls[2].ResetToRack();
        yield return 0.5f;
        balls[2].Rb.linearVelocity = new Vector3(2f, 2f, 0.5f);   // up and sideways off the table
        yield return 2f;
        Check("Knocked ball really left the rack", Vector3.Distance(balls[2].transform.position, rackSpot[balls[2]]) > 0.5f, true);
        yield return 8f;
        Check("Ball knocked off the rack returns", Vector3.Distance(balls[2].transform.position, rackSpot[balls[2]]) < 0.3f, true);

        while (difficulty.Level < 2 && Time.time - roundStart < 50f)
        {
            tester.Shoot(2f);
            yield return 4f;
        }
        Check("Level 2 starts and the hoop moves", difficulty.Level == 2 && Vector3.Distance(hoopHome, difficulty.transform.position) > 0.5f, true);

        yield return Mathf.Max(0f, roundStart + 59f - Time.time);
        Check("Round is still running at 59 s", score.IsPlaying, true);
        yield return 1.5f;
        Check("Round ends after 60 s", score.IsPlaying, false);

        before = score.Score;
        tester.Shoot(2f);
        yield return 4f;
        Check("Basket after the buzzer does not count", score.Score - before, 0);

        score.StartRound();
        yield return 0.5f;
        Check("New round resets score, level and hoop",
            score.Score == 0 && difficulty.Level == 1 && Vector3.Distance(hoopHome, difficulty.transform.position) < 0.05f, true);

        // Aim-and-release shooting: the same ShotAssist code the hands and controllers use.
        var hand = new GameObject("Test Hand").AddComponent<ShotAssist>();
        Vector3 releaseAt = new Vector3(0.2f, 1.3f, 0.3f);
        Vector3 toHoop = ShotMath.Flat(trigger.position - releaseAt);
        hand.transform.SetPositionAndRotation(releaseAt, Quaternion.LookRotation(toHoop));
        before = score.Score;
        balls[0].Launch(releaseAt, hand.GetAssistedVelocity(releaseAt, Vector3.zero, 9.81f));
        yield return 4f;
        Check("Pointing at the hoop and releasing scores", score.Score - before, 3);

        hand.transform.rotation = Quaternion.LookRotation(Quaternion.Euler(0f, 60f, 0f) * toHoop);
        before = score.Score;
        balls[1].Launch(releaseAt, hand.GetAssistedVelocity(releaseAt, new Vector3(0.3f, 0.5f, 0f), 9.81f));
        yield return 4f;
        Check("Pointing 60 degrees away does not score", score.Score - before, 0);
        Object.Destroy(hand.gameObject);

        // Streak: three baskets in a row = On Fire, and the fourth is worth double.
        score.StartRound();
        yield return 0.5f;
        for (int i = 0; i < 3; i++)
        {
            tester.Shoot(2f);
            yield return 3f;
        }
        Check("Three baskets in a row = On Fire", score.OnFire, true);
        before = score.Score;
        tester.Shoot(2f);
        yield return 3f;
        Check("Basket while On Fire is worth double", score.Score - before, 4);
        balls[0].Launch(new Vector3(2f, 1.5f, 1f), new Vector3(0f, 2f, 0.5f));   // lands on the floor
        yield return 3f;
        Check("A miss ends the streak", score.OnFire, false);

        // Practice mode: no timer, hoop stays still, baskets still score.
        score.StartPractice();
        yield return 0.5f;
        for (int i = 0; i < 4; i++)
        {
            tester.Shoot(2f);
            yield return 3f;
        }
        Check("Practice: hoop stays still at 8+ points", score.Score >= 8 && difficulty.Level == 1 && Vector3.Distance(hoopHome, difficulty.transform.position) < 0.05f, true);
        yield return 62f - 12.5f;
        Check("Practice: no time limit", score.IsPlaying, true);

        // Around the World: only a basket from the glowing spot counts; finishing all spots ends the round.
        var tour = Object.FindAnyObjectByType<AroundTheWorld>();
        score.StartAroundTheWorld();
        yield return 0.5f;
        var shooter = new GameObject("Test Shooter").AddComponent<ShotAssist>();
        Basketball TourShot(Vector3 from, Basketball ball)
        {
            from.y = 1.4f;
            shooter.transform.SetPositionAndRotation(from, Quaternion.LookRotation(ShotMath.Flat(trigger.position - from)));
            ball.Launch(from, shooter.GetAssistedVelocity(from, Vector3.zero, 9.81f));
            return ball;
        }
        TourShot(tour.SpotPosition(2), balls[0]);   // spot 3 while spot 1 is current
        yield return 3.5f;
        Check("Around the World: basket from the wrong spot does not count", tour.Current, 0);
        for (int i = 0; i < tour.Count; i++)
        {
            int was = tour.Current;
            for (int attempt = 0; attempt < 3 && tour.Current == was; attempt++)   // allow an occasional rim-out
            {
                TourShot(tour.SpotPosition(tour.Current), balls[(i + attempt) % balls.Length]);
                yield return 3.5f;
            }
        }
        Check("Around the World: all spots cleared ends the round", tour.Finished && !score.IsPlaying, true);
        Object.Destroy(shooter.gameObject);

        // B button: call a ball into the hand.
        score.StartPractice();
        yield return 0.5f;
        var shortcuts = Object.FindAnyObjectByType<ControllerShortcuts>();
        var rightHand = Object.FindObjectsByType<UnityEngine.XR.Interaction.Toolkit.Interactors.NearFarInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .First(n => n.transform.parent.name == "Right Controller");
        foreach (var m in Object.FindObjectsByType<UnityEngine.XR.Interaction.Toolkit.Inputs.XRInputModalityManager>(FindObjectsSortMode.None))
            m.enabled = false;   // keep the simulated controller active
        rightHand.transform.parent.gameObject.SetActive(true);
        yield return 0.2f;
        shortcuts.Recall(rightHand);
        yield return 0.6f;
        var called = balls.OrderBy(b => Vector3.Distance(b.transform.position, rightHand.transform.position)).First();
        Check("B button: a ball flies to the hand and waits there", called.IsFlyingToHand && Vector3.Distance(called.transform.position, rightHand.transform.position) < 0.35f, true);
        yield return 4f;
        Check("B button: an ungrabbed ball drops after 4 s", called.IsFlyingToHand, false);

        // Dunk: carry the held ball down through the rim (as after a jump with A).
        score.StartRound();
        yield return 0.3f;
        shortcuts.Recall(rightHand);
        yield return 0.4f;
        var dunkBall = balls.OrderBy(b => Vector3.Distance(b.transform.position, rightHand.transform.position)).First();
        rightHand.interactionManager.SelectEnter((UnityEngine.XR.Interaction.Toolkit.Interactors.IXRSelectInteractor)rightHand,
            dunkBall.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>());   // the player grabs it with the trigger
        yield return 0.2f;
        Vector3 rimPos = trigger.parent.position;
        Transform controller = rightHand.transform.parent;
        before = score.Score;
        for (float h = 0.6f; h > -0.5f; h -= 0.04f)
        {
            controller.position = rimPos + Vector3.up * h + Vector3.back * 0.05f;
            yield return 0.02f;
        }
        yield return 0.5f;
        Check("Dunk scores 3 points", score.Score - before, 3);
        rightHand.interactionManager.SelectExit((UnityEngine.XR.Interaction.Toolkit.Interactors.IXRSelectInteractor)rightHand,
            rightHand.interactablesSelected[0]);

        // Buzzer stops the hoop.
        score.StartRound();
        score.AddPoints(14);
        yield return 2f;
        score.EndRound();
        Vector3 stoppedAt = difficulty.transform.position;
        yield return 1.5f;
        Check("Hoop stops moving after the buzzer", Vector3.Distance(stoppedAt, difficulty.transform.position) < 0.02f, true);
    }

    static void Check<T>(string name, T actual, T expected)
    {
        bool ok = EqualityComparer<T>.Default.Equals(actual, expected);
        if (ok) passed++; else failed++;
        string line = $"[RuleTests] {(ok ? "PASS" : "FAIL")}: {name} (expected {expected}, got {actual})";
        if (ok) Debug.Log(line); else Debug.LogWarning(line);
    }
}
