using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Audio;

public enum EnemyState
{
    Patrolling,
    Chasing,
    Attacking,
    Ambushed
}

/// <summary>
/// Shared enemy AI state machine, anti-clumping flanking & separation steering,
/// anti-wall-push player clearance, death VFX/audio/loot, and EnemyObject collider stability.
/// </summary>
public abstract class EnemyStateManager : MonoBehaviour
{
    [Header("References")]
    [SerializeField] protected NavMeshAgent agent;
    [SerializeField] protected AudioSource audioSource;
    [SerializeField] protected AudioMixer sfxMixer;
    [SerializeField] protected AudioClip enemyAmbushSound;
    [SerializeField] protected AudioClip deathSound;
    [SerializeField] protected AudioClip spottedSound;
    [SerializeField] protected AudioClip shootSound;
    [SerializeField] protected LayerMask whatIsGround, whatIsPlayer;

    [Header("Patrolling")]
    [SerializeField] protected Vector3 walkPoint;
    [SerializeField] protected bool walkPointSet;
    [SerializeField] protected float walkPointRange;

    [Header("Attacking")]
    public float timeBetweenAttacks;
    public bool ability;

    [Header("Ranges")]
    [SerializeField] protected float sightRange;
    [SerializeField] protected float attackRange;

    [Header("States")]
    public bool playerInSightRange;
    public bool ambushed;
    [SerializeField] protected bool playerInAttackRange;
    [SerializeField] protected bool playerIsVisible;

    public EnemyState CurrentState { get; protected set; } = EnemyState.Patrolling;

    protected Transform playerTarget;
    protected PlayerMovement player;
    protected GameObject bloodExplosion;
    protected GameObject ammoPack;
    protected bool alreadyAttacked;
    protected float attackCooldownTimer;
    protected bool spotted;
    protected bool isDead;

    protected readonly int excludedLayerMask = ~(1 << 9);

    // Override per enemy archetype for natural spacing
    protected virtual float PreferredFlankRadius => 2.8f;
    protected virtual float AgentStoppingDistance => 2.2f;
    protected virtual float MinPlayerClearance => 1.45f;

    private static readonly List<EnemyStateManager> ActiveEnemies = new List<EnemyStateManager>(32);
    private static int nextFlankSlot;

    private Transform enemyColliderTransform;
    private Vector3 initialColliderLocalPos;
    private float aiSenseTimer;
    private float flankAngleRad;
    private const float AiSenseInterval = 0.1f;
    private const float SeparationRadius = 2.4f;
    private const float SeparationRadiusSqr = SeparationRadius * SeparationRadius;
    private const float SeparationWeight = 1.6f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        ActiveEnemies.Clear();
        nextFlankSlot = 0;
    }

    protected virtual void Awake()
    {
        SetupColliderStability();
    }

    private void SetupColliderStability()
    {
        // Prevent NavMeshAgent child CapsuleCollider from drifting or behaving as a moving static collider in PhysX
        Transform child = transform.Find("EnemyObject");
        if (child)
        {
            enemyColliderTransform = child;
            initialColliderLocalPos = child.localPosition;

            if (!child.TryGetComponent<Rigidbody>(out var rb))
                rb = child.gameObject.AddComponent<Rigidbody>();

            rb.isKinematic = true;
            rb.useGravity = false;
        }
    }

    private void OnEnable()
    {
        SceneCache.RegisterEnemy();
        ActiveEnemies.Add(this);
    }

    private void OnDisable()
    {
        SceneCache.UnregisterEnemy();
        ActiveEnemies.Remove(this);
    }

    private void Start()
    {
        playerTarget = SceneCache.PlayerObject;
        player = SceneCache.PlayerMovement;
        bloodExplosion = SceneCache.BloodExplosion;
        ammoPack = SceneCache.AmmoPack;

        // Golden-angle flanking slot + varied avoidance priority prevents blob clumping
        flankAngleRad = (nextFlankSlot++ * 137.508f) * Mathf.Deg2Rad;
        if (agent)
        {
            agent.avoidancePriority = Random.Range(30, 70);
            agent.stoppingDistance = AgentStoppingDistance;
        }

        // Stagger AI sensing across frames so enemies don't all raycast/repath on the same tick
        aiSenseTimer = Random.Range(0f, AiSenseInterval);

        OnEnemyStart();
    }

    protected virtual void OnEnemyStart() { }

    protected virtual void FixedUpdate()
    {
        if (!playerTarget) return;

        float fixedDt = Time.fixedDeltaTime;

        if (attackCooldownTimer > 0f)
        {
            attackCooldownTimer -= fixedDt;
            if (attackCooldownTimer <= 0f)
                alreadyAttacked = false;
        }

        OnEnemyFixedTick(fixedDt);

        aiSenseTimer -= fixedDt;
        if (aiSenseTimer <= 0f)
        {
            aiSenseTimer += AiSenseInterval;
            UpdateSensing();
            UpdateStateMachine();
        }
        else if (CurrentState == EnemyState.Attacking)
        {
            PerformAttack();
        }

        EnforcePlayerClearance();
    }

    protected virtual void OnEnemyFixedTick(float fixedDt) { }

    private void LateUpdate()
    {
        // Keep child collider locked strictly to the NavMeshAgent root (eliminates collider drift on slopes/links)
        if (enemyColliderTransform)
            enemyColliderTransform.SetLocalPositionAndRotation(initialColliderLocalPos, Quaternion.identity);
    }

    /// <summary>
    /// Prevents kinematic enemy agents from walking inside the player's capsule and shoving them through walls.
    /// </summary>
    private void EnforcePlayerClearance()
    {
        if (!agent || !agent.isOnNavMesh || !playerTarget) return;

        Vector3 toPlayer = playerTarget.position - transform.position;
        toPlayer.y = 0f;
        float distSqr = toPlayer.sqrMagnitude;
        float clearance = MinPlayerClearance;

        if (distSqr < clearance * clearance)
        {
            // Stop advancing into the player so we never corner-crush them through walls
            agent.isStopped = true;
            if (Vector3.Dot(agent.velocity, toPlayer) > 0f)
                agent.velocity = Vector3.zero;
        }
    }

    protected abstract void UpdateSensing();
    protected abstract void PerformAttack();
    public abstract void ConfigureForWave(WaveSpawner.Wave wave);

    private void UpdateStateMachine()
    {
        if (ambushed)
        {
            CurrentState = EnemyState.Ambushed;
            ChasePlayer();
            if (playerInAttackRange)
            {
                walkPointSet = false;
                ambushed = false;
            }
            return;
        }

        if (!playerInSightRange && !playerInAttackRange)
        {
            CurrentState = EnemyState.Patrolling;
            Patrolling();
        }
        else if (!playerInAttackRange || !playerIsVisible)
        {
            CurrentState = EnemyState.Chasing;
            ChasePlayer();
        }
        else
        {
            CurrentState = EnemyState.Attacking;
            PerformAttack();
        }
    }

    protected void FacePlayer()
    {
        if (!playerTarget) return;
        transform.LookAt(new Vector3(playerTarget.position.x, transform.position.y, playerTarget.position.z));
    }

    protected void Patrolling()
    {
        if (!walkPointSet) SearchWalkPoint();

        if (walkPointSet && agent && agent.isOnNavMesh)
        {
            agent.isStopped = false;
            agent.SetDestination(walkPoint);
        }

        if ((transform.position - walkPoint).sqrMagnitude < 1f)
            walkPointSet = false;
    }

    protected void SearchWalkPoint()
    {
        float randomZ = Random.Range(-walkPointRange, walkPointRange);
        float randomX = Random.Range(-walkPointRange, walkPointRange);
        Vector3 randomPoint = transform.position + new Vector3(randomX, 0f, randomZ);

        if (NavMesh.SamplePosition(randomPoint, out NavMeshHit hit, walkPointRange, NavMesh.AllAreas))
        {
            Vector3 agentToRandomPoint = hit.position - transform.position;
            randomPoint = hit.position + agentToRandomPoint.normalized * 2f;

            if (NavMesh.SamplePosition(randomPoint, out hit, walkPointRange, NavMesh.AllAreas))
            {
                walkPoint = hit.position;
                walkPointSet = true;
            }
        }
    }

    protected void ChasePlayer()
    {
        if (agent && agent.isOnNavMesh && player)
        {
            Vector3 targetPos = ComputeSpreadChaseTarget(player.groundPosition);
            Vector3 toPlayer = playerTarget.position - transform.position;
            toPlayer.y = 0f;

            // Only resume moving if outside minimum player clearance
            if (toPlayer.sqrMagnitude >= MinPlayerClearance * MinPlayerClearance)
            {
                agent.isStopped = false;
                agent.SetDestination(targetPos);
            }
        }

        walkPointSet = false;

        if (!spotted)
        {
            if (Random.Range(0, 3) == 1 && audioSource && spottedSound)
                audioSource.PlayOneShot(spottedSound);

            spotted = true;
        }
    }

    /// <summary>
    /// Offsets the chase destination onto this enemy's personal flank slot + repels from nearby allies
    /// so groups surround the player instead of clumping into a single blob.
    /// </summary>
    private Vector3 ComputeSpreadChaseTarget(Vector3 playerGroundPos)
    {
        Vector3 toPlayer = playerGroundPos - transform.position;
        toPlayer.y = 0f;
        float distSqr = toPlayer.sqrMagnitude;

        // Apply golden-angle flank offset when approaching medium/close range
        Vector3 desired = playerGroundPos;
        if (distSqr < 400f) // within 20m
        {
            float scale = Mathf.Clamp01(Mathf.Sqrt(distSqr) / 10f);
            float radius = PreferredFlankRadius * Mathf.Lerp(0.65f, 1f, scale);
            Vector3 flankOffset = new Vector3(Mathf.Cos(flankAngleRad), 0f, Mathf.Sin(flankAngleRad)) * radius;
            desired += flankOffset;
        }

        // Add soft separation vector away from nearby allies
        Vector3 separation = Vector3.zero;
        Vector3 myPos = transform.position;
        for (int i = 0; i < ActiveEnemies.Count; i++)
        {
            EnemyStateManager other = ActiveEnemies[i];
            if (!other || other == this) continue;

            Vector3 diff = myPos - other.transform.position;
            diff.y = 0f;
            float sqr = diff.sqrMagnitude;
            if (sqr > 0.0001f && sqr < SeparationRadiusSqr)
            {
                float dist = Mathf.Sqrt(sqr);
                float strength = (SeparationRadius - dist) / SeparationRadius;
                separation += (diff / dist) * strength;
            }
        }

        if (separation.sqrMagnitude > 0.001f)
            desired += separation.normalized * Mathf.Min(separation.magnitude, 1.5f) * SeparationWeight;

        if (NavMesh.SamplePosition(desired, out NavMeshHit hit, 2.5f, NavMesh.AllAreas))
            return hit.position;

        return playerGroundPos;
    }

    public void Ambushed()
    {
        ambushed = true;
        CurrentState = EnemyState.Ambushed;
        if (audioSource && enemyAmbushSound)
            audioSource.PlayOneShot(enemyAmbushSound);
    }

    public void KillEnemy()
    {
        if (isDead) return;
        isDead = true;

        ObjectPoolManager.SpawnParticle(bloodExplosion, transform.position, Quaternion.identity, 1f);
        SceneCache.PlayPooledSFX(deathSound, sfxMixer);

        if (ammoPack && Random.Range(0, 3) == 1)
            Instantiate(ammoPack, transform.position + Vector3.up, Quaternion.identity);

        Destroy(gameObject);
    }

    protected virtual void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, attackRange);
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, sightRange);
    }
}
