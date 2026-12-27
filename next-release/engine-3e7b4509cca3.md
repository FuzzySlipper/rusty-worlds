## What a game has to change

- Nothing. **The Engine moves from `0.1.0-dev.41f9afdaea77` to `0.1.0-dev.3e7b4509cca3`,** and no call changes. What follows counts for a game that comes
  from `41f9afdaea77`; one from an older pair reads the notes of the releases in between as well. (#13002)

## What looks, behaves or costs differently

- **On a page a mouse button counts while another is held.** Pressed or let go meanwhile, it never reached the game. So nobody could strike with the left
  button while the right one held a guard, and a button let go first stayed held. A window had the fault only with a free cursor. (rusty-engine #12984)
- **A game closed by its window's cross or by its own quit is disposed,** and its queued saves are written. Until now neither happened.
  (rusty-engine #12967)
- **A game ends sooner.** It no longer takes its renderer apart first, which took a large one some seconds. (rusty-engine #12937)
- **In a window on Windows,** resizing no longer ends a game whose page Chromium draws, the picture goes on while the window is moved or resized, and
  Ctrl+C in the terminal no longer ends in a panic. (rusty-engine #12924, #12949, #12943)
- **Shorter halts** when the anti-aliasing or the clouds are changed for the first time, and with traced light when all of a place gives way to another
  at once. (rusty-engine #12952)
- **In a crowd one of a pack goes through a free doorway at once,** and the others make way. Two who stood left and right of a door for one could hold
  each other up for seconds. Bodies with a `Narrows` of 1 press through doors sooner than they did. Worlds uses no crowds yet. (rusty-engine #12982)

## What is new

- Nothing.
