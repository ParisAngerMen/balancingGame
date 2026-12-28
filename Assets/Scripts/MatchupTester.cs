using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Automatic balance test. When the scene starts it makes every pair of unit types fight,
/// with 1 to maxUnitsPerSide units on each side, and writes the winner of each fight to a CSV file.
/// The fights use the real game code: this script only spawns the units and watches who is left.
/// </summary>
public class MatchupTester : MonoBehaviour
{
    [System.Serializable]
    public class SelectedMatchup
    {
        public GameObject unitA;
        public int countA = 1;
        public GameObject unitB;
        public int countB = 1;
    }

    [Header("Units to test (prefabs)")]
    public GameObject[] units;

    [Header("Test size")]
    // Each side goes from 1 unit up to this number
    public int maxUnitsPerSide = 4;
    // Times every matchup is repeated (the teams swap ends on every repetition)
    public int repetitions = 3;

    [Header("Selected matchups (runs only these fights when enabled)")]
    public bool onlySelectedMatchups = false;
    public SelectedMatchup[] selectedMatchups;
    // Times each selected matchup is fought
    public int selectedRepetitions = 100;
    // Kept apart from the full test so its results are not overwritten
    public string selectedResultsFile = "TestResults/selected_matchups_results.csv";

    [Header("Fight setup")]
    // Distance between the two sides when they spawn (keep it above the longest vision range)
    public float startDistance = 32f;
    // Sideways space between units of the same side
    public float unitSpacing = 2f;
    // Time.timeScale used while testing (1 = normal speed)
    public float gameSpeed = 5f;
    // A fight that lasts longer than this (in game seconds) is recorded as a timeout
    public float fightTimeLimit = 90f;

    [Header("Google Sheet")]
    // The test waits for the Sheet values to be loaded before starting
    public ExcelManager sheetSync;
    // Longest wait for the Sheet, in real seconds
    public float syncWaitLimit = 15f;

    [Header("Output")]
    // Path of the results file, relative to the project folder
    public string resultsFile = "TestResults/matchup_results.csv";

    // Smallest distance kept between a spawn point and the centre of a base
    private const float BaseClearance = 4.5f;

    private readonly CultureInfo csvCulture = CultureInfo.InvariantCulture;
    private string status = "Matchup test: waiting to start";
    private string resultsPath;

    // Wins per result ("Melee", "Tank", "Draw", "Timeout"), shown while a selected matchup runs
    private readonly Dictionary<string, int> winCounts = new Dictionary<string, int>();

    private Vector3 redStart;
    private Vector3 blueStart;
    private Vector3 redToBlue;

    private void Start()
    {
        StartCoroutine(RunAllTests());
    }

    private IEnumerator RunAllTests()
    {
        // 1. Wait for the unit stats to arrive from the Google Sheet
        status = "Matchup test: loading unit stats from the Sheet";
        float waited = 0f;

        while (sheetSync != null && !sheetSync.Finished && waited < syncWaitLimit)
        {
            waited += Time.unscaledDeltaTime;
            yield return null;
        }

        yield return null;

        if (!PrepareArena() || units == null || units.Length < 2)
        {
            status = "Matchup test: cannot run (needs both bases and at least two units)";
            Debug.LogError(status);
            yield break;
        }

        if (onlySelectedMatchups && !SelectedMatchupsAreValid())
        {
            status = "Matchup test: every selected matchup needs two units";
            Debug.LogError(status);
            yield break;
        }

        PrepareResultsFile();

        if (onlySelectedMatchups)
        {
            yield return RunSelectedMatchups();
            yield break;
        }

        int pairs = units.Length * (units.Length - 1) / 2;
        int total = pairs * maxUnitsPerSide * maxUnitsPerSide * repetitions;
        int done = 0;

        Time.timeScale = gameSpeed;

        // 2. Every pair of unit types, every combination of counts, several repetitions
        for (int a = 0; a < units.Length; a++)
        {
            for (int b = a + 1; b < units.Length; b++)
            {
                for (int countA = 1; countA <= maxUnitsPerSide; countA++)
                {
                    for (int countB = 1; countB <= maxUnitsPerSide; countB++)
                    {
                        for (int run = 1; run <= repetitions; run++)
                        {
                            done++;
                            status = "Matchup test " + done + " / " + total + ": " +
                                     countA + " " + units[a].name + " vs " + countB + " " + units[b].name;

                            yield return RunFight(units[a], countA, units[b], countB, run);
                        }
                    }
                }
            }
        }

        Time.timeScale = 1f;
        status = "Matchup test finished: " + done + " fights. Results in " + resultsFile;
        Debug.Log(status + " (" + resultsPath + ")");
    }

    private bool SelectedMatchupsAreValid()
    {
        if (selectedMatchups == null || selectedMatchups.Length == 0)
        {
            return false;
        }

        foreach (SelectedMatchup matchup in selectedMatchups)
        {
            if (matchup.unitA == null || matchup.unitB == null)
            {
                return false;
            }
        }

        return true;
    }

    // Repeats each selected matchup many times to measure its win rate
    private IEnumerator RunSelectedMatchups()
    {
        string finished = "";
        Time.timeScale = gameSpeed;

        foreach (SelectedMatchup matchup in selectedMatchups)
        {
            string title = matchup.countA + " " + matchup.unitA.name + " vs " + matchup.countB + " " + matchup.unitB.name;
            winCounts.Clear();

            for (int run = 1; run <= selectedRepetitions; run++)
            {
                status = title + ": fight " + run + " / " + selectedRepetitions + WinSummary();
                yield return RunFight(matchup.unitA, matchup.countA, matchup.unitB, matchup.countB, run);
            }

            Debug.Log(title + WinSummary());
            finished += "\n" + title + WinSummary();
        }

        Time.timeScale = 1f;
        status = "Matchup test finished" + finished;
        Debug.Log(status + "\n" + resultsPath);
    }

    private string WinSummary()
    {
        string summary = "";

        foreach (KeyValuePair<string, int> result in winCounts)
        {
            summary += " | " + result.Key + " " + result.Value;
        }

        return summary;
    }

    // Finds the bases, makes them immune to stray hits and works out where each team spawns
    private bool PrepareArena()
    {
        GameObject redBase = GameObject.FindGameObjectWithTag("RedBase");
        GameObject blueBase = GameObject.FindGameObjectWithTag("BlueBase");

        if (redBase == null || blueBase == null)
        {
            return false;
        }

        // A base that falls would load the victory scene and stop the test
        if (redBase.TryGetComponent(out BaseScript redScript))
        {
            redScript.invulnerable = true;
        }

        if (blueBase.TryGetComponent(out BaseScript blueScript))
        {
            blueScript.invulnerable = true;
        }

        Vector3 between = blueBase.transform.position - redBase.transform.position;
        between.y = 0f;

        float baseDistance = between.magnitude;

        if (baseDistance < 0.01f)
        {
            return false;
        }

        redToBlue = between / baseDistance;

        // Both teams start on the line between the bases, the same distance from the middle
        float distance = Mathf.Min(startDistance, baseDistance - 2f * BaseClearance);

        if (distance < startDistance)
        {
            Debug.LogWarning("Matchup test: the bases are too close for a start distance of " + startDistance +
                             ", using " + distance + " instead");
        }

        Vector3 middle = (redBase.transform.position + blueBase.transform.position) * 0.5f;
        redStart = middle - redToBlue * (distance * 0.5f);
        blueStart = middle + redToBlue * (distance * 0.5f);

        return true;
    }

    private void PrepareResultsFile()
    {
        string projectFolder = Directory.GetParent(Application.dataPath).FullName;
        resultsPath = Path.Combine(projectFolder, onlySelectedMatchups ? selectedResultsFile : resultsFile);
        Directory.CreateDirectory(Path.GetDirectoryName(resultsPath));

        var header = new List<string>();

        // The stats used in this run, so the results can be compared with the Sheet
        header.Add("# Unit,MaxHP,Damage,Range,Cooldown,Speed,MinDamage,MaxDamage");

        foreach (GameObject unit in units)
        {
            if (unit != null && unit.TryGetComponent(out EnemyController stats))
            {
                header.Add("# " + string.Join(",", unit.name, Number(stats.maxHealth), Number(stats.damage),
                    Number(stats.range), Number(stats.cooldown), Number(stats.Speed),
                    Number(stats.minDamage), Number(stats.maxDamage)));
            }
        }

        header.Add("SideA,CountA,SideB,CountB,Run,SideATeam,Winner,Survivors,SurvivorHealthPercent,FightSeconds");
        File.WriteAllLines(resultsPath, header);
    }

    private IEnumerator RunFight(GameObject unitA, int countA, GameObject unitB, int countB, int run)
    {
        // The teams swap ends on every repetition so neither side of the map is favoured
        bool sideAIsRed = run % 2 == 1;

        // The side that spawns first acts first in every frame, so that also alternates (every two runs)
        bool sideAFirst = (run - 1) / 2 % 2 == 0;

        List<EnemyController> sideA = sideAFirst ? SpawnSide(unitA, countA, sideAIsRed) : null;
        List<EnemyController> sideB = SpawnSide(unitB, countB, !sideAIsRed);

        if (sideA == null)
        {
            sideA = SpawnSide(unitA, countA, sideAIsRed);
        }

        float startTime = Time.time;
        bool timedOut = false;

        // Wait until one side has no units left
        while (true)
        {
            yield return null;

            sideA.RemoveAll(unit => unit == null);
            sideB.RemoveAll(unit => unit == null);

            if (sideA.Count == 0 || sideB.Count == 0)
            {
                break;
            }

            if (Time.time - startTime > fightTimeLimit)
            {
                timedOut = true;
                break;
            }
        }

        float fightSeconds = Time.time - startTime;

        string winner;
        List<EnemyController> survivors = null;
        int startingCount = 0;

        if (timedOut)
        {
            winner = "Timeout";
        }
        else if (sideA.Count == 0 && sideB.Count == 0)
        {
            winner = "Draw";
        }
        else if (sideB.Count == 0)
        {
            winner = unitA.name;
            survivors = sideA;
            startingCount = countA;
        }
        else
        {
            winner = unitB.name;
            survivors = sideB;
            startingCount = countB;
        }

        int survivorCount = 0;
        float healthPercent = 0f;

        if (survivors != null)
        {
            survivorCount = survivors.Count;

            // Health left on the winning side, as a share of the health it started with
            float healthLeft = 0f;
            float healthAtStart = 0f;

            foreach (EnemyController unit in survivors)
            {
                healthLeft += Mathf.Max(0f, unit.currentHealth);
                healthAtStart = unit.maxHealth * startingCount;
            }

            healthPercent = healthAtStart > 0f ? 100f * healthLeft / healthAtStart : 0f;
        }

        winCounts.TryGetValue(winner, out int previousWins);
        winCounts[winner] = previousWins + 1;

        File.AppendAllText(resultsPath, string.Join(",",
            unitA.name, countA.ToString(csvCulture), unitB.name, countB.ToString(csvCulture),
            run.ToString(csvCulture), sideAIsRed ? "Red" : "Blue", winner,
            survivorCount.ToString(csvCulture), Number(Mathf.Round(healthPercent)), Number(Mathf.Round(fightSeconds * 100f) / 100f))
            + "\n");

        // Clear the field for the next fight
        DestroyUnits(sideA);
        DestroyUnits(sideB);
        Projectile.DestroyAll();

        yield return null;
        yield return new WaitForSeconds(0.2f);
    }

    private List<EnemyController> SpawnSide(GameObject prefab, int count, bool isRed)
    {
        var spawned = new List<EnemyController>();

        Vector3 centre = isRed ? redStart : blueStart;
        Vector3 facing = isRed ? redToBlue : -redToBlue;
        Vector3 sideways = Vector3.Cross(Vector3.up, redToBlue);

        for (int i = 0; i < count; i++)
        {
            // Units of one side stand in a row, facing the enemy
            float offset = (i - (count - 1) * 0.5f) * unitSpacing;
            Vector3 position = centre + sideways * offset;

            // Put the unit on the walkable ground closest to that point
            if (NavMesh.SamplePosition(position, out NavMeshHit hit, 6f, NavMesh.AllAreas))
            {
                position = hit.position;
            }

            GameObject clone = Instantiate(prefab, position, Quaternion.LookRotation(facing));
            clone.name = prefab.name;

            // Same team setup as SpawnerScript.SetTeam
            clone.layer = LayerMask.NameToLayer(isRed ? "Red" : "Blue");

            if (clone.TryGetComponent(out EnemyController controller))
            {
                controller.enemyMask = LayerMask.GetMask(isRed ? "Blue" : "Red");
                spawned.Add(controller);
            }
        }

        return spawned;
    }

    private static void DestroyUnits(List<EnemyController> side)
    {
        foreach (EnemyController unit in side)
        {
            if (unit != null)
            {
                Destroy(unit.gameObject);
            }
        }

        side.Clear();
    }

    private string Number(float value)
    {
        return value.ToString(csvCulture);
    }

    private void OnDestroy()
    {
        // Never leave the game sped up if the test is interrupted
        Time.timeScale = 1f;
    }

    // Progress shown at the top of the Game view
    private void OnGUI()
    {
        GUI.Box(new Rect(Screen.width * 0.5f - 300f, 10f, 600f, 10f + 16f * status.Split('\n').Length), status);
    }
}
