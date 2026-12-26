# Changelog — gregMod.MoreModules

Format: [Keep a Changelog](https://keepachangelog.com/de/1.0.0/). Version: see [`VERSION`](VERSION).

## [1.0.20] — 2026-09-24

### Changed

- English strings throughout.

## [Unreleased]

### Fixed

- Restore custom module and box templates before load, including after an invalidated template holder.
- Record custom IDs when a module leaves its box, preserve them on insertion and repair unique non-vanilla tiers before saving without converting vanilla twins.
- Reset module IDs when returned to boxes. Preserve stable IDs and use positional Harmony getter arguments.
- Support both observed shop initialization signatures without pre-spawning items on the current checkout-based path.

Based in part on the persistence work in PR #1 by falon1000; adapted to the current main branch.

### Changed

- Sibling detection now only yields to gregMod.RealisticModules when its `Enabled=true` (v1.0.19).

### Added

- RJ45 10Gbps, SFP+ 10Gbps, SFP28 25Gbps as shop packages (5x + trays, dedicated prefabs/boxes/prices/sprites per form factor).
- Unified open-source layout (README, docs, badges) following the gregCore template.

### Fixed

- Boxes/modules vanishing on relog: `sfpsBoxedPrefab` is now extended with
  custom box templates alongside `sfpPrefabs`, and new
  `GetSfpPrefab`/`GetSfpBoxPrefab` prefixes serve custom IDs on demand so
  save/load can resolve boxType/prefabID 1000+. `EnsureRegistry` re-establishes
  both arrays if the game resets them between Awake and load.
- Loaded tray/bulk boxes regain their capacity: the expansion scan now also
  runs after `LoadSFPsFromSave`, not just after purchase.
- Stable save IDs: `ModuleDefinition.SaveId` (1000+) is persisted instead of
  the array position — reordering the catalog can no longer silently remap
  saves. Duplicates/invalid IDs are rejected with an error at setup.
- Stale take-tags are cleared on scene change (Unity recycles instance IDs).
- Sibling handling re-evaluates on every Awake instead of latching until
  restart, so disabling RealisticModules mid-session restores the catalog.
- InsertSFP rewrite only for tagged box modules or unambiguous speed (protects vanilla RJ45/SFP+/SFP28 saves).

## [1.0.18] — 2026-09-23

### Fixed

- **Wrong shop prefabs/icons:** base-module detection only accepts vanilla `SFP_*` names (previously `CustomSFP_*` was picked as "highest speed" → `sfpType=0` RJ45, `Shop template: itemID=0`). Shop template now matches the Fibre 40G box (`itemID` / highest box ID), not the module prefabID.
- **Wrong delivery box:** `BuildBoxPrefab` uses `BaseBoxPrefabIndex` (vanilla box array) instead of `BasePrefabID` (module ID space — out of range → fallback RJ45 box).

## [1.0.17] — 2026-09-23

- Tray triple-spawn fix, scanner fixes (see `docs/CHANGELOG.md`).

## [1.0.16] — 2026-09-22

- Tray triple-spawn fix.

## [0.1.0] — 2026-09-22

- Initial standardized baseline.
