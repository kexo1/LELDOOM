using UnityEngine;

public class Rambo : EnemyStateManager
{
    [Header("Rambo Attacking")]
    public float reloadTime;
    public int maxAmmo;

    private GameObject projectile;
    private GameObject projectileLead;
    private Camera playerCamera;
    private Rigidbody playerRb;

    private float projectileRadius = 0.15f;
    private float ammo;
    private float leftRight = 1f;
    private float strafeSwitchTimer;

    protected override float PreferredFlankRadius => 4.2f;
    protected override float AgentStoppingDistance => 3.0f;
    protected override float MinPlayerClearance => 1.7f;

    protected override void OnEnemyStart()
    {
        playerRb = SceneCache.PlayerRb;
        playerCamera = SceneCache.PlayerCamera;
        projectile = SceneCache.RamboProjectile;
        projectileLead = SceneCache.RamboLeadProjectile;
        projectileRadius = GetProjectileWorldRadius(projectile, 0.15f);
        ammo = maxAmmo;
        strafeSwitchTimer = Random.Range(1.5f, 3f);
    }

    public override void ConfigureForWave(WaveSpawner.Wave wave)
    {
        timeBetweenAttacks = wave.ramboAttackSpeed;
        reloadTime = wave.ramboReloadTime;
        maxAmmo = wave.ramboMaxAmmo;
        ammo = maxAmmo;
        ability = wave.ramboAbility;

        if (agent)
        {
            agent.speed = wave.ramboSpeed;
            agent.acceleration = wave.ramboSpeed * 8f;
        }
    }

    protected override void OnEnemyFixedTick(float fixedDt)
    {
        if (strafeSwitchTimer > 0f)
            strafeSwitchTimer -= fixedDt;
    }

    protected override void UpdateSensing()
    {
        Vector3 toPlayer = playerTarget.position - transform.position;
        float distSqr = toPlayer.sqrMagnitude;
        float sightRangePad = sightRange + 0.5f;
        float attackRangePad = attackRange + 0.5f;

        playerInSightRange = distSqr <= sightRangePad * sightRangePad;
        playerInAttackRange = distSqr <= attackRangePad * attackRangePad;

        if (!playerInSightRange && !spotted && !ambushed)
        {
            playerIsVisible = false;
            return;
        }

        if (TryGetClearProjectileShot(projectileRadius, attackRange + 1f, out _, out _))
        {
            playerIsVisible = true;

            if (playerCamera)
            {
                Vector3 directionToEnemy = transform.position - playerCamera.transform.position;
                float angle = Vector3.Angle(playerCamera.transform.forward, directionToEnemy);

                if (angle <= playerCamera.fieldOfView * 0.75f)
                    ZigZag();
                else if (agent && agent.isOnNavMesh)
                    agent.SetDestination(transform.position);
            }
        }
        else
        {
            playerIsVisible = false;
        }
    }

    private void ZigZag()
    {
        if (!agent || !agent.isOnNavMesh || agent.isOnOffMeshLink)
            return;

        if (strafeSwitchTimer <= 0f)
        {
            leftRight *= -1f;
            strafeSwitchTimer = Random.Range(1.5f, 3f);
        }

        Vector3 toPlayer = playerTarget.position - transform.position;
        Vector3 zigzagDirection = Vector3.Cross(toPlayer, Vector3.up).normalized * leftRight;
        float distanceToPlayer = toPlayer.magnitude;
        float desiredShootDistance = attackRange * 0.75f;

        agent.isStopped = false;
        if (distanceToPlayer > desiredShootDistance && distanceToPlayer <= attackRange)
        {
            float newDistance = Mathf.Clamp(distanceToPlayer - 1f, desiredShootDistance, attackRange);
            agent.destination = toPlayer.normalized * newDistance + transform.position + zigzagDirection * 5f;
        }
        else
        {
            agent.destination = transform.position + zigzagDirection * 5f;
        }
    }

    protected override void PerformAttack()
    {
        FacePlayer();

        if (alreadyAttacked)
            return;

        if (
            !TryGetClearProjectileShot(
                projectileRadius,
                attackRange + 1f,
                out Vector3 spawnPos,
                out Vector3 aimDirection
            )
        )
        {
            playerIsVisible = false;
            CurrentState = EnemyState.Chasing;
            ChasePlayer();
            return;
        }

        Rigidbody bulletRig;

        if (player && player.playerPrediction && ability && playerRb)
        {
            Vector3 predictedPos =
                playerTarget.position
                + playerRb.linearVelocity * (Vector3.Distance(spawnPos, playerTarget.position) / 32f);
            Vector3 toPredicted = predictedPos - spawnPos;
            float predictedDist = toPredicted.magnitude;
            Vector3 leadDir = predictedDist > 0.001f ? toPredicted / predictedDist : aimDirection;

            if (IsProjectileSegmentClear(spawnPos, leadDir, Mathf.Min(predictedDist, 4f), projectileRadius))
            {
                bulletRig = ObjectPoolManager.SpawnProjectile(projectileLead, spawnPos, Quaternion.identity, 2f);
                aimDirection = leadDir;
            }
            else
            {
                bulletRig = ObjectPoolManager.SpawnProjectile(projectile, spawnPos, Quaternion.identity, 2f);
            }
        }
        else
        {
            bulletRig = ObjectPoolManager.SpawnProjectile(projectile, spawnPos, Quaternion.identity, 2f);
        }

        if (bulletRig)
            bulletRig.AddForce(aimDirection * 32f, ForceMode.Impulse);

        if (audioSource && shootSound)
            audioSource.PlayOneShot(shootSound);

        ammo -= 1f;
        float delay;
        if (ammo <= 0f)
        {
            delay = reloadTime;
            ammo = maxAmmo;
        }
        else
        {
            delay = timeBetweenAttacks;
        }

        alreadyAttacked = true;
        attackCooldownTimer = delay;
    }
}
