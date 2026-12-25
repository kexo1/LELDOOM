using UnityEngine;

public class WeaponPickUp : PickupBase
{
    [SerializeField]
    private WeaponSwitching weaponSwitching;

    [SerializeField]
    private WaveSpawner waveSpawner;

    [SerializeField]
    private AudioManager audioManager;

    [SerializeField]
    private GameObject malorian;

    [SerializeField]
    private GameObject weaponHolder;

    [SerializeField]
    private GameObject door;

    [SerializeField]
    private GameObject player;

    public GameObject MalorianObject => malorian;

    protected override bool TryConsume(Collider playerCollider)
    {
        if (malorian && weaponHolder)
            malorian.transform.parent = weaponHolder.transform;

        if (weaponSwitching)
        {
            weaponSwitching.SetWeapons();
            weaponSwitching.Select(1);
        }

        if (waveSpawner)
            waveSpawner.StartCoroutine(waveSpawner.WeaponPopUp());

        if (door)
            door.SetActive(true);
        if (player)
            player.transform.position = new Vector3(0f, 1.05f, 0f);
        if (audioManager)
            audioManager.PlaySFX(audioManager.secretFound);

        Destroy(gameObject, 6f);
        return true;
    }
}
