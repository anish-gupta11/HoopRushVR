using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Owns the game state for the three modes:
///   Timed      – 60 seconds, moving-hoop difficulty, streaks ("On Fire" doubles points after 3 in a row).
///   Practice   – no timer, still hoop, aiming guide.
///   AroundTheWorld – move to each shooting spot in turn and score from it; the time is the score.
/// Also keeps shot statistics, saved records, the end-of-round summary, crowd cheers and a CSV log of every shot.
/// One instance per scene; other scripts reach it through ScoreManager.Instance.
/// </summary>
public class ScoreManager : MonoBehaviour
{
    public enum GameMode { Timed, Practice, AroundTheWorld }

    public static ScoreManager Instance { get; private set; }

    [Header("Round")]
    [SerializeField] float roundLength = 60f;
    [Tooltip("Start a round as soon as the scene loads (handy while testing).")]
    [SerializeField] bool autoStart = false;
    [Tooltip("Baskets in a row needed to be 'On Fire' (double points).")]
    [SerializeField] int fireStreak = 3;
    [SerializeField] AroundTheWorld aroundTheWorld;

    [Header("UI (world-space TextMeshPro)")]
    [SerializeField] TMP_Text scoreText;
    [SerializeField] TMP_Text timerText;
    [SerializeField] TMP_Text messageText;
    [Tooltip("Large banner for streaks, On Fire and results.")]
    [SerializeField] TMP_Text statusText;
    [SerializeField] TMP_Text bestText;
    [Tooltip("Small display above the backboard, so score and time are visible while shooting.")]
    [SerializeField] TMP_Text hoopScoreText;
    [SerializeField] TMP_Text hoopTimeText;

    [Header("Events")]
    public UnityEvent<int> onScoreChanged;
    public UnityEvent onRoundStarted;
    public UnityEvent onRoundEnded;
    public UnityEvent<bool> onFireChanged;
    [Tooltip("Crowd reaction: 1 = basket, 2 = big moment, 3 = huge.")]
    public UnityEvent<int> onCheer;

    const string HighScoreKey = "HoopRush.HighScore";
    const string BestTourKey = "HoopRush.BestAroundTheWorld";

    public int Score { get; private set; }
    public bool IsPlaying { get; private set; }
    public GameMode Mode { get; private set; } = GameMode.Timed;
    public int Streak { get; private set; }
    public bool OnFire => Mode == GameMode.Timed && Streak >= fireStreak;
    public int HighScore => PlayerPrefs.GetInt(HighScoreKey, 0);
    public float BestTourTime => PlayerPrefs.GetFloat(BestTourKey, 0f);

    /// <summary>Right thumbstick click toggles the aiming guide in every mode (it is always on in practice).</summary>
    public bool GuideAlwaysOn { get; set; }
    public bool ShowGuide => IsPlaying && (Mode == GameMode.Practice || GuideAlwaysOn);

    int shots, makes, threes, dunks, bestStreak;
    float timeLeft, elapsed;
    int round;
    string logPath;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        logPath = Path.Combine(Application.persistentDataPath, "shot_log.csv");
    }

    void Start()
    {
        timeLeft = roundLength;
        UpdateUI();
        if (autoStart)
            StartRound();
        else
            ShowMessage("Grab a ball (trigger), point at the hoop and let go.\nA = jump   B/Y = call a ball   X = restart");
    }

    void Update()
    {
        if (!IsPlaying)
            return;
        elapsed += Time.deltaTime;
        if (Mode == GameMode.Timed)
        {
            timeLeft -= Time.deltaTime;
            if (timeLeft <= 0f)
            {
                timeLeft = 0f;
                EndRound();
            }
        }
        UpdateUI();
    }

    /// <summary>START button: a 60-second game with moving-hoop difficulty.</summary>
    public void StartRound() => Begin(GameMode.Timed);

    /// <summary>PRACTICE button: no timer, the hoop stays still and the aiming guide is shown.</summary>
    public void StartPractice() => Begin(GameMode.Practice);

    /// <summary>AROUND THE WORLD button: score from each spot in turn, as fast as possible.</summary>
    public void StartAroundTheWorld() => Begin(GameMode.AroundTheWorld);

    /// <summary>X button: start the current mode again.</summary>
    public void Restart() => Begin(Mode);

    void Begin(GameMode mode)
    {
        Mode = mode;
        Score = 0;
        shots = makes = threes = dunks = bestStreak = 0;
        Streak = 0;
        onFireChanged?.Invoke(false);
        timeLeft = roundLength;
        elapsed = 0f;
        IsPlaying = true;
        round++;
        foreach (var ball in FindObjectsByType<Basketball>(FindObjectsSortMode.None))
            ball.ResetToRack();
        if (aroundTheWorld != null)
        {
            if (mode == GameMode.AroundTheWorld)
                aroundTheWorld.Begin();
            else
                aroundTheWorld.Show(false);
        }
        switch (mode)
        {
            case GameMode.Practice:
                ShowStatus("PRACTICE", new Color(0.45f, 0.7f, 1f));
                ShowMessage("The aiming line turns green when you're on target.\nPress START for a real game.");
                break;
            case GameMode.AroundTheWorld:
                ShowStatus("GO TO SPOT 1", new Color(1f, 0.6f, 0.15f));
                ShowMessage($"Score from each of the {aroundTheWorld.Count} glowing spots in order.\nWalk with the left stick or teleport with the right stick.");
                break;
            default:
                ShowStatus("GO!", new Color(0.3f, 1f, 0.45f));
                ShowMessage("Score as much as you can in 60 seconds!\n3 in a row = ON FIRE (double points). Jump with A to dunk.");
                break;
        }
        UpdateUI();
        onScoreChanged?.Invoke(Score);
        onRoundStarted?.Invoke();
    }

    public void EndRound()
    {
        if (!IsPlaying)
            return;
        IsPlaying = false;
        bool wasOnFire = OnFire;
        Streak = 0;
        if (wasOnFire)
            onFireChanged?.Invoke(false);
        string accuracy = shots > 0 ? $"{100 * makes / shots}%" : "-";
        string summary = $"Shots {makes}/{shots} ({accuracy})   3-pointers {threes}   Dunks {dunks}   Best streak {bestStreak}";

        if (Mode == GameMode.AroundTheWorld && aroundTheWorld != null && aroundTheWorld.Finished)
        {
            bool record = BestTourTime <= 0f || elapsed < BestTourTime;
            if (record)
            {
                PlayerPrefs.SetFloat(BestTourKey, elapsed);
                PlayerPrefs.Save();
            }
            ShowStatus(record ? $"NEW RECORD: {elapsed:F1} s!" : $"FINISHED IN {elapsed:F1} s", new Color(1f, 0.85f, 0.2f));
            ShowMessage($"Shots {makes}/{shots} ({accuracy})   Best time {BestTourTime:F1} s\nPress X or the button to go again");
            onCheer?.Invoke(3);
        }
        else if (Mode == GameMode.Timed && Score > HighScore)
        {
            PlayerPrefs.SetInt(HighScoreKey, Score);
            PlayerPrefs.Save();
            ShowStatus($"NEW HIGH SCORE: {Score}!", new Color(1f, 0.85f, 0.2f));
            ShowMessage($"{summary}\nPress START to play again");
            onCheer?.Invoke(3);
        }
        else
        {
            ShowStatus($"FINAL SCORE {Score}", Color.white);
            ShowMessage($"{summary}\nPress START to play again");
        }
        UpdateUI();
        onRoundEnded?.Invoke();
    }

    /// <summary>
    /// Called when a ball goes through the hoop. 'release' is where the shot was taken from (used by
    /// Around the World); 'dunk' is true when the player pushed the ball through while holding it.
    /// Returns the points awarded (0 outside a round, or a basket from the wrong spot).
    /// </summary>
    public int RegisterBasket(int basePoints, bool threePointer, float distance, int level, Vector3 release, bool dunk)
    {
        if (!IsPlaying)
            return 0;
        shots++;
        makes++;
        if (threePointer)
            threes++;
        if (dunk)
            dunks++;

        if (Mode == GameMode.AroundTheWorld)
        {
            if (dunk || aroundTheWorld == null || !aroundTheWorld.IsAtCurrentSpot(release))
            {
                ShowStatus($"SHOOT FROM SPOT {aroundTheWorld.Current + 1}!", new Color(1f, 0.6f, 0.15f));
                Log(distance, threePointer, true, 0, level, dunk);
                return 0;
            }
            aroundTheWorld.Advance();
            Score = aroundTheWorld.Current;
            Log(distance, threePointer, true, 1, level, dunk);
            if (aroundTheWorld.Finished)
            {
                EndRound();
            }
            else
            {
                ShowStatus($"NICE! GO TO SPOT {aroundTheWorld.Current + 1}", new Color(0.3f, 1f, 0.45f));
                onCheer?.Invoke(1);
            }
            UpdateUI();
            onScoreChanged?.Invoke(Score);
            return 1;
        }

        int points = OnFire ? basePoints * 2 : basePoints;
        Score += points;
        bool fireBefore = OnFire;
        Streak++;
        bestStreak = Mathf.Max(bestStreak, Streak);
        if (OnFire && !fireBefore)
            onFireChanged?.Invoke(true);
        Log(distance, threePointer, true, points, level, dunk);

        if (dunk)
            ShowStatus(OnFire ? "DUNK!  x2" : "DUNK!", new Color(1f, 0.35f, 0.2f));
        else if (OnFire)
            ShowStatus("ON FIRE!  x2 POINTS", new Color(1f, 0.45f, 0.1f));
        else
            ShowStatus(Streak >= 2 ? $"{Streak} IN A ROW" : threePointer ? "THREE!" : "", Color.white);
        onCheer?.Invoke(dunk || (OnFire && !fireBefore) ? 3 : threePointer || OnFire ? 2 : 1);

        UpdateUI();
        onScoreChanged?.Invoke(Score);
        return points;
    }

    /// <summary>Called when a released ball lands without scoring.</summary>
    public void RegisterMiss(float distance, bool threePointer, int level)
    {
        if (!IsPlaying)
            return;
        shots++;
        bool wasOnFire = OnFire;
        Streak = 0;
        if (wasOnFire)
            onFireChanged?.Invoke(false);
        if (Mode == GameMode.Timed)
            ShowStatus("", Color.white);
        Log(distance, threePointer, false, 0, level, false);
        UpdateUI();
    }

    /// <summary>Adds points directly (used by the automated tests).</summary>
    public void AddPoints(int points)
    {
        if (!IsPlaying)
            return;
        Score += points;
        UpdateUI();
        onScoreChanged?.Invoke(Score);
    }

    void Log(float distance, bool threePointer, bool made, int points, int level, bool dunk)
    {
        try
        {
            if (!File.Exists(logPath))
                File.WriteAllText(logPath, "time,round,mode,level,distance_m,three_point,dunk,made,points,streak\n");
            File.AppendAllText(logPath,
                $"{System.DateTime.Now:s},{round},{Mode},{level},{distance:F2},{(threePointer ? 1 : 0)},{(dunk ? 1 : 0)},{(made ? 1 : 0)},{points},{Streak}\n");
        }
        catch (IOException e)
        {
            Debug.LogWarning("[HoopRush] Could not write shot log: " + e.Message);
        }
    }

    void UpdateUI()
    {
        string score = Mode == GameMode.AroundTheWorld && aroundTheWorld != null ? $"{Score}/{aroundTheWorld.Count}" : Score.ToString();
        string time = Mode switch
        {
            GameMode.Practice when IsPlaying => "--",
            GameMode.AroundTheWorld => elapsed.ToString("F1"),
            _ => Mathf.CeilToInt(timeLeft).ToString(),
        };
        if (scoreText != null)
            scoreText.text = score;
        if (timerText != null)
            timerText.text = time;
        if (hoopScoreText != null)
            hoopScoreText.text = score;
        if (hoopTimeText != null)
            hoopTimeText.text = time;
        if (bestText != null)
            bestText.text = BestTourTime > 0f ? $"BEST {HighScore}  |  TOUR {BestTourTime:F1}s" : $"BEST {HighScore}";
    }

    void ShowStatus(string text, Color color)
    {
        if (statusText == null)
            return;
        statusText.text = text;
        statusText.color = color;
    }

    void ShowMessage(string text)
    {
        if (messageText != null)
            messageText.text = text;
    }
}
