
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
        rambo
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
        if (impactParticlePrefab != null) return;

        if (projectile == WhichProjectile.mago)
            impactParticlePrefab = SceneCache.MagoProjectileImpact;
        else if (projectile == WhichProjectile.rambo)
            impactParticlePrefab = SceneCache.RamboProjectileImpact;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (hasHit) return;

        if (other.gameObject.name == "EnemyObject" || other.gameObject.CompareTag("Pickables") || other.gameObject.CompareTag("Projectile"))
            return;

        hasHit = true;

        if (other.gameObject.name == "PlayerObject" && other.TryGetComponent<AttributesManager>(out var atm))
            atm.DealDamage(atm.gameObject, damage);

        ResolveImpactPrefab();
        if (impactParticlePrefab != null)
        {
            ObjectPoolManager.SpawnParticle(impactParticlePrefab, transform.position, Quaternion.identity);
        }

        ObjectPoolManager.Return(gameObject);
    }
}