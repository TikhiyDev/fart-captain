# Changelog

## 1.0.3 — 2026-10-26

- Move the small hop key from Space to NumPad 5 so it does not conflict with the game's default gas control.

## 1.0.2 — 2026-10-26

- Add Space for a small host boat hop.
- Add NumPad 8/2/4/6 impulses forward, backward, left and right, plus NumPad 7/9/1/3 diagonals.
- Add clickable directional impulse buttons and describe the controls in the panel.

## 1.0.1 — 2026-10-23

- Keep the cursor unlocked through the game's camera and input handlers while the panel is open.
- Block local camera orbit and gameplay input in the panel without skipping the game's input initialization.
- Use FishNet host state across scene changes and resolve the local boat again instead of silently resetting on RaceState replacement.
- Apply edited settings atomically with F8; add H as an explicit gas test key and TICK/GAS/force diagnostics.
- Move extra thrust to the centre of mass and cap impulse/acceleration. Remove automatic spinning from the chaos preset, smooth manual rotation, move steering to J/L to avoid camera-arrow conflicts.
- Add an owned-plugin updater with rollback backups and Unity runtime smoke tests.

## 1.0.0 — 2026-10-23

- FartCaptain (Пук-капитан): host-only gas and boat chaos panel.
- Gas boost, fuel, speed, rotation, impulses, protection and temporary return points.
- Install.cmd and Uninstall.cmd entry points matching the NeedleNet preview.3 workflow.
- Automatic Steam library discovery with a manual path fallback.
- Game fingerprint verification, profile backups and file ownership manifest for removal.
- C# build and static compatibility checks passed; in-game validation remains pending.
