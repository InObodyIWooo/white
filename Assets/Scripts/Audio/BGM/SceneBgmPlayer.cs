using UnityEngine;

public sealed class SceneBgmPlayer : MonoBehaviour
{
    [SerializeField] private AudioClip musicClip;
    [SerializeField] private bool loopMusic = true;
    [SerializeField] private bool playOnEnable = true;
    [SerializeField] private bool restartIfSame;
    [SerializeField, Min(0f)] private float fadeOutDuration = 0.2f;
    [SerializeField, Min(0f)] private float fadeInDuration = 0.35f;
    [SerializeField] private bool stopOnDisable;
    [SerializeField, Min(0f)] private float stopFadeOutDuration = 0.2f;

    private void OnEnable()
    {
        if (!playOnEnable)
            return;
        PlayNow();
    }

    private void OnDisable()
    {
        if (!stopOnDisable)
            return;

        AudioManager.StopMusicGlobal(stopFadeOutDuration);
    }

    public void PlayNow()
    {
        if (musicClip == null)
            return;

        AudioManager.PlayMusicGlobal(musicClip, loopMusic, restartIfSame, fadeOutDuration, fadeInDuration);
    }
}
