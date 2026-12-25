using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Audio;

public enum EnemyState
{
    Patrolling,
    Chasing,
    Attacking,
    Ambushed,
}

[NoAutoStaticsCleanup]
public abstract class EnemyStateManager : MonoBehaviour
{
    [Header("References")]
    [SerializeField]
    protected NavMeshAgent agent;

    [SerializeField]
    protected AudioSource audioSource;

    [SerializeField]
    protected AudioMixer sfxMixer;

    [SerializeField]
    protected AudioClip enemyAmbushSound;

    [SerializeField]
    protected AudioClip deathSound;

    [SerializeField]
    protected AudioClip spottedSound;

    [SerializeField]
    protected AudioClip shootSound;

    [SerializeField]
    protected LayerMask whatIsGround,
        whatIsPlayer;

    [Header("Patrolling")]
    [SerializeField]
    protected Vector3 walkPoint;

    [SerializeField]
    protected bool walkPointSet;

    [SerializeField]
    protected float walkPointRange;

    [Header("Attacking")]
    public float timeBetweenAttacks;
    public bool ability;

    [Header("Ranges")]
    [SerializeField]
    protected float sightRange;

    [SerializeField]
    protected float attackRange;

    [Header("States")]
    public bool playerInSightRange;
    public bool ambushed;

    [SerializeField]
    protected bool playerInAttackRange;

    [SerializeField]
    protected bool playerIsVisible;

    public EnemyState CurrentState { get; protected set; } = EnemyState.Patrolling;

    protected Transform playerTarget;
    protected PlayerMovement player;
    protected GameObject bloodExplosion;
    protected GameObject ammoPack;
    protected bool alreadyAttacked;
    protected float attackCooldownTimer;
    protected bool spotted;
    protected bool isDead;

    // Exclude Ignore Raycast (2), UI (5), CameraOverlay (7), Weapon (8), ExcludedProjectile (9), WhatIsEnemy (10)
    protected readonly int losLayerMask = ~((1 << 2) | (1 << 5) | (1 << 7) | (1 << 8) | (1 << 9) | (1 << 10));

    // Solid world geometry only (also excludes WhatIsPlayer (3))
    protected readonly int worldObstructionMask = ~(
        (1 << 2) | (1 << 3) | (1 << 5) | (1 << 7) | (1 << 8) | (1 << 9) | (1 << 10)
    );

    private const float ProjectileClearanceMargin = 0.03f;
    private const float PointBlankDistance = 0.45f;
    private const float ChaseWithoutLosStoppingDistance = 0.25f;

    // Override per enemy archetype for natural spacing
    protected virtual float PreferredFlankRadius => 2.8f;
    protected virtual float AgentStoppingDistance => 2.2f;
    protected virtual float MinPlayerClearance => 1.45f;

    private static readonly List<EnemyStateManager> ActiveEnemies = new(32);
    private static int nextFlankSlot;
    private static float cachedPlayerNavFixedTime = -1f;
    private static Vector3 cachedPlayerNavPos;
    public static bool FreezeAllAI;

    private Transform enemyColliderTransform;
    private Vector3 initialColliderLocalPos;
    private Vector3 cachedWorldPos;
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
        cachedPlayerNavFixedTime = -1f;
        cachedPlayerNavPos = Vector3.zero;
        FreezeAllAI = false;
    }

    public static IReadOnlyList<EnemyStateManager> AllActiveEnemies => ActiveEnemies;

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
        cachedWorldPos = transform.position;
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
        flankAngleRad = nextFlankSlot++ * 137.508f * Mathf.Deg2Rad;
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
        if (!playerTarget)
            return;

        cachedWorldPos = transform.position;

        if (FreezeAllAI)
        {
            if (agent && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
            return;
        }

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
    /// Prevents kinematic enemy agents from walking inside the player's capsule and shoving them through walls,
    /// while never freezing enemies separated from the player by a wall or floor/roof elevation.
    /// </summary>
    private void EnforcePlayerClearance()
    {
        if (!agent || !agent.isOnNavMesh || agent.isOnOffMeshLink || !playerTarget)
            return;

        if (IsWithinUnobstructedPlayerClearance())
        {
            Vector3 toPlayer = playerTarget.position - transform.position;
            toPlayer.y = 0f;

            // Stop advancing into the player so we never corner-crush them through walls
            agent.isStopped = true;
            if (Vector3.Dot(agent.velocity, toPlayer) > 0f)
                agent.velocity = Vector3.zero;
        }
    }

    protected bool IsWithinUnobstructedPlayerClearance()
    {
        if (!playerTarget)
            return false;

        Vector3 myChest = transform.position + Vector3.up;
        Vector3 playerPos = playerTarget.position;
        if (Mathf.Abs(playerPos.y - myChest.y) > 1.8f)
            return false;

        Vector3 toPlayer = playerPos - transform.position;
        toPlayer.y = 0f;
        float clearance = MinPlayerClearance;
        if (toPlayer.sqrMagnitude >= clearance * clearance)
            return false;

        // Only stop advancing when enemy and player are in the same unobstructed space (not separated by a wall)
        return !Physics.Linecast(myChest, playerPos, worldObstructionMask, QueryTriggerInteraction.Ignore);
    }

    protected static float GetProjectileWorldRadius(GameObject projectilePrefab, float fallback = 0.15f)
    {
        if (!projectilePrefab || !projectilePrefab.TryGetComponent<SphereCollider>(out var col))
            return fallback;

        Vector3 scale = projectilePrefab.transform.lossyScale;
        float maxScale = Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
        return Mathf.Max(0.05f, col.radius * maxScale);
    }

    protected bool HasDirectLineOfSight(float maxRange)
    {
        if (!playerTarget)
            return false;

        Vector3 origin = transform.position + Vector3.up;
        Vector3 targetPos = playerTarget.position;
        Vector3 toTarget = targetPos - origin;
        float dist = toTarget.magnitude;
        if (dist > maxRange)
            return false;

        if (dist <= PointBlankDistance)
            return !Physics.Linecast(origin, targetPos, worldObstructionMask, QueryTriggerInteraction.Ignore);

        if (
            Physics.Raycast(
                origin,
                toTarget / dist,
                out RaycastHit hit,
                dist + 0.5f,
                losLayerMask,
                QueryTriggerInteraction.Ignore
            )
        )
            return hit.collider.CompareTag(CombatCollisionHelper.PlayerTag);

        return false;
    }

    /// <summary>
    /// Validates that a projectile of the given world radius can spawn without overlapping nearby walls
    /// and travel unobstructed to the player. When the enemy is grazing a side wall (NavMesh radius 0.2m
    /// can be narrower than Mago's 0.3m orb), tests small shoulder offsets on the same side of the wall.
    /// </summary>
    protected bool TryGetClearProjectileShot(
        float projectileRadius,
        float maxRange,
        out Vector3 clearSpawnPos,
        out Vector3 aimDirection
    )
    {
        clearSpawnPos = transform.position + Vector3.up;
        aimDirection = transform.forward;
        if (!playerTarget)
            return false;

        Vector3 baseOrigin = transform.position + Vector3.up;
        Vector3 targetPos = playerTarget.position;
        Vector3 toTarget = targetPos - baseOrigin;
        float baseDist = toTarget.magnitude;
        if (baseDist > maxRange)
            return false;

        float clearanceRadius = projectileRadius + ProjectileClearanceMargin;

        if (TryValidateShotFromOrigin(baseOrigin, targetPos, clearanceRadius, maxRange, out aimDirection))
        {
            clearSpawnPos = baseOrigin;
            return true;
        }

        // Only try small shoulder nudges if the center chest overlaps a grazing side wall
        if (!Physics.CheckSphere(baseOrigin, clearanceRadius, worldObstructionMask, QueryTriggerInteraction.Ignore))
            return false;

        Vector3 flatForward = new(toTarget.x, 0f, toTarget.z);
        if (flatForward.sqrMagnitude < 0.0001f)
            flatForward = transform.forward;
        else
            flatForward.Normalize();

        Vector3 right = Vector3.Cross(Vector3.up, flatForward).normalized;
        const float sideNudge = 0.28f;
        const float forwardNudge = 0.22f;

        Vector3 candidateRight = baseOrigin + right * sideNudge;
        if (
            !Physics.Linecast(baseOrigin, candidateRight, worldObstructionMask, QueryTriggerInteraction.Ignore)
            && TryValidateShotFromOrigin(candidateRight, targetPos, clearanceRadius, maxRange, out aimDirection)
        )
        {
            clearSpawnPos = candidateRight;
            return true;
        }

        Vector3 candidateLeft = baseOrigin - right * sideNudge;
        if (
            !Physics.Linecast(baseOrigin, candidateLeft, worldObstructionMask, QueryTriggerInteraction.Ignore)
            && TryValidateShotFromOrigin(candidateLeft, targetPos, clearanceRadius, maxRange, out aimDirection)
        )
        {
            clearSpawnPos = candidateLeft;
            return true;
        }

        Vector3 candidateFwd = baseOrigin + flatForward * forwardNudge;
        if (
            !Physics.Linecast(baseOrigin, candidateFwd, worldObstructionMask, QueryTriggerInteraction.Ignore)
            && TryValidateShotFromOrigin(candidateFwd, targetPos, clearanceRadius, maxRange, out aimDirection)
        )
        {
            clearSpawnPos = candidateFwd;
            return true;
        }

        return false;
    }

    private bool TryValidateShotFromOrigin(
        Vector3 origin,
        Vector3 targetPos,
        float clearanceRadius,
        float maxRange,
        out Vector3 aimDirection
    )
    {
        Vector3 toTarget = targetPos - origin;
        float dist = toTarget.magnitude;
        aimDirection = dist > 0.001f ? toTarget / dist : transform.forward;
        if (dist > maxRange)
            return false;

        // 1. Reject if the projectile would immediately spawn overlapping any wall/floor/ceiling/prop
        if (Physics.CheckSphere(origin, clearanceRadius, worldObstructionMask, QueryTriggerInteraction.Ignore))
            return false;

        // Point-blank fallback: origin may be inside the player's capsule (Raycast ignores backfaces)
        if (dist <= PointBlankDistance)
            return !Physics.Linecast(origin, targetPos, worldObstructionMask, QueryTriggerInteraction.Ignore);

        // 2. Confirm direct center-line LOS reaches the player (not blocked by a wall or prop)
        if (
            !Physics.Raycast(
                origin,
                aimDirection,
                out RaycastHit rayHit,
                dist + 0.5f,
                losLayerMask,
                QueryTriggerInteraction.Ignore
            ) || !rayHit.collider.CompareTag(CombatCollisionHelper.PlayerTag)
        )
            return false;

        // 3. Sweep the full orb radius up to the player's collider surface so doorway corners/walls block shots accurately
        float sweepDistance = Mathf.Max(0f, rayHit.distance - clearanceRadius);
        if (
            sweepDistance > 0.01f
            && Physics.SphereCast(
                origin,
                clearanceRadius,
                aimDirection,
                out _,
                sweepDistance,
                worldObstructionMask,
                QueryTriggerInteraction.Ignore
            )
        )
            return false;

        return true;
    }

    protected bool IsProjectileSegmentClear(Vector3 origin, Vector3 dir, float distance, float projectileRadius)
    {
        if (distance <= 0.01f)
            return true;
        float clearanceRadius = projectileRadius + ProjectileClearanceMargin;
        if (Physics.CheckSphere(origin, clearanceRadius, worldObstructionMask, QueryTriggerInteraction.Ignore))
            return false;
        return !Physics.SphereCast(
            origin,
            clearanceRadius,
            dir,
            out _,
            distance,
            worldObstructionMask,
            QueryTriggerInteraction.Ignore
        );
    }

    protected abstract void UpdateSensing();
    protected abstract void PerformAttack();
    public abstract void ConfigureForWave(WaveSpawner.Wave wave);

    private void UpdateStateMachine()
    {
        if (ambushed)
        {
            if (playerInAttackRange && playerIsVisible)
            {
                walkPointSet = false;
                ambushed = false;
                spotted = true;
                CurrentState = EnemyState.Attacking;
                PerformAttack();
                return;
            }

            CurrentState = EnemyState.Ambushed;
            ChasePlayer();
            return;
        }

        if (!playerInSightRange && !playerInAttackRange && !spotted)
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
        if (!playerTarget)
            return;
        transform.LookAt(new Vector3(playerTarget.position.x, transform.position.y, playerTarget.position.z));
    }

    protected void Patrolling()
    {
        if (!walkPointSet)
            SearchWalkPoint();

        if (walkPointSet && agent && agent.isOnNavMesh)
        {
            agent.stoppingDistance = 0.5f;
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
        if (agent && agent.isOnNavMesh && !agent.isOnOffMeshLink && player)
        {
            Vector3 playerNavPos = GetPlayerNavMeshPosition();
            Vector3 targetPos = ComputeSpreadChaseTarget(playerNavPos);

            // Without LOS (e.g. player camping inside a house), never stop 2.5-3m short outside a doorway/corner
            agent.stoppingDistance = playerIsVisible ? AgentStoppingDistance : ChaseWithoutLosStoppingDistance;

            // Only pause advancing when actually face-to-face with the player (never across a wall)
            if (!IsWithinUnobstructedPlayerClearance())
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
    /// Resolves a NavMesh position in the same unobstructed room as the player, even when the player
    /// is standing on furniture (bed/table) or pressed against an exterior house wall.
    /// </summary>
    protected Vector3 GetPlayerNavMeshPosition()
    {
        float nowFixed = Time.fixedTime;
        if (Mathf.Approximately(cachedPlayerNavFixedTime, nowFixed))
            return cachedPlayerNavPos;

        cachedPlayerNavFixedTime = nowFixed;
        cachedPlayerNavPos = ResolvePlayerNavMeshPositionUncached();
        return cachedPlayerNavPos;
    }

    private Vector3 ResolvePlayerNavMeshPositionUncached()
    {
        Vector3 groundPos = player ? player.groundPosition : playerTarget.position;
        Vector3 playerChest = playerTarget ? playerTarget.position : groundPos + Vector3.up;

        // Fast path: player is standing directly on walkable NavMesh floor
        if (
            NavMesh.SamplePosition(groundPos, out NavMeshHit directHit, 0.85f, NavMesh.AllAreas)
            && !Physics.Linecast(
                playerChest,
                directHit.position + Vector3.up * 0.5f,
                worldObstructionMask,
                QueryTriggerInteraction.Ignore
            )
        )
        {
            return directHit.position;
        }

        // Player is jumping or standing on non-NavMesh furniture (e.g. bed/table inside a house):
        // find the closest NavMesh point that has no wall between it and the player
        Vector3 bestPos = groundPos;
        float bestDistSqr = float.MaxValue;
        bool found = false;

        for (int ring = 0; ring < 2; ring++)
        {
            float radius = ring == 0 ? 1.25f : 2.25f;
            for (int i = 0; i < 8; i++)
            {
                float angle = i * (Mathf.PI * 0.25f);
                Vector3 probe = new(
                    playerChest.x + Mathf.Cos(angle) * radius,
                    groundPos.y,
                    playerChest.z + Mathf.Sin(angle) * radius
                );

                if (!NavMesh.SamplePosition(probe, out NavMeshHit hit, 2.0f, NavMesh.AllAreas))
                    continue;

                if (
                    Physics.Linecast(
                        playerChest,
                        hit.position + Vector3.up * 0.5f,
                        worldObstructionMask,
                        QueryTriggerInteraction.Ignore
                    )
                )
                    continue;

                float dSqr = (hit.position - playerChest).sqrMagnitude;
                if (dSqr < bestDistSqr)
                {
                    bestDistSqr = dSqr;
                    bestPos = hit.position;
                    found = true;
                }
            }

            if (found)
                return bestPos;
        }

        if (NavMesh.SamplePosition(groundPos, out NavMeshHit fallbackHit, 4.0f, NavMesh.AllAreas))
            return fallbackHit.position;

        return groundPos;
    }

    protected bool IsFlankPointInSameRoom(Vector3 playerNavPos, Vector3 candidateNavPos)
    {
        if (NavMesh.Raycast(playerNavPos, candidateNavPos, out _, NavMesh.AllAreas))
            return false;

        Vector3 playerChest = playerTarget ? playerTarget.position : playerNavPos + Vector3.up;
        return !Physics.Linecast(
            playerChest,
            candidateNavPos + Vector3.up * 0.9f,
            worldObstructionMask,
            QueryTriggerInteraction.Ignore
        );
    }

    /// <summary>
    /// Offsets the chase destination onto this enemy's personal flank slot + repels from nearby allies
    /// so groups surround the player in open spaces without snapping destinations outside house walls.
    /// </summary>
    protected virtual Vector3 ComputeSpreadChaseTarget(Vector3 playerNavPos)
    {
        // When we cannot see the player (e.g. player camping inside a house), path directly through doorways into the room
        if (!playerIsVisible)
            return playerNavPos;

        Vector3 toPlayer = playerNavPos - transform.position;
        toPlayer.y = 0f;
        float distSqr = toPlayer.sqrMagnitude;

        // Apply golden-angle flank offset when approaching medium/close range in open LOS
        Vector3 desired = playerNavPos;
        if (distSqr < 400f) // within 20m
        {
            float scale = Mathf.Clamp01(Mathf.Sqrt(distSqr) / 10f);
            float radius = PreferredFlankRadius * Mathf.Lerp(0.65f, 1f, scale);
            Vector3 flankOffset = new Vector3(Mathf.Cos(flankAngleRad), 0f, Mathf.Sin(flankAngleRad)) * radius;
            desired += flankOffset;
        }

        // Add soft separation vector away from nearby allies (uses cachedWorldPos to avoid O(N^2) native Transform reads)
        Vector3 separation = Vector3.zero;
        Vector3 myPos = cachedWorldPos;
        for (int i = 0; i < ActiveEnemies.Count; i++)
        {
            EnemyStateManager other = ActiveEnemies[i];
            if (!other || other == this)
                continue;

            Vector3 diff = myPos - other.cachedWorldPos;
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

        if (
            NavMesh.SamplePosition(desired, out NavMeshHit hit, 2.0f, NavMesh.AllAreas)
            && IsFlankPointInSameRoom(playerNavPos, hit.position)
        )
            return hit.position;

        return playerNavPos;
    }

    public void Ambushed()
    {
        ambushed = true;
        CurrentState = EnemyState.Ambushed;
        if (audioSource && enemyAmbushSound)
            audioSource.PlayOneShot(enemyAmbushSound);
    }

    public void KillEnemy(bool guaranteeAmmoDrop = false)
    {
        if (isDead)
            return;
        isDead = true;

        ObjectPoolManager.SpawnParticle(bloodExplosion, transform.position, Quaternion.identity, 1f);
        SceneCache.PlayPooledSFX(deathSound, sfxMixer);

        if (ammoPack && (guaranteeAmmoDrop || Random.Range(0, 3) == 1))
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
