using TMPro;
using UnityEngine;


public class WeaponSwitching : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Transform playerCameraPos;
    public TMP_Text ammoText;
    public Weapon heldWeapon;

    [Header("Settings")]
    [SerializeField] private float switchTime;

    private int selectedWeapon = 0;
    private Transform[] weapons;

    public int SelectedWeaponIndex => selectedWeapon;
    public int WeaponCount => weapons != null ? weapons.Length : 0;
    public Transform GetWeaponTransform(int index) =>
        weapons != null && index >= 0 && index < weapons.Length ? weapons[index] : null;

    private void Start() 
    {
        SetWeapons();
        Select(selectedWeapon);
    }

    private void Update() 
    {
        if (Time.timeScale == 0f || weapons == null || weapons.Length == 0) return;

        int previousSelectedWeapon = selectedWeapon;
        for (int i = 0; i < weapons.Length; i++)
        {
            if (GameInput.WasWeaponSlotPressed(i))
                selectedWeapon = i;
        }

        // Mouse scroll input for weapon switching
        float scroll = GameInput.WeaponScroll;
        if (Mathf.Abs(scroll) > 0.01f)
        {
            int weaponDelta = (int)Mathf.Sign(scroll);
            int newWeaponIndex = selectedWeapon + weaponDelta;

            newWeaponIndex = Mathf.Clamp(newWeaponIndex, 0, weapons.Length - 1);

            if (newWeaponIndex != selectedWeapon)
                selectedWeapon = newWeaponIndex;
        }

        if (previousSelectedWeapon != selectedWeapon) Select(selectedWeapon);
    }

    public void SetWeapons()
    {
        weapons = new Transform[transform.childCount];

        for (int i = 0; i < transform.childCount; i++)
            weapons[i] = transform.GetChild(i);
    }

    public void Select(int weaponIndex)
    {
        if (weapons == null || weaponIndex < 0 || weaponIndex >= weapons.Length) return;

        selectedWeapon = weaponIndex;
        for (int i = 0; i < weapons.Length; i++)
        {
            if (i == weaponIndex)
            {
                weapons[i].gameObject.SetActive(true);
                heldWeapon = weapons[i].GetComponent<Weapon>();
                heldWeapon.Switch(transform, playerCameraPos, ammoText);
            }
            else
                weapons[i].gameObject.SetActive(false);
        }
    }
}
