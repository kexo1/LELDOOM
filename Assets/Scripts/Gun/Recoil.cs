using UnityEngine;

public class Recoil : MonoBehaviour
{   
    private Vector3 currentRotation;
    private Vector3 targetRotation;
    public Weapon heldWeapon;

    void Update()
    {   
        if (heldWeapon == null || Time.timeScale == 0f) return;

        targetRotation = Vector3.Lerp(targetRotation, Vector3.zero, heldWeapon.returnSpeed * Time.deltaTime);
        currentRotation = Vector3.Slerp(currentRotation, targetRotation, heldWeapon.snapiness * Time.deltaTime);
        transform.localRotation = Quaternion.Euler(currentRotation);
    }

    public void RecoilFire() 
    {   
        if(heldWeapon.scoping) targetRotation += new Vector3(heldWeapon.aimRecoilX, Random.Range(-heldWeapon.aimRecoilY, heldWeapon.aimRecoilY), Random.Range(-heldWeapon.aimRecoilZ, heldWeapon.aimRecoilZ));
        else targetRotation += new Vector3(heldWeapon.recoilX, Random.Range(-heldWeapon.recoilY, heldWeapon.recoilY), Random.Range(-heldWeapon.recoilZ, heldWeapon.recoilZ));
    }

}
