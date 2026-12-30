**1.38.1**
 ---
 ```
- Turning off the quick configure button now also stops the first-time setup from opening by itself
- Long modifier descriptions are no longer cut off in the quick configure window
- Most raids no longer bring fog or darkness thick enough to hide the fight, raids can skip setting weather
- The Elder's army can now raid once Eikthyr is defeated
- Fixes the weather of the troll and Elder raids, which never appeared
- Fixes loot from buried parts of ore veins, and on steep slopes, falling through the ground
- Regions now follow rivers and coasts instead a bit better
```

**1.38.0**
 ---
 ```
- The quick configure window, its prompts and its tooltips now follow the game's GUI scale, so they are no longer tiny on high resolution screens
- Fire, frost and lightning creatures have new visual effects that are easier to tell apart
- Nemesis bosses can be held back until the world has, or has not, reached certain progress
- Fixes stutters when raids start and when Nemesis bosses and their groups appear
- Loot can be set to start scaling at a later star, by creature or biome
- VNEI now shows the drops of creatures with a custom loot table
```

**1.37.1**
 ---
 ```
- Fixes Nemesis minions and a Swamp Nemesis boss that never appeared
- Black Forest Nemesis bosses bring rancid remains in place of skeleton archers
- Remote Nemesis bosses no longer wait for the areas around them to finish loading
```

**1.37.0**
 ---
 ```
- Improves compatibility with other mods which break asset loading
- Improves compatibility with mods which intercept all patches and modify them
```

**1.36.1**
 ---
 ```
- Kall keeps the same stars and modifiers through all phases of his fight and can no longer recieve the splitting modifier
```

**1.36.0**
 ---
 ```
- Tame offspring now take their parent's current level immediately instead of waiting for the second frame setup
- Kall's second phase now gets stars and modifiers, and each spirit killed takes an equal share of its health, so a starred Kall can always be beaten.
- Kall's spirits no longer hurt each other, and his second phase ends on its own if its spirits are gone for a minute

 API changes:
- Other mods can now skip SLS leveling, scaling, color, loot changes, modifiers etc for specific creatures
- Other mods can now protect their own places and saved objects from Nemesis bosses, raids and location resets
- Mods can now check exactly what the installed version of the API guarantees.
```

**1.35.0**
 ---
 ```
- Updated for Valheim 1.0.30
	- Fixes location resets not working on dedicated servers after the 1.0.30 update
- Improve shielded vfx
- Added Nemesis support for water spawns, only allows water creatures to spawn in the ocean
- New installs get Nemesis bosses, minions and loot for the Deep North, and serpent escorts for ocean bosses.
- Admins can now remove modifiers from nearby creatures with (sls-mod-remove)
```

**1.34.0**
 ---
 ```
- Conditional Scaling now supports adding stars to biomes after a boss defeat
- The quick config panel's Level Scaling page now previews how each boss defeat will change the level
- Remote Nemesis bosses
	- Each biome now spawns bosses up to its own limit
	- Can appear anywhere in a biome that has no distance range set.
	- Fixes remote Nemesis boss map pins disappearing after logging out or restarting the server.
```

**1.33.0**
 ---
 ```
- Trees now vary in size from tree to tree, more so the further you go from the center
	- Mistlands, Ashlands and Deep North trees no longer grow far larger than the rest of the world, and admins can limit tree size per biome.
	- Felled logs now keep their tree's toughness and wood, and scaled trees no longer sometimes end up larger than intended.
- Fixes fire, frost, poison and lightning effects on creatures showing as large pink squares when other mods add default shaders without the correct platform support.
- Location resets no longer warn about berry bushes on every load, and existing reset settings are tidied up to match.
```

**1.32.0**
 ---
 ```
 - Quick config panel now has a simple/advanced view
	- Simple allows configuring basic features and creature levels
	- Tree, rock and bird scaling, distance loot and the Nemesis system are now off by default
	- Troll raids now start after Bonemass (does not change existing configs).
- New scaling option, Regions!
	- Regions, Zones and distance scaling are now off by default (does not change existing configs)
	- The quick config panel has a new Level Scaling page with every distance, zone and region setting
	- Quick configuration for region, distance and zone scaling now preview how they impact level curves too
- Lox no longer lose speed with each star on new installs.
- Improves mounted riding for all creatures and all sizes.
- Fixes tree and bird resizing sometimes stopping partway after their settings change.
- Comditional scaling Improvements
	- Number of adjustment increments can now be configured
	- Delay between current biome and difficulty increase can be configured (default 1 biome behind)
- Biomes added by other mods can now be used in all of the biome related spots
	- Adds an optional way for a custom biome to use another biome's settings when it has none of its own.
	- Creature setup no longer stops when a biome lookup fails inside another mod
	- Creature levels follow local biomes such as Biome Generator's domes
	- Worlds resized by Expand World Size now get zones, object levels and Nemesis placement across the whole area
	- The panel and console commands now list custom biomes.
- Bosses can now have their own Table style level-up chances, separate from every other curve, with their own box on the panel.
```

**1.31.1**
 ---
 ```
- Fixes Volatile sound effects not following sfx controls
```

**1.31.0**
 ---
 ```
- Adds compatibility options for other mods to control HUD changes for creatures 
	- API Options for other UI mods
	- Adds compatibility with Auga
- Defeating a boss with conditional scaling on no longer lowers the level cap in the newest biomes or knocks existing creatures down to it.
- Adds some missing translations
 ```

**1.30.0**
 ---
 ```
- Optimized creature modifier data
	- Other mods, Nemesis spawns and raid spawns can give individual creatures their own modifier values.
	- This allows fine tuning modifier intensity on a per creature basis.
 ```

**1.29.0**
 ---
 ```
- Evolving creatures now show a bar under their health with their progress to the next level
- Creatures above five stars now show icons for up to 5 modifiers
- Fixes sls-kill-all not killing every creature
- Fixes frost caves, dvergr towns and other large dungeons never resetting on slower servers
- Fixes nonCharacterSpecificLoot not being applied in some cases
	- ice cave stalagtites now drop crystals again by default
 ```

**1.28.0**
 ---
 ```
- Adds six creature and one boss modifiers: Stalward, Regenerating, Vampiric, Shielded, Frost Nova, Lightning Nova and Earth Caller (boss)
	- Alert, Big, Small and Fast now have their own icons.
	- Adds an optional circle that shows where a death nova will burst.
	- Delete your Modifiers.yaml to get the new defaults
- Adds an option for summons on the players' side, like nature staff roots, to keep their normal level instead of rolling stars.
- Fixes every Nemesis minion dropping its boss's reward, including groups already in the world.
- Nemesis boss gem and jewelry drops are now chances rather than guaranteed, and loot bag bosses no longer multiply that reward.
- Adds an admin command to remove Nemesis spawns from the whole world or nearby (sls-nemesis-cleanup)
- Remote Nemesis bosses can now be turned on or off from the quick config Nemesis page.
 ```

**1.27.0**
 ---
 ```
- Dungeon resets use less server resources, and a dungeon whose rooms fail to load is left alone with an error naming the room.
- Reset reports now say when a location raised errors while it was being rebuilt, this can happen if a mods prefab is missing
- New default configs now reset bear caves, the Deep North villages, dungeons and shipwrecks, and more small ruins across the earlier biomes.
 ```

**1.26.4**
 ---
 ```
- Eitr draining creatures now show their own icon and name.
- Fixes a nemesis miniboss never reaching the player it was made from on a dedicated server.
- Fixes starred creatures sometimes dropping less loot than unstarred ones, and small loot gains per star are no longer rounded away.
- Location resets no longer delete items and pieces from mods the server does not have installed.
- Fixes reset locations being rebuilt slightly turned after a server restart, which could leave old spawners behind.
- Fixes an error with boss health bars when another mod changes them.
- Adds a Vietnamese translation.
 ```

**1.26.3**
 ---
 ```
- Fixes trophies, including boss trophies, no longer dropping more from higher level creatures when all loot is set to scale with level.
- Fixes location resets adding extra vegetation and pickables to an area instead of only replacing what was taken.
- Location resets now only warn about world object growth beyond what they actually restored.
 ```

**1.26.2**
 ---
 ```
- Makes log drops specifically follow their extended drop shape
- Makes drops accept loot conversion, fire now turns wood to coal when on fire, as in vanilla
- Fixes the Mod Config button sometimes showing in a different language from the game
 ```

**1.26.1**
 ---
 ```
- Makes stacked and not stacked drops able to use the randomized spawn locations now (configurable as LootDropScatterPositions)
 ```

**1.26.0**
 ---
 ```
- Adds many more nemesis names
- Adds a small delay after a raid has stopped spawning enemies before it ends
- Raids no longer wait until all enemies are killed by default (can still be enabled with RaidActiveTillDefeated)
- Localization updates for the quick configuration system
 ```

**1.25.1**
 ---
 ```
- Valheim Plus loot settings are now applied in addition to SLS loot settings
- Valheim Plus's difficulty settings now stack with the multiplayer scaling
 ```

**1.25.0**
 ---
 ```
- Creatures now follow the world's Combat modifier, so harder settings bring more starred and larger creatures, and death novas hit harder.
- Creatures and objects with their own loot tables now follow the world's Resources modifier.
- The level and loot setup pages show the world's modifiers and include them in their charts and estimates.
- Improves performance of the map's distance rings and zone outlines
 ```

**1.24.0**
 ---
 ```
- Resized creatures now hold weapons that match their size again
- Improves riding for larger creatures, and makes them easier to mount.
- Per-star attack speed now counts stars the same way as the other per-star bonuses.
- Improves performance of enemy health bars, creature resizing and damage handling.
- Creature setup is faster and is spread out when many creatures load at once, such as right after joining a world, to avoid a stutter.
- Admin command to apply stat changes to a specific creature (sls-creature-setstat)
- A modifier given to a creature by command or by another mod now changes its size and resistances for every nearby player at once, not only after it reloads.
- A creature that levels up by evolving now shows its new stars, speed and size to every nearby player at once.
- Improves consistency of corpse coloring and sizes
 ```

**1.23.1**
 ---
 ```
- Improve cache lookups for user defined prefabs, warn on missing or incorrect prefabs
 ```

**1.23.0**
 ---
 ```
- Final boss fixes
- Adds the Deep North's two raids, and existing raid settings keep their changes when the new raids are added.
- When creature levels follow boss progress, defeating (final boss) now raises levels one more step everywhere.
- Raid music now plays, and raids can use the Deep North's music.
- The Ashlands monolith raid and the blob raid now show proper start and end messages instead of raw text keys.
- Dungeons now reset even when players have built around the entrance or left tombstones and items inside.
- Tombstones, dropped items and player builds inside a dungeon are kept where they lie when it resets.
- Locations now only check the ground right around them for players and player builds, so a build elsewhere in the same area no longer stops them resetting.
- Servers can set how close players and builds may be before a location waits, from the quick configure panel.
 ```

**1.22.0**
 ---
 ```
- When creature levels follow boss progress, each boss now clearly raises levels in its own biome and every earlier one, and Fader adds a step of its own that also reaches the Ashlands and Deep North. (Delete or update your LevelSettings.yaml for the new defaults)
- Servers can now turn off the night spawns each boss unlocks, one boss at a time, from the quick configure panel.
- Raids no longer spawn inside a player's base when there is no room outside it, such as when another mod has enlarged the base area, and are skipped instead.
- Servers with very large bases can now have raids look further out for room instead of being skipped, and a raid's map area now grows to cover wherever its creatures come from.
- Creatures now stop growing at a size limit, and servers can set that limit and how much creatures grow with each star from the quick configure panel, or give single creatures their own limit.
 ```

**1.21.0**
 ---
 ```
- Adds Reflection, a new major modifier that can send projectiles back the way they came, or off to the side on a glancing hit.
- Adds Small, a new minor modifier that shrinks a creature and weakens its hits, and never shows up on a creature that is also Big.
	- Servers with their own list of major or minor modifiers need to add Reflection or Small to it before they appear.
- Summoned creatures are now held to half of their summoner's stars by default, and servers can change or remove that limit.
- Bosses can now be allowed major and minor modifiers on top of their boss modifiers, and regular creatures can be allowed boss modifiers; both are off by default and set from the quick configure panel.
- Fixes creatures that missed their major modifier roll also losing their chance at a minor one.
- Players now wait much longer between raids.
- Raids no longer start on a player who is near a boss.
- Fixed an exploit that let a modified client change server configs or run admin commands by pretending to be an admin who is online.
 ```

**1.20.0**
 ---
 ```
- The first-time setup now shows once per user rather than once per mod manager profile; the record is shared by every profile, in ModQuickConfig/FirstRun.cfg next to your Valheim saves
- Welcome and notice popups from mods sharing the Mod Config button now open one at a time, in order, instead of on top of each other
- New Distance Rings page in the quick configure panel: add, remove and move the map's level rings, edit each ring's bonus, and chart what it does
- Loot distance rings can now be added, removed and moved from the Loot page, not just tuned
- Every quick configure page has a Reset page button that puts that page back to the defaults; nothing is written until you Save
- Location resets no longer take over a zone the server already has loaded while a dungeon in it is still loading its rooms; the reset used to unload that live zone when it finished
- Players now get the boss defeat keys (and ones like KilledTroll) the world already has when they join or respawn, so raids needing player keys open for everyone and not just whoever got the kill (GrantWorldDefeatKeysOnJoin)
- Raids are smaller: every raid creature's MaxSpawned is cut to about two thirds. RaidSettings.yaml resets to the new defaults; the old file is backed up next to it
 ```

**1.19.1**
 ---
 ```
- Ulvs now swim with their own walk cycle; vanilla gives them the player's swim animation, which their rig cannot play, so they slid across water frozen
- Raid, summoned, split and grown-up creatures no longer get extra copies from the spawn-rate multiplier
	- Copies of raid Ulvs spawned asleep on the lake bed and filled the log with "kinematic body" warnings
	- Also covers spawn with a level, creatures dropped as loot, and sls-creature-setlevel
- Raid creatures now spawn upright instead of at a random tilt
- Abomination has default loot: Root and Guck scale with stars, the trophy stays a single drop
- Fixed Jotunn sometimes treating SLS as part of Jotunn at startup, which also renamed its network messages
 ```

**1.19.0**
 ---
 ```
- Players no longer take control of creatures to set them up; they wait for the server to assign them
- Other players no longer see an over-level creature at its old level before it is rerolled
- Evolving and SoulEater growth is now applied by the game that controls the growing creature
- Only the controlling game saves creature health, damage, size and modifiers, so other players no longer overwrite them
- Nemesis spawners now wait for the server to assign them instead of taking control after 4 seconds
- Raid spawn points found after the raid changed hands are now sent to the new controlling player
- A raid whose spawn-point search was lost (e.g. the player left) now searches again after 60 seconds
- Death Fire and Poison Nova sounds now follow the SFX volume slider
- Location reset now restores ground paint properly and regrows grass across the whole reset area (1.0 fix)
- sls-mod-give now sticks on creatures another player controls
 ```

**1.18.2**
 ---
 ```
- API attribute changes (base, per-level, damage received, flat damage bonus) are now saved on the creature, so they survive reloads, ownership changes and config reloads, and every player sees them
- New API SetCreatureSpawnManaged: SLS still scales the creature, but never deletes it, copies it or changes its level
- Spawn-rate removals now happen at the end of the frame, like disabled-spawn removals
 ```

**1.18.1**
 ---
 ```
- Updated DropThat compatibility for 1.0
- Fixed Fire and Poison Nova on creatures with no default weapons (skeletons, for one) using a flat 100 damage estimate instead of the weapon they hold
- SoulEater, Splitter and Evolving now only run on the game that controls the dying creature.
- LifeLink only passes damage to a living, untamed creature that is not hostile to the boss.
	- LifeLink's passed-on damage no longer triggers the attacker's on-hit effects a second time
- Fixed Alert's hearing range growing every time the config reloaded. Removing Alert now restores the original range
 ```

**1.18.0**
 ---
 ```
- MaxBossLevel now caps bosses everywhere. Bosses above it are corrected on load.
- Boss-conditional tiers now set the biome's level range, fall back to the tier's All entry, and are no longer overridden by a biome curve
- Raid LevelMin is now applied; LevelMax 0 or left out uses MaxLevel
- NearBaseOnly raids now work on dedicated servers
- Fixed a ColorSettings.yaml missing DefaultLevelColorization breaking creature setup
- Fixed Nemesis minibosses being capped a star low and ignoring MaxBossLevel
- Fixed zone kills counting tames, training dummies and once per nearby player
- Fixed a misspelled Faction putting raid and Nemesis creatures on the player's side
- Fixed rolled levels going over the cap when a chance table starts above it
- Changing MaxLevel or MaxBossLevel re-checks loaded creatures once, leaving those at their cap alone
- Clients pick up edits to their own client-side settings without reconnecting
- Quick configure 
	- keeps hand-written level curves: moving Max stars alone no longer replaces one, and saves no longer overwrite them
	- lists each modifier's in-game name next to its config name
	- saves check every file before writing, Escape closes the panel, sliders keep out-of-range values, decimals work on comma locales
 ```

**1.17.0**
 ---
 ```
- New quick configure Loot page
- Zone levels, raid cooldowns, Nemesis remote bosses and location reset timers are now match worldID not name
- A zone data file that records no world is no longer loaded
 ```

**1.16.0**
 ---
 ```
- Quick configure raids page: a Raid creature density slider (1-6, default 3) rescales every raid's creatures per wave and max alive
- Fixed BossSummoner spawning summons inside rocks: outdoor summons now try several spots and reject any blocked by rock, altar or building geometry
- Fixed BossEnemyHealthMultiplier and BossEnemyDamageMultiplier being ignored: the biome HealthPerLevel/DamagePerLevel was overriding them, so the quick configure boss HP and damage per star sliders did nothing. Per-creature config still wins over both
- Fixed an HP per star of 0 giving a creature 0 health instead of its base health
 ```

**1.15.0**
 ---
 ```
- New TamesSkipRandomLevelRoll option: tamed creatures spawned without a level stay at 0 stars instead of rolling a random level (levels inherited from parents still apply)
- Fixed RandomizeTameLevels: bred offspring always kept the parent's level instead of the rolled one (the roll can now also land on the parent's level)
- First-time setup: on a fresh install quick configure opens once on the main menu with a welcome page; existing installs skip it (SetupTutorialComplete)
- No-map worlds get the ring/zone level readout in the top right corner instead of on the minimap; each line toggles on the quick configure scaling page (ShowNoMapRingLevel, ShowNoMapZoneLevel)
- Quick configure: save from any page, hover any setting for its config key and description, and the X asks before discarding
- Bosses can have their own level curve (BossLevelupGenerators), charted on that page
- Fixed Nemesis BossKillBonus never being added to the score
- Fixed taking damage raising the Nemesis score (DamageTakenFactor is now always a loss)
- Fixed level generator NightMultiplier being ignored; it now applies at night
- A distance bonus no longer lets a level generator roll below its MinLevel
 ```

**1.14.0**
 ---
 ```
- Fixes for raids that never ended: If no creatures hit a full spawn a raid could never end
- RaidActiveTillDefeated is now capped by the new RaidActiveTillDefeatedMaxSeconds setting (default 5 minutes)
- Fixes raid stacking: Raid collision checks moved to the server side.
- sls-raid-clear-pins command removes every SLS raid map pin from your map; raids still running redraw theirs
	- stopevent still kills running raids and cleans up
- The vanilla event banner now shows the raid's start message while you are inside an SLS raid's area
- RaidSettings.yaml is now versioned (RaidVersion) and is reset to the new defaults on load, the old file is backed up next to it first
	- Spawn interval is increased for groups during a raid (gives you more time to deal with enemies before they pile up)
- Remote Nemesis bosses now hunt the nearest player like their minions (RemoteSpawning.BossesHuntPlayers, default on)
 ```

**1.13.1**
 ---
 ```
- Raid runners left behind by earlier versions are deleted the first time anyone loads their area
 ```

**1.13.0**
 ---
 ```
- Fixed finished raids staying in the world save and starting back up whenever their area was loaded again
- Raid map pins now show for every player, including players who join or reload into a raid that is already running
- Walking away from or logging out near a raid no longer deletes its creatures that are still loaded around you
- A raid ending or unloading now only stops its own music, not boss, location or other event music
- Ending a raid now also removes creatures spawned after the raid passed to another player
- Fixed a NullReferenceException from the map rings when joining a server before the minimap had loaded
 ```

**1.12.0**
 ---
 ```
- New Table curve style for level generators: write the chances yourself in LevelupChanceTablesBySpan and reuse them for any generator covering the same number of levels (thanks NyrZ)
- The quick configure panel can edit the Table values for its default level generator
- A level generator using Table with no matching table falls back to the Exponential curve instead of always rolling its lowest level
- Broken level tables (missing keys, values that do not go down) are reported once when LevelSettings.yaml loads
- New ConditionalBossKeyOrder decides which defeated boss sets the conditional levelup tier; entry order in the file no longer matters
- Fixed conditional levelup chances getting stuck on the Eikthyr tier
- Boss-conditional tiers now update when a boss is defeated for everyone, including dedicated servers, and reset when changing worlds
 ```

**1.11.0**
 ---
 ```
- Player bases now block a reset: the workbench area that stops monsters spawning
	- Relax it per group with PlayerBaseEffect: Ignore. A prefab ignored under PlayerBuiltPiece projects no base either
- Players who hide their position on the map are no longer invisible to the reset's safety check
- ExtraTerrainRadius is now clamped to ProtectionRadius minus 32m, so terrain is never reset further out than player property was checked for
- A chunk whose reset did not finish now gets two short retries instead of waiting a full cycle
 ```

**1.10.2**
 ---
 ```
- Remove cheat flag for SLS commands, admin is still required.
 ```

**1.10.1**
 ---
 ```
- Remove yaml.net outside check
 ```

**1.10.0**
 ---
 ```
- Deep North Update!
 ```

**1.9.1**
 ---
 ```
- The server's raid check schedule is now saved with the world, instead of restarting on every login
- New Raids option RaidCooldownClock chooses what raid cooldowns are measured against
	- PlayerTime counts only time that player has spent in the world
	- WorldTime (default) counts time the world is played by anyone, matching previous behaviour
 ```

**1.9.0**
 ---
 ```
- Improves performance for mass deletion of creatures or other objects
- Fixed tree and bird level scaling stripping drop weights, so multi-item drop tables only ever dropped their first entry - Beech gave Resin but no Feathers or Seeds, Scorched Trees gave Blackwood but no Charcoal
- Retuned tree drops
	- Its default rises from 0.2 to 0.5 so per-level yields stay close to before.
 ```

**1.8.0**
 ---
 ```
- Fixed Location Reset stripping pieces out of structures it had just rebuilt
- Fixed zone levels and kill counts resetting every time a world loaded
- New ZoneScaling option ZoneDecayClock chooses what zone decay measures against
	- GameTime counts only time the world is actually being played
	- RealTime (default) counts real world time, so time between play sessions can reduce zone heat
- Improves performance for some rare raid and nemesis checks
 ```

**1.7.3**
 ---
 ```
- Location Reset no longer clears everything inside a location's radius, it is now more precise
- Vegetation resets no longer create prefabs world generation never places
	- Dormant entries are now skipped, and each one is named in the log once per world
- Creatures are now linked to the spawner that made them, and the links are rebuilt at world load
	- Covers SpawnArea (greydwarf nests, bone piles, EvilHearts) and TriggerSpawner
	- Linked creatures are removed with their spawner wherever they have wandered
- Chunk log lines now report vegetation preserved, objects cleared, and duplicates dropped
 ```

**1.7.2**
 ---
 ```
 - Fixes Exponential loot giving vanilla amounts for creatures with vanilla drop tables (the multiplier collapsed to 1x)
 - Exponential now scales as (1 + PerLevelLootScale)^(level-1) everywhere, so a 0-star creature is exactly 1x and the defaults match vanilla's doubling
 - Reworks ChancePerLevel, amounts now scale linearly like PerLevel, with only a chance to drop at all
	- PerLevelLootChanceScale and ChanceBaseChancePerLevel control the chance an item has to drop, impacts all creature drops when enabled
 - Fixes near infinite loot drops failing to spawn
 ```

**1.7.1**
 ---
 ```
	- Fix for being too tired and not including 1.7.0 in the package yesterday
 ```

**1.7.0**
 ---
 ```
- The mod API can now drive Location Resets. See API/README.md
	- Mods can register their own reset targets (a custom dungeon, a modded ore) with an interval or a cron schedule, and they join the normal background sweep
	- Mods can reset a named location, or everything within a radius, and get a result summary back
	- Mods can ask when a location or a map chunk was last reset, and when it is next due
	- Registrations survive a config reload and a world reload, and never get written into your yaml
	- Your LocationResetSettings.yaml always wins: adding a Locations:/Vegetation: key for the same prefab takes manual control. Protection rules cannot be set from the API at all
	- Resets requested through the API default to waiting for players to leave the area; a mod has to opt in to forcing one
- Adds sls-loc-reset-named, which resets a single named location near you - including one no reset group covers
- Adds sls-loc-info, reporting when the chunk you are standing in was last examined, when its location was last reset, and what is blocking it
- Adds sls-loc-api, listing reset targets other mods have registered
- sls-loc-status now lists API-registered targets and whether your config is overriding them
- Only one manual reset can run at a time now, and the background sweep stands down while one does. Two overlapping resets could previously tear down each other's zones
- API/README.md documented a type name that does not exist (StarLevelSystemAPI); the class is StarLevelSystem.API
- The Location Reset API works from a client as well as the server, over a new RPC pair, so a mod whose logic runs client-side (an item that renews a dungeon for the player who used it) works without a server-side counterpart
	- Every Location Reset API method is callback-shaped and returns whether the request was dispatched; on the server the callback still runs immediately
	- Client requests are not admin-gated, so the server bounds them: ClientLocationResetMaxRadius, ClientLocationResetMaxDistance and ClientLocationResetCooldownSeconds. Player structures are protected from every route regardless
	- sls-loc-api tags registrations that arrived from a client with the peer they came from
	- A Location Reset API callback always fires exactly once, including when the request is refused. A refusal arrives as a normal result with outcome 'refused', a reason, and a machine-readable refusalCode (too_far, cooldown, no_such_location, already_running, hard_blocked, ...), so a mod can retry, explain or refund from the one place instead of guessing
- Evolving creatures can now gain modifiers as they level up: EvolvingCanRollNewModifiers (off by default) and EvolvingChanceToRollNewModifier (0.15) in the Modifiers section
	- Each evolution makes one roll; on success the creature gains exactly one new modifier of a single type - Major or Minor (Boss for bosses) - chosen at random from the types that still have room under the creature's modifier limits, honouring LimitCreatureModifiersToCreatureStarLevel against the level just reached. A creature never gains a modifier it already has
- Evolving creatures now apply their new level on the owning client as soon as they evolve
- Improved weighted modifier selection list consistency
 ```

**1.6.2**
 ---
 ```
- Stamina & EitrDrain, nerfed default draining ratios and per level increases 
- BossSummoner fixes:
	- Summoner now does a much better job tracking its spawned list
	- Summoner now prevents overspawning of creatures better
	- Summoner creatures inside a dungeon now spawn their summons in the dungeon, instead of on the surface below it
- Location reset fixes:
	- A rebuilt dungeon now re-seals its keyed entrance
	- A location that was not rebuilt now says why in the chunk log
 ```

**1.6.1**
 ---
 ```
- Adds options to ignore player built prefabs on a group-by-group basis for resets
	- This allows forcing resets on high value locations, such as dungeons/ores (it still skips for players present and wards)
- Adds a new config option OverLevelTamesGetRerolledOnLoad which defaults to false. This controls if tamed creatures which are over a biome or global max level limit get rerolled
- Adds a new command sls-creature-setlevel, which sets the closest creatures level
 ```

**1.6.0**
 ---
 ```
- Modifies the quick configuration system to add support for more mods
- Every yaml config file now contains full documentation in-file
- New command `sls-raid-spawn [raid_name] [x] [z]` force-starts a specific raid
- Creature modifier fixes:
	- LifeLink now uses a per-creature cooldown
	- Summoner bosses now work for every summoner
	- PoisonNova and FireNova can fire from the same creature
	- ElementalChaos can now also roll Poison
	- Splitter spawns are capped and spread across frames instead of instantiating every split synchronously in the death frame
	- Modifiers added via the console command or the API now actually apply their stat changes
- Level and loot fixes:
	- PerLevelTreeLootScale sub-logs use their spawn point's rotation as vanilla does
	- SpawnMultiplicationAppliesToTames was inverted
	- Distance level bonuses now use the starter temple as their center on dedicated-server clients even with map rings disabled
	- The over-level correction now uses the same biome-aware max level as the roll gate
- Raid fixes:
	- A raid wave with an invalid prefab name now logs and skips it
	- Fixed a startup error when no saved raid registry exists yet
	- Raid and nemesis spawns are now woken on spawn, and stay awake
	- Raid creatures now actually hunt the player more reliably
- Nemesis fixes:
	- Nemesis map pins are cleared on logout so they can't leak into the next world
	- Fixed a player-death score update that could throw before any score data existed, and minibosses defined without minions no longer throw when spawning
- Config fixes:
	- World state files (location reset stamps, zone data, raid registry, Nemesis remote state) are now stored per-world; switching worlds previously overwrote one world's state with another's. Existing files migrate automatically
	- Hand-editing the main cfg from the main menu is now picked up
- PAPI Changes:
	- AddNewModifierToSLS now wired up
- Performance improvements:
	- Creature, tree and HUD caches are now evicted more reliably
	- The per-hit damage modifier path no longer builds its debug report unless the damage debug flag is on
	- The enemy HUD no longer allocates unless names/modifiers have changed
	- Hover names for SLS-renamed creatures are localized once
	- Size updates skip the global physics sync when the scale is unchanged
	- Nearby-creature queries use the game's character registry instead of an unfiltered physics sphere
	- Attack damage factors read the creature cache
	- Terrain resets batch all craters in a chunk
 ```

**1.5.4**
 ---
 ```
- Fixes raids never starting on crossplay (PlayFab) servers
- Fixes a player's private keys not being set when the player was dead or respawning
 ```

**1.5.3**
 ---
 ```
- Improves resiliance of per-player data synchronization for individual raids
 ```

**1.5.2**
 ---
 ```
 - Admins can now run the server-authoritative commands (all sls-loc-* plus sls-nemesis-spawn) from a connected client
	- Non-admins are refused, and the server re-checks the sender on every request rather than trusting the client
	- Tab-completion now works on every argument, and offers values that depend on the earlier arguments - sls-mod-give completes the modifier type, then only the modifiers belonging to that type
	- Output is coloured by severity. Turn it off with the EnableTerminalColors client setting. The BepInEx log and the Location Reset chunk log are always plain text
	- Adds sls-help, which lists the SLS commands grouped by area with their old names
 - Renamed commands to a consistent sls-<area>-<verb> scheme. Every old name still works, so existing macros and guides are unaffected
	- SLS-loc-reset-status/here/audit/dump/stamp-all -> sls-loc-status/reset/audit/dump/stamp
	- SLS-killall -> sls-creature-killall, SLS-give-modifier -> sls-mod-give, SLS-Dump-LootTables -> sls-loot-dump
	- SLS-rebuild-zones -> sls-zone-rebuild, SLS-spawn-nemesis-remote -> sls-nemesis-spawn, SLS-SetNem-Score -> sls-nemesis-score
	- SLS-reset-player-modifiers -> sls-player-reset (note this command is still only for debugging really, players can't have modifiers... right now)
 ```

**1.5.1**
 ---
 ```
 - Improves ZDO growth tracking for vegetation
 - EnableDebugLocationResetDetails now breaks down the details of any chunk that ends a reset with more ZDOs than it started with
	- If you see repeatedly that a chunk is ending with more ZDOs than it started with, please report it to the mod author with the details of the chunk and the server's configuration
 - Improves dungeon reset to ensure creature removal
 ```

**1.5.0**
 ---
 ```
 - Adds the Location Reset system! Restores looted overworld locations, dungeons, ores, pickables and vegetation so they can be gathered again. Built for large servers where many players compete for a finite pool of resources. Disabled by default (EnableLocationReset), and every location/vegetation entry is opt-in
	- Resets run server-side in the background, and ONLY in zones with no players nearby, so players never see a reset happen
- Adds full safety fallback for empty configs. If a config is empty it will automatically revert to the default configuration. 
- Fixes UseVanillaRaidConfiguration not producing vanilla raids for clients whose config sync failed to arrive. SLS raid names deliberately match the vanilla event names, so a client that never received the server's setting would intercept every vanilla raid the server broadcast, hide it (no banner, minimap circle, music or weather) and start a fresh SLS raid on each 2 second re-broadcast instead. The vanilla raid pipeline is server-authoritative, so clients now always defer to the server for it and a missed sync no longer changes what a client does
	- The raid config is server authoritative: on a server the server's UseVanillaRaidConfiguration and RaidSettings.yaml are synced to clients, so editing them client-side does nothing. This is now noted in the config description and the README
- Fixes vanilla raid weather never applying again after the first SLS raid. Raids released the environment override by forcing "Clear" rather than clearing it, which left a permanent override in place that outranked biome weather and vanilla raid weather. Raids now hand the override back, and only if another system has not taken it over since
- Fixes GlobalRaidIntervalScalar compounding
- Switching UseVanillaRaidConfiguration on mid-session now tears down any running SLS raid instead of stranding its creatures, map pins, music and forced weather permanently
```

**1.4.2**
 ---
 ```
 - Updates the required Jotunn version
 ```

**1.4.1**
 ---
 ```
 - Addresses a network delay that could cause a creature to not gain its modifier name even after gaining the modifier
 ```

**1.4.0**
 ---
 ```
 - Adds support for negative SizePerLevel, so creatures can be configured to shrink with each star
 	- Adds MinimumCreatureScale config (default 0.1), the floor a creature can shrink to. Prevents zero sized or inside-out creatures
	- PerLevelScaleBonus now accepts negative values (range is -0.5 to 2)
	- Fixes changed size settings not applying to already spawned creatures until they respawned
 - Fixes creatures at exactly the max level re-rolling their level
 - Fixes bosses between MaxLevel and MaxBossLevel being treated as over-levelled and constantly re-rolled
 - Fixes ragdolls of creatures whose prefab is not unit-scaled (lox, troll) being sized incorrectly
 - Improved HUD performance slightly
 - Improves cache eviction of HUDs slightly
 - Improves drainer effects to be modified based on how you handle the attack
	- Dodging a drainer attack will prevent the full drain effect
	- Blocking a drain attack will prevent a small amount of the effect
	- Parrying a drain attack will prevent a moderate amount of the effect
 ```

**1.3.0**
 ---
 ```
 - Adds ChancePerLevel as a loot style, which gives each drop a chance to happen that scales on the creatures level (drops amounts scale linearly)
 - Pickables are now fully supported for custom loot drops via nonCharacterSpecificLoot in LootSettings.yaml, keyed by pickable prefab name (e.g. Pickable_Turnip)
 - Improves Lootdebug logging to show more details of how loot is calculated
 - Adds ChancePerLevel as a selectable LootDropCalculationType: each drop becomes an all-or-nothing lottery whose chance grows with level (base amount or nothing), applied to creature, tree, rock, pickable and destructible loot
 - Adds PerLevelLootChanceScale config (default 0.05): under the PerLevel loot style, increases the chance a sub-100% drop occurs by this amount per level, on top of any per-drop ChanceScaleFactor
 - Improves accuracy of distance loot scaling
 - Fixes incorrect logging of tamed loot drop skips
 - EnableDistanceLootModifier Bepinex config (along with enableDistanceLootModifier in Lootsettings.yaml) now both control distance scaling fully
 - Fixes LootDropCalculationType not being applied on load (Exponential scaling was ignored until the setting was changed)
 - Improves minimap redraw conditions
 ```

**1.2.2**
 ---
 ```
 - Trims Nemesis score data to prevent unbounded history
 ```

**1.2.1**
 ---
 ```
 - Fix cache collision causing incorrect naming in multiplayer
 - New configuration (default enabled) to hide zone and rings below fog layer
 - Improves the force spawn command for Nemesis minibosses to allow usage on dedicated servers
 - Fixes Nemesis world bosses never appearing on dedicated servers
 ```

**1.2.0**
 ---
 ```
 - Adds Nemesis world-boss spawns! (disabled by default EnableNemesisRemoteSpawning)
	- Configuration allows generating world bosses from any enemy prefab
	- Custom names, custom loot tables, modify boss stats
 ```

**1.1.3**
 ---
 ```
 - Fixes a bug where Nemesis boss creation could fail and cause an NRE
 - Fixes Nemesis bosses not being removed from the potential spawn list when they are spawned
 ```

**1.1.2**
 ---
 ```
 - Adds DespawnIfNotAlerted for Nemesis spawns configuration, as an optional way to cleanup
 - Improves compatibility with mods that adjust creature health
 ```

**1.1.1**
 ---
 ```
 - Fixes support for UI scales at extremes
 - Adds configuration options to control all Boss HUD positioning
	- Configure space to top of screen
	- Configure vertical stacking or horizontal stacking
	- Configure buffer space between boss entries
 ```

**1.1.0**
 ---
 ```
 - Fixes multi-fracture rocks not spawning drops at the broken position (was always falling back to rock center)
 - Raids now wind down gracefully: when a raid ends its creatures stop hunting and wander off to despawn instead of being deleted instantly
	- New config RaidWindDownSeconds (default 60) sets how long creatures linger before the backstop runs
	- New config RaidForceDeleteStragglers (default on) force-deletes any creatures still present at the end of the window; disable to let them all despawn on their own
 - Zone decay rate is now configurable
	- New config ZoneDecayLevelsPerHour (default 0.25) sets how many zone levels decay per real hour; 0 disables decay, higher values speed it up
	- Default decay slowed (one level every 4 hours, ~12 hours for a level-4 zone) and reduced frequency 
 ```

**1.0.1**
 ---
 ```
 - Fixes monsters scaling in dungeons when not set
 - Adds a configuration to enable the previous health font (UI, UseCustomHealthFont)
 ```

**1.0.0**
 ---
 ```
- Provides a simple configuration GUI
	- Can be turned off through configuration
	- Allows tuning some of the largest system knobs that otherwise require yaml editing
- Levelup chance Generators
	- Similar to color generators, these are simple definitions which allow building out complex or large level curves
	- Define a min, max, style (linear, exponential, gaussian), and chance to configure levelup chances
	- Multiple level generators can be used to provide unique level curves
- Adds boss kill based, scaling
	- As the world's bosses are defeated (global keys), levelup chances for creatures in each biome will change
	- The highest entry is selected, and optionally influences any biomes with custom levelup chances (uses level generators)
- Zone Scaling
	- Zones fill the map, they scale independantly. Regular kills in a zone will cause it to spawn stronger enemies.
	- Zones can be seen through a togglable overlay on the minimap
- Current Zone & Distance level can be optionally shown on the minimap now
- Fixes overlapping multiple boss name/healthbars, they are now stacked vertically at their full native width (spacing configurable via BossHealthbarStackSpacing)
- Fix for rare race condition that could result in players seeing a creatures as a different level with enough latency
- Adds a simple configuration for seperately limiting boss creatures levels
- Adds two missing icons to modifier icon display style
- Fixes a bug which would cause raids to silently fail almost immediately
- Added MultiplayerEnemyMinDamageTaken which caps the damage reduction provided to creatures from multiplayer scaling (default creatures take a minimum of 20% damage)
- Fixes DropThat compatibility so DropThat's item modifiers (durability/quality/custom stacks/EpicLoot/etc.) are applied to creature loot again
	- Note: DropThat item modifiers still do not apply to SLS-handled object loot (rocks/trees/destructibles), which keep SLS's level/distance scaling
- Some spelling fixes :) no promises, my spelling still sucks.
- Performance Optimizations for the Nemesis and Raid systems
```

**0.21.0**
 ---
 ```
- Adds configuration to allow setting and changing how modifier icons/stars are displayed
	- This now updates live
	- Supports disabling all star/icon changes for modifiers (just name changes)
	- Adds many of the missing Icon style displays for modifiers (note 2 are still missing and will be added as time permits)
- Fixes a chance that the nemesis system could error during player death (now pauses correctly)
```

**0.20.7**
 ---
 ```
- Fixes Raid network serialization occasionally running into errors starting
```

**0.20.6**
 ---
 ```
- Fixes Tames not properly inheriting levels from their parents by chance
```

**0.20.5**
 ---
 ```
- Fixed drop counts not scaling in some scenarios properly
- Fixed inverted drop individual vs stacked configs, moved these configs to LootSystem Section
- Nemesis system (delete config if you want the changes)
	- Removed boss faction settings for generic attack groups and biome defender groups
	- Added player current health check
	- Added custom loot for Nemesis creatures
	- Added a treasure troll for the plains at high threat levels (very low chance)
```

**0.20.4**
 ---
 ```
- Fixed Nemesis spawns not obeying the max level
- Fixed Lootbag item drops always spawning as individual items, now uses the preference system
- Fixed Nemesis key lookups not gating events from happening
- Added additional position conditionals for Biome Defender nemesis events
	- Updated Nemesis configuration version
	- Allows Nemesis events which are not tied to score
	- Ensured that Nemesis persistent log can't grow too big
	- Fixed an issue where the Nemesis system could be too kind on newly loaded players
	- Improved Nemesis logging details
- Fixes an issue which would disable a raid when it could normally find all spawn points
```

**0.20.3**
 ---
 ```
- Increased default raid configuration size (delete your RaidSettings.yaml if you want the new default)
- Fixed an issue where creatures would not become aggressive during raids or nemesis spawns
- Adds additional fallback for raids that fail to determine spawn points
- Improved flexibility of Nemesis spawn configuration, new default configuration (delete your NemesisSettings.yaml)
	- Adds Nemesis hunters that spawn when players are in a biome that is significantly ahead of their progression
```

**0.20.2**
 ---
 ```
- Improves compatibility with Custom Raids (both SLS Raids and Customs can be active now)
- Fixes a data consistency issue with merging spawn denial groups
- Fixes a harmless but spammy error when logging to the main menu
- Sets egg quality to level 1 for quantity egg production, quality egg production still allows higher levels (and fewer eggs)
```

**0.20.1**
 ---
 ```
- Fixes Nemesis system spawning the wrong attack groups
- Added docs for Nemesis system configuration
- Retuned damage levels for the nemesis system slightly, configs will be updated to the new version automatically
```

**0.20.0**
 ---
 ```
- Nemesis System initial release (Active by default)
	- The nemesis system is a active-reactive game master that regularly monitors your gameplay and manipulates the world around you
		- Nemesis can spawn creatures, waves, minibosses, lootgoblins
		- Nemesis can downgrade or upgrade the stars of newly spawned creatures
		- Nemesis shares data with other nearby players, ensuring that a group of players gets an experience which roughly fits group average performance
- Fix for distance level calculation fallback not preferring custom bonuses
- Rewired EnableDistanceLevelBonus to specifically disable distance bonuses, not night or biome bonuses
- Adds compatibility for FiresGhettoNetworking, allowing server ownership of creature creation and modifications
- Adds a configuration option (default true) for all raids which extends their duration until the raid creatures are killed.
	- Creatures now have a maximum concurrent spawns (MaxSpawned) and a maximum number of times the spawner can fire (MaxSpawnTriggers)
- Creature setup time optimizations
- Creature damaged on frames before it is fully configured now tracks damage done instead of percentage damage done
- Fixed an edge case that could cause infinite duration raids or 30s raids
```

**0.19.5**
 ---
 ```
- Stamina and Eitr draining modifiers are now based on damage taken. Blocking is now effective against these, heavy damage creatures can completely drain your resources.
- Raid compatibility with Custom Raids
 ```

**0.19.4**
 ---
 ```
- Fixes boss music not playing when custom raids are configured
 ```

**0.19.3**
 ---
 ```
- Fix corpse sizing incorrectly, precaches corpse sizes
 ```

**0.19.2**
 ---
 ```
- Include missing assets
- Default API updates
 ```

**0.19.1**
 ---
 ```
- Improves size modification caching
- Improves shutdown transition when destroying raid objects
- Adds Key Anti-Affinity checks
- Adds configurable config polling to better support server-side live changes regardless of hosting provider
- Prevents API changes on null objects, such as already deleted creatures
 ```

**0.19.0**
 ---
 ```
- Custom Raids!
	- Adds a completely overhauled raid system
	- Concurrent raids are now supported (multiple raids can happen at the same time in different locations)
	- Raids can be configured to be triggered off Private Keys, Global Keys, and various other factors
	- Raid spawns can be heavily customized, level (and ranges of levels), modifiers, creatures etc
	- Raid announcements, durations etc can all be customized
	- Cooldown, time between raids, concurrent number of raids, max raids active on the server are all customizable
- Adds health modification change detection
- Improves creature health change application on configuration changes
- Night multiplied spawns can be configured to despawn during the day (default true)
- Improves value merging for distance_level_modifier when set specifically on a per-creature basis
 ```

**0.18.13**
 ---
 ```
- Level damage adjustment for custom damage per level settings now properly accounts for 0 stars and does not double count for higher stars
- Reduced logging for HUD changes
- Base damage modifiers are now included in logged calculations if you have DamageLogging enabled
- Improves cache rebuild when levelsettings.yaml is changed
 ```

**0.18.12**
 ---
 ```
- Updated default colorization for FallenValkyrie level 7-10 to be darker and less bright
- HUDS not showing creature modifiers in the creature name when being regenerated after moving out of range and back
 ```

**0.18.11**
 ---
 ```
- Fix for the `sls-kill-all` command to behave closer to vanilla
- Fix for infinitely high HP creatures not being killable
 ```

**0.18.10**
 ---
 ```
- Default player per level damage modifier fallback to 1
	Note: it is still not recommended to modify player attributes as it is not fully supported yet 
	if you do modify player attributes and need to revert consider running `sls-reset-player-modifiers`
 ```

**0.18.9**
 ---
 ```
- Damage calculation range fix for FireNova and PoisonNova
 ```

**0.18.8**
 ---
 ```
- Fixes per level damage not being applied correctly, race conditional
- Adds additional safety checks for Lifelink, Elemental Chaos and Fire/Poison Nova
 ```

**0.18.7**
 ---
 ```
- Volatile damage calculation safeguards
 ```

**0.18.6**
 ---
 ```
- Fixes boss modifier limit not being applied correctly (could inherit the major modifier limit instead)
 ```

**0.18.5**
 ---
 ```
- More safety checks for modifier effects
- Adds an activation sound effect for FireNova and PoisonNova
- Improves consistency of FireNova and PoisonNova damage
 ```

**0.18.4**
 ---
 ```
- Reblances levelup requirements for Evolving modifier
	- Increased requirement for creatures to level up
	- Heal creatures when they do level up
- Fixes UI cache not updating when a creatures modifiers are removed
- Fixes UI cache not transitioning from level 5 to level 6 display properly
 ```

**0.18.3**
 ---
 ```
- Fixes infinite damage redirection loop with multiple lifelink bosses
 ```

**0.18.2**
 ---
 ```
- Fix Elemental chaos config lookup
- Disable some debug logging
- Clears cache when networked creature changes are sent to prevent stale caches
- Adds additional optional logging for combat details
- Adds default config for Evolving modifier
- Fixes per-level damage modifiers not applying properly for level 0
 ```

**0.18.1**
 ---
 ```
- Fix modifier name cache reset
 ```

**0.18.0**
 ---
 ```
- Added resizing options for enemy healthbars
	- Added an option to enable health numbers on healthbars
 - Redesigns Modifier icons to all follow star designs
 - Adds new Modifiers: (Delete your modifiers.yaml if you want the new ones)
	- Fire Resistant
	- Frost Resistant
	- Poison Resistant
	- Spirit Resistant
	- Elemental Chaos
	- Evolving
	- Poison Nova
 - Improves compatibility with mods that add custom spawners
 - Fixes Zil & Thungr combo spawning too many Zils when killing Thungr
 - Nerfed lifelink significantly
 - Reduced particle visibility for distant modifiers
 - Increased the speed at which characters are deleted when they are selected for deletion
 - Adds default spawn multipliers for all mini-bosses to prevent spawn multiplying
 - Fixed a bug that would cause per player scaled drops to multiply too much
 - Fixed a potential cache collision from re-used characters
 - Fix for erratic level 1 spawning from the spawn command
 ```

**0.17.13**
 ---
 ```
 - Fix for incorrect level selection
 ```

**0.17.12**
 ---
 ```
 - Fix for incorrect level selection
 - Fix for NPE when displaying creature breeding disabled
 ```

**0.17.10**
 ---
 ```
 - Fixes biome based configurations mutating the "all" biome configuration (Thanks Warp!)
 - Ensure that custom levels beyond the default levelup can properly select the highest level (assuming it is under the global max level)
 - Removes spirit, pickaxe, and chop from damage totals used to calculate modifier bonus damage
 ```

**0.17.9**
 ---
 ```
 - Fixes creature spawn rate reduction, and allows it to properly operate up to 100% (completely removing creature from spawning)
 - Added additional safety checks for creating rings outside the valid size ranges on the map (negative rings will be ignored)
 - Modified how distance level bonus influence is applied to level calculations. It now only applies to the bonus exclusively, instead of the whole value
 ```

**0.17.8**
 ---
 ```
 - Adds a configuration (off by default) to allow bred animals to be infertile (50% chance, configurable)
 - Fixes OnePerPlayer configuration giving one more piece of loot than intended
 - Ensures trees destruction show their destruction effects
 - Isolates Async code
 ```

**0.17.7**
 ---
 ```
 - Adds a configuration (off by default) to allow bred animals a chance (5%, configurable) of gaining an additional level compared to their parents (up to max)
 - Delays minimap drawing till after configuration is synced from dedicated servers
 ```

**0.17.6**
 ---
 ```
 - Changes Egg scaling to increase productivity instead of level (configurable)
	- This means that higher level creatures will produce more eggs, but the eggs themselves will not be higher level
 - Adds a configuration option to enable force level scaling for drops which normally do not scale (trophies)
 ```

**0.17.5**
 ---
 ```
 - Fixes an issue where fish could cause stuttering when interacting with the prep table
 ```

**0.17.4**
 ---
 ```
 - New default configurations require that you delete your existing configuration if you want to use them!
	- Fixes default loot distance modifiers providing too much loot
	- Adjusts the default levelup chance to reduce high levels in the early game
	- Adjusts level distance modifiers to allow for a wider range of levels at all distances
 - Ensures per level damage modifiers are applied correctly to boss types
 - Improves resiliance to invalid configurations
 ```

**0.17.3**
 ---
 ```
 - Improves performance when used with DropThat
 ```

**0.17.2**
 ---
 ```
 - Health coalesence multiplication fix
 ```

**0.17.1**
 ---
 ```
 - Improves compatibility with Drop That
 ```

**0.17.0**
 ---
 ```
 - Initial fix for riding issues with large or extremely large Lox and Askvin
	- Changes are applied when the creature is loaded (or reloaded)
 - Improves loot drop calculations to be more explicit in how each factor impacts the total loot
 - Ensures that tamed creatures custom names are shown instead of name modifiers
 - Enables performance modifications for treebase drops, along with custom loot table definitions
 ```

**0.16.2**
 ---
 ```
 - Fixes a crash when mining Flametal
 ```

**0.16.1**
 ---
 ```
 - Improves support for rock leveling
 - Prevents potential exponential rock leveling on massive multipart drop tables
 ```

**0.16.0**
 ---
 ```
 - Performance patch support for Minerock
 - Improves compatibility between DropThat and SLS
 - Adds in loot table support for non-creature loot objects
	- Loot table dump command now supports including all of these (trees, DropOnDestroy, Minerock, Minerock5)
 - Safety checks for removing all of the colorization configuration
 - Adds a command to kill nearby creatures and prevent them from dropping loot
 - Adds documentation for existing terminal commands
 ```

**0.15.3**
 ---
 ```
 - Configuration to set ordering of name generation for creatures with modifiers
 - Updated documentation to cover how to limit and expand star levels based on distance
 - Fixes requiredModifiers not being enforced correctly and exposes configuration to set requiredModifiers per creature
	- requiredModifiers can be added to any entry in creatureConfiguration, modifiers must include their name and type eg: 
	  Boar:
		requiredModifiers:
		  Fire: Major
 ```

**0.15.2**
 ---
 ```
 - Improves max level reduction
 - Fixes level distance bonuses being applied as a multiplier instead of additive
	- distance multipliers are still available in the form of biome distance scalars, by default these are used to curb extreme distance difficulty increases for Ashlands and DeepNorth
 - Adds client side configuration to enable viewing final level calculation math and all modifiers that were applied to reach that level
 ```

**0.15.1**
 ---
 ```
 - Prevents stone level scaling from being negative
 - Fixes an issue where logs could spawn more than 2 segments on destruction
 - Fixes an issue where deleting your configuration could result in loot table errors
 ```

**0.15.0**
 ---
 ```
 - Adds loot leveling for Rocks (no size changes for rocks)
	- Levels and loot increase configurable
	- Rock levels are disabled by default (enable in the configs)
- Adds a performance patch for wood, rock and destructible drops that will combine drops to help reduce heavy load when gaining massive amounts of resources
 ```

**0.14.6**
 ---
 ```
 - Consistency improvements for delayed growth setup for bred creatures
 - Recoloring of overleveled creatures that get rerolled
 ```

**0.14.5**
 ---
 ```
 - Simplifies Modifier method setup calls
 - Ensure creature modifier prefixes are limited properly
 - Ensure creature modifiers are rolled by zowner or secondary
 ```

**0.14.4**
 ---
 ```
 - Fixes cache reset before znet has updated character level
 - Fixes level on-change running during loading
 - Fixes children exploding instead of growing up
 - Fixes Fish and Bird onchange settings running too early when connecting to a server
 ```

**0.14.3**
 ---
 ```
 - Fixes drops being left behind by creatures selected for deletion
 - Fixes spawned creatures not having their levels set correctly in some cases
 ```

**0.14.2**
 ---
 ```
 - Significantly improves cache updates for networked changes to creature modifiers and levels
 - Force rerolling of creatures above the maximum level will now also resize them to the correct size
 - Fixes a race condition where tamed breeding creature would not inherit the correct level
 - Fixes and issue where splitters would not always inherit the correct level from the parent creature
 ```

**0.14.1**
 ---
 ```
 - Fixes an issue where deterministic tree scaling would result in no wood if the tree rolled level 0
 - Added in-game size-rescaling for trees, fish, and birds, changing size configurations will now automatically rescale
 ```

**0.14.0**
 ---
 ```
 - Improves UI synchronziation for creature modifier names
 - Fixes an error when Lifelink triggers
 - Changes configuration for Trees, Birds and Fish to have their own config section
   - Trees now level up primarily based on distance to spawn/center of the world.
   - Fish size is now reduced
 ```

**0.13.0**
 ---
 ```
 - Added a configuration option to force-reroll creatures that are over the specified max level when loaded
 - Enables Map Ring redraw/removal when setting is changed
 - Added more safety checks to BossSummoner
 - Fixes an issue where characters would not get size increases
 - Re-implements character client side cache
 - Modifiers Updated (please delete your Modifiers.yaml)
	- Changes Modifier name generation to be deterministic, removes multiple prefix and postfix options
	- Updated Modifier configuration with user important details being centric
 ```

**0.12.1**
 ---
 ```
 - Logged detailed scaling changes for damage per level
 - Fix splitter not splitting when using fallbacks
 - More cache invalidation for UI related and setup changes
 - Fix size scale setting weapon sizes to zero before a creature has scale data
 - Fixed Character specific level tables not being used if a biome table was available
 ```

**0.12.0**
 ---
 ```
 - Fixes an issue where resistant creatures would be immune to damage (does not apply to creatures that have already rolled this modifier)
 - Improves modifier and level consistency across players with variable connection speeds and latencies
 - Provides more information for damage recieved and dealt modifiers, can be enabled/disabled seperately in the config (per client)
 - Changed a number of base values in the modifiers configuration, it is recommended you delete your configuration
 - Some modifiers no longer run regularly and instead are setup once, again required that you regenerate your configuration (delete Modifiers.yaml)
 - Tuning
	- Nerfed the boss modifier for resist pierce to be 25% resistance plus 2% per level
	- Buffed Lootbags to provide more loot, also makes the creature slightly higher health and move faster
	- Capped resistance modifiers at 80% resistance, nerfed default resistance values
	- Increased the delay for the boss affix summoner
	- Significantly reduced brutal speed modifiers (some old configs had these at 100%+ increases)
	- Improved fallback logic for Splitter
 ```

**0.11.8**
 ---
 ```
 - Improves cache consistency between clients
 - Provides configuration to allow tames to pass modifiers to child creatures
 - Allows configuring tame modifier inheritence
 - Ensures children maintain their modifiers when growing up
 ```

**0.11.7**
 ---
 ```
 - Asynchronous creature checks and fallback for creature setup
 - Fixes server error when attempting to build minimap rings
 ```

**0.11.6**
 ---
 ```
 - Fixes baby creatures not inheriting level when not using randomized baby levels
 ```

**0.11.5**
 ---
 ```
 - Adds safety checks when removing all level definitions
 ```

**0.11.4**
 ---
 ```
 - Expands DistanceScaleModifier to also work when applied to specific creatures
 ```

**0.11.3**
 ---
 ```
 - Fixes character specific level settings not always overriding default level settings
 - Provides a way to set force level control for specific creatures
	- Training dummy is default included in this
 - Expanded caching of short term character entries to prevent constant recalculation
 - Fixed tame level settings not being under the correct category
 ```

**0.11.2**
 ---
 ```
 - Fixes spawn levels not being set for creatures created from loot table drops
 - Fixed level not always being accounted for in loot table drop calculations
 - Set default custom loot drops for Oozers (blobElite)
	- No longer spawns 2 blobs per level, now spawns up to 6 blobs, moderately scaling by level
	- Delete your CreatureLootSettings.yaml if you want the new default
 ```

**0.11.1**
 ---
 ```
 - Fixes distance calculations for dungeons incorrectly accounting for height
 ```

**0.11.0**
 ---
 ```
 - Adds Ring drawing for spawn distance modifiers for visualization
  - This is toggleable via config, and can be shown/hidden per player from the map itself
  - Color configuration for all rings
  - Rings are automatically redrawn when configuration changes
  - Retuned all of the default distance modifiers to allow slightly more regular difficulty increases, along with much higher star levels
	- Delete your config (LevelSettings.yaml) if you want the new default
 - Fixes an error when trying to spawn null creatures
 - Improves spawning not leveling up creatures from certain spawners
 ```

**0.10.2**
 ---
 ```
 - Compatibility improvements for spawner level control when the cache can't be built
 - Improves compatibility for mods that break or remove spawner effects
 ```

**0.10.1**
 ---
 ```
 - Fixed a bug (from 0.10.0) which prevented many of the random world spawns from happening
 - Tuned level up table to have more staggered steps towards the higher levels
 - Disabled a few more optional debug logs
 - Added back in default loot table modifications for greydwarves to drop greydwarf eyes
 - "Fixed" a feature where extremely high level creatures with many modifiers would always spawn with splitter, and multiply on kills
 ```

**0.10.0**
 ---
 ```
 - Adds night-time specific configuration
	- Disable certain spawns at night, per creature/biome (disable night spawns caused by boss kills etc)
	- Modify spawn rates at night, per creature/biome
	- Modify level scales at night, per creature/biome (higher or lower chances of high level creatures)
 - Fixes a bug where creature items would be twice as big as intended
 - Adds configuration options to controll which spawners SLS controls (now defaults manual spawns to not be controlled)
	- This improves support for mods which manually spawn creatures
 - Updates default level scales to be more aggressive and increase weight further from center
 - Disabled some optional debug logging
 - Rebalances default level settings configuration
 ```

**0.9.6**
 ---
 ```
 - Fixes lifelink always applying a damage reduction, now only applies damage reduction if there is a target to redirect damage to
 - Adds: BiomeMinLevelOverride and CreatureMinLevelOverride, which will ensure creatures spawn at least at the specified level
 ```

**0.9.5**
 ---
 ```
 - Colorization configuration (allow skipping colorization)
 - API fix for colorization not applying correctly
 ```

**0.9.4**
 ---
 ```
 - Improves configurability of local player damage and health scaling
 - Fixes frost modifier effect for Linux
 - Reduced default spawn rate config
 ```

**0.9.3**
 ---
 ```
 - Limits the number of modifiers that can be applied due to star level for both modifier types, instead of individually
 - Prevents global and per creature configuration from stacking health modifiers
 - Per level damage modifications take the highest priority modifier only
 - Retuned many of the damage modifers to be less aggressive in their damage increases
 ```

**0.9.2**
 ---
 ```
- Ensures manually spawned creatures get a fair chance of modifiers
- Fixes CreatureLootSettings.yaml not being live reloaded after edits
- Added a global exclusion list for modifiers that will apply to all creatures, defaults to just TWIG
	- Delete your config (Modifiers.yaml) if you want the new default
- Fixes modifier configuration not being reloaded on startup
- Removed the immediate explosion from FireNova, it now only has the 1 second delayed explosion
 ```

**0.9.1**
 ---
 ```
 - Fixes NPE when no loot configuration is defined
 - Fixes NPE when trying to add a modifier that does not exist
 - Improves support for huge numbers of modifiers on creatures
 - Adds API functions to add modifiers to creatures
 ```

**0.9.0**
 ---
 ```
 - Partial API support, manipulation of creature levels, color, attributes, damage, damage recived
 - Reduces spawn multiplier checks during race conditions
 - Prevents UI errors when creatures have duplicated modifiers
 ```

**0.8.4**
 ---
 ```
 - Compatibility improvements for mods with weaponless characters
 - Adds a config option to limit the number of modifiers that a creature gets to its star level in addition to the max number of modifiers
 - Updated name generation to always add available modifiers
 - Added a config option to avoid spawn multiplying boss creatures
 ```

**0.8.3**
 ---
 ```
 - Compatibility improvement with mods that manipulate or add star entries
 ```

**0.8.2**
 ---
 ```
 - Fix for splitting tames not spawned tamed minions
 - NPE fix for creatures death before setup
 - Config spelling fix for LootDropCalculationType
 ```

**0.8.1**
 ---
 ```
 - Adding incompatibility with CLLC
 - Improving compatibility for spawned child creatures multiplied by biome multipliers
 - Improving multiplier compatibility for spawn command and boss spawns
 - Adding initial translations for 26 languages
 ```

**0.8.0**
 ---
 ```
 - Public release
 ```