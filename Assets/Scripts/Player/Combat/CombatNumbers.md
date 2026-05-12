# Combat Numbers

## Baseline

This pass uses `impactPower > staggerResistance` as the core interruption rule.

Enemy resistance tiers:

| State | Stagger Resistance | Meaning |
| --- | ---: | --- |
| Idle / chase / recovery | 3 | Any player hit with `impact >= 4` will stagger. |
| Normal enemy attack | 6 | Only player enders, dash attacks, counters, and charged releases interrupt. |
| Future heavy enemy attack | 9 | Resists normal combo finishers; only counters and full-charge enders should interrupt. |

Enemy impact tiers:

| Tier | Impact | Suggested Use |
| --- | ---: | --- |
| Light poke | 4 | Fast jab, arrow, weak bite. |
| Standard melee | 6 | Default humanoid slash. |
| Heavy swing | 9 | Two-hand cleave, launcher, elite punish. |
| Guard break | 12 | Large smash, shield-crack move, brute tackle. |
| Boss crush | 15 | Boss-only slam or cinematic punish. |

Player resistance tiers:

| Tier | Stagger Resistance | Meaning |
| --- | ---: | --- |
| Air light / exposed startup | 1-2 | Easily stuffed by any enemy attack. |
| Ground light chain | 2-5 | Beats idle enemies, loses to active enemy attacks. |
| Committed mobility / charge release | 6-8 | Trades through standard enemy attacks, still loses to heavy enemy attacks. |
| Sword block | 11 | Holds against standard and heavy hits, but future guard-break moves can crack it. |
| Shield block | 16 | Main stable defense layer. |

## Joanna Actions

Single-phase attacks:

| Action | Damage | Impact | Stagger Resistance | Notes |
| --- | ---: | ---: | ---: | --- |
| `Combo_1_1` | 10 | 4 | 2 | Light starter. |
| `Combo_1_2` | 12 | 5 | 3 | Link hit, stable against idle enemies. |
| `Combo_1_3` | 20 | 7 | 4 | First route finisher, interrupts standard enemy attacks. |
| `Combo_2_1` | 11 | 5 | 3 | Alternate route starter. |
| `Combo_2_2` | 14 | 6 | 4 | Mid-string pressure step. |
| `Combo_2_3` | 20 | 8 | 5 | Heavier route finisher. |
| `UpLightAttack` | 14 | 6 | 5 | Fast launcher-style punish. |
| `UpAttack` | 15 | 7 | 5 | Ground-to-air bridge, should beat normal enemy swings. |
| `DashAttack_Shield` | 16 | 7 | 7 | Safer engage tool. |
| `DashAttack_Sword` | 18 | 8 | 6 | Higher risk, higher punish. |
| `AirCombo1` | 9 | 4 | 1 | Air starter. |
| `AirCombo2` | 11 | 5 | 2 | Air link. |
| `BlockSwordCounter` | 22 | 10 | 8 | Guaranteed parry punish / hard interrupt. |
| `BlockSword` | 0 | 0 | 11 | Defensive stance. |
| `BlockShield` | 0 | 0 | 16 | Stronger defensive stance. |
| `ChargeJump` | 0 | 0 | 6 | Movement/positioning action; no direct hit. |

Multi-phase attacks:

| Action | Phase | Damage | Impact | Stagger Resistance | Notes |
| --- | --- | ---: | ---: | ---: | --- |
| `AirCombo3` | Air | 12 | 5 | 4 | Air finisher startup hit. |
| `AirCombo3` | Down | 18 | 8 | 4 | Landing spike / real finish. |
| `ChargeLightAttack` | Release | 16 | 7 | 7 | Early release. |
| `ChargeLightAttack` | ReleaseMax | 20 | 9 | 7 | Full-charge reward. |
| `ChargeLightAttack` | ReleaseMaxEnd | 22 | 10 | 7 | Late contact / final commit. |
| `ChargeLightCut` | Release | 18 | 8 | 7 | Advancing cut. |
| `ChargeUpLightAttack` | Release | 16 | 7 | 7 | Anti-air / backstep slash opener. |
| `ChargeUpLightAttack` | ReleaseMax | 20 | 9 | 7 | Full-charge anti-air hit. |
| `ChargeUpLightAttack` | ReleaseMaxEnd | 22 | 10 | 7 | Final confirm. |
| `ChargeHeavyAttack` | Release | 20 | 9 | 8 | Heavy ground punish. |
| `ChargeHeavyAttack` | ReleaseMax | 26 | 11 | 8 | Fully charged breaker. |
| `ChargeHeavyAirAttack` | Release | 18 | 8 | 8 | Air dive opener. |
| `ChargeHeavyAirAttack` | ReleaseMax | 22 | 9 | 8 | Full-charge dive. |
| `ChargeHeavyAirAttack` | ReleaseEnd | 24 | 10 | 8 | Ground impact. |
| `ChargeHeavyAirAttack` | ReleaseMaxEnd | 30 | 12 | 8 | Hardest air finisher. |

## Current Interrupt Matrix

`Skeleton_Attack1` is tuned as the current standard melee baseline:

| Asset | Damage | Impact | Resistance Bonus | Result |
| --- | ---: | ---: | ---: | --- |
| `Skeleton_Brain` | - | - | Base `3` | Joanna light hits stagger idle/chasing skeletons. |
| `Skeleton_Attack1` | 12 | 6 | `+3` | Total attack resistance `6`; Joanna needs `impact >= 7` to interrupt during its swing. |

Practical outcomes:

- Joanna light starters and air lights interrupt idle enemies, but do not stuff an already active skeleton attack.
- Joanna combo finishers, `UpAttack`, both dash attacks, `BlockSwordCounter`, and charged release phases do interrupt `Skeleton_Attack1`.
- `Skeleton_Attack1` interrupts Joanna light strings and air strings, but not committed charge releases or dash shield pressure.
- Future enemy heavy attacks should use `impact 9`, which cleanly beats Joanna's normal offense and forces shield/block/counter decisions.
