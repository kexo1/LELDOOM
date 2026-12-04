using Vector3 = UnityEngine.Vector3;
using UnityEngine;
using UnityEngine.AI;
using System.Collections;
using UnityEngine.Audio;

public class Rambo : MonoBehaviour
{   
    [Header("References")]
    [SerializeField] private NavMeshAgent agent;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioMixer sfxMixer;
    [SerializeField] private AudioClip enemyAmbushSound;
    [SerializeField] private AudioClip deathSound;
    [SerializeField] private AudioClip shootSound;
    [SerializeField] private AudioClip spottedSound;
    [SerializeField] private LayerMask whatIsGround, whatIsPlayer;
    private Transform playerPos;
    private GameObject projectile;
    private GameObject projectileLead;
    private Camera playerCamera;
    private PlayerMovement player;
    private GameObject bloodExplosion;
    private GameObject ammoPack;
    private Rigidbody playerRb;

    [Header("Patrolling")]
    [SerializeField] private Vector3 walkPoint;
    [SerializeField] private bool walkPointSet;
    [SerializeField] private float walkPointRange;

    [Header("Attacking")]
    public float timeBetweenAttacks;
    public float reloadTime;
    public int maxAmmo;
    public bool ability;
    private float ammo;
    private float leftRight = 1f;
    private bool switchDirection = true;
    private bool alreadyAttacked = false;

    [Header("States")]
    public bool playerInSightRange;
    public bool ambushed;
    [SerializeField] private bool playerInAttackRange;
    [SerializeField] private bool playerIsVisible;
    [SerializeField] private float sightRange;
    [SerializeField] private float attackRange;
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
        playerRb = SceneCache.PlayerRb;
        player = SceneCache.PlayerMovement;
        playerPos = SceneCache.PlayerObject;
        projectile = SceneCache.RamboProjectile;
        projectileLead = SceneCache.RamboLeadProjectile;
        playerCamera = SceneCache.PlayerCamera;
        if (projectile != null && projectile.TryGetComponent<SphereCollider>(out var col))
            projectileRadius = col.radius;
        bloodExplosion = SceneCache.BloodExplosion;
        ammoPack = SceneCache.AmmoPack;
        ammo = maxAmmo;

        aiSenseTimer = Random.Range(0f, AiSenseInterval);
    }

    private void FixedUpdate()
    {
        if (playerPos == null) return;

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
        Vector3 toPlayer = playerPos.position - transform.position;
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
        var castTarget = playerPos.position + Vector3.down - transform.position;

        if (Physics.Raycast(castOrigin, castTarget, out RaycastHit hit, attackRange + 1, excludedLayerMask))
        {
            if (hit.collider.gameObject.CompareTag("Player"))
            {
                playerIsVisible = true;

                Vector3 directionToEnemy = transform.position - playerCamera.transform.position;
                float angle = Vector3.Angle(playerCamera.transform.forward, directionToEnemy);

                if (angle <= playerCamera.fieldOfView * 0.75f && playerInSightRange)
                    ZigZag();
                else if (angle > playerCamera.fieldOfView * 0.75f)
                    agent.SetDestination(transform.position);
            }
            else 
                playerIsVisible = false;
        }
        else
        {
            playerIsVisible = false;
        }
    }

    private void ZigZag()
    {
        if (!switchDirection)
        {
            Vector3 toPlayer = playerPos.position - transform.position;

            Vector3 zigzagDirection = Vector3.Cross(toPlayer, Vector3.up).normalized * leftRight;

            float distanceToPlayer = toPlayer.magnitude;
            float desiredShootDistance = attackRange * 0.75f;

            if (distanceToPlayer > desiredShootDistance && distanceToPlayer <= attackRange)
            {   
                // Choose closer distance so that player wouldn't escape
                float newDistance = Mathf.Clamp(distanceToPlayer - 1f, desiredShootDistance, attackRange);
                Vector3 closerDirection = toPlayer.normalized;
                agent.destination = closerDirection * newDistance + transform.position + zigzagDirection * 5f;
            }
            else
                agent.destination = transform.position + zigzagDirection * 5f;

        } else
        {
            leftRight *= -1;
            StartCoroutine(SwitchCooldown());
        }
    }

    private IEnumerator SwitchCooldown()
    {
        switchDirection = false;
        yield return new WaitForSeconds(Random.Range(1.5f, 3f));
        switchDirection = true;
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
        transform.LookAt(new Vector3(playerPos.transform.position.x, transform.position.y, playerPos.transform.position.z));

        if (!alreadyAttacked)
        {   
            Rigidbody bulletRig;
            Vector3 aimDirection;

            // Here it's calculated if player has been going in one direction too long, then predict player movement
            if (player.playerPrediction && ability)
            {
                bulletRig = ObjectPoolManager.SpawnProjectile(projectileLead, transform.position + Vector3.up, Quaternion.identity, 2f);

                Vector3 predictedPos = playerPos.position + Vector3.down + playerRb.linearVelocity * (Vector3.Distance(transform.position, playerPos.position) / 32f);
                aimDirection = (predictedPos - transform.position).normalized;
            }
            else
            {   
                bulletRig = ObjectPoolManager.SpawnProjectile(projectile, transform.position + Vector3.up, Quaternion.identity, 2f);

                aimDirection = (playerPos.position + Vector3.down - transform.position).normalized;
            }
                
            if (bulletRig != null)
                bulletRig.AddForce(aimDirection * 32f, ForceMode.Impulse);

            audioSource.PlayOneShot(shootSound);
            ammo -= 1;
            float delay;
            
            if (ammo <= 0)
            {
                delay = reloadTime;
                ammo = maxAmmo;
            }
            else
                delay = timeBetweenAttacks;

            alreadyAttacked = true;
            Invoke(nameof(ResetAttack), delay);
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