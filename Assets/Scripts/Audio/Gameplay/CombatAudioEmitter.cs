using UnityEngine;

public sealed class CombatAudioEmitter : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private CombatController combat;

    [Header("Guard Audio (Fallback)")]
    [SerializeField] private AudioClip defaultBlockSuccessClip;
    [SerializeField] private AudioClip defaultParrySuccessClip;
    [SerializeField] private AudioClip[] defaultBlockSuccessClips;
    [SerializeField] private AudioClip[] defaultParrySuccessClips;

    [Header("Playback")]
    [SerializeField] private Transform anchor;
    [SerializeField] private bool spatial;
    [SerializeField, Min(0f)] private float volumeScale = 1f;
    [SerializeField, Min(0f)] private float pitch = 1f;

    private CombatEventHub _boundEvents;
    private AudioSource _activePhaseLoopSource;
    private ICombatAction _activePhaseLoopAction;
    private int _activePhaseLoopIndex = -1;

    private void Awake()
    {
        if (combat == null)
            combat = GetComponentInParent<CombatController>();
        if (anchor == null)
            anchor = transform;
    }

    private void OnEnable()
    {
        TryBindEvents();
    }

    private void Update()
    {
        if (_boundEvents == null)
            TryBindEvents();

        if (spatial && _activePhaseLoopSource != null && _activePhaseLoopSource.isPlaying)
        {
            Transform t = anchor != null ? anchor : transform;
            _activePhaseLoopSource.transform.position = t.position;
        }
    }

    private void OnDisable()
    {
        if (_boundEvents != null)
        {
            _boundEvents.ActionStarted -= OnActionStarted;
            _boundEvents.ActionPhaseStarted -= OnActionPhaseStarted;
            _boundEvents.ActionEnded -= OnActionEnded;
            _boundEvents.BlockSuccess -= OnBlockSuccess;
            _boundEvents.ParrySuccess -= OnParrySuccess;
            _boundEvents = null;
        }

        StopPhaseSustainLoop();
    }

    // Legacy animation-event hooks are intentionally no-op now.
    public void AE_AttackSwing() { }
    public void AE_SkillCast() { }

    private void OnActionStarted(CombatActionEvent evt)
    {
        AudioClip phaseClip = ResolvePhaseStartClip(evt.Action, evt.Context != null ? evt.Context.ActionPhaseIndex : 0);
        if (phaseClip != null)
            return;

        AudioClip clip = evt.Action?.Data != null ? evt.Action.Data.startAudioClip : null;
        PlayAtAnchor(clip);
    }

    private void OnActionPhaseStarted(CombatActionPhaseEvent evt)
    {
        AudioClip clip = ResolvePhaseStartClip(evt.Action, evt.PhaseIndex);
        PlayAtAnchor(clip);
        UpdatePhaseSustainLoop(evt.Action, evt.PhaseIndex);
    }

    private void OnActionEnded(CombatActionEvent _)
    {
        StopPhaseSustainLoop();
    }

    private void OnBlockSuccess(BlockEvent _)
    {
        GuardFeatureSO guardFeature = combat != null ? combat.Context?.ActiveGuardFeature : null;
        AudioClip clip = guardFeature != null
            ? guardFeature.PickBlockSuccessAudioClip()
            : PickRandomAudioClip(defaultBlockSuccessClips, defaultBlockSuccessClip);
        if (clip == null)
            clip = PickRandomAudioClip(defaultBlockSuccessClips, defaultBlockSuccessClip);
        PlayAtAnchor(clip);
    }

    private void OnParrySuccess(ParryEvent _)
    {
        GuardFeatureSO guardFeature = combat != null ? combat.Context?.ActiveGuardFeature : null;
        AudioClip clip = guardFeature != null
            ? guardFeature.PickParrySuccessAudioClip()
            : PickRandomAudioClip(defaultParrySuccessClips, defaultParrySuccessClip);
        if (clip == null)
            clip = PickRandomAudioClip(defaultParrySuccessClips, defaultParrySuccessClip);
        PlayAtAnchor(clip);
    }

    private void PlayAtAnchor(AudioClip clip)
    {
        if (clip == null)
            return;

        Transform t = anchor != null ? anchor : transform;
        AudioManager.PlayClipGlobal(clip, t.position, spatial, volumeScale, pitch);
    }

    private void TryBindEvents()
    {
        if (_boundEvents != null)
            return;

        if (combat == null)
            combat = GetComponentInParent<CombatController>();
        if (combat == null || combat.Events == null)
            return;

        _boundEvents = combat.Events;
        _boundEvents.ActionStarted += OnActionStarted;
        _boundEvents.ActionPhaseStarted += OnActionPhaseStarted;
        _boundEvents.ActionEnded += OnActionEnded;
        _boundEvents.BlockSuccess += OnBlockSuccess;
        _boundEvents.ParrySuccess += OnParrySuccess;
    }

    private static AudioClip ResolvePhaseStartClip(ICombatAction action, int phaseIndex)
    {
        CombatActionSO data = action != null ? action.Data : null;
        if (data == null)
            return null;
        if (!data.IsValidPhaseIndex(phaseIndex))
            return null;

        CombatActionPhase phase = data.GetPhase(phaseIndex);
        return phase != null ? phase.startAudioClip : null;
    }

    private static AudioClip ResolvePhaseSustainClip(ICombatAction action, int phaseIndex)
    {
        CombatActionSO data = action != null ? action.Data : null;
        if (data == null)
            return null;
        if (!data.IsValidPhaseIndex(phaseIndex))
            return null;

        CombatActionPhase phase = data.GetPhase(phaseIndex);
        return phase != null ? phase.sustainAudioClip : null;
    }

    private void UpdatePhaseSustainLoop(ICombatAction action, int phaseIndex)
    {
        AudioClip sustainClip = ResolvePhaseSustainClip(action, phaseIndex);
        if (sustainClip == null)
        {
            StopPhaseSustainLoop();
            return;
        }

        if (_activePhaseLoopSource != null &&
            _activePhaseLoopSource.isPlaying &&
            _activePhaseLoopSource.clip == sustainClip &&
            _activePhaseLoopAction == action &&
            _activePhaseLoopIndex == phaseIndex)
        {
            return;
        }

        StopPhaseSustainLoop();
        Transform t = anchor != null ? anchor : transform;
        _activePhaseLoopSource = AudioManager.PlayLoopClipGlobal(sustainClip, t.position, spatial, volumeScale, pitch);
        _activePhaseLoopAction = action;
        _activePhaseLoopIndex = phaseIndex;
    }

    private void StopPhaseSustainLoop()
    {
        if (_activePhaseLoopSource != null)
            AudioManager.StopLoopGlobal(_activePhaseLoopSource);

        _activePhaseLoopSource = null;
        _activePhaseLoopAction = null;
        _activePhaseLoopIndex = -1;
    }

    private static AudioClip PickRandomAudioClip(AudioClip[] clips, AudioClip fallback)
    {
        if (clips != null && clips.Length > 0)
        {
            int validCount = 0;
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] != null)
                    validCount++;
            }

            if (validCount > 0)
            {
                int pick = RandomManager.RangeInt(0, validCount, RandomStream.Fx);
                for (int i = 0; i < clips.Length; i++)
                {
                    AudioClip clip = clips[i];
                    if (clip == null)
                        continue;

                    if (pick == 0)
                        return clip;
                    pick--;
                }
            }
        }

        return fallback;
    }
}
