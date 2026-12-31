## What is new

- People at work (#13341): `AtWork` says what somebody at an anvil or behind a counter is at, lets them stop when they are spoken to, and has them go on afterwards with what they do most there. A `Piece` of a `Repertoire` can say in which parts it may be broken off (`Stops`), so that nobody stops with a hammer on its way down, and `InterruptWindow.StopsOf` takes them from the `interruptWindows` in a motion's marks. A game that uses neither sees no change. [docs/bodies.md](https://github.com/FuzzySlipper/rusty-worlds/blob/main/docs/bodies.md#sitting-down-working-and-what-one-does-by-turns) says how.
- `Town.NameOf` (#13341): what the game called the spot somebody has, so that it can say what one does there.
