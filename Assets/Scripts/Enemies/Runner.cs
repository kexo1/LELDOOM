using Unity.Scripting.LifecycleManagement;
using UnityEngine;

[NoAutoStaticsCleanup]
public class Runner : EnemyStateManager
{
    [Header("Runner Attacking")]
    public int damage;
    public float dashSpeedMultiplier;

    private static int nextRunnerFlankSign;

    private Camera playerCamera;
    private AttributesManager playerHealth;
    private float baseAgentSpeed;
    private float dashActiveTimer;
    private float dashCooldownTimer;
    private float flankSide = 1f;
    private float flankSwitchTimer;

    protected override float PreferredFlankRadius => 0.55f;
    protected override float AgentStoppingDistance => 1.05f;
    protected override float MinPlayerClearance => 1.25f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetRunnerStatics() => nextRunnerFlankSign = 0;

    protected override void OnEnemyStart()
    {
        playerHealth = SceneCache.PlayerAttributes;
        playerCamera = SceneCache.PlayerCamera;
        if (agent)
            baseAgentSpeed = agent.speed;
        dashCooldownTimer = Random.Range(1.2f, 2.5f);
        flankSide = (nextRunnerFlankSign++ % 2 == 0) ? 1f : -1f;
        flankSwitchTimer = Random.Range(2.8f, 5.2f);
    }

    public override void ConfigureForWave(WaveSpawner.Wave wave)
    {
        damage = wave.runnerDamage;
        timeBetweenAttacks = wave.runnerAttackSpeed;
        ability = wave.runnerAbility;
        dashSpeedMultiplier = wave.runnerDashSpeedMultiplier;

        if (agent)
        {
            agent.speed = wave.runnerSpeed;
            agent.acceleration = wave.runnerSpeed * 5f;
            baseAgentSpeed = wave.runnerSpeed;
        }
    }

    protected override void OnEnemyFixedTick(float fixedDt)
    {
        if (dashActiveTimer > 0f)
        {
            dashActiveTimer -= fixedDt;
            if (dashActiveTimer <= 0f && agent)
                agent.speed = baseAgentSpeed;
        }

        if (dashCooldownTimer > 0f)
            dashCooldownTimer -= fixedDt;

        flankSwitchTimer -= fixedDt;
        if (flankSwitchTimer <= 0f)
        {
            flankSide = -flankSide;
            flankSwitchTimer = Random.Range(2.8f, 5.5f);
        }
    }

    protected override Vector3 ComputeSpreadChaseTarget(Vector3 playerNavPos)
    {
        // Without line of sight (e.g. player camping inside a house), path directly through doorways into the room
        if (!playerIsVisible)
            return playerNavPos;

        Vector3 toRunner = transform.position - playerNavPos;
        toRunner.y = 0f;
        float dist = toRunner.magnitude;

        // Close-range or already behind the player: snap straight in for the melee kill
        Vector3 camFwd = playerCamera ? playerCamera.transform.forward : Vector3.forward;
        camFwd.y = 0f;
        if (camFwd.sqrMagnitude > 0.001f)
            camFwd.Normalize();
        else
            camFwd = Vector3.forward;

        Vector3 dirFromPlayer = dist > 0.01f ? toRunner / dist : camFwd;
        float inFrontDot = Vector3.Dot(camFwd, dirFromPlayer);

        // Strong wide melee flanking arc while approaching from the front at 5m..26m in open space
        if (dist > 5.0f && dist < 26f && inFrontDot > 0.05f)
        {
            Vector3 right = Vector3.Cross(Vector3.up, dirFromPlayer).normalized;

            // Swing wider laterally when the player is staring straight at us
            float playerAimPressure = Mathf.Clamp01(inFrontDot);
            float lateralArc = Mathf.Lerp(3.0f, 7.0f, playerAimPressure) * Mathf.Clamp01((dist - 4.2f) / 9f);

            // Curve around the player's shoulder toward their flank
            Vector3 flankGoal = playerNavPos + right * (flankSide * lateralArc) - camFwd * (1.8f * playerAimPressure);

            if (
                UnityEngine.AI.NavMesh.SamplePosition(
                    flankGoal,
                    out UnityEngine.AI.NavMeshHit hit,
                    3.0f,
                    UnityEngine.AI.NavMesh.AllAreas
                ) && IsFlankPointInSameRoom(playerNavPos, hit.position)
            )
                return hit.position;
        }

        // Once close (<= 5m) OR already behind the player: commit straight into melee strike range (never wait behind player!)
        return playerNavPos;
    }

    protected override void UpdateSensing()
    {
        Vector3 toPlayer = playerTarget.position - transform.position;
        float sightRangePad = sightRange + 0.5f;
        playerInSightRange = toPlayer.sqrMagnitude <= sightRangePad * sightRangePad;

        Vector3 toPlayerFromUpper = playerTarget.position - (transform.position + Vector3.up);
        float attackRangePad = attackRange + 0.5f;
        playerInAttackRange = toPlayerFromUpper.sqrMagnitude <= attackRangePad * attackRangePad;

        if (!playerInSightRange && !spotted && !ambushed)
        {
            playerIsVisible = false;
            return;
        }

        playerIsVisible = HasDirectLineOfSight(sightRange + 1f);

        if (ability && playerCamera && dashCooldownTimer <= 0f && playerIsVisible)
        {
            Vector3 directionToEnemy = transform.position - playerCamera.transform.position;
            float angle = Vector3.Angle(playerCamera.transform.forward, directionToEnemy);
            if (angle <= playerCamera.fieldOfView * 0.75f)
                TryStartDash(toPlayer.sqrMagnitude);
        }
    }

    private void TryStartDash(float distSqr)
    {
        if (!agent)
            return;

        if (distSqr > attackRange * attackRange && distSqr <= sightRange * sightRange)
        {
            agent.speed = baseAgentSpeed * dashSpeedMultiplier;
            dashActiveTimer = 0.3f;
            dashCooldownTimer = Random.Range(1.5f, 3f);
        }
    }

    protected override void PerformAttack()
    {
        if (agent && agent.isOnNavMesh && !agent.isOnOffMeshLink)
            agent.isStopped = true;

        FacePlayer();

        if (alreadyAttacked)
            return;

        if (!HasDirectLineOfSight(attackRange + 1f))
        {
            playerIsVisible = false;
            CurrentState = EnemyState.Chasing;
            ChasePlayer();
            return;
        }

        alreadyAttacked = true;
        attackCooldownTimer = timeBetweenAttacks;

        if (playerHealth)
            playerHealth.DealDamage(playerHealth.gameObject, damage);

        if (audioSource && shootSound)
            audioSource.PlayOneShot(shootSound);
    }

    protected override void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position + Vector3.up, attackRange);
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, sightRange);
    }
}
