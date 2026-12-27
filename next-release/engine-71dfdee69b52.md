## What a game has to change

- **The Engine moves from `0.1.0-dev.193cda75e7e4` to `0.1.0-dev.71dfdee69b52`.** Don't take `0.1.0-dev.3ed14fe75f96` between them: a large pack
  could lock at a door. No call of Worlds' changes. What follows counts for a game that comes from `193cda75e7e4`; one from an older pair reads the
  notes of the releases in between as well. (#12955)
- **Code that names every member of a `CrowdBody` or a `CrowdCreateRequest` by position** gets new ones: `Narrows` after `Room` (0.6 for what it was),
  then `Acceleration` (2), and `Stepping` in the request (`CrowdStepping.Updates`). `new CrowdBody(id, position, yaw) with { ... }` and
  `Crowd.Create(session)` need nothing. (rusty-engine #12944, #12945, #12951)
- **A listener on `EngineCalls`** can't call the Engine from `Called`, not even after it has taken itself off. (rusty-engine #12914)

## What looks, behaves or costs differently

- **On Windows with an NVIDIA card, a new size of the window no longer keeps graphics memory.** Until now each size kept about 50 MB until the game
  ended. On DX12 a repaint of the page kept a picture as large as the window, and no longer does. (rusty-engine #12924)
- **DLSS and ray-traced light stay on after the window was minimized or tiny.** Until now they were off from then until the game ended.
  (rusty-engine #12924, #12941)
- **A minimized window isn't drawn on Windows,** and a window whose page is drawn by Servo no longer loses a little with every input.
  (rusty-engine #12924)
- **Whoever walks in a crowd gains and loses speed alike however long the steps are,** by 2 m/s² as at 60 steps a second. In a game that steps less
  often they set off and stop more slowly than before. A higher `Acceleration` brings that back. (rusty-engine #12951)

## What is new

- **Crowds walk on a page in the browser,** where making one was refused. The step is part of the update there. Worlds uses no crowds
  yet. (rusty-engine #12939)
- **A game can step a crowd itself:** `CrowdStepping.Product` and `engine.Crowd.Step(crowd, seconds)`. The same steps with the same goals then come out
  the same to the last bit. (rusty-engine #12944)
- **Bodies in a crowd that can't turn sideways in a press:** `CrowdBody.Narrows` of 1. (rusty-engine #12945)
