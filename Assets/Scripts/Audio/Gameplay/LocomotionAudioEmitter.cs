using UnityEngine;

public sealed class LocomotionAudioEmitter : MonoBehaviour
{
    [Header("Footstep Clips")]
    [SerializeField] private AudioClip footstepLeftClip;
    [SerializeField] private AudioClip footstepRightClip;

    [Header("State Clips")]
    [SerializeField] private AudioClip dashClip;
    [SerializeField] private bool dashLoop;
    [SerializeField] private AudioClip rollClip;
    [SerializeField] private bool rollLoop;
    [SerializeField] private AudioClip backstepClip;
    [SerializeField] private bool backstepLoop;

    [Header("Anchors")]
    [SerializeField] private Transform defaultAnchor;
    [SerializeField] private Transform leftFootAnchor;
    [SerializeField] private Transform rightFootAnchor;
    [SerializeField] private bool spatial;
    [SerializeField, Min(0f)] private float volumeScale = 1f;
    [SerializeField, Min(0f)] private float pitch = 1f;

    private AudioSource _activeLoopSource;

    private void Awake()
    {
        if (defaultAnchor == null)
            defaultAnchor = transform;
    }

    public void PlayFootstepLeft() => PlayOneShot(footstepLeftClip, leftFootAnchor);
    public void PlayFootstepRight() => PlayOneShot(footstepRightClip, rightFootAnchor);

    public void PlayDashStart()
    {
        if (dashLoop)
        {
            StartLoop(dashClip);
            return;
        }
        PlayOneShot(dashClip, defaultAnchor);
    }

    public void PlayDashEnd()
    {
        if (dashLoop)
            StopLoop();
    }

    public void PlayRollStart()
    {
        if (rollLoop)
        {
            StartLoop(rollClip);
            return;
        }
        PlayOneShot(rollClip, defaultAnchor);
    }

    public void PlayRollEnd()
    {
        if (rollLoop)
            StopLoop();
    }

    public void PlayBackstepStart()
    {
        if (backstepLoop)
        {
            StartLoop(backstepClip);
            return;
        }
        PlayOneShot(backstepClip, defaultAnchor);
    }

    public void PlayBackstepEnd()
    {
        if (backstepLoop)
            StopLoop();
    }

    private void PlayOneShot(AudioClip clip, Transform anchor)
    {
        if (clip == null)
            return;

        Transform target = anchor != null ? anchor : defaultAnchor;
        if (target == null)
            target = transform;

        AudioManager.PlayClipGlobal(clip, target.position, spatial, volumeScale, pitch);
    }

    private void StartLoop(AudioClip clip)
    {
        if (clip == null)
            return;

        Transform target = defaultAnchor != null ? defaultAnchor : transform;
        StopLoop();
        _activeLoopSource = AudioManager.PlayLoopClipGlobal(clip, target.position, spatial, volumeScale, pitch);
    }

    private void StopLoop()
    {
        if (_activeLoopSource == null)
            return;
        AudioManager.StopLoopGlobal(_activeLoopSource);
        _activeLoopSource = null;
    }

    private void OnDisable()
    {
        StopLoop();
    }

    private void LateUpdate()
    {
        if (_activeLoopSource == null)
            return;

        Transform target = defaultAnchor != null ? defaultAnchor : transform;
        _activeLoopSource.transform.position = target.position;
    }
}
