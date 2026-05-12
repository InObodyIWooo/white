using System;
using System.Reflection;
using UnityEngine;

public sealed class FxCameraShakeManager : MonoBehaviour
{
    public static FxCameraShakeManager Instance => _instance;

    [Header("Global")]
    [SerializeField] private bool setAsGlobalOnAwake = true;
    [SerializeField] private bool keepAcrossScenes;
    [SerializeField] private bool destroyDuplicateInstances = true;

    [Header("Cinemachine Noise Target")]
    [SerializeField] private MonoBehaviour virtualCamera;
    [SerializeField] private bool autoFindVirtualCamera = true;
    [SerializeField] private bool logResolveWarning = true;

    [Header("Shake")]
    [SerializeField] private bool useUnscaledTime = true;
    [SerializeField, Min(0f)] private float frequencyGainWhileShake = 1f;
    [SerializeField, Min(0f)] private float amplitudeScale = 1f;
    [SerializeField, Min(0f)] private float decayPerSecond = 7f;

    private static FxCameraShakeManager _instance;

    private float _remainingTime;
    private float _amplitude;

    private object _noise;
    private MemberInfo _ampMember;
    private MemberInfo _freqMember;
    private float _baseAmplitude;
    private float _baseFrequency;
    private bool _resolved;
    private bool _warnedMissingNoise;

    private static readonly string[] NoiseTypeNames =
    {
        "Cinemachine.CinemachineBasicMultiChannelPerlin, Cinemachine",
        "Unity.Cinemachine.CinemachineBasicMultiChannelPerlin, Unity.Cinemachine"
    };

    private void Awake()
    {
        EnsureGlobalInstance();
        if (setAsGlobalOnAwake && _instance != this)
            return;

        ResolveNoiseIfNeeded();
    }

    private void OnDisable()
    {
        if (_instance == this)
            RestoreNoise();
    }

    private void LateUpdate()
    {
        ResolveNoiseIfNeeded();
        if (_noise == null)
            return;

        float dt = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
        if (_remainingTime <= 0f || _amplitude <= 0f)
        {
            RestoreNoise();
            return;
        }

        _remainingTime = Mathf.Max(0f, _remainingTime - dt);
        _amplitude = Mathf.Max(0f, _amplitude - decayPerSecond * dt);

        SetMemberValue(_ampMember, _baseAmplitude + _amplitude * amplitudeScale);
        SetMemberValue(_freqMember, _baseFrequency + frequencyGainWhileShake);

        if (_remainingTime <= 0f && _amplitude <= 0f)
            RestoreNoise();
    }

    public void RequestShake(float duration, float amplitude)
    {
        if (duration <= 0f || amplitude <= 0f)
            return;

        ResolveNoiseIfNeeded();
        if (_noise == null)
            return;

        _remainingTime = Mathf.Max(_remainingTime, duration);
        _amplitude = Mathf.Max(_amplitude, amplitude);
    }

    public static void Request(float duration, float amplitude)
    {
        if (_instance == null)
            return;
        _instance.RequestShake(duration, amplitude);
    }

    private void EnsureGlobalInstance()
    {
        if (!setAsGlobalOnAwake)
            return;

        if (_instance != null && _instance != this)
        {
            Debug.LogWarning($"[FX] Duplicate FxCameraShakeManager found on {name}, keeping {_instance.name}.", this);
            if (destroyDuplicateInstances)
                Destroy(gameObject);
            return;
        }

        _instance = this;
        if (keepAcrossScenes)
            DontDestroyOnLoad(gameObject);
    }

    private void ResolveNoiseIfNeeded()
    {
        if (_resolved && _noise != null)
            return;

        object vcam = virtualCamera != null ? virtualCamera : (autoFindVirtualCamera ? FindAnyVirtualCamera() : null);
        if (vcam == null)
        {
            _resolved = true;
            WarnNoNoise("[FX] Camera shake could not find a virtual camera.");
            return;
        }

        Type noiseType = ResolveNoiseType();
        if (noiseType == null)
        {
            _resolved = true;
            WarnNoNoise("[FX] Camera shake could not resolve Cinemachine noise type.");
            return;
        }

        object noise = GetNoiseFromVirtualCamera(vcam, noiseType);
        if (noise == null)
        {
            _resolved = true;
            WarnNoNoise("[FX] Camera shake could not resolve BasicMultiChannelPerlin from virtual camera.");
            return;
        }

        MemberInfo ampMember = ResolveMember(noise.GetType(), "m_AmplitudeGain", "AmplitudeGain");
        MemberInfo freqMember = ResolveMember(noise.GetType(), "m_FrequencyGain", "FrequencyGain");
        if (ampMember == null || freqMember == null)
        {
            _resolved = true;
            WarnNoNoise("[FX] Camera shake found noise component, but amplitude/frequency members are missing.");
            return;
        }

        _noise = noise;
        _ampMember = ampMember;
        _freqMember = freqMember;
        _baseAmplitude = GetMemberValue(_ampMember);
        _baseFrequency = GetMemberValue(_freqMember);
        _resolved = true;
    }

    private object FindAnyVirtualCamera()
    {
        Type vcamType = ResolveType(
            "Cinemachine.CinemachineVirtualCameraBase, Cinemachine",
            "Unity.Cinemachine.CinemachineVirtualCameraBase, Unity.Cinemachine",
            "Cinemachine.CinemachineVirtualCamera, Cinemachine",
            "Unity.Cinemachine.CinemachineCamera, Unity.Cinemachine");

        if (vcamType == null)
            return null;

        MonoBehaviour[] all = FindObjectsOfType<MonoBehaviour>(true);
        for (int i = 0; i < all.Length; i++)
        {
            MonoBehaviour mb = all[i];
            if (mb == null) continue;
            if (!vcamType.IsAssignableFrom(mb.GetType())) continue;
            virtualCamera = mb;
            return mb;
        }

        return null;
    }

    private static Type ResolveNoiseType()
    {
        for (int i = 0; i < NoiseTypeNames.Length; i++)
        {
            Type t = Type.GetType(NoiseTypeNames[i]);
            if (t != null) return t;
        }
        return null;
    }

    private static Type ResolveType(params string[] fullTypeNames)
    {
        for (int i = 0; i < fullTypeNames.Length; i++)
        {
            Type t = Type.GetType(fullTypeNames[i]);
            if (t != null) return t;
        }
        return null;
    }

    private static object GetNoiseFromVirtualCamera(object vcam, Type noiseType)
    {
        if (vcam == null || noiseType == null)
            return null;

        MethodInfo[] methods = vcam.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        for (int i = 0; i < methods.Length; i++)
        {
            MethodInfo method = methods[i];
            if (method.Name != "GetCinemachineComponent") continue;
            if (!method.IsGenericMethodDefinition) continue;
            if (method.GetGenericArguments().Length != 1) continue;
            if (method.GetParameters().Length != 0) continue;

            try
            {
                MethodInfo generic = method.MakeGenericMethod(noiseType);
                object noise = generic.Invoke(vcam, null);
                if (noise != null) return noise;
            }
            catch
            {
            }
        }

        if (vcam is Component component)
        {
            Component direct = component.GetComponent(noiseType);
            if (direct != null) return direct;

            Component child = component.GetComponentInChildren(noiseType, true);
            if (child != null) return child;
        }

        return null;
    }

    private static MemberInfo ResolveMember(Type type, params string[] names)
    {
        if (type == null || names == null)
            return null;

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        for (int i = 0; i < names.Length; i++)
        {
            string name = names[i];
            if (string.IsNullOrWhiteSpace(name))
                continue;

            FieldInfo field = type.GetField(name, flags);
            if (field != null && field.FieldType == typeof(float))
                return field;

            PropertyInfo prop = type.GetProperty(name, flags);
            if (prop != null && prop.PropertyType == typeof(float) && prop.CanRead && prop.CanWrite)
                return prop;
        }

        return null;
    }

    private float GetMemberValue(MemberInfo member)
    {
        if (member is FieldInfo field)
            return (float)field.GetValue(_noise);
        if (member is PropertyInfo prop)
            return (float)prop.GetValue(_noise);
        return 0f;
    }

    private void SetMemberValue(MemberInfo member, float value)
    {
        if (_noise == null || member == null)
            return;

        float v = Mathf.Max(0f, value);
        if (member is FieldInfo field)
            field.SetValue(_noise, v);
        else if (member is PropertyInfo prop)
            prop.SetValue(_noise, v);
    }

    private void RestoreNoise()
    {
        _remainingTime = 0f;
        _amplitude = 0f;
        if (_noise == null)
            return;

        SetMemberValue(_ampMember, _baseAmplitude);
        SetMemberValue(_freqMember, _baseFrequency);
    }

    private void WarnNoNoise(string message)
    {
        if (!logResolveWarning || _warnedMissingNoise)
            return;
        _warnedMissingNoise = true;
        Debug.LogWarning(message, this);
    }
}
