using UnityEngine;

public class ProjectileScript : MonoBehaviour
{
    private GameObject impactParticlePrefab;
    private bool hasHit;
    public int damage;
    public WhichProjectile projectile;

    public enum WhichProjectile
    {
        mago,
        rambo,
    }

    private void Start()
    {
        ResolveImpactPrefab();
    }

    public void ResetForSpawn(int waveDamage)
    {
        damage = waveDamage;
        hasHit = false;
        ResolveImpactPrefab();
    }

    private void ResolveImpactPrefab()
    {
        if (impactParticlePrefab)
            return;

        if (projectile == WhichProjectile.mago)
            impactParticlePrefab = SceneCache.MagoProjectileImpact;
        else if (projectile == WhichProjectile.rambo)
            impactParticlePrefab = SceneCache.RamboProjectileImpact;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (hasHit || CombatCollisionHelper.ShouldIgnoreProjectileHit(other))
            return;

        hasHit = true;

        CombatCollisionHelper.TryDamagePlayerFromCollider(other, damage);

        ResolveImpactPrefab();
        if (impactParticlePrefab)
            ObjectPoolManager.SpawnParticle(impactParticlePrefab, transform.position, Quaternion.identity);

        ObjectPoolManager.Return(gameObject);
    }
}
