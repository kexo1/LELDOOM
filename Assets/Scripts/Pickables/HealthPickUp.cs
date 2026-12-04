using System;
using UnityEngine;

public class HealthPickUp : MonoBehaviour
{
    public AttributesManager attributesManager;
    [SerializeField] private PlayerScript playerScript;
    private GameObject parent;
    private AudioManager audioManager;
    private bool pickedUp;
    
    private void Start() 
    {
        parent = transform.parent != null ? transform.parent.gameObject : gameObject;
        attributesManager = SceneCache.PlayerAttributes;
        audioManager = SceneCache.AudioManager;
    }

    private void OnTriggerEnter(Collider other)
    {   
        if (pickedUp || !other.CompareTag("Player")) return;
        if (attributesManager == null || playerScript == null) return;

        if (attributesManager.health < playerScript.maxHealth)
        {
            pickedUp = true;
            attributesManager.AddHP(Math.Min(attributesManager.health + 50, playerScript.maxHealth));
            if (audioManager != null)
                audioManager.PlaySFX(audioManager.healthPickupSound);
            Destroy(parent);
        }
    }
}
