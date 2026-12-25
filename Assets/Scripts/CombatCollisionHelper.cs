using System;
using UnityEngine;

/// <summary>
/// Centralizes combat collision rules (projectile filtering, enemy/player damage routing,
/// and slide-ram impacts) so layer/tag/object-name checks live in one single place.
/// </summary>
public static class CombatCollisionHelper
{
    public const int PlayerLayer = 3;
    public const int GroundLayer = 6;
    public const int BulletLayer = 9;
    public const int EnemyLayer = 10;

    public const string PlayerTag = "Player";
    public const string PickablesTag = "Pickables";
    public const string ProjectileTag = "Projectile";
    public const string EnemyObjectName = "EnemyObject";
    public const string PlayerObjectName = "PlayerObject";

    public static bool ShouldIgnoreProjectileHit(Collider other)
    {
        if (!other || other.isTrigger)
            return true;
        GameObject go = other.gameObject;
        return go.name == EnemyObjectName || go.CompareTag(PickablesTag) || go.CompareTag(ProjectileTag);
    }

    public static bool TryDamagePlayerFromCollider(Collider other, int damage)
    {
        if (!other || other.gameObject.name != PlayerObjectName)
            return false;
        if (!other.TryGetComponent<AttributesManager>(out var atm))
            return false;

        atm.DealDamage(atm.gameObject, damage);
        return true;
    }

    public static bool TryHandleSlideEnemyImpact(
        Collision collision,
        bool isSliding,
        float currentMoveSpeed,
        float minImpactSpeed,
        AudioManager audioManager,
        AttributesManager playerHealth,
        PlayerScript playerScript
    )
    {
        if (!isSliding || currentMoveSpeed <= minImpactSpeed)
            return false;
        if (collision.gameObject.name != EnemyObjectName)
            return false;
        if (!collision.transform.TryGetComponent<AttributesManager>(out var enemyAtm))
            return false;

        enemyAtm.DealDamage(enemyAtm.gameObject, 50, guaranteeAmmoDrop: true);

        if (audioManager)
            audioManager.PlaySFX(audioManager.slideHit);

        if (playerHealth && playerScript)
            playerHealth.AddHP(Math.Min(playerHealth.health + 10, playerScript.maxHealth));

        return true;
    }
}
