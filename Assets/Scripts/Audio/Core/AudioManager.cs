using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public sealed class AudioManager : MonoBehaviour
{
    public static AudioManager Instance => _instance;

    [Header("Global")]
    [SerializeField] private bool setAsGlobalOnAwake = true;
    [SerializeField] private bool keepAcrossScenes = true;
    [SerializeField] private bool destroyDuplicateInstances = true;

    [Header("Volume")]
    [SerializeField, Range(0f, 1f)] private float masterVolume = 1f;
    [SerializeField, Range(0f, 1f)] private float sfxVolume = 1f;
    [SerializeField, Range(0f, 1f)] private float musicVolume = 1f;

    [Header("SFX Pool")]
    [SerializeField, Min(1)] private int sfxVoices = 24;
    [SerializeField] private Transform sfxContainer;
    [SerializeField] private bool defaultSfxSpatial = false;
    [SerializeField, Range(0f, 1f)] private float defaultSfxSpatialBlend = 0f;

    [Header("Music")]
    [SerializeField] private AudioSource musicSource;
    [SerializeField] private bool useUnscaledTimeForMusicFade = true;

    private static AudioManager _instance;
    private readonly List<AudioSource> _sfxSources = new();
    private readonly Dictionary<AudioCueSO, float> _cueLastPlayTime = new();
    private int _voiceCursor;
    private Coroutine _musicFadeRoutine;

    private void Awake()
    {
        EnsureGlobalInstance();
        if (setAsGlobalOnAwake && _instance != this)
            return;

        EnsureSfxPool();
        EnsureMusicSource();
        ApplyRuntimeVolumes();
    }

    private void Update()
    {
        ApplyRuntimeVolumes();
    }

    public void SetMasterVolume(float value)
    {
        masterVolume = Mathf.Clamp01(value);
        ApplyRuntimeVolumes();
    }

    public void SetSfxVolume(float value)
    {
        sfxVolume = Mathf.Clamp01(value);
        ApplyRuntimeVolumes();
    }

    public void SetMusicVolume(float value)
    {
        musicVolume = Mathf.Clamp01(value);
        ApplyRuntimeVolumes();
    }

    public bool PlayClip(AudioClip clip, Vector3 position, bool spatial = false, float volumeScale = 1f, float pitch = 1f)
    {
        if (clip == null)
            return false;

        AudioSource source = AcquireSfxSource();
        if (source == null)
            return false;

        source.Stop();
        source.transform.position = position;
        source.clip = clip;
        source.loop = false;
        source.pitch = pitch;
        source.spatialBlend = spatial ? 1f : 0f;
        source.volume = Mathf.Max(0f, volumeScale) * masterVolume * sfxVolume;
        source.Play();
        return true;
    }

    public AudioSource PlayLoopClip(AudioClip clip, Vector3 position, bool spatial = false, float volumeScale = 1f, float pitch = 1f)
    {
        if (clip == null)
            return null;

        AudioSource source = AcquireSfxSource();
        if (source == null)
            return null;

        source.Stop();
        source.transform.position = position;
        source.clip = clip;
        source.loop = true;
        source.pitch = pitch;
        source.spatialBlend = spatial ? 1f : 0f;
        source.volume = Mathf.Max(0f, volumeScale) * masterVolume * sfxVolume;
        source.Play();
        return source;
    }

    public void StopLoop(AudioSource source)
    {
        if (source == null)
            return;
        source.Stop();
        source.loop = false;
    }

    public bool PlaySfx(AudioCueSO cue, Vector3 position, bool spatial = false, float volumeScale = 1f, float pitchScale = 1f)
    {
        if (cue == null)
            return false;

        AudioClip clip = cue.PickClip();
        if (clip == null)
            return false;

        float now = Time.unscaledTime;
        if (cue.MinInterval > 0f && _cueLastPlayTime.TryGetValue(cue, out float last))
        {
            if (now - last < cue.MinInterval)
                return false;
        }
        _cueLastPlayTime[cue] = now;

        AudioSource source = AcquireSfxSource();
        if (source == null)
            return false;

        source.Stop();
        source.transform.position = position;
        source.clip = clip;
        source.loop = cue.Loop;
        source.pitch = cue.PickPitch(pitchScale);
        source.spatialBlend = spatial
            ? cue.SpatialBlend
            : (defaultSfxSpatial ? defaultSfxSpatialBlend : 0f);
        source.volume = cue.PickVolume(volumeScale) * masterVolume * sfxVolume;
        source.Play();
        return true;
    }

    public bool PlaySfx2D(AudioCueSO cue, float volumeScale = 1f, float pitchScale = 1f)
    {
        return PlaySfx(cue, transform.position, false, volumeScale, pitchScale);
    }

    public void StopMusic(float fadeOutDuration = 0f)
    {
        if (musicSource == null)
            return;

        if (_musicFadeRoutine != null)
            StopCoroutine(_musicFadeRoutine);

        if (fadeOutDuration <= 0f)
        {
            musicSource.Stop();
            return;
        }

        _musicFadeRoutine = StartCoroutine(CoFadeMusicStop(fadeOutDuration));
    }

    public bool PlayMusic(AudioCueSO cue, bool restartIfSame = false, float fadeOutDuration = 0.15f, float fadeInDuration = 0.35f)
    {
        if (musicSource == null || cue == null)
            return false;

        AudioClip clip = cue.PickClip();
        if (clip == null)
            return false;

        if (!restartIfSame && musicSource.clip == clip && musicSource.isPlaying)
            return true;

        if (_musicFadeRoutine != null)
            StopCoroutine(_musicFadeRoutine);
        _musicFadeRoutine = StartCoroutine(CoPlayMusic(clip, cue, fadeOutDuration, fadeInDuration));
        return true;
    }

    public static bool PlaySfxGlobal(AudioCueSO cue, Vector3 position, bool spatial = false, float volumeScale = 1f, float pitchScale = 1f)
    {
        return _instance != null && _instance.PlaySfx(cue, position, spatial, volumeScale, pitchScale);
    }

    public static bool PlayClipGlobal(AudioClip clip, Vector3 position, bool spatial = false, float volumeScale = 1f, float pitch = 1f)
    {
        return _instance != null && _instance.PlayClip(clip, position, spatial, volumeScale, pitch);
    }

    public static AudioSource PlayLoopClipGlobal(AudioClip clip, Vector3 position, bool spatial = false, float volumeScale = 1f, float pitch = 1f)
    {
        return _instance != null ? _instance.PlayLoopClip(clip, position, spatial, volumeScale, pitch) : null;
    }

    public static void StopLoopGlobal(AudioSource source)
    {
        _instance?.StopLoop(source);
    }

    public static bool PlaySfx2DGlobal(AudioCueSO cue, float volumeScale = 1f, float pitchScale = 1f)
    {
        return _instance != null && _instance.PlaySfx2D(cue, volumeScale, pitchScale);
    }

    public static bool PlayMusicGlobal(AudioCueSO cue, bool restartIfSame = false, float fadeOutDuration = 0.15f, float fadeInDuration = 0.35f)
    {
        return _instance != null && _instance.PlayMusic(cue, restartIfSame, fadeOutDuration, fadeInDuration);
    }

    public bool PlayMusic(AudioClip clip, bool loop = true, bool restartIfSame = false, float fadeOutDuration = 0.15f, float fadeInDuration = 0.35f)
    {
        if (musicSource == null || clip == null)
            return false;

        if (!restartIfSame && musicSource.clip == clip && musicSource.isPlaying)
            return true;

        if (_musicFadeRoutine != null)
            StopCoroutine(_musicFadeRoutine);
        _musicFadeRoutine = StartCoroutine(CoPlayMusicClip(clip, loop, masterVolume * musicVolume, fadeOutDuration, fadeInDuration));
        return true;
    }

    public static bool PlayMusicGlobal(AudioClip clip, bool loop = true, bool restartIfSame = false, float fadeOutDuration = 0.15f, float fadeInDuration = 0.35f)
    {
        return _instance != null && _instance.PlayMusic(clip, loop, restartIfSame, fadeOutDuration, fadeInDuration);
    }

    public static void StopMusicGlobal(float fadeOutDuration = 0f)
    {
        _instance?.StopMusic(fadeOutDuration);
    }

    private void EnsureGlobalInstance()
    {
        if (!setAsGlobalOnAwake)
            return;

        if (_instance != null && _instance != this)
        {
            Debug.LogWarning($"[Audio] Duplicate AudioManager found on {name}, keeping {_instance.name}.", this);
            if (destroyDuplicateInstances)
                Destroy(gameObject);
            return;
        }

        _instance = this;
        if (keepAcrossScenes)
            DontDestroyOnLoad(gameObject);
    }

    private void EnsureSfxPool()
    {
        if (sfxContainer == null)
        {
            GameObject go = new GameObject("SfxVoices");
            go.transform.SetParent(transform, false);
            sfxContainer = go.transform;
        }

        for (int i = _sfxSources.Count; i < sfxVoices; i++)
        {
            GameObject go = new GameObject($"SfxVoice_{i:00}");
            go.transform.SetParent(sfxContainer, false);
            AudioSource source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = defaultSfxSpatial ? defaultSfxSpatialBlend : 0f;
            _sfxSources.Add(source);
        }
    }

    private void EnsureMusicSource()
    {
        if (musicSource != null)
            return;

        GameObject go = new GameObject("MusicSource");
        go.transform.SetParent(transform, false);
        musicSource = go.AddComponent<AudioSource>();
        musicSource.playOnAwake = false;
        musicSource.loop = true;
        musicSource.spatialBlend = 0f;
    }

    private AudioSource AcquireSfxSource()
    {
        EnsureSfxPool();

        for (int i = 0; i < _sfxSources.Count; i++)
        {
            int idx = (_voiceCursor + i) % _sfxSources.Count;
            AudioSource candidate = _sfxSources[idx];
            if (candidate == null) continue;
            if (candidate.isPlaying) continue;
            _voiceCursor = (idx + 1) % _sfxSources.Count;
            return candidate;
        }

        AudioSource fallback = _sfxSources[_voiceCursor];
        _voiceCursor = (_voiceCursor + 1) % _sfxSources.Count;
        return fallback;
    }

    private void ApplyRuntimeVolumes()
    {
        float musicMul = masterVolume * musicVolume;
        if (musicSource != null && _musicFadeRoutine == null)
            musicSource.volume = musicMul;
    }

    private IEnumerator CoPlayMusic(AudioClip clip, AudioCueSO cue, float fadeOutDuration, float fadeInDuration)
    {
        float dt;
        float targetVolume = masterVolume * musicVolume * cue.PickVolume(1f);

        if (musicSource.isPlaying && fadeOutDuration > 0f)
        {
            float from = musicSource.volume;
            float t = 0f;
            while (t < fadeOutDuration)
            {
                dt = useUnscaledTimeForMusicFade ? Time.unscaledDeltaTime : Time.deltaTime;
                t += dt;
                float k = Mathf.Clamp01(t / fadeOutDuration);
                musicSource.volume = Mathf.Lerp(from, 0f, k);
                yield return null;
            }
        }

        musicSource.Stop();
        musicSource.clip = clip;
        musicSource.loop = cue.Loop;
        musicSource.pitch = 1f;
        musicSource.volume = 0f;
        musicSource.Play();

        if (fadeInDuration <= 0f)
        {
            musicSource.volume = targetVolume;
            _musicFadeRoutine = null;
            yield break;
        }

        float timer = 0f;
        while (timer < fadeInDuration)
        {
            dt = useUnscaledTimeForMusicFade ? Time.unscaledDeltaTime : Time.deltaTime;
            timer += dt;
            float k = Mathf.Clamp01(timer / fadeInDuration);
            musicSource.volume = Mathf.Lerp(0f, targetVolume, k);
            yield return null;
        }

        musicSource.volume = targetVolume;
        _musicFadeRoutine = null;
    }

    private IEnumerator CoPlayMusicClip(AudioClip clip, bool loop, float targetVolume, float fadeOutDuration, float fadeInDuration)
    {
        float dt;
        targetVolume = Mathf.Max(0f, targetVolume);

        if (musicSource.isPlaying && fadeOutDuration > 0f)
        {
            float from = musicSource.volume;
            float t = 0f;
            while (t < fadeOutDuration)
            {
                dt = useUnscaledTimeForMusicFade ? Time.unscaledDeltaTime : Time.deltaTime;
                t += dt;
                float k = Mathf.Clamp01(t / fadeOutDuration);
                musicSource.volume = Mathf.Lerp(from, 0f, k);
                yield return null;
            }
        }

        musicSource.Stop();
        musicSource.clip = clip;
        musicSource.loop = loop;
        musicSource.pitch = 1f;
        musicSource.volume = 0f;
        musicSource.Play();

        if (fadeInDuration <= 0f)
        {
            musicSource.volume = targetVolume;
            _musicFadeRoutine = null;
            yield break;
        }

        float timer = 0f;
        while (timer < fadeInDuration)
        {
            dt = useUnscaledTimeForMusicFade ? Time.unscaledDeltaTime : Time.deltaTime;
            timer += dt;
            float k = Mathf.Clamp01(timer / fadeInDuration);
            musicSource.volume = Mathf.Lerp(0f, targetVolume, k);
            yield return null;
        }

        musicSource.volume = targetVolume;
        _musicFadeRoutine = null;
    }

    private IEnumerator CoFadeMusicStop(float fadeOutDuration)
    {
        float from = musicSource.volume;
        float timer = 0f;
        while (timer < fadeOutDuration)
        {
            float dt = useUnscaledTimeForMusicFade ? Time.unscaledDeltaTime : Time.deltaTime;
            timer += dt;
            float k = Mathf.Clamp01(timer / fadeOutDuration);
            musicSource.volume = Mathf.Lerp(from, 0f, k);
            yield return null;
        }

        musicSource.Stop();
        musicSource.volume = masterVolume * musicVolume;
        _musicFadeRoutine = null;
    }
}
