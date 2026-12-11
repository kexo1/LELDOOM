using UnityEngine;

[CreateAssetMenu(fileName = "LicensedMusicPack", menuName = "LELDOOM/Music Pack")]
public class MusicPack : ScriptableObject
{
    public AudioClip mainMenuSoundtrack;
    public AudioClip startSoundtrack;
    public AudioClip arenaSoundtrack;
    public AudioClip youSurvived;
    public AudioClip youDied;
    public AudioClip unusedSecretSoundtrack;
}
