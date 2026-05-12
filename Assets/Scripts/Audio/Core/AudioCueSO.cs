using UnityEngine;

[CreateAssetMenu(menuName = "Game/Audio/Audio Cue")]
public sealed class AudioCueSO : ScriptableObject
{
    [Header("Clips")]
    public AudioClip[] clips;
    [SerializeField] private bool randomizeClip = true;

    [Header("Playback")]
    [SerializeField] private bool loop;
    [SerializeField, Min(0f)] private float minInterval = 0f;
    [SerializeField, Min(0f)] private float volume = 1f;
    [SerializeField] private Vector2 volumeRange = new Vector2(1f, 1f);
    [SerializeField] private Vector2 pitchRange = new Vector2(1f, 1f);
    [SerializeField, Range(0f, 1f)] private float spatialBlend = 0f;

    public bool Loop => loop;
    public float MinInterval => Mathf.Max(0f, minInterval);
    public float SpatialBlend => Mathf.Clamp01(spatialBlend);

    public AudioClip PickClip()
    {
        if (clips == null || clips.Length == 0)
            return null;

        if (!randomizeClip || clips.Length == 1)
            return clips[0];

        int index = Random.Range(0, clips.Length);
        return clips[index];
    }

    public float PickVolume(float volumeScale = 1f)
    {
        float min = Mathf.Min(volumeRange.x, volumeRange.y);
        float max = Mathf.Max(volumeRange.x, volumeRange.y);
        float randomMul = Random.Range(min, max);
        return Mathf.Max(0f, volume) * Mathf.Max(0f, randomMul) * Mathf.Max(0f, volumeScale);
    }

    public float PickPitch(float pitchScale = 1f)
    {
        float min = Mathf.Min(pitchRange.x, pitchRange.y);
        float max = Mathf.Max(pitchRange.x, pitchRange.y);
        float randomPitch = Random.Range(min, max);
        return randomPitch * pitchScale;
    }
}
