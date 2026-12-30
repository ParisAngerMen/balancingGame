using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;

public class SpawnerScript : MonoBehaviour
{
    [Header("Units")]
    public GameObject[] enemies;

    [Header("Spawn areas")]
    [SerializeField] private AreaSpawner blueArea;
    [SerializeField] private AreaSpawner redArea;

    [Header("Placement")]
    [SerializeField] private LayerMask groundMask;
    [SerializeField] private float minSpacing = 1f;

    public bool canSpawn = false; // enables keys 1-9

    [Header("Red team AI")]
    public bool enableAutoSpawn = false;
    public float timeToSpawn = 3f;
    private float spawnTimer = 0f;

    private readonly List<EnemyController> placedUnits = new List<EnemyController>();
    private int selectedIndex = -1;
    private bool simulationStarted = false;

    private void Start()
    {
        Time.timeScale = 1f;
    }

    private void Update()
    {
        if (simulationStarted)
        {
            if (enableAutoSpawn) AutoSpawnRed();
            return;
        }

        // Keys 1-9 select a unit (as well as the UI buttons)
        for (int i = 0; canSpawn && i < enemies.Length && i < 9; i++)
        {
            if (Input.GetKeyDown(KeyCode.Alpha1 + i)) SelectUnit(i);
        }

        // Do not place anything when clicking on the UI
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;

        if (Input.GetMouseButtonDown(0)) TryPlaceUnit();
        if (Input.GetMouseButtonDown(1)) TryRemoveUnit();
    }

    // Assign to the OnClick of each unit button (with its index)
    public void SelectUnit(int index)
    {
        if (index < 0 || index >= enemies.Length || enemies[index] == null)
        {
            Debug.LogWarning("No unit is assigned at index " + index);
            return;
        }

        selectedIndex = index;
    }

    // Assign to the OnClick of the start button
    public void StartSimulation()
    {
        if (simulationStarted) return;

        bool hasRed = placedUnits.Exists(u => u.gameObject.layer == LayerMask.NameToLayer("Red"));
        bool hasBlue = placedUnits.Exists(u => u.gameObject.layer == LayerMask.NameToLayer("Blue"));

        // With the AI enabled there is no need to place red units
        if ((!hasRed && !enableAutoSpawn) || !hasBlue)
        {
            Debug.LogWarning("Place at least one unit on each team");
            return;
        }

        simulationStarted = true;
        spawnTimer = timeToSpawn; // the AI spawns its first unit straight away
        Time.timeScale = 1f;

        // Each controller runs its Start when it is enabled for the first time
        foreach (EnemyController unit in placedUnits)
        {
            unit.enabled = true;
        }
    }

    public void StartGame()
    {
        Time.timeScale = 1f;
    }

    // Used by the shop: creates the unit at a free point of its team's area
    public bool SetTeam(GameObject prefab, bool isRed)
    {
        AreaSpawner area = isRed ? redArea : blueArea;
        if (prefab == null || area == null) return false;

        placedUnits.RemoveAll(u => u == null); // remove units that were already destroyed

        for (int attempt = 0; attempt < 20; attempt++)
        {
            if (!NavMesh.SamplePosition(area.RandomPoint(), out NavMeshHit navHit, 2f, NavMesh.AllAreas)) continue;
            if (placedUnits.Exists(u => Vector3.Distance(u.transform.position, navHit.position) < minSpacing)) continue;

            EnemyController unit = SpawnUnit(prefab, navHit.position, isRed);
            if (unit == null) return false;

            unit.enabled = simulationStarted;
            return true;
        }

        Debug.LogWarning("There is no free space left in the spawn area");
        return false;
    }

    private void TryPlaceUnit()
    {
        if (selectedIndex < 0) return;

        Ray ray = Camera.main.ScreenPointToRay(Input.mousePosition);
        if (!Physics.Raycast(ray, out RaycastHit hit, 1000f, groundMask, QueryTriggerInteraction.Ignore)) return;

        // The team depends on the area that was clicked
        bool isRed;
        if (!enableAutoSpawn && redArea.Contains(hit.point)) isRed = true;
        else if (blueArea.Contains(hit.point)) isRed = false;
        else return;

        if (!NavMesh.SamplePosition(hit.point, out NavMeshHit navHit, 1f, NavMesh.AllAreas)) return;

        // Avoid piling units up
        foreach (EnemyController unit in placedUnits)
        {
            if (Vector3.Distance(unit.transform.position, navHit.position) < minSpacing) return;
        }

        SpawnUnit(enemies[selectedIndex], navHit.position, isRed);
    }

    private void AutoSpawnRed()
    {
        spawnTimer += Time.deltaTime;
        if (spawnTimer < timeToSpawn || enemies.Length == 0) return;

        spawnTimer = 0f;

        GameObject prefab = enemies[Random.Range(0, enemies.Length)];
        if (prefab == null) return;
        if (!NavMesh.SamplePosition(redArea.RandomPoint(), out NavMeshHit navHit, 2f, NavMesh.AllAreas)) return;

        EnemyController unit = SpawnUnit(prefab, navHit.position, true);
        if (unit != null) unit.enabled = true;
    }

    private EnemyController SpawnUnit(GameObject prefab, Vector3 position, bool isRed)
    {
        GameObject clone = Instantiate(prefab, position, Quaternion.identity);
        clone.name = prefab.name;
        SetLayerRecursively(clone, LayerMask.NameToLayer(isRed ? "Red" : "Blue"));

        if (!clone.TryGetComponent(out EnemyController controller))
        {
            Debug.LogWarning(prefab.name + " has no EnemyController");
            Destroy(clone);
            return null;
        }

        controller.enemyMask = LayerMask.GetMask(isRed ? "Blue" : "Red");

        // Waits until the start button is pressed
        controller.enabled = false;
        placedUnits.Add(controller);
        return controller;
    }

    private void TryRemoveUnit()
    {
        Ray ray = Camera.main.ScreenPointToRay(Input.mousePosition);
        if (!Physics.Raycast(ray, out RaycastHit hit, 1000f, ~0, QueryTriggerInteraction.Ignore)) return;

        EnemyController unit = hit.collider.GetComponentInParent<EnemyController>();

        if (unit != null && placedUnits.Remove(unit))
        {
            Destroy(unit.gameObject);
        }
    }

    private static void SetLayerRecursively(GameObject obj, int layer)
    {
        obj.layer = layer;

        foreach (Transform child in obj.transform)
        {
            SetLayerRecursively(child.gameObject, layer);
        }
    }
}
