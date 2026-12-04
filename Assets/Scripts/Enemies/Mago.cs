using Vector3 = UnityEngine.Vector3;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Audio;

public class Mago : MonoBehaviour
{   
    [Header("References")]
    [SerializeField] private NavMeshAgent agent;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioMixer sfxMixer;
    [SerializeField] private AudioClip enemyAmbushSound;
    [SerializeField] private AudioClip enemyHitSound;
    [SerializeField] private AudioClip deathSound;
    [SerializeField] private AudioClip spottedSound;
    [SerializeField] private AudioClip shootSound;
    [SerializeField] private LayerMask whatIsGround, whatIsPlayer;
    private Transform playerObject;
    private PlayerMovement player;
    private GameObject projectile;
    private GameObject bloodExplosion;
    private GameObject ammoPack;
    
    [Header("Attacking")]
    public float timeBetweenAttacks;
    public float launchSpeed;
    public bool ability;
    public float abilityProjectileCount;
    public float abilityProjectileDegree;
    private bool alreadyAttacked = false;

    [Header("Ranges")]
    [SerializeField] private float sightRange;
    [SerializeField] private float attackRange;

    [Header("Patrolling")]
    [SerializeField] private Vector3 walkPoint;
    [SerializeField] private bool walkPointSet;
    [SerializeField] private float walkPointRange;

    [Header("States")]
    public bool playerInSightRange;
    [SerializeField] private bool playerInAttackRange;
    [SerializeField] private bool playerIsVisible;
    public bool ambushed;
    private bool spotted = false;
    private bool isDead = false;
    private float aiSenseTimer;
    private const float AiSenseInterval = 0.1f;

    private float projectileRadius;
    private readonly int excludedLayerMask = ~(1 << 9);

    private void OnEnable()
    {
        SceneCache.RegisterEnemy();
    }

    private void OnDisable()
    {
        SceneCache.UnregisterEnemy();
    }

    private void Start() 
    {
        playerObject = SceneCache.PlayerObject;
        player = SceneCache.PlayerMovement;
        projectile = SceneCache.MagoProjectile;
        if (projectile != null && projectile.TryGetComponent<SphereCollider>(out var col))
            projectileRadius = col.radius;
        bloodExplosion = SceneCache.BloodExplosion;
        ammoPack = SceneCache.AmmoPack;

        // Stagger AI sensing across frames so enemies don't all raycast/repath on the same tick
        aiSenseTimer = Random.Range(0f, AiSenseInterval);
    }

    private void FixedUpdate()
    {
        if (playerObject == null) return;

        aiSenseTimer -= Time.fixedDeltaTime;
        if (aiSenseTimer <= 0f)
        {
            aiSenseTimer += AiSenseInterval;
            GetRanges();
            StateManager();
        }
        else if (!ambushed && playerInSightRange && playerInAttackRange && playerIsVisible)
        {
            AttackPlayer();
        }
    }

    private void StateManager()
    {
        if (!ambushed)
        {
            if (!playerInSightRange && !playerInAttackRange) Patrolling();
            if ((playerInSightRange && !playerInAttackRange) || (playerInSightRange && playerInAttackRange && !playerIsVisible)) ChasePlayer();
            if (playerInSightRange && playerInAttackRange && playerIsVisible) AttackPlayer();

        } else {

            ChasePlayer();
            if (playerInAttackRange)
            {
                walkPointSet = false;
                ambushed = false;
            }
        }
    }

    private void GetRanges()
    {
        Vector3 toPlayer = playerObject.position - transform.position;
        float distSqr = toPlayer.sqrMagnitude;
        float sightRangePad = sightRange + 0.5f;
        float attackRangePad = attackRange + 0.5f;

        playerInSightRange = distSqr <= sightRangePad * sightRangePad;
        playerInAttackRange = distSqr <= attackRangePad * attackRangePad;

        if (!playerInSightRange)
        {
            playerIsVisible = false;
            return;
        }

        var castOrigin = transform.position + Vector3.up;
        var castTarget = playerObject.position + Vector3.down - transform.position;

        if (Physics.Raycast(castOrigin, castTarget, out RaycastHit hit, attackRange + 1, excludedLayerMask))
        {
            playerIsVisible = hit.collider.gameObject.CompareTag("Player");
        }
        else
        {
            playerIsVisible = false;
        }
    }
    
    private void Patrolling()
    {
        if (!walkPointSet) SearchWalkPoint();

        if (walkPointSet)
            agent.SetDestination(walkPoint);

        Vector3 distanceToWalkPoint = transform.position - walkPoint;

        if (distanceToWalkPoint.sqrMagnitude < 1f)
            walkPointSet = false;
    }

    private void ChasePlayer()
    {
        agent.SetDestination(player.groundPosition);
        walkPointSet = false;
        agent.isStopped = false;

        if (!spotted)
        {
            if(Random.Range(0, 3) == 1)
            {
                audioSource.PlayOneShot(spottedSound);
            }
            spotted = true;
        }
    }

    public void Ambushed()
    {
        ambushed = true;
        audioSource.PlayOneShot(enemyAmbushSound);
    }

    private void AttackPlayer()
    {   
        agent.isStopped = true;
        transform.LookAt(new Vector3(playerObject.transform.position.x, transform.position.y, playerObject.transform.position.z));

        if (!alreadyAttacked)
        {   
            if (ability)
            {
                Vector3 spawnPos = transform.position + Vector3.up;
                Vector3 directionToPlayer = (playerObject.transform.position + Vector3.down - transform.position).normalized;
                for (int i = 0; i < abilityProjectileCount; i++)
                {
                    Rigidbody bulletRig = ObjectPoolManager.SpawnProjectile(projectile, spawnPos, Quaternion.identity, 2f);
                    if (bulletRig != null)
                    {
                        float angleOffset = (i - (abilityProjectileCount - 1) * 0.5f) * abilityProjectileDegree;
                        Quaternion rotation = Quaternion.AngleAxis(angleOffset, Vector3.up);
                        Vector3 rotatedDirection = rotation * directionToPlayer;
                        bulletRig.AddForce(rotatedDirection * launchSpeed, ForceMode.Impulse);
                    }
                }
            }
            else
            {   
                Rigidbody bulletRig = ObjectPoolManager.SpawnProjectile(projectile, transform.position + Vector3.up, Quaternion.identity, 2f);
                if (bulletRig != null)
                {
                    Vector3 directionToPlayer = (playerObject.transform.position + Vector3.down - transform.position).normalized;
                    bulletRig.AddForce(directionToPlayer * launchSpeed, ForceMode.Impulse);
                }
            }
                
            alreadyAttacked = true;
            audioSource.PlayOneShot(shootSound);
            Invoke(nameof(ResetAttack), timeBetweenAttacks);
        }
    }

    private void ResetAttack()
    {
        alreadyAttacked = false;
    }

    private void SearchWalkPoint()
    {
        float randomZ = Random.Range(-walkPointRange, walkPointRange);
        float randomX = Random.Range(-walkPointRange, walkPointRange);
        Vector3 randomPoint = transform.position + new Vector3(randomX, 0f, randomZ);

        if (NavMesh.SamplePosition(randomPoint, out NavMeshHit hit, walkPointRange, NavMesh.AllAreas))
        {
            // Choose the random point based on the agent's current position and walk point
            Vector3 agentToRandomPoint = hit.position - transform.position;
            randomPoint = hit.position + agentToRandomPoint.normalized * 2f;

            if (NavMesh.SamplePosition(randomPoint, out hit, walkPointRange, NavMesh.AllAreas))
            {
                walkPoint = hit.position;
                walkPointSet = true;
            }
        }
    }

    public void KillEnemy()
    {
        if (isDead) return;
        isDead = true;

        ObjectPoolManager.SpawnParticle(bloodExplosion, transform.position, Quaternion.identity, 1f);
        SceneCache.PlayPooledSFX(deathSound, sfxMixer);

        if (Random.Range(0, 3) == 1)
        {
            var origin = transform.position + Vector3.up;
            Instantiate(ammoPack, origin, Quaternion.identity);
        }

        Destroy(gameObject);
    }

    private void OnDrawGizmosSelected() 
    {
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, attackRange);
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, sightRange);
    }
}
