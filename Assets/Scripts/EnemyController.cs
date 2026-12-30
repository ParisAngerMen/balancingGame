using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

public class EnemyController : MonoBehaviour, IDamageable
{
    // How often the unit scans for targets (seconds)
    private const float SightInterval = 0.1f;

    // Objects / Transforms
    [Header("Enemy Base")]
    public GameObject enemyBase;

    // Float
    [Header("Balance Variables")]
    [SerializeField] private float speed;
    public float Speed => speed;
    public float invunerableSeconds = 1f;
    private float invunerableTimer;
    private bool canBeDamaged = true;
    private bool isDead;
    // Damage received this frame, applied in LateUpdate
    private float pendingDamage;
    [field: SerializeField] public float maxHealth { get; set; }
    public float currentHealth { get; set; }
    [SerializeField] public float damage;
    [SerializeField] public float maxDamage;
    [SerializeField] public float minDamage;
    [SerializeField] public float range;
    [SerializeField] public float cooldown;
    [SerializeField] public float lootPoints;
    [SerializeField] public float cost;
    // "Number of Units" column of the Sheet, only used by the debug menu's Combat Power
    public float numberOfUnits = 1f;
    // "Target Hit" column of the Sheet, only used by the debug menu's Combat Power
    public float targetHit = 1f;

    [Header("Other Variables")]
    [SerializeField] private float visionRange;
    public float attackTimer = 0f;
    [SerializeField] private float angleRange;
    [SerializeField] private float rotSpeed;
    public GameObject enemyHit;
    public NavMeshAgent navMeshAgent;
    public LayerMask enemyMask;

    public EnemyStateMachine StateMachine { get; set; }
    public EnemyState WalkState { get; set; }
    [Header("Enemy States")]
    [SerializeField] public EnemyState AttackState;

    [Header("UI")]
    [SerializeField] private Slider healthBar;

    [Header("Effects")]
    [SerializeField] private ParticleSystem hitEffectPrefab;
    [SerializeField] public AudioClip attackSound;
    [SerializeField] public AudioClip hurtSound;
    private AudioSource audioSource;

    private void Awake()
    {
        audioSource = GetComponent<AudioSource>();
        navMeshAgent = GetComponent<NavMeshAgent>();

        // The state machine has to exist before the states that receive it are created
        StateMachine = new EnemyStateMachine();
        WalkState = new EnemyWalkState(this, StateMachine);
        SetAttack();
    }

    /// <summary>
    /// Overwrites the balance values of this unit (used to load them from the Google Sheet).
    /// </summary>
    public void ApplyStats(float newMaxHealth, float newDamage, float newMinDamage, float newMaxDamage, float newRange, float newCooldown,
        float newLootPoints, float newCost, float newSpeed, float newNumberOfUnits, float newTargetHit)
    {
        maxHealth = newMaxHealth;
        // Average damage (used by the debug menu's DPS and Combat Power)
        damage = newDamage;
        minDamage = newMinDamage;
        maxDamage = newMaxDamage;
        range = newRange;
        cooldown = newCooldown;
        lootPoints = newLootPoints;
        cost = newCost;
        speed = newSpeed;
        numberOfUnits = newNumberOfUnits;
        targetHit = newTargetHit;
    }

    /// <summary>
    /// Damage of one hit: a random value between the minimum and the maximum damage.
    /// </summary>
    public float RollDamage()
    {
        return maxDamage > 0f ? Random.Range(minDamage, maxDamage) : damage;
    }

    public virtual void SetAttack()
    {
        AttackState = new EnemyAttackState(this, StateMachine);
    }

    public void ChangeToWalkState()
    {
        StateMachine.ChangeState(WalkState);
    }

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        // The team (layer) is assigned by the spawner right after instantiating,
        // so the enemy base is resolved here instead of in Awake
        FindEnemyBase();

        enemyHit = enemyBase;
        currentHealth = maxHealth;

        if (healthBar != null)
        {
            healthBar.maxValue = maxHealth;
            healthBar.value = currentHealth;
        }

        if (navMeshAgent != null)
        {
            navMeshAgent.speed = speed;
            navMeshAgent.stoppingDistance = range;
        }

        StateMachine.Initialize(WalkState);
        StartSight();
    }

    private void FindEnemyBase()
    {
        if (gameObject.layer == LayerMask.NameToLayer("Blue"))
        {
            enemyBase = GameObject.FindGameObjectWithTag("RedBase");
        }

        else if (gameObject.layer == LayerMask.NameToLayer("Red"))
        {
            enemyBase = GameObject.FindGameObjectWithTag("BlueBase");
        }

        if (enemyBase == null)
        {
            Debug.LogWarning(name + " could not find an enemy base to walk to");
        }
    }

    private void Update()
    {
        if (StateMachine.CurrentEnemyState != null)
        {
            StateMachine.CurrentEnemyState.FrameUpdate();
        }

        if (!canBeDamaged)
        {
            invunerableTimer += Time.deltaTime;
            if (invunerableTimer >= invunerableSeconds)
            {
                invunerableTimer = 0f;
                canBeDamaged = true;
            }
        }
    }

    // Every unit attacks in Update and all damage is applied afterwards, so two units that
    // hit each other on the same frame both land their hit, whichever was spawned first
    private void LateUpdate()
    {
        if (isDead || pendingDamage <= 0f)
        {
            return;
        }

        currentHealth -= pendingDamage;
        pendingDamage = 0f;

        if (healthBar != null)
        {
            healthBar.value = currentHealth;
        }

        if (currentHealth <= 0)
        {
            Die();
        }
    }

    public void TakeDamage(float damage)
    {
        if (isDead || !canBeDamaged)
        {
            return;
        }

        pendingDamage += damage;

        // With no invulnerability time configured every hit counts,
        // even several hits landing on the same frame
        if (invunerableSeconds > 0f)
        {
            canBeDamaged = false;
            invunerableTimer = 0f;
        }

        if (hitEffectPrefab != null)
        {
            var fx = Instantiate(hitEffectPrefab, transform.position, Quaternion.identity);
            Destroy(fx.gameObject, fx.main.duration + fx.main.startLifetime.constantMax);
        }

        if (hurtSound != null && audioSource != null)
        {
            audioSource.PlayOneShot(hurtSound);
        }
    }

    public void Die()
    {
        // Destroy() only takes effect at the end of the frame, so make sure
        // the loot is not awarded more than once
        if (isDead)
        {
            return;
        }

        isDead = true;
        StopAllCoroutines();

        if (PointManager.instance != null)
        {
            // Killing a red unit rewards blue and vice versa
            bool rewardRed = gameObject.layer != LayerMask.NameToLayer("Red");
            PointManager.instance.AddPoints(lootPoints, rewardRed);
        }

        Destroy(gameObject);
    }

    /// <summary>
    /// Sends the agent to a position. Returns false when the agent cannot move
    /// (disabled or not placed on the NavMesh).
    /// </summary>
    public bool MoveTo(Vector3 destination)
    {
        if (!AgentIsReady())
        {
            return false;
        }

        return navMeshAgent.SetDestination(destination);
    }

    /// <summary>
    /// True when the target is within attack range, or when the agent has already
    /// got as close to it as it can (for example a base carved out of the NavMesh).
    /// </summary>
    public bool IsTargetInRange(GameObject target)
    {
        if (target == null)
        {
            return false;
        }

        Vector3 origin = transform.position;
        Vector3 closestPoint = target.transform.position;

        if (target.TryGetComponent(out Collider targetCollider))
        {
            bool supportsClosestPoint = !(targetCollider is MeshCollider meshCollider) || meshCollider.convex;
            closestPoint = supportsClosestPoint
                ? targetCollider.ClosestPoint(origin)
                : targetCollider.bounds.ClosestPoint(origin);
        }

        Vector3 offset = closestPoint - origin;
        offset.y = 0f;

        if (offset.sqrMagnitude <= range * range)
        {
            return true;
        }

        return AgentIsReady()
               && !navMeshAgent.pathPending
               && navMeshAgent.remainingDistance <= navMeshAgent.stoppingDistance;
    }   
    private bool AgentIsReady()
    {
        return navMeshAgent != null && navMeshAgent.isActiveAndEnabled && navMeshAgent.isOnNavMesh;
    }

    public void StartSight()
    {
        StartCoroutine(SightCheck());
    }

    public IEnumerator SightCheck()
    {
        var wait = new WaitForSeconds(SightInterval);

        while (true)
        {
            bool needTarget = enemyHit == null || enemyHit == enemyBase;

            if (needTarget)
            {
                Collider[] hitColliders = Physics.OverlapSphere(transform.position, visionRange, enemyMask,
                    QueryTriggerInteraction.Collide);

                float closestDist = float.MaxValue;
                GameObject closest = null;

                foreach (Collider hit in hitColliders)
                {
                    if (hit == null || hit.gameObject == gameObject)
                    {
                        continue;
                    }

                    Vector3 targetDirection = hit.transform.position - transform.position;
                    float angle = Vector3.Angle(targetDirection, transform.forward);
                    float distance = targetDirection.magnitude;

                    // Real distance to this candidate, not its world-position magnitude
                    if (angle < angleRange && distance < closestDist)
                    {
                        closestDist = distance;
                        closest = hit.gameObject;
                    }
                }

                if (closest != null)
                {
                    enemyHit = closest;
                    MoveTo(enemyHit.transform.position);

                    if (StateMachine.CurrentEnemyState != AttackState)
                    {
                        StateMachine.ChangeState(AttackState);
                    }
                }
            }

            yield return wait;
        }
    }

    protected virtual void OnDrawGizmosSelected()
    {
        Vector3 position = transform.position;

        // Vision: the whole radius (faint) and the cone the unit actually sees
        Gizmos.color = new Color(1f, 0.92f, 0.016f, 0.3f);
        Gizmos.DrawWireSphere(position, visionRange);

        Gizmos.color = Color.yellow;
        DrawVisionCone(position);

        // Attack range
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(position, range);

        // Current target: red while it can be attacked, cyan while it is still out of range
        if (enemyHit != null)
        {
            Vector3 targetPosition = enemyHit.transform.position;

            Gizmos.color = IsTargetInRange(enemyHit) ? Color.red : Color.cyan;
            Gizmos.DrawLine(position, targetPosition);
            Gizmos.DrawWireSphere(targetPosition, 0.5f);
        }

        // The agent is only available (and on the NavMesh) while playing
        if (Application.isPlaying && AgentIsReady())
        {
            Gizmos.color = Color.green;
            Gizmos.DrawWireCube(navMeshAgent.destination, Vector3.one);
            Gizmos.DrawLine(position, navMeshAgent.destination);
        }
    }

    // Draws the horizontal slice of the vision cone (angleRange to each side of the facing direction)
    private void DrawVisionCone(Vector3 origin)
    {
        const int segments = 32;

        float halfAngle = Mathf.Clamp(angleRange, 0f, 180f);
        Vector3 forward = transform.forward;
        forward.y = 0f;

        if (forward.sqrMagnitude < 0.0001f)
        {
            forward = Vector3.forward;
        }

        forward.Normalize();

        // Facing direction
        Gizmos.DrawLine(origin, origin + forward * visionRange);

        Vector3 previous = origin + Quaternion.AngleAxis(-halfAngle, Vector3.up) * forward * visionRange;
        bool isFullCircle = halfAngle >= 180f;

        if (!isFullCircle)
        {
            Gizmos.DrawLine(origin, previous);
        }

        for (int i = 1; i <= segments; i++)
        {
            float angle = Mathf.Lerp(-halfAngle, halfAngle, i / (float)segments);
            Vector3 next = origin + Quaternion.AngleAxis(angle, Vector3.up) * forward * visionRange;

            Gizmos.DrawLine(previous, next);
            previous = next;
        }

        if (!isFullCircle)
        {
            Gizmos.DrawLine(origin, previous);
        }
    }
}
