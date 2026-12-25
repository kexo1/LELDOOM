using UnityEngine;
using UnityEngine.SceneManagement;

public class AudioManager : MonoBehaviour
{
    [Header("References")]
    public AudioSource musicScore;
    public AudioSource SFXSource;

    [SerializeField]
    private AudioSource unusedSecretAudioSource;

    [Header("Music (Unlicensed / Public Default)")]
    public AudioClip arenaSoundtrack;
    public AudioClip youSurvived;
    public AudioClip youDied;
    public AudioClip startSoundtrack;

    // Populated automatically at build time (or Editor Play Mode) only when USE_LICENSED_MUSIC is enabled.
    [HideInInspector]
    [SerializeField]
    private MusicPack activeLicensedPack;

    [Header("Player")]
    public AudioClip[] slideSound;
    public AudioClip[] landSound;
    public AudioClip[] ammoPickupSound;
    public AudioClip healthPickupSound;
    public AudioClip jumpPadSound;
    public AudioClip enemyHit;
    public AudioClip playerHit;
    public AudioClip slideHit;
    public AudioClip nextWave;
    public AudioClip secretFound;

    private void Awake()
    {
#if UNITY_EDITOR && USE_LICENSED_MUSIC
        if (activeLicensedPack == null)
        {
            activeLicensedPack = UnityEditor.AssetDatabase.LoadAssetAtPath<MusicPack>(
                "Assets/GameAssets/Sounds/Music/Licensed/LicensedMusicPack.asset"
            );
        }
#endif
    }

    private void Start()
    {
        PlayStartMusic();
        ApplyUnusedSecretMusic();
    }

    private void ApplyUnusedSecretMusic()
    {
        if (!unusedSecretAudioSource || !unusedSecretAudioSource.isActiveAndEnabled)
            return;

#if USE_LICENSED_MUSIC
        AudioClip secretClip = activeLicensedPack != null ? activeLicensedPack.unusedSecretSoundtrack : null;
        if (secretClip != null)
        {
            unusedSecretAudioSource.clip = secretClip;
            unusedSecretAudioSource.loop = true;
            unusedSecretAudioSource.Play();
            return;
        }
#endif
        unusedSecretAudioSource.Stop();
        unusedSecretAudioSource.clip = null;
    }

    public void SetBuildLicensedPack(MusicPack pack)
    {
        activeLicensedPack = pack;
    }

    private AudioClip ResolveMusic(AudioClip fallback, AudioClip licensed)
    {
#if USE_LICENSED_MUSIC
        return licensed != null ? licensed : fallback;
#else
        return fallback;
#endif
    }

    public void PlayStartMusic()
    {
        AudioClip licensedClip = null;
        if (activeLicensedPack != null)
        {
            bool isMainMenu = SceneManager.GetActiveScene().name == "Main Menu";
            licensedClip =
                isMainMenu && activeLicensedPack.mainMenuSoundtrack != null
                    ? activeLicensedPack.mainMenuSoundtrack
                    : activeLicensedPack.startSoundtrack;
        }
        PlayMusic(ResolveMusic(startSoundtrack, licensedClip));
    }

    public void PlayArenaMusic()
    {
        PlayMusic(
            ResolveMusic(arenaSoundtrack, activeLicensedPack != null ? activeLicensedPack.arenaSoundtrack : null)
        );
    }

    public void PlayWinMusic()
    {
        PlayMusicOnce(ResolveMusic(youSurvived, activeLicensedPack != null ? activeLicensedPack.youSurvived : null));
    }

    public void PlayDeathMusic()
    {
        PlayMusicOnce(ResolveMusic(youDied, activeLicensedPack != null ? activeLicensedPack.youDied : null));
    }

    public void StopMusic()
    {
        musicScore.Stop();
    }

    public void PlayMusic(AudioClip clip)
    {
        if (!clip || !musicScore)
            return;
        musicScore.clip = clip;
        musicScore.Play();
    }

    public void PlayMusicOnce(AudioClip clip)
    {
        if (!clip || !musicScore)
            return;
        musicScore.PlayOneShot(clip);
    }

    public void PlaySFX(AudioClip clip)
    {
        if (!clip || !SFXSource)
            return;
        SFXSource.PlayOneShot(clip);
    }

    public void PlaySFX(params AudioClip[] clips)
    {
        if (clips == null || clips.Length == 0 || !SFXSource)
            return;
        AudioClip clip = clips[Random.Range(0, clips.Length)];
        if (clip)
            SFXSource.PlayOneShot(clip);
    }
}
