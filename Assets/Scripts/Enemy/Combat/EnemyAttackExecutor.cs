using System.Collections.Generic;
using UnityEngine;

public sealed class EnemyAttackExecutor : MonoBehaviour
{
    [Header("Melee")]
    [SerializeField] private EnemyMeleeHitbox[] meleeHitboxes;
    [SerializeField] private string defaultMeleeHitboxId = "default";

    [Header("Projectile")]
    [SerializeField] private EnemyProjectileEmitter[] projectileEmitters;

    private readonly Dictionary<string, EnemyMeleeHitbox> _meleeMap = new();
    private readonly Dictionary<string, EnemyProjectileEmitter> _projectileMap = new();

    private void Awake()
    {
        if (meleeHitboxes == null || meleeHitboxes.Length == 0)
            meleeHitboxes = GetComponentsInChildren<EnemyMeleeHitbox>(true);
        if (projectileEmitters == null || projectileEmitters.Length == 0)
            projectileEmitters = GetComponentsInChildren<EnemyProjectileEmitter>(true);

        BuildMaps();
    }

    public void Execute(EnemyAttackSO attack, EnemyController owner, EnemyBlackboard blackboard)
    {
        if (attack == null)
            return;

        switch (attack.mode)
        {
            case EnemyAttackMode.Projectile:
                ExecuteProjectile(attack, owner, blackboard);
                break;
            default:
                ExecuteMelee(attack, owner, blackboard);
                break;
        }
    }

    private void ExecuteMelee(EnemyAttackSO attack, EnemyController owner, EnemyBlackboard blackboard)
    {
        OpenMeleeHitbox(attack, owner, blackboard, attack.meleeActiveTime);
    }

    private void ExecuteProjectile(EnemyAttackSO attack, EnemyController owner, EnemyBlackboard blackboard)
    {
        EnemyProjectileEmitter emitter = ResolveProjectileEmitter(attack.projectileEmitterId);
        emitter?.Fire(attack, owner, blackboard);
    }

    private Vector2 ResolveMeleeDirection(EnemyAttackSO attack, EnemyController owner, EnemyBlackboard blackboard, Vector2 source)
    {
        if (attack.meleeUseDirectionOverride && attack.meleeDirection.sqrMagnitude > 0.0001f)
            return attack.meleeDirection.normalized;

        if (attack.meleeUseFacing)
        {
            int sign = owner != null ? owner.FacingSign : 1;
            return new Vector2(sign, 0f);
        }

        if (blackboard != null && blackboard.HasTarget)
        {
            Vector2 toTarget = (Vector2)blackboard.Target.position - source;
            if (toTarget.sqrMagnitude > 0.0001f)
                return toTarget.normalized;
        }

        return Vector2.right;
    }

    private EnemyMeleeHitbox ResolveMeleeHitbox(string id)
    {
        string key = NormalizeId(id);
        if (_meleeMap.TryGetValue(key, out EnemyMeleeHitbox hitbox) && hitbox != null)
            return hitbox;

        if (_meleeMap.TryGetValue(NormalizeId(defaultMeleeHitboxId), out hitbox) && hitbox != null)
            return hitbox;

        if (meleeHitboxes != null && meleeHitboxes.Length > 0)
            return meleeHitboxes[0];

        return null;
    }

    private EnemyProjectileEmitter ResolveProjectileEmitter(string id)
    {
        string key = NormalizeId(id);
        if (_projectileMap.TryGetValue(key, out EnemyProjectileEmitter emitter) && emitter != null)
            return emitter;

        if (_projectileMap.TryGetValue("default", out emitter) && emitter != null)
            return emitter;

        if (projectileEmitters != null && projectileEmitters.Length > 0)
            return projectileEmitters[0];

        return null;
    }

    public bool OpenMeleeHitbox(EnemyAttackSO attack, EnemyController owner, EnemyBlackboard blackboard, float activeDuration)
    {
        if (attack == null)
            return false;

        EnemyMeleeHitbox hitbox = ResolveMeleeHitbox(attack.meleeHitboxId);
        if (hitbox == null)
            return false;

        Vector2 dir = ResolveMeleeDirection(attack, owner, blackboard, hitbox.transform.position);
        int facingSign = Mathf.Abs(dir.x) > 0.0001f
            ? (dir.x >= 0f ? 1 : -1)
            : (owner != null ? owner.FacingSign : 1);

        hitbox.Activate(
            attackData: attack.attackData,
            attackerStunReceiver: owner,
            ownerRoot: owner != null ? owner.transform : null,
            attackDirection: dir,
            attackFacingSign: facingSign,
            activeDuration: Mathf.Max(0f, activeDuration));
        return true;
    }

    public void CloseMeleeHitbox(string id = null)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            if (meleeHitboxes == null) return;
            for (int i = 0; i < meleeHitboxes.Length; i++)
                meleeHitboxes[i]?.Deactivate();
            return;
        }

        EnemyMeleeHitbox hitbox = ResolveMeleeHitbox(id);
        hitbox?.Deactivate();
    }

    public void ResetMeleeHitCache(string id = null)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            if (meleeHitboxes == null) return;
            for (int i = 0; i < meleeHitboxes.Length; i++)
                meleeHitboxes[i]?.ResetHitCache();
            return;
        }

        EnemyMeleeHitbox hitbox = ResolveMeleeHitbox(id);
        hitbox?.ResetHitCache();
    }

    private void BuildMaps()
    {
        _meleeMap.Clear();
        _projectileMap.Clear();

        if (meleeHitboxes != null)
        {
            for (int i = 0; i < meleeHitboxes.Length; i++)
            {
                EnemyMeleeHitbox hitbox = meleeHitboxes[i];
                if (hitbox == null) continue;
                string key = hitbox.HitboxId;
                if (!_meleeMap.ContainsKey(key))
                    _meleeMap.Add(key, hitbox);
            }
        }

        if (projectileEmitters != null)
        {
            for (int i = 0; i < projectileEmitters.Length; i++)
            {
                EnemyProjectileEmitter emitter = projectileEmitters[i];
                if (emitter == null) continue;
                string key = emitter.EmitterId;
                if (!_projectileMap.ContainsKey(key))
                    _projectileMap.Add(key, emitter);
            }
        }
    }

    private static string NormalizeId(string id)
    {
        if (!string.IsNullOrWhiteSpace(id))
            return id.Trim();
        return "default";
    }
}
