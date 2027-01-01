## What a game has to change

Nothing.

## What looks, behaves or costs differently

- Rebuilt Crossroads' canonical `ue5-core-82` motion bank cleanly against Asset Studio `db60c88` after removing the temporary `fixGnmSpecClips`, `compensateScale`, and `patchRuntimeManifest` workarounds from `crossroads/Bodies/build-bank.mjs`, switching `crossroads/Bodies/bank.json` to `keepCoveredAuto: true`, and isolating build caches via `--cache-dir` and `--report-path none`.
