using UnityEngine;

public class Secret : MonoBehaviour
{
    [SerializeField] private AudioManager audioManager;
    [SerializeField] private AudioClip sfx;
    private bool played;

    public void RunSecret()
    {
        if (!played)
        {
            played = true;
            audioManager.PlaySFX(sfx);
        }  
    }
}
