using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class BaseScript : MonoBehaviour, IDamageable
{
    [field: SerializeField] public float maxHealth { get; set; }
    public float currentHealth { get; set; }

    [Header("Health Bar")]
    // The health bar Canvas of a unit prefab: the base gets a copy of it
    [SerializeField] private GameObject healthBarTemplate;
    // Distance above the top of the base
    [SerializeField] private float healthBarHeight = 1f;
    // Size compared with the bar of a unit
    [SerializeField] private float healthBarScale = 2f;

    private Slider healthBar;
    private bool isDead;

    // Set by the matchup test so stray hits cannot end the game during a test run
    [HideInInspector] public bool invulnerable;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        currentHealth = maxHealth;
        CreateHealthBar();
    }

    private void CreateHealthBar()
    {
        if (healthBarTemplate == null)
        {
            return;
        }

        // Centred above the top of the base
        Vector3 barPosition = transform.position;

        if (TryGetComponent(out Collider baseCollider))
        {
            Bounds bounds = baseCollider.bounds;
            barPosition = new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
        }

        barPosition += Vector3.up * healthBarHeight;

        GameObject bar = Instantiate(healthBarTemplate);
        bar.name = "HealthBar";

        // Set the size in world units first, then attach it so the scale of the base does not stretch it
        bar.transform.position = barPosition;
        bar.transform.localScale = healthBarTemplate.transform.localScale * healthBarScale;
        bar.transform.SetParent(transform, true);

        healthBar = bar.GetComponentInChildren<Slider>(true);

        if (healthBar != null)
        {
            healthBar.maxValue = maxHealth;
            healthBar.value = currentHealth;
        }
    }

    public void TakeDamage(float damage)
    {
        if (isDead || invulnerable)
        {
            return;
        }

        currentHealth -= damage;

        if (healthBar != null)
        {
            healthBar.value = currentHealth;
        }

        if (currentHealth <= 0)
        {
            Die();
        }
    }

    public void Die()
    {
        // Several hits can land on the same frame: only end the game once
        if (isDead)
        {
            return;
        }

        isDead = true;
        Destroy(gameObject);

        if (gameObject.layer == LayerMask.NameToLayer("Red")) // the red base fell
        {
            SceneManager.LoadScene("BlueVictory");
        }

        else
        {
            SceneManager.LoadScene("RedVictory");
        }
    }
}
