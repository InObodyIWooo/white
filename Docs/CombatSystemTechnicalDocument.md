# 战斗系统技术文档
 
本文档面向程序、策划和技术美术，说明当前项目战斗系统的运行流程、核心类职责，以及 ScriptableObject 配置方式。文档以当前代码结构为准，重点覆盖玩家战斗、敌人战斗、命中结算、技能/能力卡/词条和 SO 数据配置。。

## 1. 系统范围

战斗系统主要由以下部分组成：

- 玩家战斗入口：`Assets/Scripts/Player/Combat/CombatCore/CombatController.cs`
- 动作运行时：`CombatActionSO`、`CombatComboSO`、`CombatActionRuntime`
- 动作图：`ActionNodeSO`、`ActionTransitionSO`、`ActionGraphResolver`
- 命中与伤害：`CombatHitbox`、`DamageReceiver`、`HitPipeline`、`HitResolver`、`HitEffectController`
- 格挡/招架/反击：`GuardFeatureSO`、`GuardProfileSO`、`GuardMeterProfileSO`
- 技能特性与派生攻击：`SkillFeatureSO`、`AttackSpawnFeatureSO`、`AttackSpawnDefinitionSO`
- 词条与属性修正：`CombatEntrySO`、`CombatEntryController`
- 能力卡与技能树：`AbilityCardDefinitionSO`、`AbilityCardRuntimeManager`、`CombatSkillTreeManager`
- 敌人战斗：`EnemyController`、`EnemyBrainSO`、`EnemyAttackSO`、`EnemyAttackSetSO`

当前项目还有一个旧的 `Assets/Scripts/Player/Combat/README.md`，内容存在编码乱码问题。后续维护建议以本文档为主。

## 2. 总体架构

战斗系统是数据驱动结构：运行时代码只负责“读取输入、选择动作、播放动画、打开窗口、产生命中、结算结果”，具体动作、伤害、阶段、分支、技能、词条、敌人攻击都放在 SO 中配置。

核心链路可以概括为：

```text
输入/AI 决策
  -> 命令缓冲或敌人攻击选择
  -> 动作图/技能/连段解析
  -> CombatActionRuntime 或 EnemyAttackExecutor 执行动作
  -> 动画事件打开命中框/格挡窗口/连段窗口
  -> HitEvent
  -> DamageReceiver
  -> HitPipeline
  -> HitResolver + HitEffectController
  -> 伤害、硬直、击退、特效、音效、资源、反击窗口
```

## 3. 玩家战斗流程

### 3.1 初始化流程

玩家对象由 `PlayerController` 统一装配。`Awake` 阶段会创建 `PlayerContext`，初始化属性、动画驱动、战斗控制器、装备、资源和状态机。

关键流程：

```text
PlayerController.Awake
  -> ResolveReferences
  -> 创建 PlayerContext
  -> PlayerStatController.Initialize
  -> PlayerAnimatorDriver.Initialize
  -> CombatController.Initialize
  -> CombatEntryController.Initialize
  -> CombatResourceBank.Initialize
  -> 注册移动状态、CombatState、HitstunState、DeadState
```

`PlayerController.Update` 每帧会先更新输入、传感器、朝向、冷却和战斗控制器，再驱动状态机。`FixedUpdate` 则处理物理状态和战斗固定帧移动。

### 3.2 输入到动作

玩家攻击和技能输入先进入 `CombatCommandBuffer`。缓冲支持短时间内缓存按下事件和按住时长，避免玩家在动作窗口前后少量误差导致连段失败。

当前主要使用 Action Graph 模式：

```text
CombatController.Tick
  -> UpdateCommandBuffer
  -> TryInjectAttackHoldRepeat
  -> TickSkillRuntimes
  -> TickActionGraphMode
      -> 更新连段/反击/后动作缓冲时间
      -> 跳过受击、翻滚、冲刺、死亡等不可出招状态
      -> ActionGraphResolver 解析当前节点转移
      -> 如果允许，也解析 starter 节点
      -> 检查 CanStartAction、冷却、资源和地面/空中条件
      -> QueueNode
```

`ActionGraphResolver` 的优先级是：

1. 当前动作节点的 `transitions`。
2. 当前 combo 的外部 graph transition。
3. 允许 starter 时，从所有 starter 节点中选择满足条件且优先级最高的节点。

### 3.3 动作运行时

当 `CombatController` 选中动作后，会创建或复用 `CombatActionRuntime`。动作开始时会：

- 检查 `startRequirements`。
- 执行 `startTransactions`，例如消耗资源。
- 重置动作窗口和命中缓存。
- 写入 `CombatContext.CurrentAction`、`CurrentPhaseIndex`。
- 触发 `CombatEventHub.ActionStarted` 和 `ActionPhaseStarted`。
- 播放 `animationId` 对应动画。

动作阶段由 `CombatActionSO.phases` 配置。每个阶段可以是：

- `None`：不持续，依靠动画事件或 fallback 结束。
- `Hold`：只要按键保持就持续，松开后请求结束或切阶段。
- `Timed`：持续固定时间后进入目标阶段或结束。
- `Charge`：根据蓄力时间和释放时机切到普通释放、满蓄力释放或结束阶段。

### 3.4 动画事件窗口

动作窗口主要由 `CombatAnimationEvents` 接收 Unity AnimationEvent，再转发给 `CombatController`。

常用事件：

| 动画事件 | 作用 |
| --- | --- |
| `AE_OpenHitbox` / `AE_CloseHitbox` | 打开/关闭玩家命中框 |
| `AE_ResetHitbox` | 清空本次动作已命中过的目标 |
| `AE_OpenChainWindow` / `AE_CloseChainWindow` | 打开/关闭连段窗口 |
| `AE_OpenCancelWindow` / `AE_CloseCancelWindow` | 打开/关闭取消窗口 |
| `AE_MoveStart` / `AE_MoveStop` | 打开/关闭动作位移窗口 |
| `AE_OpenBlockWindow` / `AE_CloseBlockWindow` | 打开/关闭格挡窗口 |
| `AE_OpenParryWindow` / `AE_CloseParryWindow` | 打开/关闭招架窗口 |
| `AE_OpenInvuln` / `AE_CloseInvuln` | 打开/关闭无敌 |
| `AE_SetPhase` / `AE_NextPhase` | 切换动作阶段 |
| `AE_EndAction` | 请求动作结束 |

配置动作时要保证动画事件和 SO 中的窗口设计一致。例如普通攻击需要命中框事件和连段窗口事件，格挡动作需要 block/parry 窗口事件，蓄力动作需要释放阶段或结束事件。

### 3.5 连段、派生和反击

连段来源有两类：

- `CombatComboSO.actions`：传统数组连段，按顺序执行。
- `ActionNodeSO + ActionTransitionSO`：动作图分支，支持方向、按键、窗口、tag、资源等条件。

`ActionTransitionSO.allowAfterSourceActionEnd` 和 `postActionBufferTime` 用于动作结束后的短缓冲。例如某些派生允许在上一个动作结束后 0.3 秒内继续输入。

反击由 `GuardFeatureSO` 在招架成功后打开 `CounterWindow`。动作图中可用 `CounterWindowOpen` 条件，或在 guard feature 的 counter 配置中直接指定 transition/action。

## 4. 命中、伤害和受击流程

### 4.1 命中事件

玩家命中由 `CombatHitbox` 触发：

```text
CombatHitbox.OnTriggerEnter2D
  -> 找到 CombatHurtbox
  -> 跳过已命中目标
  -> 读取当前 Action/Phase 的 AttackData
  -> 构造 HitEvent
  -> DamageReceiver.ApplyHit
  -> CombatController.NotifyHit
```

敌人近战命中由 `EnemyMeleeHitbox` 触发，敌人远程由 `SimpleProjectile` 触发，最终也会进入 `DamageReceiver.ApplyHit`。

### 4.2 DamageReceiver 和 HitPipeline

`DamageReceiver` 是所有可受击对象的统一入口。它会优先使用 `HitPipeline`：

```text
DamageReceiver.ApplyHit
  -> 构造 HitContext / HitPipelineContext
  -> HitPipeline.Resolve
      -> Invincible 阶段
      -> LegacyPreProcessors
      -> GuardArmor 阶段
      -> HitResolver 计算伤害、硬直、击退、元素、暴击等
      -> Reaction 阶段判断是否进入 hitstun
      -> Presentation 阶段
  -> HitEffectController 处理血量、击退、特效、音效、数字
  -> HitReceived / HitResolved 事件
```

硬直规则是当前战斗系统的重要平衡规则：

```text
如果 impactPower > staggerResistance，则目标进入受击硬直。
```

目标总抗打断一般由两部分组成：

- 静态/基础抗性：敌人的 `EnemyBrainSO.baseStaggerResistance`，或玩家当前动作的 `CombatActionSO.staggerResistance`。
- 动态抗性：敌人当前攻击的 `EnemyAttackSO.staggerResistanceBonus`，格挡窗口中的 block/parry 抗性等。

注意：玩家格挡类动作的 `staggerResistance` 只在 block/parry 窗口内有效。窗口关闭后不会继续提供格挡抗性。

### 4.3 格挡、招架和防御槽

格挡能力由 `GuardFeatureSO` 提供。它通常挂在 `CombatSkillSO.features` 上，并且只在当前动作 `actionType == Block` 时生效。

格挡/招架流程：

```text
玩家处于 Block 动作
  -> 动画事件打开 ParryWindow 或 BlockWindow
  -> HitPipeline 进入 GuardArmor 阶段
  -> CombatController.TryResolveIncomingGuard
  -> GuardFeatureRuntime 检查方向、unblockable/unparryable、防御槽
  -> 成功则设置 GuardType.Block 或 GuardType.Parry
  -> 应用 GuardProfileSO 中的伤害/硬直/击退/停顿倍率
  -> 消耗 GuardMeter
  -> 招架成功时打开 CounterWindow
```

`GuardProfileSO` 负责配置减伤、抗性、招架反击硬直、防御崩溃硬直等。`GuardMeterProfileSO` 负责配置防御槽上限、恢复延迟和恢复速度。

### 4.4 资源与能量

`CombatResourceBank` 目前管理三类资源：

- `Health`
- `ManaCharge`
- `ManaPoint`

`ManaPoint` 由 `ManaCharge / ManaChargeThreshold` 派生，并受 `ManaPointMax` 限制。行动命中、受击、格挡、招架可以触发资源变化，变化倍率通过 `ActorStatId.EnergyGainRate` 等属性控制。

动作可以在以下位置配置资源规则：

- `CombatActionSO.startRequirements`
- `CombatActionSO.startTransactions`
- `CombatActionPhase.enterRequirements`
- `CombatActionPhase.enterTransactions`
- `CombatActionPhase.sustainRequirements`
- `CombatActionPhase.sustainTransactions`

事务失败策略：

- `BlockEnter`：不允许进入动作。
- `RequestActionEnd`：请求当前动作结束。
- `ForceRelease`：强制释放蓄力或保持动作。
- `Ignore`：忽略失败。

## 5. 技能、能力卡、词条和技能树

### 5.1 技能运行时

`CombatSkillSO` 可以直接配置一个 `action`，也可以配置 `combo` 或 Action Graph starter。技能装备到 Slot1/Slot2 后，`CombatController` 会为技能创建 `CombatSkillRuntime`。

`CombatSkillRuntime` 会收集两类 feature：

- 技能 SO 自带的 `features`。
- 通过 `CombatEntrySO.grantedSkillFeatures` 动态授予的 feature。

Feature 会订阅战斗事件，例如动作开始、阶段开始、命中、受击前守卫阶段等。当前主要 feature 有：

- `GuardFeatureSO`：格挡、招架、防御槽、反击窗口。
- `AttackSpawnFeatureSO`：按动作/阶段/命中事件生成派生攻击体。

### 5.2 词条系统

`CombatEntrySO` 是战斗系统的通用增强条目。它可以配置：

- 属性修正：`statModifiers`
- 元素效果：`elementalEffects`
- 授予技能 feature：`grantedSkillFeatures`
- 授予 trait：`grantedTraits`

`CombatEntryController` 会根据当前上下文解析词条作用域：

- `PlayerGlobal`：玩家全局生效。
- `SkillAny`：任意技能生效。
- `SkillById`：指定技能 ID 生效。
- `SkillSlot`：指定技能槽生效。
- `ActionById`：指定动作 ID 生效。
- `ActionTag`：指定动作 tag 生效。
- `PhaseTag`：指定阶段 tag 生效。

属性修正顺序为基础值加上当前动作/阶段的 base entries，再叠加运行时 entry source 和 bound entry source。常用属性见 `ActorStatId`，包括暴击、攻击速度、蓄力速度、能量获取、元素伤害倍率等。

### 5.2.1 词条可装载路径

当前项目里，“词条存在于某个 SO 上”不等于“已经装载到运行时”。按实际代码，词条可装载路径分为以下几类。

#### 路径 A：动作/阶段内建词条

来源：

- `CombatActionSO.baseEntries`
- `CombatActionPhase.baseEntries`

装载方式：

- 这类词条不通过 `CombatEntryController.SetEntrySource` 或 `SetBoundEntrySource` 注入。
- 结算时由 `CombatEntryController.GetResolvedStatValue` 直接读取当前 `query.Action.baseEntries` 和 `query.Phase.baseEntries`。

生效条件：

- 当前动作正是该 `CombatActionSO`
- 如果配置在 phase 上，还必须命中当前 phase

特点：

- 这是“动作自带词条”，天然生效。
- 如果某个派生动作 phase 上有 `baseEntries`，只要运行时真的进入了那个动作 phase，词条就会参与结算。
- 但是这条路径默认不等于“能力卡词条装载”。它更接近动作本体固有属性。

#### 路径 B：能力卡卡面基础词条

来源：

- `AbilityCardDefinitionSO.baseEntries`

装载方式：

- `AbilityCardRuntimeAffixManager.ApplyRuntimeEntries`
- `AbilityCardEntryCollector.CollectRuntimeBoundEntries`
- `CombatEntryController.SetBoundEntrySource("ability_card_runtime_affixes", ...)`

绑定范围：

- 卡面基础词条不会作为全局 entry 直接注入。
- 它会被展开成绑定到该卡 payload 动作集合上的 `CombatBoundEntry`
- 展开逻辑由 `AppendCardWideRuntimeEntries` 负责

生效条件：

- 卡必须已装备到当前 loadout
- 词条会对该卡解析出的 payload 动作生效

特点：

- 这是“卡牌自带且装备后必定装载”的路径。
- 如果要让一个词条明确作为卡牌固有加成展示和装载，这条路径最稳定。

#### 路径 C：能力卡可选词缀

来源：

- `AbilityCardDefinitionSO.availableEntries`
- payload 内动作的 `CombatActionSO.availableEntries`
- payload 内 phase 的 `CombatActionPhase.availableEntries`
- payload 内 ActionGraph 节点递归关联到的 action/phase `availableEntries`

装载方式：

1. `AbilityCardEntryCollector.CollectRecords` 收集候选词条
2. `AbilityCardAffixPoolManager` 只把 `record.isAvailable` 的词条加入词缀池
3. `AbilityCardRuntimeAffixManager.TryApplyAffix` 把某个 affixId 装到卡槽
4. `AbilityCardRuntimeAffixManager.ApplyRuntimeEntries` 将已装备词缀转成 `CombatBoundEntry`
5. `CombatEntryController.SetBoundEntrySource("ability_card_runtime_affixes", ...)`

生效条件：

- 卡必须已装备
- 词条必须属于该卡当前可接受的 affix record
- 词条必须已经被 runtime affix state 装到该卡

特点：

- `availableEntries` 只是“可装载候选”，不是自动生效词条。
- 没有经过 affix 装配的 `availableEntries` 不会进入运行时。
- 这条路径才是当前能力卡系统里的“正式词缀装载”路径。
- 技能的 `starterNode`、`groundAttackStarterNode`、`airAttackStarterNode`，以及 combo graph transition 目标节点都会被递归纳入候选。

#### 路径 D：能力卡运行时全局 entry

来源：

- `ResolvedAbilityLoadout.runtimeEntries`

装载方式：

- `AbilityCardRuntimeManager.ApplyRuntimeEntries`
- `CombatEntryController.SetEntrySource("ability_cards", runtimeEntries)`

当前状态：

- 代码上这条路径是存在的。
- 但 `AbilityCardResolver.CollectNodeRuntimeEffects` 目前主要只收集 `runtimeTags`
- `runtimeEntries` 当前没有完整的 entry 收集逻辑

特点：

- 这是“能力卡装备后直接注入 entry source”的预留路径。
- 现阶段不应把它当作主要词条装载方案。

#### 路径 E：装备/外部系统注入

来源：

- `PlayerEquipmentController`
- 其他系统主动调用 `CombatEntryController.SetEntrySource`
- 其他系统主动调用 `CombatEntryController.SetBoundEntrySource`
- 旧版全局属性路径 `SetGlobalStatSource`

装载方式：

- 装备词条通过 `PlayerEquipmentController` 注入到 `EquipmentEntrySourceId`
- 旧版纯属性修正走 `EquipmentGlobalStatSourceId`

特点：

- 这条路径不依赖能力卡。
- 适合装备、局内拾取、被动解锁、调试注入等来源。

### 5.2.2 当前词条系统的装载判定

如果从“当前能力卡词条系统允许装载什么”来判断，可以按下面的规则理解：

- `baseEntries` on `CombatActionSO` / `CombatActionPhase`
  - 属于动作内建词条
  - 会参与战斗结算
  - 但不等于能力卡词缀装载

- `baseEntries` on `AbilityCardDefinitionSO`
  - 属于卡面基础词条
  - 装备卡后会稳定装载

- `availableEntries` on card/action/phase
  - 只是可候选词条
  - 必须经过 affix 装配才会真正装载

- `runtimeEntries`
  - 代码预留
  - 当前不是主路径

因此，如果需求是“词条展示必须符合当前词条系统的词条装载”，那么展示口径最稳妥的定义应该是：

- 已装载词条
  - 卡面 `baseEntries`
  - 已装备 affix 的 `availableEntries`
  - 装备/外部系统注入的 entry source 或 bound entry source
- 动作内建词条
  - payload action/phase 上的 `baseEntries`
  - 展示在已装备能力卡详情中，并标注作用范围
  - 这类词条不经过 affix 槽装载，但会随动作/phase 进入战斗结算

- 不应按“已装载词条”展示的内容
  - 尚未装备的 `availableEntries`

尚未装备的 `availableEntries` 可以在能力卡库中作为“可装备词条”展示；如果玩家未发现该词条，UI 应显示为 `???`。

### 5.2.3 ActionGraph 派生词条整改

为了让派生动作上的数值词条和射弹类词条保持一致，当前代码已补齐 ActionGraph payload 的递归解析。

当前能力卡词条收集会覆盖：

- 派生分支显式配置的 `CombatBranchOptionSO.grantedActions`
- 技能卡解锁的 `CombatSkillSO.action`
- 技能卡解锁的 `CombatSkillSO.combo`
- 技能卡解锁的 `starterNode`
- 技能卡解锁的 `groundAttackStarterNode`
- 技能卡解锁的 `airAttackStarterNode`
- combo 中的 `graphTransitions`
- 派生分支显式配置的 `CombatBranchOptionSO.grantedLightCombos`
- 派生分支显式配置的 `CombatBranchOptionSO.grantedActionGraphNodes`

派生卡只靠 `grantedRuntimeTags` 解锁 transition 时，系统无法可靠从 tag 反查到具体 action node。因此如果派生卡希望展示或装载某个派生 action/phase 的词条，需要在对应 `CombatBranchOptionSO.grantedActionGraphNodes` 中显式填入该派生节点。

如果派生内容本身是单个 `CombatActionSO`，应填入 `grantedActions`；如果派生内容由 `CombatComboSO` 组织，应填入 `grantedLightCombos`。`CombatComboSO` 会递归收集自身 `actions` 以及 `graphTransitions` 指向节点中的 action/phase 词条。

射弹类词条通常通过 `CombatEntrySO.grantedSkillFeatures` 授予 `AttackSpawnFeatureSO`。整改后，runtime affix 装载出的 action/phase 绑定词条也会被 `CombatController` 注册成 feature runtime，因此只要词条已经通过能力卡装载，并且绑定到了对应派生 action 或 phase，射弹 feature 就能在该派生 action 上生效。

### 5.3 能力卡流程

能力卡系统由以下运行时组成：

- `AbilityCardDefinitionSO`：单张卡的定义。
- `AbilityCardCatalogSO`：卡池目录。
- `AbilityCardLoadoutManager`：当前装备的 combo/skill/derive 卡。
- `AbilityCardResolver`：把卡和技能树节点解析成技能、连段和 runtime tags。
- `AbilityCardRuntimeManager`：把解析结果应用到 `PlayerSkillManager` 和 `CombatController`。
- `AbilityCardRuntimeAffixManager`：管理卡槽词缀，并将词缀转为 `CombatBoundEntry`。

基本流程：

```text
玩家解锁技能树节点/能力卡
  -> AbilityCardLoadoutManager 装备卡牌
  -> AbilityCardResolver 解析 combo、skill1、skill2、runtime tags
  -> AbilityCardRuntimeManager 应用技能/连段到 PlayerSkillManager
  -> CombatController.SetCombo / SetSkills
  -> CombatController.SetRuntimeTags
  -> RuntimeAffixManager 应用词缀 bound entries
```

当前实现中，`AbilityCardResolver` 已预留 `runtimeEntries`，但 `CollectNodeRuntimeEffects` 主要收集 `passiveRuntimeTags` 和 branch option 的 `grantedRuntimeTags`。卡面 `baseEntries`、`availableEntries` 主要通过能力卡词缀采集和绑定流程使用。如果需要“装备卡后无需词缀也直接生效的 entry”，建议补齐 resolver 中的 entry 收集逻辑，或通过 `CombatEntryController.SetEntrySource` 明确注入。

### 5.4 技能树流程

技能树由 `CombatSkillTreeSO`、`CombatSkillTreeNodeSO`、`CombatBranchOptionSO` 组成。

技能树节点可以解锁：

- 技能：`unlockedSkills`
- 轻攻击连段：`unlockedLightCombos`
- 被动 runtime tags：`passiveRuntimeTags`
- 分支选项：`unlockedBranchOptions`

分支选项可以授予 runtime tags、技能或连段，并且支持 `exclusiveGroupId` 做互斥选择。Action Graph 中可以通过 `HasTag` / `MissingTag` 控制某些派生是否可用。

## 6. 敌人战斗流程

敌人由 `EnemyController` 驱动，配置来自 `EnemyBrainSO` 和 `EnemyAttackSetSO`。

### 6.1 敌人状态流

敌人状态机包含：

- `Idle`
- `Patrol`
- `Think`
- `Search`
- `Chase`
- `Combat`
- `Attack`
- `Hitstun`
- `Dead`

常规流程：

```text
Idle/Patrol
  -> EnemyPerception 发现目标
  -> Chase 追击
  -> 距离进入攻击范围后进入 Combat
  -> Combat 按 decision interval 尝试选择攻击
  -> 找到攻击后 SetPendingAttack 并进入 Think
  -> Think 等待随机思考时间
  -> Attack 播放动画
  -> 动画事件执行命中框/投射物
  -> AttackEnd 返回 Think 或 Chase
```

### 6.2 敌人攻击执行

`EnemyAttackSelector` 根据距离、视线、冷却、权重和是否允许立即重复选择攻击。`EnemyAttackExecutor` 负责执行：

- `MeleeHitbox`：打开 `EnemyMeleeHitbox`，由动画事件控制窗口。
- `Projectile`：通过 `EnemyProjectileEmitter` 从对象池发射 `SimpleProjectile`。

敌人的打断抗性为：

```text
EnemyBrainSO.baseStaggerResistance + 当前 EnemyAttackSO.staggerResistanceBonus
```

当前敌人投射物发射时通常不会绑定玩家侧 `CombatController` owner，因此不会触发玩家专属的 `NotifyHit` 或玩家 entry 查询。如果后续要给敌人投射物增加专属词条/命中回调，需要扩展敌人 owner 或敌人 entry 系统。

## 7. ScriptableObject 配置说明

### 7.1 玩家基础配置

#### PlayerConfigSO

路径示例：`Assets/ScriptObject/Joanna/JPlayerConfig.asset`

主要负责移动基础参数，如移动速度、加速度、跳跃、冲刺、翻滚、墙面、平台边缘等。战斗数值大多已经转移到 `PlayerMutableStatConfigSO`。

#### PlayerMutableStatConfigSO

路径示例：`Assets/ScriptObject/Joanna/JPlayerMutableStats.asset`

常用字段：

- `maxHealth`
- `runSpeed`
- `dashSpeed`
- `critChance`
- `critDamage`
- `attackSpeedRate`
- `chargeTimeRate`
- `energyGainRate`
- `manaPointMax`
- `manaChargeThreshold`
- `lifeStealRate`
- 元素伤害和元素状态倍率

当前 Joanna 示例：

- `maxHealth = 100`
- `runSpeed = 8`
- `dashSpeed = 20`
- `attackSpeedRate = 1`
- `chargeTimeRate = 1`
- `manaPointMax = 5`
- `manaChargeThreshold = 100`

### 7.2 CombatActionSO

创建菜单：`Game/Combat/CombatAction`

这是玩家动作的核心 SO。一个动作可以是普通攻击、技能、格挡或其他动作。

关键字段：

| 字段 | 说明 |
| --- | --- |
| `actionId` | 动作 ID，用于词条作用域、调试和存档 |
| `actionType` | `Attack`、`Skill`、`Block`、`Other` |
| `attackKind` | `Light` 或 `Heavy` |
| `animationId` | 传给动画控制器的动作编号 |
| `tags` | 动作级 tag，用于词条和动作图条件 |
| `allowChain` | 是否允许进入连段逻辑 |
| `staggerResistance` | 动作期间的抗打断值 |
| `condition` | `Any`、`GroundOnly`、`AirOnly` |
| `inputDirection` | `Any`、`Up`、`Down`、`Neutral` |
| `startRequirements` | 进入动作前的资源条件 |
| `startTransactions` | 进入动作时执行的资源变化 |
| `baseEntries` | 动作自带基础词条 |
| `availableEntries` | 可作为卡牌/词缀池的词条 |
| `phases` | 动作阶段列表 |
| `cooldown` | 技能冷却，技能或格挡动作会使用 |

#### CombatActionPhase

每个 phase 可以配置：

| 字段 | 说明 |
| --- | --- |
| `phaseId` | 阶段 ID |
| `tags` | 阶段 tag |
| `sustainMode` | `None`、`Hold`、`Timed`、`Charge` |
| `sustainDuration` | 持续或蓄力时间 |
| `onReleasePhase` | 松开按键后进入的阶段索引 |
| `onTimeoutPhase` | timed 超时后进入的阶段索引 |
| `onFullChargePhase` | 满蓄力后进入的阶段索引 |
| `defaultPhase` | 默认目标阶段 |
| `requestEndIfNoTarget` | 没有目标阶段时是否请求结束动作 |
| `endEventFallbackTime` | 没有动画结束事件时的 fallback 时间 |
| `moveMode` | `None`、`Driven`、`InputDriven` |
| `moveApplyMode` | 连续施加或一次性施加 |
| `moveVelocity` | 动作位移速度 |
| `moveDuration` | 位移持续时间 |
| `moveUseFacing` | 是否按角色朝向翻转 X |
| `attackData` | 本阶段命中数据 |
| `baseEntries` / `availableEntries` | 阶段级词条 |

#### AttackData

`AttackData` 是实际命中数据：

- `damage`
- `hitstun`
- `impactPower`
- `damageType`
- `guardDamage`
- `knockbackProfile`
- `unblockable`
- `unparryable`
- `disableCritical`
- `statusType`
- `statusBuildUp`
- `elementalEffects`
- `hitstop`
- `cameraShakePower`
- `impactFxPrefab`
- `hitAudioClip`

配置建议：所有会造成打断的攻击都要同时检查 `impactPower` 和目标抗性。单纯提高伤害不会提高打断能力。

### 7.3 CombatComboSO

创建菜单：`Game/Combat/CombatCombo`

关键字段：

- `actions`：按顺序执行的动作列表。
- `allowHoldRepeat`：是否允许按住攻击自动连段。
- `holdRepeatInitialDelay`：按住后首次自动输入延迟。
- `holdRepeatInterval`：后续自动输入间隔。
- `graphTransitions`：从 combo 某段接到动作图节点的外部转移。
- `chainBufferTime`：连段输入缓冲。

当前示例：`Assets/ScriptObject/Joanna/Skills/TripleCombo/Triple1Combo.asset`

- `allowHoldRepeat = true`
- `holdRepeatInitialDelay = 0.2`
- `holdRepeatInterval = 0.1`
- `chainBufferTime = 0.5`

### 7.4 ActionNodeSO

创建菜单：`Game/Combat/Action Graph/Node`

节点可以直接指向一个 `CombatActionSO`，也可以指向一个 `CombatComboSO` 的某一段。

关键字段：

- `nodeId`
- `action`
- `combo`
- `comboEntryIndex`
- `transitions`
- `consumeStarterCommand`
- `starterDirection`

运行时还会注入 starter 信息，例如 starter 对应 `Attack` / `Skill1` / `Skill2`、所属技能槽、优先级和 owner skill。

### 7.5 ActionTransitionSO

创建菜单：`Game/Combat/Action Graph/Transition`

关键字段：

- `transitionId`
- `targetNode`
- `priority`
- `consumeInputCommand`
- `conditionMode`：`All` 或 `Any`
- `conditions`
- `allowAfterSourceActionEnd`
- `postActionBufferTime`

条件类型：

- `Always`
- `InputCommandPressed`
- `InputDirection`
- `HoldDurationAtLeast`
- `ChainWindowOpen`
- `CancelWindowOpen`
- `BlockWindowOpen`
- `ParryWindowOpen`
- `CounterWindowOpen`
- `LastActionHit`
- `LastActionMiss`
- `Grounded`
- `Airborne`
- `HasTag`
- `MissingTag`
- `ResourceAtLeast`

示例：`Assets/ScriptObject/Joanna/Skills/ActionGraph/Transition/To_UpLightAttack.asset`

- 需要 `InputCommandPressed = Attack`
- 需要 runtime tag `branch.skill.spin.backstep`
- 允许动作结束后继续输入：`allowAfterSourceActionEnd = true`
- 后动作缓冲：`postActionBufferTime = 0.3`

### 7.6 CombatSkillSO

创建菜单：`Game/Combat/CombatSkill`

关键字段：

- `skillId`
- `action`
- `combo`
- `starterNode`
- `groundAttackStarterNode`
- `airAttackStarterNode`
- `features`
- `groundAttackCombo`
- `airAttackCombo`
- `attackOverridePriority`

配置原则：

- 只有一个简单技能时，可以直接填 `action`。
- 需要分支或按方向/空地选择时，优先填 Action Graph starter。
- 需要修改普通攻击时，填 `groundAttackCombo` / `airAttackCombo`，并设置优先级。
- 格挡、派生攻击、特殊生成物等能力应放在 `features`。

### 7.7 GuardFeatureSO / GuardProfileSO / GuardMeterProfileSO

`GuardFeatureSO` 创建菜单：`Game/Combat/Skill Feature/Guard`

关键字段：

- `guardProfile`
- `guardMeterProfile`
- `guardMeterKey`
- `resetGuardMeterOnInitialize`
- `counter`
- `blockSuccessAudioClips`
- `parrySuccessAudioClips`
- `guardFxProfile`

`GuardProfileSO` 创建菜单：`Game/Combat/Guard Profile`

关键字段：

- `requireFront`
- `blockDamageMultiplier`
- `blockHitstunMultiplier`
- `blockImpactMultiplier`
- `blockKnockbackMultiplier`
- `blockGuardDamageMultiplier`
- `parryDamageMultiplier`
- `parryHitstunMultiplier`
- `parryImpactMultiplier`
- `parryKnockbackMultiplier`
- `parryCounterHitstun`
- `parryGuardDamageMultiplier`
- `guardBreakHitstun`

`GuardMeterProfileSO` 创建菜单：`Game/Combat/Guard Meter Profile`

关键字段：

- `maxValue`
- `regenDelay`
- `regenRate`

当前剑格挡示例：

- `BlockSword_Action.staggerResistance = 11`
- `Sword.requireFront = true`
- `Sword.blockDamageMultiplier = 0`
- `Sword.parryCounterHitstun = 2`
- `GuardMeter.maxValue = 100`
- `GuardMeter.regenDelay = 1`
- `GuardMeter.regenRate = 50`

### 7.8 AttackSpawnFeatureSO / AttackSpawnDefinitionSO

`AttackSpawnFeatureSO` 创建菜单：`Game/Combat/Skill Feature/Attack Spawn`

用于根据动作事件生成派生攻击体，例如剑气、冲击波、命中后追加 projectile。

关键字段：

- `trigger`：触发事件、动作/阶段/tag 匹配。
- `allowDerivedHitTrigger`：派生命中是否还能继续触发。
- `definition`：生成体定义。
- `spawn transform`：生成位置和方向。
- `burst`：连发数量、间隔、散射、镜像等。
- `pool prewarm`：对象池预热数量。

`AttackSpawnDefinitionSO` 创建菜单：`Game/Combat/Attack Spawn Definition`

关键字段：

- `prototypePrefab`
- `animatorOverride`
- `attackData`
- `motionMode`
- `speed`
- `lifetime`
- `returnOnAnyHit`
- `deactivateOnSuccessfulHit`
- `hitMask`
- `visual scale/tint`

派生攻击会带 `CombatTag.Derived`，`HitResolver` 默认不会让派生攻击继承所有动作/阶段范围内的词条，避免递归或数值翻倍。

### 7.9 命中特效相关 SO

#### KnockbackProfileSO

创建菜单：`Game/Combat/Knockback Profile`

配置击退等级、向量、随机偏差、应用模式和方向模式。击退等级会和目标的击退抗性比较。

#### HitFxProfileSO

创建菜单：`Game/Combat/Hit FX Profile`

配置命中、格挡、招架的 FX prefab、生成位置、是否跟随目标、锚点和生命周期。

#### CombatDamageNumberProfileSO

创建菜单：`Game/Combat/Damage Number Profile`

配置伤害数字字体、材质、颜色、偏移、速度、重力、生命周期、暴击缩放等。

#### ElementalStatusConfigSO

创建菜单：`Game/Combat/Elemental Status Config`

配置雷击积累、冰冻积累、冻结时长、减速上限等。运行时由 `ElementalStatusController` 处理燃烧、雷击、霜冻、冻结。

### 7.10 CombatEntrySO

创建菜单：`Game/Combat/Entry`

关键字段：

- `entryId`
- `description`
- `sourceKind`
- `scope`
- `statModifiers`
- `elementalEffects`
- `grantedSkillFeatures`
- `grantedTraits`

属性枚举 `ActorStatId` 常用项：

- `MaxHealth`
- `RunSpeed`
- `DashSpeed`
- `CritChance`
- `CritDamage`
- `AttackSpeedRate`
- `ChargeTimeRate`
- `EnergyGainRate`
- `ManaPointMax`
- `ManaChargeThreshold`
- `LifeStealRate`
- `FireDamageRate`
- `ThunderDamageRate`
- `IceDamageRate`
- `BurnDamageRate`
- `ShockBuildUpRate`
- `FrostBuildUpRate`

修正方式：

- `AddFlat`：直接加值。
- `AddPercentBase`：按基础值加百分比。
- `Multiply`：乘算。
- `Override`：覆盖。

当前示例：

- `Assets/ScriptObject/Entries/New Combat Entry SO.asset`：`AttackSpeedRate` 使用 `Multiply`，值为 2。
- `Assets/ScriptObject/Entries/New Combat Entry SO 1.asset`：`EnergyGainRate` 使用 `AddFlat`，值为 1。

### 7.11 AbilityCardDefinitionSO

创建菜单：`Game/Combat/Ability Cards/Card`

关键字段：

- `cardId`
- `displayName`
- `description`
- `kind`：`Skill`、`Combo`、`Derive`
- `linkedNodes`
- `deriveCards`
- `affixSlotCount`
- `baseEntries`
- `availableEntries`
- `cardSprite`
- `backSprite`
- `revealAnimatorController`

示例：`Assets/ScriptObject/Joanna/Card/Skill/Card_Skill_Guard_Sword.asset`

- `cardId = skill_guard_sword`
- `kind = Skill`
- `affixSlotCount = 4`
- linked node 指向剑格挡技能树节点。

### 7.12 CombatSkillTreeSO / Node / Branch Option

`CombatSkillTreeSO` 创建菜单：`Game/Combat/Skill Tree/Tree`

关键字段：

- `treeId`
- `displayName`
- `alwaysUnlockedSkills`
- `alwaysUnlockedCombos`
- `alwaysUnlockedRuntimeTags`
- `alwaysUnlockedBranchOptions`
- `nodes`

`CombatSkillTreeNodeSO` 创建菜单：`Game/Combat/Skill Tree/Node`

关键字段：

- `nodeId`
- `displayName`
- `description`
- `defaultUnlocked`
- `defaultEquipped`
- `prerequisites`
- `requiredPermitId`
- `unlockedSkills`
- `unlockedLightCombos`
- `passiveRuntimeTags`
- `unlockedBranchOptions`

`CombatBranchOptionSO` 创建菜单：`Game/Combat/Skill Tree/Branch Option`

关键字段：

- `optionId`
- `displayName`
- `exclusiveGroupId`
- `grantedRuntimeTags`
- `grantedActions`
- `grantedSkills`
- `grantedLightCombos`
- `grantedActionGraphNodes`

`grantedActionGraphNodes` 用于显式声明该分支额外解锁的 ActionGraph 节点。它主要服务能力卡展示、词缀池收集和 action/phase 绑定词条装载，尤其适合只靠 runtime tag 打开的派生动作。

派生 payload 的配置口径：

- 单个动作：填 `grantedActions`
- 一个或多个连段：填 `grantedLightCombos`
- 完整技能：填 `grantedSkills`
- ActionGraph 分支节点：填 `grantedActionGraphNodes`

示例：`Assets/ScriptObject/Joanna/Skills/CombatTree/TreeNodes/N_Guard_Sword.asset`

- `nodeId = N_Guard_Sword`
- `displayName = 剑格挡`
- 解锁 `BlockSword_Skill`

### 7.13 EnemyBrainSO

创建菜单：`Game/Enemy/Brain`

关键字段：

- 巡逻：`enablePatrol`、`patrolRadius`、`patrolSpeed`、`patrolPauseMin/Max`
- 追击：`chaseSpeed`、`chaseStopDistance`、`attackRangeBuffer`
- 战斗：`combatEnterRange`、`combatExitRange`、`combatDecisionInterval`
- 思考：`decisionThinkTimeMin/Max`
- 搜索：`loseSightGraceTime`、`searchDuration`、`searchSpeed`
- 受击：`hitstunDeceleration`、`baseStaggerResistance`
- 感知：`targetSearchInterval`、`faceTargetWhileIdle`

当前 Skeleton 示例：

- `patrolRadius = 3`
- `patrolSpeed = 2`
- `chaseSpeed = 6`
- `chaseStopDistance = 1.2`
- `combatDecisionInterval = 0.1`
- `baseStaggerResistance = 3`
- `targetSearchInterval = 0.4`

### 7.14 EnemyAttackSO / EnemyAttackSetSO

`EnemyAttackSO` 创建菜单：`Game/Enemy/Attack`

关键字段：

- `attackId`
- `animationId`
- `mode`：`MeleeHitbox` 或 `Projectile`
- `cooldown`
- `minRange`
- `maxRange`
- `weight`
- `requireLineOfSight`
- `lockMovement`
- `faceTargetDuringAttack`
- `moveSpeedDuringWindup`
- `staggerResistanceBonus`
- `attackData`
- `meleeHitboxId`
- `meleeActiveTime`
- `meleeWindowByAnimationEvents`
- `projectileEmitterId`
- projectile 速度和生命周期覆盖

当前 Skeleton 攻击示例：

- `attackId = EnemyAttack`
- `animationId = 1`
- `mode = MeleeHitbox`
- `cooldown = 1`
- `minRange = 0`
- `maxRange = 1`
- `staggerResistanceBonus = 3`
- `damage = 12`
- `hitstun = 0.3`
- `impactPower = 6`
- `guardDamage = 12`
- `meleeHitboxId = default`
- `meleeWindowByAnimationEvents = true`

`EnemyAttackSetSO` 创建菜单：`Game/Enemy/Attack Set`

关键字段：

- `selectionMode`：`WeightedRandom` 或 `RoundRobin`
- `allowImmediateRepeat`
- `attacks`

当前 Skeleton 示例为 `RoundRobin`，并允许立即重复。

## 8. 当前数值示例

### 8.1 Joanna 普通三连

示例路径：`Assets/ScriptObject/Joanna/Skills/TripleCombo`

| 动作 | damage | impactPower | staggerResistance |
| --- | ---: | ---: | ---: |
| `Combo_1_1` | 10 | 4 | 2 |
| `Combo_1_2` | 12 | 5 | 3 |
| `Combo_1_3` | 20 | 7 | 4 |
| `Combo_2_1` | 11 | 5 | 3 |
| `Combo_2_2` | 14 | 6 | 4 |
| `Combo_2_3` | 20 | 8 | 5 |

### 8.2 Joanna 蓄力动作

示例路径：`Assets/ScriptObject/Joanna/Skills/Charge/ChargeLightAttack_Action.asset`

阶段结构：

- `Charging`：`sustainMode = Charge`，`sustainDuration = 1`
- `release`：普通释放，`damage = 16`，`impactPower = 7`
- `releaseMax`：满蓄力释放，`damage = 20`，`impactPower = 9`
- `releaseMaxEnd`：满蓄力终段，`damage = 22`，`impactPower = 10`

蓄力类动作要重点检查 `onReleasePhase`、`onFullChargePhase`、释放动画事件和命中窗口。

### 8.3 Joanna 格挡

示例路径：

- `Assets/ScriptObject/Joanna/Skills/BlockSword_Skill.asset`
- `Assets/ScriptObject/Joanna/Skills/Block/BlockSword_Action.asset`
- `Assets/ScriptObject/Joanna/Skills/Block/GuardFeatureSO_Sword.asset`
- `Assets/ScriptObject/Joanna/Skills/Block/Sword.asset`
- `Assets/ScriptObject/Joanna/Skills/Block/GuardMeter.asset`

核心配置：

- `BlockSword_Action.actionType = Block`
- `BlockSword_Action.sustainMode = Hold`
- `BlockSword_Action.staggerResistance = 11`
- `GuardFeatureSO_Sword.counter.enabled = true`
- `GuardFeatureSO_Sword.counter.transition` 指向反击 transition
- `Sword.requireFront = true`
- `Sword.blockDamageMultiplier = 0`
- `Sword.parryCounterHitstun = 2`

### 8.4 Skeleton 敌人

示例路径：`Assets/ScriptObject/Enemy/Skeleton`

基础抗打断：

```text
Skeleton_Brain.baseStaggerResistance = 3
```

攻击期间抗打断：

```text
baseStaggerResistance 3 + Skeleton_Attack1.staggerResistanceBonus 3 = 6
```

Skeleton 攻击数据：

```text
damage = 12
hitstun = 0.3
impactPower = 6
guardDamage = 12
```

按照当前规则，只有 `impactPower > 6` 的命中才能在 Skeleton 出招期间打断它。

## 9. 新内容配置工作流

### 9.1 新增一个玩家普通动作

1. 创建 `CombatActionSO`。
2. 填写 `actionId`、`actionType = Attack`、`animationId`、地面/空中条件。
3. 在 `phases` 中配置位移和 `AttackData`。
4. 在动画片段中添加命中框、连段窗口、结束事件。
5. 如果属于传统连段，加入 `CombatComboSO.actions`。
6. 如果属于派生动作，创建 `ActionNodeSO` 并配置 `ActionTransitionSO`。
7. 如果需要通过技能树/能力卡解锁，将对应 skill、combo、branch option 或 runtime tag 接到节点和卡牌。

### 9.2 新增一个蓄力技能

1. 创建 `CombatActionSO`，`actionType = Skill`。
2. 第一个 phase 使用 `sustainMode = Charge`。
3. 配置 `onReleasePhase` 和 `onFullChargePhase`。
4. 释放阶段配置实际 `AttackData`。
5. 创建 `CombatSkillSO`，将 action 或 starter node 填入。
6. 创建能力卡和技能树节点，解锁该技能。
7. 在动画上配置蓄力开始、释放命中框、动作结束事件。

### 9.3 新增一个格挡/招架技能

1. 创建 `CombatActionSO`，设置 `actionType = Block`。
2. phase 通常使用 `sustainMode = Hold`。
3. 动画添加 block/parry 窗口事件。
4. 创建 `GuardProfileSO` 和 `GuardMeterProfileSO`。
5. 创建 `GuardFeatureSO`，指定 profile、meter 和 counter。
6. 创建 `CombatSkillSO`，将 block action 和 guard feature 填入。
7. 如有反击动作，创建对应 `CombatActionSO`、`ActionNodeSO`、`ActionTransitionSO`。
8. 技能树和能力卡接入该技能。

### 9.4 新增能力卡词缀

1. 创建 `CombatEntrySO`。
2. 设置 `sourceKind` 和 `scope`。
3. 添加 `statModifiers`、元素效果或授予 feature。
4. 将 entry 放入能力卡的 `availableEntries` 或动作/阶段的 `availableEntries`。
5. 通过 `AbilityCardRuntimeAffixManager` 的卡槽词缀流程应用。
6. 运行时检查 `CombatEntryController` 中对应 source 是否已经注入。

### 9.5 新增敌人攻击

1. 创建 `EnemyAttackSO`。
2. 配置 `attackId`、`animationId`、`mode`、距离、冷却、权重。
3. 配置 `AttackData`。
4. 近战攻击设置 `meleeHitboxId`，并在动画中添加打开/关闭 hitbox 事件。
5. 远程攻击设置 `projectileEmitterId`，并配置 projectile 方向和速度覆盖。
6. 将攻击加入 `EnemyAttackSetSO.attacks`。
7. 调整 `EnemyBrainSO` 的追击距离、战斗距离和决策间隔。

## 10. 调试检查清单

- 动作无法释放：检查输入是否进入 `CombatCommandBuffer`，技能是否装备，starter node 是否注册，`condition` 是否满足，资源是否足够。
- 连段接不上：检查 `allowChain`、`AE_OpenChainWindow`、`chainBufferTime`、transition 条件和 `consumeInputCommand`。
- 派生不出现：检查 runtime tag 是否由技能树/分支/能力卡授予，transition 是否需要 `HasTag`，`postActionBufferTime` 是否过短。
- 命中没有伤害：检查 hitbox collider、hurtbox、layer mask、`AttackData.damage`、`DamageReceiver` 是否存在。
- 命中不打断：检查 `impactPower > staggerResistance`，敌人出招时还有 `staggerResistanceBonus`。
- 格挡无效：检查当前动作是否 `actionType = Block`，动画是否打开 block/parry window，`GuardFeatureSO` 是否挂在技能上，攻击是否 `unblockable/unparryable`。
- 招架后不能反击：检查 `GuardFeatureSO.counter`、反击 transition、`CounterWindowOpen` 条件和动作图注册。
- 蓄力释放不对：检查 `sustainMode = Charge`、`onReleasePhase`、`onFullChargePhase`、输入保持状态和 phase 索引。
- 敌人不攻击：检查 `EnemyPerception` target mask、攻击距离、LOS 条件、冷却、attack set 是否为空。
- 敌人打不到玩家：检查 `EnemyMeleeHitbox` id、动画事件、hitbox collider、玩家 hurtbox 和 layer。

## 11. 已知实现注意点

- `PlayerSkillManager.SaveLoadoutToSelectedSlot` 当前直接返回 `true`，`LoadLoadoutFromSelectedSlot` 返回 `false`。如果需要正式存档技能装备，需要补齐这两个方法。
- `AbilityCardResolver.runtimeEntries` 当前没有完整收集卡面 entry。卡牌词条主要通过 `AbilityCardRuntimeAffixManager` 生成 bound entries。
- `GuardResolver` 是旧版 `HitProcessorBase` 防御逻辑；Action Graph 模式下主要走 `GuardFeatureSO` + `HitPipeline`。
- 敌人 projectile 当前通常不带玩家侧 `CombatController` owner，因此不会走玩家动作/技能 entry 的命中上下文。
- 现有 Action Graph 节点中部分 `nodeId` 仍是默认 `Node`，transitionId 也有默认 `Transition`。运行时依赖引用对象本身可以工作，但调试日志会更难读，建议后续补充唯一 ID。
