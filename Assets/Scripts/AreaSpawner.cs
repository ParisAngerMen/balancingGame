using UnityEngine;

[RequireComponent(typeof(BoxCollider))]
public class AreaSpawner : MonoBehaviour
{
    [SerializeField] private Color gizmoColor = new Color(0f, 0f, 1f, 0.3f);

    private BoxCollider box;

    // Se ejecuta al añadir el componente en el editor
    private void Reset()
    {
        BoxCollider col = GetComponent<BoxCollider>();
        col.isTrigger = true;
        col.size = new Vector3(8f, 1f, 8f);
    }

    private void Awake()
    {
        box = GetComponent<BoxCollider>();
    }

    // Comprueba si el punto está dentro del área (ignora la altura)
    public bool Contains(Vector3 worldPoint)
    {
        Vector3 local = transform.InverseTransformPoint(worldPoint) - box.center;

        return Mathf.Abs(local.x) <= box.size.x * 0.5f &&
               Mathf.Abs(local.z) <= box.size.z * 0.5f;
    }

    // Punto aleatorio dentro del área, a la altura de su centro
    public Vector3 RandomPoint()
    {
        Vector3 offset = new Vector3(
            Random.Range(-0.5f, 0.5f) * box.size.x,
            0f,
            Random.Range(-0.5f, 0.5f) * box.size.z);

        return transform.TransformPoint(box.center + offset);
    }

    private void OnDrawGizmos()
    {
        BoxCollider col = GetComponent<BoxCollider>();

        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = gizmoColor;
        Gizmos.DrawCube(col.center, col.size);
        Gizmos.color = new Color(gizmoColor.r, gizmoColor.g, gizmoColor.b, 1f);
        Gizmos.DrawWireCube(col.center, col.size);
    }
}
