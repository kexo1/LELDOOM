using UnityEngine;

public class Runner : EnemyStateManager
{
    [Header("Runner Attacking")]
    public int damage;
    public float dashSpeedMultiplier;

    private Camera playerCamera;
    private AttributesManager playerHealth;
    private float baseAgentSpeed;
    private float dashActiveTimer;
    private float dashCooldownTimer;

    protected override float PreferredFlankRadius => 1.55f;
    protected override float AgentStoppingDistance => 1.45f;
    protected override float MinPlayerClearance => 1.35f;

    protected override void OnEnemyStart()
    {
        playerHealth = SceneCache.PlayerAttributes;
        playerCamera = SceneCache.PlayerCamera;
        if (agent) baseAgentSpeed = agent.speed;
        dashCooldownTimer = Random.Range(1.5f, 3f);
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
    }

    protected override void UpdateSensing()
    {
        Vector3 toPlayer = playerTarget.position - transform.position;
        float sightRangePad = sightRange + 0.5f;
        playerInSightRange = toPlayer.sqrMagnitude <= sightRangePad * sightRangePad;

        Vector3 toPlayerFromUpper = playerTarget.position - (transform.position + Vector3.up);
        float attackRangePad = attackRange + 0.5f;
        playerInAttackRange = toPlayerFromUpper.sqrMagnitude <= attackRangePad * attackRangePad;

        if (!playerInSightRange)
        {
            playerIsVisible = false;
            return;
        }

        Vector3 castOrigin = transform.position + Vector3.up;
        Vector3 castTarget = playerTarget.position + Vector3.down - transform.position;

        if (Physics.Raycast(castOrigin, castTarget, out RaycastHit hit, attackRange + 1f, excludedLayerMask))
            playerIsVisible = hit.collider.CompareTag("Player");
        else
            playerIsVisible = false;

        if (ability && playerCamera && dashCooldownTimer <= 0f)
        {
            Vector3 directionToEnemy = transform.position - playerCamera.transform.position;
            float angle = Vector3.Angle(playerCamera.transform.forward, directionToEnemy);
            if (angle <= playerCamera.fieldOfView * 0.75f)
                TryStartDash(toPlayer.sqrMagnitude);
        }
    }

    private void TryStartDash(float distSqr)
    {
        if (!agent) return;

        if (distSqr > attackRange * attackRange && distSqr <= sightRange * sightRange)
        {
            agent.speed = baseAgentSpeed * dashSpeedMultiplier;
            dashActiveTimer = 0.3f;
            dashCooldownTimer = Random.Range(1.5f, 3f);
        }
    }

    protected override void PerformAttack()
    {
        if (agent) agent.isStopped = true;
        FacePlayer();

        if (alreadyAttacked) return;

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
