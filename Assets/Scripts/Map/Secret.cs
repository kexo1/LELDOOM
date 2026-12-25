using UnityEngine;

public class Secret : MonoBehaviour
{
    [SerializeField]
    private AudioManager audioManager;

    [SerializeField]
    private AudioClip sfx;
    private bool played;

    public void RunSecret()
    {
        if (!played)
        {
            played = true;
            if (audioManager && sfx)
                audioManager.PlaySFX(sfx);
        }
    }

    public void ResetSecret()
    {
        played = false;
    }
}
