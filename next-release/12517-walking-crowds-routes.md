## What a game has to change

- Nothing. All four walking improvements apply automatically through `Wayfinder`, `MeleeCircle`, and `BodiesApart`.

## What looks, behaves or costs differently

- Large crowds (`MeleeCircle`) targeting someone beside a wall or shut door now cache exhausted wall-bounded waiting sectors per step and skip redundant ray/reach queries on validated arcs, dropping 100-attacker route queries at walls/shut doors from ~43–62 routes/walker/step to ~5–6 routes/walker/step (~2.6–3× faster) while preserving zero per-step allocations and full turn-taking when a door opens (#12491).
- Crowds of 20 walkers under `BodiesApart` now fall back to bounded alternating push relaxation whenever summed pushes would shove a separated walker deeper into another body, reducing worst-case body overlap after the first second across doorway, bend, wall, and 70 cm passage scenes from up to 55–80 cm (18/24 cases > 5 cm) to ≤ 4.0 cm (0/24 cases > 5 cm) while keeping knotted packs and doorway throughput intact (#12518).
- Lone walkers on `Wayfinder` now slide route steps clear of walls using their walking capsule (`BodySize.WalksIn` when set, or full radius), reducing wall penetration across 0.25 m, 0.5 m, and 0.8 m cells to 0.00–0.01 cm with 100% arrival for grid-width and `WalksIn` wide bodies and zero per-step allocations (#12517).
- `BodiesApart` now detects head-on opposing walkers with different goals at doorways and breaks symmetry deterministically (higher-priority walker holds right-of-way while the yielding walker flanks or backs cleanly out of the opening, with a patience-based squeeze fallback in dead-end corridors) instead of treading in place indefinitely (#13378).
