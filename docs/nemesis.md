# Nemesis System (NemesisSettings.yaml)

[All documentation](README.md)

The Nemesis system is off by default, turn on `EnableNemesisSystem` in the main config to use it.

It is designed to constantly tune the world around a player or group of players to ensure that their experience and challenges are appropriate.

It does this by analyzing things the player does and tracking statistics about the players combat performance. Lower combat scores result in reduced challenge,
high combat scores result in increased challenge.

This is all extremely configurable, and everyone's experience is likely to be very different due to differences in skill or playstyle and that is ok.
Ideally everyone should feel times of challenge, and that setbacks do not feel overwhelmingly punishing.

Nemesis system also contains the ability to make unique enemies that will attempt to hunt you (or a friend) down in the future (small chance to spawn).

Nemesis configuration.
```
NemesisVersion: 1
CreateMinibossFromPlayerKiller: true   # controls whether or not player deaths can result in a nemesis enemy being created
CreationRemovesSourceCreature: true    # whether or not the create that turns into a nemesis boss gets removed from its current location
NemesisBossChance: 0.1                 # chance that a nemesis boss can be created
NemesisBossMaxLevelBonus: 0.4          # percentage level bonus for the nemesis boss
NemesisBossMinLevelBonus: 0.2
NemesisMinionTemplatesByBiome: ...
ScoreSystem:                           # Nemesis score system determines player score and what actions can happen
  NeutralScore: 5000                   # score moves back towards this neutral point all of the time
  MaxScore: 10000                      # max score
  DeathScoreReduction: 1500            # how much score is reduced when the player dies
  DecayPerUpdate: 250                  # how much the score moves towards neutral constantly
  NearbyPlayerRadius: 60               # nearby radius for syncing score with friends
  MeleeDamageDealtFactor: 0.75         # score contribution of melee damage
  MagicDamageDealtFactor: 0.5          # score contribution for magic damage
  RangedDamageDealtFactor: 0.25        # score contribution for ranged damage
  DamageTakenFactor: 0.5               # score lost per point of damage taken (sign is ignored)
  BossKillBonus: 500                   # score bonus from killing a boss
GaurenteedChanges:                     # nemesis changes that always happen
  FirstBossSetLevel: true              # first world boss of each kind when enabled will use the specified level
  FirstBossLevel: 1
```

There are a few additional sections to this config that are worth covering also. Chance changes being the primary one.

```
ChanceChanges:
  CreatureOps:                              # Chance changes are random actions the nemesis system can take
    CharredAttack:                          # name of the action, required unique
      RequiredGlobalKeys:                   # global keys the world must have, spawn actions only
      - defeated_fader
      NotRequiredGlobalKeys: []             # global keys the world must not have, spawn actions only
      Chance: 0.3                           # chance the action will happen (valid values 1 <-> 0)
      LevelBonus: 5                         # level bonus applied to spawns from this
      DeniedBiomes:                         # Biomes this is not allowed to happen in
      - DeepNorth
      AllowedBiomes: []                     # Biomes this is allowed to happen in, empty allows all
      ScoreThreshold: 9000                  # Score threshold, the players score must be at least at this level (if above neutral score) or below this level if threshold is below neutral score
      Action: Spawn                         # action, valid options: ChangeLevel, AddModifier, RemoveModifier, Spawn, SpawnMiniboss
      ScoreChange: -2000                    # point change applied to score when this event happens
      SpawnConfig:                          # Spawns associated with this config
      - Prefab: Charred_Melee               # spawn creature prefab
        SpawnGroupSize: 1                   # number of creatures to spawn
        Faction: Boss                       # faction to assign to the creature
        RequiredModifiers:                  # modifiers the creature must have
          Fire: Major
        ModifierOverrides:                  # this spawn's own values for its modifiers, in place of the ones in Modifiers.yaml
          Fire:
            BasePower: 0.5                  # BasePower, PerlevelPower and Config entries, any of them; the rest stay as configured
      - Prefab: Charred_Archer
        SpawnGroupSize: 2
        Faction: Boss
        RequiredModifiers:
          Fire: Major
          ...
```

NemesisMinionTemplatesByBiome controls the minions which can be added to a nemesis spawn.

```
NemesisMinionTemplatesByBiome:
  Meadows:
  - PrefabName: Neck
    MinAmount: 6
    MaxAmount: 9
    CreatureBaseValueModifiers:
      BaseHealth: 2
    CreaturePerLevelValueModifiers:
      DamagePerLevel: 0.01
    ModifierOverrides:                 # the minions' own values for modifiers they have or roll, as on a spawn above
      Fast:
        BasePower: 0.1
```

## Limiting bosses by world progress

Nemesis bosses can be held back by the world's global keys. The same rules apply to remote bosses and to the ones a `SpawnMiniboss` action brings for a player with a high score. Without any of these settings, no boss is held back.

`MinibossKeysByBiome` covers every boss of a biome. It is the one to use for bosses made from the creatures that killed players, as those are created without keys of their own.

```
MinibossKeysByBiome:
  Plains:                              # no Plains bosses until Moder is dead
    RequiredGlobalKeys: [ defeated_dragon ]
  Meadows:                             # no more Meadows bosses once Yagluth is dead
    NotRequiredGlobalKeys: [ defeated_goblinking ]
  All:                                 # every biome without an entry of its own
    RequiredGlobalKeys: [ defeated_eikthyr ]
```

A single boss takes the same two lists, in `BossCandidatesByBiome` or on the `BossSpawn` of an `AvailableMiniBosses` entry. Both the biome's keys and the boss's own have to be met.

```
RemoteSpawning:
  BossCandidatesByBiome:
    Plains:
    - Prefab: GoblinBrute
    - Prefab: Lox
      RequiredGlobalKeys: [ defeated_goblinking ]
```

- A boss needs all of its `RequiredGlobalKeys`, and none of its `NotRequiredGlobalKeys`.
- The keys are checked when a boss is picked. A remote boss already waiting in the world stays there if the keys change.
- The entries of a `SpawnConfig` take the two lists as well; one whose keys are not met is left out of the spawn.
- To hold back the whole action rather than single bosses, put the lists on the action itself.

## Remote Nemesis bosses

With `EnableNemesisRemoteSpawning` on in the main config, the server places Nemesis bosses around the world, each marked with a map pin, and places new ones as they are killed.

No Nemesis boss appears in a place another mod protects through the API, such as its own interior; the ground below such a place is still used.

```
RemoteSpawning:
  CheckIntervalMinutes: 30             # how often the server places new bosses
  MaxSpawnsPerInterval: 3              # most new bosses placed in one check
  MaxConcurrentTotal: 10               # most live bosses across every biome
  MaxConcurrentPerBiome:               # each listed biome is filled up to its number, a biome left out gets none
    Meadows: 3
    Plains: 4
    DeepNorth: 4
  BiomeRadiusRanges:                   # distance from the world center a biome's bosses are placed within
    Meadows:
      Min: 100
      Max: 3000                        # 0 is the world edge
```

A biome without a `BiomeRadiusRanges` entry can have its bosses anywhere in the world it is found. Ranges are ignored in a world resized by Expand World Size, where their distances no longer mean the same thing.
Bosses come from the player-made Nemesis bosses first, then from `BossCandidatesByBiome`; a biome with neither gets none.
Ocean bosses are placed out on deep water, so only creatures that live in the water, such as the serpents, can be one. Their minions are held to the same rule, and a player-made boss that does not live in water stays in the pool for the Nemesis events near players.
