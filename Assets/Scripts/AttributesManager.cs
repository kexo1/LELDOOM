using UnityEngine;

public class AttributesManager : MonoBehaviour
{
    public int health;
    public bool invincibility;

    private PlayerUI playerUI;
    private AudioManager audioManager;

    private void Start()
    {
        playerUI = SceneCache.PlayerUI;
        audioManager = SceneCache.AudioManager;
    }

    public void TakeDamage(int amount)
    {
        health -= amount;
    }

    public void DealDamage(GameObject target, int damage, bool guaranteeAmmoDrop = false)
    {
        if (!target || !target.TryGetComponent<AttributesManager>(out var atm))
            return;

        if (atm.invincibility)
            return;

        bool isEnemy = target.name == "EnemyObject";
        EnemyStateManager enemy = isEnemy ? target.GetComponentInParent<EnemyStateManager>() : null;

        if (enemy && !enemy.playerInSightRange && !enemy.ambushed)
            enemy.Ambushed();

        atm.TakeDamage(damage);

        if (target.name == "PlayerObject")
        {
            if (!playerUI)
                playerUI = SceneCache.PlayerUI;
            if (playerUI)
                playerUI.Health_Update(atm.health);

            if (!audioManager)
                audioManager = SceneCache.AudioManager;
            if (audioManager)
                audioManager.PlaySFX(audioManager.playerHit);
        }

        if (atm.health <= 0 && enemy)
            enemy.KillEnemy(guaranteeAmmoDrop);
    }

    public void AddHP(int hp)
    {
        health = hp;
        if (!playerUI)
            playerUI = SceneCache.PlayerUI;
        if (playerUI)
            playerUI.Health_Update(health);
    }
}
