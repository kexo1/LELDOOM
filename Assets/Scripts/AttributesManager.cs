using UnityEngine;

public class AttributesManager : MonoBehaviour
{
    public int health;
    public bool invincibility;
    private Mago mago;
    private Rambo rambo;
    private Runner runner;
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

    public void DealDamage(GameObject target, int damage)
    {
        if (target == null || !target.TryGetComponent<AttributesManager>(out var atm))
            return;

        if (!atm.invincibility)
        {
            mago = target.GetComponentInParent<Mago>();
            rambo = target.GetComponentInParent<Rambo>();
            runner = target.GetComponentInParent<Runner>();

            // Before taking damage
            if (target.name == "EnemyObject")
                BeforeTakingDamage();

            atm.TakeDamage(damage);

            if (target.name == "PlayerObject")
            {
                if (playerUI == null) playerUI = SceneCache.PlayerUI;
                if (playerUI != null)
                    playerUI.Health_Update(atm.health);

                if (audioManager == null) audioManager = SceneCache.AudioManager;
                if (audioManager != null)
                    audioManager.PlaySFX(audioManager.playerHit);
            }

            if (atm.health <= 0)
                Death(target);
        }
    }

    public void AddHP(int hp)
    {
        health = hp;
        if (playerUI == null) playerUI = SceneCache.PlayerUI;
        if (playerUI != null)
            playerUI.Health_Update(health);
    }

    private void BeforeTakingDamage()
    {   
        // If attacked when not knowing player
        if (mago != null)
        {
            if (!mago.playerInSightRange && !mago.ambushed)
                mago.Ambushed();
        }
        else if (rambo != null)
        {
            if (!rambo.playerInSightRange && !rambo.ambushed)
                rambo.Ambushed();
        }
        else if (runner != null)
        {
            if (!runner.playerInSightRange && !runner.ambushed)
                runner.Ambushed();
        }
    }

    private void Death(GameObject target)
    {
        if (target.name == "EnemyObject")
        {
            if (mago != null)
                mago.KillEnemy();
            else if (rambo != null)
                rambo.KillEnemy();
            else if (runner != null)
                runner.KillEnemy();
        }
    }
}
