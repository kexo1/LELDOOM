using System;
using UnityEngine;

public class HealthPickUp : PickupBase
{
    public AttributesManager attributesManager;

    [SerializeField]
    private PlayerScript playerScript;
    private GameObject parent;
    private AudioManager audioManager;

    private void Start()
    {
        parent = transform.parent ? transform.parent.gameObject : gameObject;
        attributesManager = SceneCache.PlayerAttributes;
        audioManager = SceneCache.AudioManager;
    }

    protected override bool TryConsume(Collider playerCollider)
    {
        if (!attributesManager || !playerScript)
            return false;
        if (attributesManager.health >= playerScript.maxHealth)
            return false;

        attributesManager.AddHP(Math.Min(attributesManager.health + 50, playerScript.maxHealth));
        if (audioManager)
            audioManager.PlaySFX(audioManager.healthPickupSound);

        Destroy(parent);
        return true;
    }
}
