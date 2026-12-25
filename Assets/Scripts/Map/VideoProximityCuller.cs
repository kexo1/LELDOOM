using UnityEngine;
using UnityEngine.Video;

/// Pauses a looping VideoPlayer when the player is far away so H.264 decoding
/// and GPU texture uploads do not burn CPU/GPU cycles across the entire match.
[RequireComponent(typeof(VideoPlayer))]
public class VideoProximityCuller : MonoBehaviour
{
    [SerializeField]
    private float playDistance = 24f;

    [SerializeField]
    private float pauseDistance = 30f;

    [SerializeField]
    private float checkInterval = 0.25f;

    private VideoPlayer videoPlayer;
    private Transform playerTransform;
    private float nextCheckTime;
    private float playDistSq;
    private float pauseDistSq;

    private void Awake()
    {
        videoPlayer = GetComponent<VideoPlayer>();
        playDistSq = playDistance * playDistance;
        pauseDistSq = pauseDistance * pauseDistance;
    }

    private void Start()
    {
        if (SceneCache.PlayerObject != null)
        {
            playerTransform = SceneCache.PlayerObject;
        }
        else if (SceneCache.PlayerCamera != null)
        {
            playerTransform = SceneCache.PlayerCamera.transform;
        }
        else if (Camera.main != null)
        {
            playerTransform = Camera.main.transform;
        }

        EvaluateProximity(forcePauseIfFar: true);
    }

    private void Update()
    {
        if (Time.unscaledTime < nextCheckTime)
            return;
        nextCheckTime = Time.unscaledTime + checkInterval;

        if (playerTransform == null)
        {
            if (SceneCache.PlayerObject != null)
            {
                playerTransform = SceneCache.PlayerObject;
            }
            else if (Camera.main != null)
            {
                playerTransform = Camera.main.transform;
            }
            else
            {
                return;
            }
        }

        EvaluateProximity(forcePauseIfFar: false);
    }

    private void EvaluateProximity(bool forcePauseIfFar)
    {
        if (videoPlayer == null || playerTransform == null)
            return;

        float distSq = (transform.position - playerTransform.position).sqrMagnitude;

        if (distSq <= playDistSq)
        {
            if (!videoPlayer.isPlaying)
            {
                videoPlayer.Play();
            }
        }
        else if (distSq >= pauseDistSq || forcePauseIfFar)
        {
            if (videoPlayer.isPlaying)
            {
                videoPlayer.Pause();
            }
        }
    }
}
