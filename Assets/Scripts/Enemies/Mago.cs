using UnityEngine;

public class Mago : EnemyStateManager
{
    [Header("Mago Attacking")]
    public float launchSpeed;
    public float abilityProjectileCount;
    public float abilityProjectileDegree;

    private GameObject projectile;
    private float projectileRadius;

    protected override float PreferredFlankRadius => 3.5f;
    protected override float AgentStoppingDistance => 2.5f;
    protected override float MinPlayerClearance => 1.6f;

    protected override void OnEnemyStart()
    {
        projectile = SceneCache.MagoProjectile;
        projectileRadius = GetProjectileWorldRadius(projectile, 0.3f);
    }

    public override void ConfigureForWave(WaveSpawner.Wave wave)
    {
        ability = wave.magoAbility;
        timeBetweenAttacks = wave.magoAttackSpeed;
        abilityProjectileCount = wave.magoProjectileCount;
        abilityProjectileDegree = wave.magoProjectileDegree;

        if (agent)
            agent.speed = wave.magoSpeed;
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

        playerIsVisible = TryGetClearProjectileShot(projectileRadius, sightRange + 1f, out _, out _);
    }

    protected override void PerformAttack()
    {
        if (agent && agent.isOnNavMesh && !agent.isOnOffMeshLink)
            agent.isStopped = true;

        FacePlayer();

        if (alreadyAttacked)
            return;

        if (
            !TryGetClearProjectileShot(
                projectileRadius,
                attackRange + 1f,
                out Vector3 spawnPos,
                out Vector3 directionToPlayer
            )
        )
        {
            playerIsVisible = false;
            CurrentState = EnemyState.Chasing;
            ChasePlayer();
            return;
        }

        if (ability)
        {
            for (int i = 0; i < abilityProjectileCount; i++)
            {
                Rigidbody bulletRig = ObjectPoolManager.SpawnProjectile(projectile, spawnPos, Quaternion.identity, 2f);
                if (bulletRig)
                {
                    float angleOffset = (i - (abilityProjectileCount - 1) * 0.5f) * abilityProjectileDegree;
                    Vector3 rotatedDirection = Quaternion.AngleAxis(angleOffset, Vector3.up) * directionToPlayer;
                    bulletRig.AddForce(rotatedDirection * launchSpeed, ForceMode.Impulse);
                }
            }
        }
        else
        {
            Rigidbody bulletRig = ObjectPoolManager.SpawnProjectile(projectile, spawnPos, Quaternion.identity, 2f);
            if (bulletRig)
                bulletRig.AddForce(directionToPlayer * launchSpeed, ForceMode.Impulse);
        }

        alreadyAttacked = true;
        if (audioSource && shootSound)
            audioSource.PlayOneShot(shootSound);
        attackCooldownTimer = timeBetweenAttacks;
    }
}
