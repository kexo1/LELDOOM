using UnityEngine;

[RequireComponent(typeof(AudioSource))]
public class RadioSound : MonoBehaviour
{
    [SerializeField]
    private AudioClip radioStatic;

    [SerializeField]
    private AudioClip magyar;

    private bool clipForced;

    void Start()
    {
        if (clipForced)
            return;

        int randomNumber = Random.Range(1, 11);
        AudioSource radioAudioSource = GetComponent<AudioSource>();

        if (randomNumber == 1)
            radioAudioSource.clip = magyar;
        else
            radioAudioSource.clip = radioStatic;

        radioAudioSource.Play();
    }

    public void PlayDanikaHouse()
    {
        clipForced = true;
        AudioSource radioAudioSource = GetComponent<AudioSource>();
        if (!radioAudioSource || !magyar)
            return;
        radioAudioSource.clip = magyar;
        radioAudioSource.loop = true;
        radioAudioSource.Play();
    }

    public void PlayStatic()
    {
        clipForced = true;
        AudioSource radioAudioSource = GetComponent<AudioSource>();
        if (!radioAudioSource || !radioStatic)
            return;
        radioAudioSource.clip = radioStatic;
        radioAudioSource.loop = true;
        radioAudioSource.Play();
    }
}
