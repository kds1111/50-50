# Course notes

Things to try, decide or come back to. One line each; strike through when done.

## Hunt findings

- **HitStop vs pause (Week 0 hunt, 2026-12-13).** Only `HitStop.cs` writes `Time.timeScale` today. Once a pause screen also sets it to 0, pausing during a freeze-frame breaks: HitStop line 42 sets it back to 1 when its wait ends, so the game runs behind the pause menu. Line 29 only guards the other order (no freeze starts while paused).
  - Fix chosen for the Lab: **one script owns `timeScale`**; HitStop and Pause ask it for a freeze or a pause, and it decides the final value. Rejected: HitStop checking for pause (couples it to menus); Pause cancelling HitStop (needs a new public method, same coupling).

## To test in play

- **HitStop feel test (Week 0, 2026-12-13).** On the `BallHandler` component, set `HitStopSeconds` to `0`, play a match, then compare with the normal value. Watch steals (strips) and clashes. If I can't feel a difference, deprecate HitStop.
  - Who depends on it: `HitStop.Freeze` is called from `BallHandler.cs` (strip, clash) and `BoardDive.cs` (dive hit, which reads the same `HitStopSeconds` from the BallHandler). Nothing reads anything back from HitStop, so removing it means deleting those three calls and the script.
