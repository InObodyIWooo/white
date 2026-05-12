using System;
using UnityEngine;

public sealed class HitEffectController : HitResultProcessorBase, IHitKnockbackResistanceProvider
{
    [Header("References")]
    [SerializeField] private DamageReceiver receiver;
    [SerializeField] private Rigidbody2D body;

    [Header("Health")]
    [SerializeField] private bool enableHealth = true;
    [SerializeField, Min(1f)] private float maxHealth = 100f;
    [SerializeField] private bool setInvincibleOnDeath = true;
    [SerializeField] private bool destroyOnDeath;
    [SerializeField, Min(0f)] private float destroyDelay;

    [Header("Knockback")]
    [SerializeField] private bool enableKnockback = true;
    [SerializeField] private KnockbackResistanceLevel knockbackResistance = KnockbackResistanceLevel.None;

    [Header("FX")]
    [SerializeField] private bool enableFx = true;
    [SerializeField] private HitFxProfileSO defaultFxProfile;
    [SerializeField] private Transform fxParent;
    [SerializeField] private Transform blockFxAnchor;
    [SerializeField] private Transform parryFxAnchor;
    [SerializeField] private Transform customFxAnchor1;
    [SerializeField] private Transform customFxAnchor2;
    [SerializeField] private bool enableHitstunFx = true;
    [SerializeField] private GameObject hitstunFxPrefab;
    [SerializeField] private Transform hitstunFxAnchor;

    [Header("Audio")]
    [SerializeField] private bool enableAttackHitAudio = true;
    [SerializeField] private bool attackHitAudioSpatial = false;

    [Header("Screen Feedback")]
    [SerializeField] private bool enableHitstopFeedback = true;
    [SerializeField, Min(0f)] private float hitstopDurationScale = 1f;
    [SerializeField, Range(0f, 1f)] private float hitstopTimeScale = 0.1f;
    [SerializeField] private bool enableCameraShakeFeedback = true;
    [SerializeField, Min(0f)] private float cameraShakeImpactScale = 1f;
    [SerializeField, Min(0f)] private float cameraShakeDuration = 1f;

    [Header("Damage Numbers")]
    [SerializeField] private bool enableDamageNumbers = true;
    [SerializeField] private Transform damageNumberAnchor;
    [SerializeField] private CombatDamageNumberProfileSO damageNumberProfile;

    public event Action<float, float> HealthChanged;
    public event Action Died;

    public float CurrentHealth => _currentHealth;
    public float MaxHealth => maxHealth;
    public float BaseMaxHealth => _baseMaxHealth > 0f ? _baseMaxHealth : Mathf.Max(1f, maxHealth);
    public KnockbackResistanceLevel CurrentKnockbackResistance => knockbackResistance;
    public bool DestroyOnDeath => destroyOnDeath;
    public float DestroyDelay => destroyDelay;
    public bool IsDead => _isDead;

    private float _currentHealth;
    private bool _isDead;
    private float _baseMaxHealth;

    private struct DamageApplicationSummary
    {
        public float appliedDamage;
        public bool justDied;
    }

    private void Awake()
    {
        if (receiver == null)
            receiver = GetComponentInParent<DamageReceiver>();
        if (body == null)
            body = GetComponentInParent<Rigidbody2D>();

        maxHealth = Mathf.Max(1f, maxHealth);
        if (_baseMaxHealth <= 0f)
            _baseMaxHealth = maxHealth;
        if (_currentHealth <= 0f)
            _currentHealth = maxHealth;
        else
            _currentHealth = Mathf.Clamp(_currentHealth, 0f, maxHealth);
    }

    public void SetBaseMaxHealth(float newBaseMaxHealth, bool refillCurrentHealth = true)
    {
        float safeBaseMaxHealth = Mathf.Max(1f, newBaseMaxHealth);
        _baseMaxHealth = safeBaseMaxHealth;
        maxHealth = safeBaseMaxHealth;

        if (refillCurrentHealth || _currentHealth <= 0f)
            _currentHealth = maxHealth;
        else
            _currentHealth = Mathf.Clamp(_currentHealth, 0f, maxHealth);

        HealthChanged?.Invoke(_currentHealth, maxHealth);
    }

    public void SetMaxHealth(float newMaxHealth, bool preserveCurrentRatio = true)
    {
        float safeNewMaxHealth = Mathf.Max(1f, newMaxHealth);
        if (Mathf.Approximately(maxHealth, safeNewMaxHealth))
            return;

        float previousMaxHealth = Mathf.Max(1f, maxHealth);
        float ratio = _currentHealth / previousMaxHealth;

        maxHealth = safeNewMaxHealth;
        _currentHealth = preserveCurrentRatio
            ? Mathf.Clamp(ratio * maxHealth, 0f, maxHealth)
            : Mathf.Clamp(_currentHealth, 0f, maxHealth);

        HealthChanged?.Invoke(_currentHealth, maxHealth);
    }

    public void ResetHealth()
    {
        _isDead = false;
        _currentHealth = maxHealth;
        if (receiver != null)
            receiver.Invincible = false;

        HealthChanged?.Invoke(_currentHealth, maxHealth);
    }

    public bool CanSpendHealth(float amount)
    {
        if (!enableHealth)
            return false;

        float safeAmount = Mathf.Max(0f, amount);
        if (safeAmount <= 0f)
            return true;

        return _currentHealth >= safeAmount;
    }

    public bool TrySpendHealth(float amount)
    {
        if (!CanSpendHealth(amount))
            return false;

        bool justDied = ApplyDamage(amount, out _);
        if (justDied)
            OnDeath();
        return true;
    }

    public float RestoreHealth(float amount)
    {
        if (!enableHealth)
            return 0f;

        float safeAmount = Mathf.Max(0f, amount);
        if (safeAmount <= 0f || _isDead)
            return 0f;

        float previousHealth = _currentHealth;
        _currentHealth = Mathf.Clamp(_currentHealth + safeAmount, 0f, maxHealth);
        if (!Mathf.Approximately(previousHealth, _currentHealth))
            HealthChanged?.Invoke(_currentHealth, maxHealth);

        return _currentHealth - previousHealth;
    }

    public bool ApplySecondaryDamage(float damage, DamageType damageType, bool isCritical = false)
    {
        if (!enableHealth || _isDead)
            return false;

        bool justDied = ApplyDamage(Mathf.Max(0f, damage), out float appliedDamage);
        if (appliedDamage > 0f)
            SpawnSecondaryDamageNumber(damageType, appliedDamage, isCritical);

        if (justDied)
            OnDeath();

        return justDied;
    }

    public override void Process(HitResult result, HitContext context)
    {
        if (_isDead) return;
        if (receiver == null && context?.Receiver != null)
            receiver = context.Receiver;

        DamageApplicationSummary damageSummary = default;
        if (enableHealth)
            damageSummary = ApplyHitResultDamage(result);

        if (damageSummary.appliedDamage > 0f && result.LifeStealAmount > 0f)
            ApplyAttackerLifeSteal(result, damageSummary.appliedDamage);

        if (enableKnockback)
            ApplyKnockback(result, context);

        if (enableFx)
            SpawnHitFx(result, context);

        if (enableAttackHitAudio)
            PlayAttackHitAudio(result);

        ApplyScreenFeedback(result);

        if (damageSummary.justDied)
            OnDeath();
    }

    private DamageApplicationSummary ApplyHitResultDamage(HitResult result)
    {
        DamageApplicationSummary summary = default;
        if (result.Damage <= 0f)
            return summary;

        HitDamageBreakdown breakdown = result.DamageBreakdown;
        if (breakdown.Total <= 0.0001f)
        {
            ApplyDamageSegment(result.PrimaryDamageType, result.Damage, result.Target, result.IsCritical, ref summary);
            return summary;
        }

        ApplyDamageSegment(result.PrimaryDamageType, breakdown.Get(result.PrimaryDamageType), result.Target, result.IsCritical, ref summary);

        ApplyDamageSegmentIfDifferent(DamageType.Physical, result.PrimaryDamageType, breakdown.physical, result.Target, result.IsCritical, ref summary);
        ApplyDamageSegmentIfDifferent(DamageType.Fire, result.PrimaryDamageType, breakdown.fire, result.Target, result.IsCritical, ref summary);
        ApplyDamageSegmentIfDifferent(DamageType.Thunder, result.PrimaryDamageType, breakdown.thunder, result.Target, result.IsCritical, ref summary);
        ApplyDamageSegmentIfDifferent(DamageType.Ice, result.PrimaryDamageType, breakdown.ice, result.Target, result.IsCritical, ref summary);

        return summary;
    }

    private void ApplyDamageSegmentIfDifferent(
        DamageType damageType,
        DamageType primaryDamageType,
        float damage,
        GameObject target,
        bool isCritical,
        ref DamageApplicationSummary summary)
    {
        if (damageType == primaryDamageType)
            return;

        ApplyDamageSegment(damageType, damage, target, isCritical, ref summary);
    }

    private void ApplyDamageSegment(
        DamageType damageType,
        float damage,
        GameObject target,
        bool isCritical,
        ref DamageApplicationSummary summary)
    {
        if (summary.justDied || damage <= 0f)
            return;

        bool justDied = ApplyDamage(damage, out float appliedDamage);
        if (appliedDamage > 0f)
        {
            summary.appliedDamage += appliedDamage;
            SpawnDamageNumber(damageType, target, appliedDamage, isCritical);
        }

        summary.justDied |= justDied;
    }

    private bool ApplyDamage(float damage, out float appliedDamage)
    {
        appliedDamage = 0f;
        if (damage <= 0f)
            return false;

        float previousHealth = _currentHealth;
        _currentHealth = Mathf.Max(0f, _currentHealth - damage);
        appliedDamage = previousHealth - _currentHealth;
        if (appliedDamage > 0f)
            HealthChanged?.Invoke(_currentHealth, maxHealth);
        return _currentHealth <= 0f;
    }

    private void ApplyKnockback(HitResult result, HitContext context)
    {
        Vector2 knockback = result.Knockback;
        if (knockback.sqrMagnitude <= 0.0001f)
            return;

        CombatController ownerCombat = context?.Receiver != null ? context.Receiver.OwnerCombat : receiver != null ? receiver.OwnerCombat : null;
        if (ownerCombat != null && ownerCombat.Context != null)
        {
            CombatContext combatCtx = ownerCombat.Context;
            if (result.KnockbackApplyMode == KnockbackApplyMode.Additive)
                combatCtx.KnockbackVelocity += knockback;
            else
                combatCtx.KnockbackVelocity = knockback;
            combatCtx.KnockbackApplyMode = result.KnockbackApplyMode;
            return;
        }

        if (body == null) return;
        if (result.KnockbackApplyMode == KnockbackApplyMode.Additive)
            body.velocity += knockback;
        else
            body.velocity = new Vector2(knockback.x, knockback.y);
    }


    private void SpawnHitFx(HitResult result, HitContext context)
    {
        if (result.GuardType == GuardResolveType.None && TryBuildAttackImpactFxRequest(result, out FxSpawnRequest attackRequest))
        {
            PlayFxRequest(attackRequest, result.Hit.Attack.impactFxPrefab);
            return;
        }

        HitFxProfileSO profile = ResolveFxProfile(result.GuardType, context);
        if (profile == null) return;

        HitFxEntry entry = profile.GetEntry(result.GuardType);
        if (entry.prefab == null) return;

        FxSpawnRequest request = BuildFxSpawnRequest(entry, result);
        PlayFxRequest(request, entry.prefab);
    }

    private bool TryBuildAttackImpactFxRequest(HitResult result, out FxSpawnRequest request)
    {
        request = default;
        AttackData attack = result.Hit.Attack;
        GameObject prefab = attack.impactFxPrefab;
        if (prefab == null)
            return false;

        Vector2 dir = result.Hit.AttackDirection;
        if (dir.sqrMagnitude <= 0.0001f && result.Hit.AttackFacingSign != 0)
            dir = new Vector2(result.Hit.AttackFacingSign >= 0 ? 1f : -1f, 0f);
        if (dir.sqrMagnitude <= 0.0001f)
            dir = Vector2.right;
        dir.Normalize();

        Quaternion rot = Quaternion.FromToRotation(Vector2.right, dir);
        float angleJitter = Mathf.Max(0f, attack.impactFxAngleJitter);
        if (angleJitter > 0f)
        {
            float jitter = RandomManager.RangeFloat(-angleJitter, angleJitter, RandomStream.Fx);
            rot *= Quaternion.Euler(0f, 0f, jitter);
        }

        Transform followTarget = result.Target != null ? result.Target.transform : null;
        float signX = Mathf.Abs(dir.x) > 0.0001f ? Mathf.Sign(dir.x) : (result.Hit.AttackFacingSign < 0 ? -1f : 1f);
        Vector2 attackOffset = attack.impactFxOffset;
        attackOffset.x *= signX;
        Vector2 randomRange = attack.impactFxRandomOffsetRange;
        Vector2 randomOffset = new Vector2(
            RandomManager.RangeFloat(-Mathf.Abs(randomRange.x), Mathf.Abs(randomRange.x), RandomStream.Fx),
            RandomManager.RangeFloat(-Mathf.Abs(randomRange.y), Mathf.Abs(randomRange.y), RandomStream.Fx));

        Vector2 baseAnchor = ResolveAttackImpactAnchorPoint(result);
        Vector2 worldPoint = baseAnchor + attackOffset + randomOffset;

        if (followTarget != null)
        {
            Vector3 localOffset = followTarget.InverseTransformPoint(worldPoint);
            request = FxSpawnRequest.Follow(prefab, followTarget, localOffset, rot, fxParent);
            return true;
        }

        request = FxSpawnRequest.At(prefab, worldPoint, rot, fxParent);
        return true;
    }

    private static Vector2 ResolveAttackImpactAnchorPoint(HitResult result)
    {
        CombatHurtbox hurtbox = result.Hit.Hurtbox;
        if (hurtbox != null)
            return hurtbox.ResolveImpactFxPoint(result.Hit.AttackDirection);

        Collider2D hurtCollider = result.Hit.HurtCollider;
        if (hurtCollider != null)
            return hurtCollider.bounds.center;

        if (result.Target != null)
            return result.Target.transform.position;

        return result.Hit.Point;
    }

    private void PlayFxRequest(FxSpawnRequest request, GameObject fallbackPrefab)
    {
        FxHandle handle = FxPoolManager.PlayGlobal(request);
        if (handle.IsValid)
            return;

        if (request.FollowTarget != null)
        {
            GameObject go = Instantiate(fallbackPrefab, request.FollowTarget);
            go.transform.localPosition = request.FollowOffset;
            go.transform.localRotation = request.Rotation;
            return;
        }

        Instantiate(fallbackPrefab, request.Position, request.Rotation, fxParent);
    }

    private HitFxProfileSO ResolveFxProfile(GuardResolveType guardType, HitContext context)
    {
        if (guardType == GuardResolveType.None)
            return defaultFxProfile;

        CombatController ownerCombat = context?.Receiver != null ? context.Receiver.OwnerCombat : receiver != null ? receiver.OwnerCombat : null;
        GuardFeatureSO guardFeature = ownerCombat != null ? ownerCombat.Context?.ActiveGuardFeature : null;
        if (guardFeature != null && guardFeature.GuardFxProfile != null)
            return guardFeature.GuardFxProfile;

        return defaultFxProfile;
    }

    private FxSpawnRequest BuildFxSpawnRequest(HitFxEntry entry, HitResult result)
    {
        Quaternion rot = Quaternion.identity;
        Vector3 worldPos = ResolveFxPosition(entry, result);
        Transform anchor = ResolveFollowAnchor(entry, result);
        float lifetimeOverride = entry.lifetimeOverride > 0f ? entry.lifetimeOverride : -1f;

        if (entry.attachMode == HitFxAttachMode.FollowTarget && result.Target != null)
            return FxSpawnRequest.Follow(entry.prefab, result.Target.transform, entry.localOffset, rot, fxParent).WithLifetime(lifetimeOverride);

        if (entry.attachMode == HitFxAttachMode.FollowAnchor && anchor != null)
            return FxSpawnRequest.Follow(entry.prefab, anchor, entry.localOffset, rot, fxParent).WithLifetime(lifetimeOverride);

        return FxSpawnRequest.At(entry.prefab, worldPos + entry.localOffset, rot, fxParent).WithLifetime(lifetimeOverride);
    }

    private Vector3 ResolveFxPosition(HitFxEntry entry, HitResult result)
    {
        switch (entry.spawnMode)
        {
            case HitFxSpawnMode.TargetCenter:
                if (result.Target != null)
                    return result.Target.transform.position;
                return result.Hit.Point;
            case HitFxSpawnMode.Anchor:
                Transform anchor = ResolveFxAnchor(entry.anchor);
                if (anchor != null)
                    return anchor.position;
                return result.Target != null ? result.Target.transform.position : (Vector3)result.Hit.Point;
            default:
                return result.Hit.Point;
        }
    }

    private Transform ResolveFollowAnchor(HitFxEntry entry, HitResult result)
    {
        if (entry.attachMode == HitFxAttachMode.FollowTarget && result.Target != null)
            return result.Target.transform;

        if (entry.attachMode == HitFxAttachMode.FollowAnchor)
            return ResolveFxAnchor(entry.anchor);

        return null;
    }

    private Transform ResolveFxAnchor(HitFxAnchor anchor)
    {
        return anchor switch
        {
            HitFxAnchor.Block => blockFxAnchor,
            HitFxAnchor.Parry => parryFxAnchor,
            HitFxAnchor.Custom1 => customFxAnchor1,
            HitFxAnchor.Custom2 => customFxAnchor2,
            _ => null
        };
    }

    private void ApplyAttackerLifeSteal(HitResult result, float appliedDamage)
    {
        HitEffectController attackerHitEffects = ResolveAttackerHitEffects(result);
        if (attackerHitEffects == null)
            return;

        float totalDamage = Mathf.Max(0.0001f, result.Damage);
        float scaledLifeSteal = result.LifeStealAmount * Mathf.Clamp01(appliedDamage / totalDamage);
        if (scaledLifeSteal > 0f)
            attackerHitEffects.RestoreHealth(scaledLifeSteal);
    }

    private static HitEffectController ResolveAttackerHitEffects(HitResult result)
    {
        CombatController attackerCombat = result.Hit.Attacker;
        if (attackerCombat == null)
            return null;

        if (attackerCombat.Context != null &&
            attackerCombat.Context.Player != null &&
            attackerCombat.Context.Player.HitEffects != null)
        {
            return attackerCombat.Context.Player.HitEffects;
        }

        HitEffectController resolved = attackerCombat.GetComponentInChildren<HitEffectController>(true);
        if (resolved != null)
            return resolved;

        return attackerCombat.GetComponentInParent<HitEffectController>();
    }

    private void OnDeath()
    {
        _isDead = true;
        if (setInvincibleOnDeath && receiver != null)
            receiver.Invincible = true;

        Died?.Invoke();
    }

    public void PlayHitstunFx()
    {
        if (!enableFx || !enableHitstunFx || hitstunFxPrefab == null)
            return;

        Transform anchor = hitstunFxAnchor != null ? hitstunFxAnchor : transform;
        FxSpawnRequest request = FxSpawnRequest.At(hitstunFxPrefab, anchor.position, Quaternion.identity, fxParent);
        PlayFxRequest(request, hitstunFxPrefab);
    }

    private void ApplyScreenFeedback(HitResult result)
    {
        if (enableHitstopFeedback)
        {
            float duration = Mathf.Max(0f, result.Hitstop * hitstopDurationScale);
            if (duration > 0f)
                FxHitStopManager.Request(duration, hitstopTimeScale);
        }

        if (enableCameraShakeFeedback)
        {
            float amplitude = Mathf.Max(0f, result.CameraShakePower * cameraShakeImpactScale);
            if (amplitude > 0f && cameraShakeDuration > 0f)
                FxCameraShakeManager.Request(cameraShakeDuration, amplitude);
        }
    }

    private void PlayAttackHitAudio(HitResult result)
    {
        if (result.GuardType != GuardResolveType.None)
            return;

        AudioClip clip = result.Hit.Attack.hitAudioClip;
        if (clip == null)
            return;

        AudioManager.PlayClipGlobal(clip, result.Hit.Point, attackHitAudioSpatial);
    }

    private void SpawnDamageNumber(DamageType damageType, GameObject target, float appliedDamage, bool isCritical)
    {
        if (!enableDamageNumbers || appliedDamage <= 0f)
            return;

        CombatDamageNumberStyle style = ResolveDamageNumberStyle();
        Color color = ResolveDamageTypeColor(style, damageType);
        float scaleMultiplier = isCritical ? Mathf.Max(1f, style.criticalScaleMultiplier) : 1f;
        SpawnDamageNumberInternal(
            BuildDamageNumberText(appliedDamage),
            color,
            ResolveDamageNumberWorldPosition(target, style),
            scaleMultiplier,
            isCritical,
            style);
    }

    private void SpawnSecondaryDamageNumber(DamageType damageType, float appliedDamage, bool isCritical)
    {
        if (!enableDamageNumbers || appliedDamage <= 0f)
            return;

        CombatDamageNumberStyle style = ResolveDamageNumberStyle();
        Color color = ResolveDamageTypeColor(style, damageType);

        SpawnDamageNumberInternal(
            BuildDamageNumberText(appliedDamage),
            color,
            ResolveDamageNumberWorldPosition(gameObject, style),
            isCritical ? Mathf.Max(1f, style.criticalScaleMultiplier) : 1f,
            emphasize: isCritical,
            style);
    }

    private void SpawnDamageNumberInternal(
        string text,
        Color color,
        Vector3 position,
        float scaleMultiplier,
        bool emphasize,
        CombatDamageNumberStyle style)
    {
        GameObject popupObject = new("DamageNumber");
        popupObject.transform.position = position;

        CombatDamageNumberPopup popup = popupObject.AddComponent<CombatDamageNumberPopup>();
        popup.Initialize(
            text,
            color,
            style.font,
            style.fontMaterial,
            style.ResolveSortingLayerId(),
            style.sortingOrder,
            style.fontSize,
            style.lifetime,
            style.fadeStartNormalized,
            style.startScale * scaleMultiplier,
            style.peakScale * scaleMultiplier,
            style.endScale * scaleMultiplier,
            style.peakTimeNormalized,
            BuildDamageNumberInitialVelocity(style),
            -Mathf.Max(0f, style.gravity),
            style.horizontalDamping,
            PickRandomValue(style.angularVelocityRange),
            style.angularDamping,
            emphasize);
    }

    private string BuildDamageNumberText(float appliedDamage)
    {
        int displayValue = Mathf.Max(1, Mathf.RoundToInt(appliedDamage));
        return displayValue.ToString();
    }

    private Vector3 ResolveDamageNumberWorldPosition(GameObject target, CombatDamageNumberStyle style)
    {
        Vector3 basePosition = damageNumberAnchor != null
            ? damageNumberAnchor.position
            : (target != null ? target.transform.position : transform.position);

        Vector2 randomOffset = new(
            RandomManager.RangeFloat(-Mathf.Abs(style.randomOffsetRange.x), Mathf.Abs(style.randomOffsetRange.x), RandomStream.Fx),
            RandomManager.RangeFloat(-Mathf.Abs(style.randomOffsetRange.y), Mathf.Abs(style.randomOffsetRange.y), RandomStream.Fx));

        return basePosition + (Vector3)style.spawnOffset + (Vector3)randomOffset;
    }

    private Vector3 BuildDamageNumberInitialVelocity(CombatDamageNumberStyle style)
    {
        return new Vector3(
            PickRandomValue(style.horizontalVelocityRange),
            PickRandomValue(style.verticalVelocityRange),
            0f);
    }

    private static Color ResolveDamageNumberColor(CombatDamageNumberStyle style, HitResult result)
    {
        DamageType damageType = ResolveDominantDamageType(result);
        return ResolveDamageTypeColor(style, damageType);
    }

    private CombatDamageNumberStyle ResolveDamageNumberStyle()
    {
        if (damageNumberProfile != null)
            return damageNumberProfile.ResolveStyle();

        return CombatDamageNumberStyle.CreateDefault();
    }

    private static DamageType ResolveDominantDamageType(HitResult result)
    {
        DamageType resolved = result.PrimaryDamageType;
        float resolvedValue = result.DamageBreakdown.Get(resolved);

        if (result.DamageBreakdown.physical > resolvedValue)
        {
            resolved = DamageType.Physical;
            resolvedValue = result.DamageBreakdown.physical;
        }

        if (result.DamageBreakdown.fire > resolvedValue)
        {
            resolved = DamageType.Fire;
            resolvedValue = result.DamageBreakdown.fire;
        }

        if (result.DamageBreakdown.thunder > resolvedValue)
        {
            resolved = DamageType.Thunder;
            resolvedValue = result.DamageBreakdown.thunder;
        }

        if (result.DamageBreakdown.ice > resolvedValue)
            resolved = DamageType.Ice;

        return resolved;
    }

    private static Color ResolveDamageTypeColor(CombatDamageNumberStyle style, DamageType damageType)
    {
        return damageType switch
        {
            DamageType.Fire => style.fireColor,
            DamageType.Thunder => style.thunderColor,
            DamageType.Ice => style.iceColor,
            _ => style.physicalColor
        };
    }

    private static float PickRandomValue(Vector2 range)
    {
        float min = Mathf.Min(range.x, range.y);
        float max = Mathf.Max(range.x, range.y);
        return RandomManager.RangeFloat(min, max, RandomStream.Fx);
    }
}
