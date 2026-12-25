using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Lightweight, zero-NavMesh background patrol for Main Menu enemies.
/// Uses smooth velocity acceleration/braking, gentle turning, and non-oscillating separation
/// inside the MenuMap room bounds.
/// </summary>
[NoAutoStaticsCleanup]
public class ScenePatrol : MonoBehaviour
{
    private static readonly List<ScenePatrol> ActivePatrollers = new();

    [Header("References")]
    [SerializeField]
    private NavMeshAgent agent;

    [Header("Patrolling")]
    [SerializeField]
    private float moveSpeed = 2.5f;

    [SerializeField]
    private float acceleration = 4.5f;

    [SerializeField]
    private float turnSpeed = 5.5f;

    [SerializeField]
    private float walkPointRange = 4.0f;

    [SerializeField]
    private float wallMarginX = 1.4f;

    [SerializeField]
    private float wallMarginZ = 1.7f;

    [SerializeField]
    private float separationRadius = 1.65f;

    [SerializeField]
    private float separationStrength = 1.1f;

    private Vector3 walkPoint;
    private Vector3 currentVelocity;
    private bool walkPointSet;
    private float pauseTimer;
    private float waypointTimer;
    private Bounds roomBounds;
    private bool hasRoomBounds;
    private float baseY;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => ActivePatrollers.Clear();

    private void OnEnable()
    {
        // Guard against stray ScenePatrol components attached to child mesh objects
        if (transform.parent && transform.parent.GetComponent<ScenePatrol>())
        {
            enabled = false;
            return;
        }
        ActivePatrollers.Add(this);
    }

    private void OnDisable() => ActivePatrollers.Remove(this);

    private void Start()
    {
        if (agent)
            agent.enabled = false;

        // Ensure safe non-zero tuning even if scene serialized old/zero fields
        if (acceleration <= 0.1f)
            acceleration = 4.5f;
        if (turnSpeed <= 0.1f)
            turnSpeed = 5.0f;
        if (wallMarginX <= 0.1f)
            wallMarginX = 1.4f;
        if (wallMarginZ <= 0.1f)
            wallMarginZ = 1.7f;
        if (separationRadius <= 0.1f)
            separationRadius = 1.65f;
        if (separationStrength <= 0.05f)
            separationStrength = 1.1f;

        // Calm, natural stroll speeds for the small 10x8m menu room (avoiding combat 6-8 m/s sprint speeds)
        string n = gameObject.name.ToLowerInvariant();
        if (n.Contains("runner"))
            moveSpeed = 3.1f;
        else if (n.Contains("rambo"))
            moveSpeed = 2.2f;
        else
            moveSpeed = 2.5f;

        baseY = transform.position.y;
        currentVelocity = Vector3.zero;
        ResolveRoomBounds();
        PickNewWalkPoint();
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f)
            return;

        Vector3 pos = transform.position;
        Vector3 targetVelocity = Vector3.zero;

        if (pauseTimer > 0f)
        {
            pauseTimer -= dt;
        }
        else
        {
            if (!walkPointSet)
                PickNewWalkPoint();

            waypointTimer += dt;
            Vector3 toTarget = walkPoint - pos;
            toTarget.y = 0f;
            float dist = toTarget.magnitude;

            if (dist < 0.45f || waypointTimer > 6.5f)
            {
                walkPointSet = false;
                pauseTimer = Random.Range(0.35f, 1.1f);
            }
            else
            {
                // Smooth deceleration as the enemy arrives at its waypoint
                float arrivalScale = Mathf.Clamp01(dist / 1.4f);
                float desiredSpeed = Mathf.Max(0.55f, moveSpeed * arrivalScale);
                targetVelocity = (toTarget / dist) * desiredSpeed;
            }
        }

        // Soft separation from other menu patrollers (blended before smoothing so it never twitches)
        float sepSq = separationRadius * separationRadius;
        for (int i = 0; i < ActivePatrollers.Count; i++)
        {
            ScenePatrol other = ActivePatrollers[i];
            if (!other || other == this)
                continue;

            Vector3 away = pos - other.transform.position;
            away.y = 0f;
            float distSq = away.sqrMagnitude;
            if (distSq > 0.0001f && distSq < sepSq)
            {
                float d = Mathf.Sqrt(distSq);
                float weight = (1f - d / separationRadius) * separationStrength * moveSpeed;
                targetVelocity += (away / d) * weight;
            }
        }

        // Clamp combined target velocity so separation can never boost speed past moveSpeed
        float maxSpeed = moveSpeed;
        if (targetVelocity.sqrMagnitude > maxSpeed * maxSpeed)
            targetVelocity = targetVelocity.normalized * maxSpeed;

        // Smooth acceleration & braking
        currentVelocity = Vector3.MoveTowards(currentVelocity, targetVelocity, acceleration * dt);

        Vector3 nextPos = pos + currentVelocity * dt;
        nextPos.y = baseY;

        if (hasRoomBounds)
        {
            nextPos.x = Mathf.Clamp(nextPos.x, roomBounds.min.x, roomBounds.max.x);
            nextPos.z = Mathf.Clamp(nextPos.z, roomBounds.min.z, roomBounds.max.z);
        }

        transform.position = nextPos;

        if (currentVelocity.sqrMagnitude > 0.04f)
        {
            Quaternion targetRot = Quaternion.LookRotation(currentVelocity.normalized, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, 1f - Mathf.Exp(-turnSpeed * dt));
        }
    }

    private void ResolveRoomBounds()
    {
        Transform floor = transform.parent ? transform.parent.Find("Cube") : null;
        if (floor && floor.TryGetComponent<Renderer>(out var floorRenderer))
        {
            Bounds b = floorRenderer.bounds;
            float minX = b.min.x + wallMarginX;
            float maxX = b.max.x - wallMarginX;
            float minZ = b.min.z + wallMarginZ;
            float maxZ = b.max.z - wallMarginZ;

            if (maxX > minX + 0.5f && maxZ > minZ + 0.5f)
            {
                roomBounds = new Bounds();
                roomBounds.SetMinMax(new Vector3(minX, baseY - 1f, minZ), new Vector3(maxX, baseY + 1f, maxZ));
                hasRoomBounds = true;
                return;
            }
        }

        float r = Mathf.Max(2.5f, walkPointRange);
        roomBounds = new Bounds(transform.position, new Vector3(r * 2f, 2f, r * 2f));
        hasRoomBounds = true;
    }

    private void PickNewWalkPoint()
    {
        Vector3 best = transform.position;
        for (int attempt = 0; attempt < 8; attempt++)
        {
            float x = Random.Range(roomBounds.min.x, roomBounds.max.x);
            float z = Random.Range(roomBounds.min.z, roomBounds.max.z);
            Vector3 candidate = new(x, baseY, z);
            best = candidate;
            if ((candidate - transform.position).sqrMagnitude >= 4.0f)
                break;
        }

        walkPoint = best;
        walkPointSet = true;
        waypointTimer = 0f;
    }
}
