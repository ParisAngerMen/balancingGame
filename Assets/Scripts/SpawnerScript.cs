using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;

public class SpawnerScript : MonoBehaviour
{
    [Header("Unidades")]
    public GameObject[] enemies;

    [Header("Áreas de spawn")]
    [SerializeField] private AreaSpawner blueArea;
    [SerializeField] private AreaSpawner redArea;

    [Header("Colocación")]
    [SerializeField] private LayerMask groundMask;
    [SerializeField] private float minSpacing = 1f;

    public bool canSpawn = false; // activa las teclas 1-9

    [Header("IA del equipo rojo")]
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

        // Teclas 1-9 para seleccionar unidad (además de los botones de la UI)
        for (int i = 0; canSpawn && i < enemies.Length && i < 9; i++)
        {
            if (Input.GetKeyDown(KeyCode.Alpha1 + i)) SelectUnit(i);
        }

        // No colocar nada si se está haciendo clic sobre la UI
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;

        if (Input.GetMouseButtonDown(0)) TryPlaceUnit();
        if (Input.GetMouseButtonDown(1)) TryRemoveUnit();
    }

    // Asignar al OnClick de cada botón de unidad (con su índice)
    public void SelectUnit(int index)
    {
        if (index < 0 || index >= enemies.Length || enemies[index] == null)
        {
            Debug.LogWarning("No hay unidad asignada en el índice " + index);
            return;
        }

        selectedIndex = index;
    }

    // Asignar al OnClick del botón de inicio
    public void StartSimulation()
    {
        if (simulationStarted) return;

        bool hasRed = placedUnits.Exists(u => u.gameObject.layer == LayerMask.NameToLayer("Red"));
        bool hasBlue = placedUnits.Exists(u => u.gameObject.layer == LayerMask.NameToLayer("Blue"));

        // Con la IA activa no hace falta colocar unidades rojas
        if ((!hasRed && !enableAutoSpawn) || !hasBlue)
        {
            Debug.LogWarning("Coloca al menos una unidad en cada equipo");
            return;
        }

        simulationStarted = true;
        spawnTimer = timeToSpawn; // la IA genera la primera unidad al momento
        Time.timeScale = 1f;

        // Al activarse por primera vez, cada controlador ejecuta su Start
        foreach (EnemyController unit in placedUnits)
        {
            unit.enabled = true;
        }
    }

    public void StartGame()
    {
        Time.timeScale = 1f;
    }

    // Lo usa la tienda: crea la unidad en un punto libre del área de su equipo
    public bool SetTeam(GameObject prefab, bool isRed)
    {
        AreaSpawner area = isRed ? redArea : blueArea;
        if (prefab == null || area == null) return false;

        placedUnits.RemoveAll(u => u == null); // quita las unidades ya destruidas

        for (int attempt = 0; attempt < 20; attempt++)
        {
            if (!NavMesh.SamplePosition(area.RandomPoint(), out NavMeshHit navHit, 2f, NavMesh.AllAreas)) continue;
            if (placedUnits.Exists(u => Vector3.Distance(u.transform.position, navHit.position) < minSpacing)) continue;

            EnemyController unit = SpawnUnit(prefab, navHit.position, isRed);
            if (unit == null) return false;

            unit.enabled = simulationStarted;
            return true;
        }

        Debug.LogWarning("No queda sitio libre en el área de spawn");
        return false;
    }

    private void TryPlaceUnit()
    {
        if (selectedIndex < 0) return;

        Ray ray = Camera.main.ScreenPointToRay(Input.mousePosition);
        if (!Physics.Raycast(ray, out RaycastHit hit, 1000f, groundMask, QueryTriggerInteraction.Ignore)) return;

        // El equipo depende del área en la que se hace clic
        bool isRed;
        if (!enableAutoSpawn && redArea.Contains(hit.point)) isRed = true;
        else if (blueArea.Contains(hit.point)) isRed = false;
        else return;

        if (!NavMesh.SamplePosition(hit.point, out NavMeshHit navHit, 1f, NavMesh.AllAreas)) return;

        // Evita amontonar unidades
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
            Debug.LogWarning(prefab.name + " no tiene EnemyController");
            Destroy(clone);
            return null;
        }

        controller.enemyMask = LayerMask.GetMask(isRed ? "Blue" : "Red");

        // Queda en espera hasta pulsar el botón de inicio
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
