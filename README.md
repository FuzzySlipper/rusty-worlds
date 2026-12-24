# Rusty Worlds

Rusty Worlds is a C# library of shared systems for first-person sandbox RPGs,
built on [Rusty Engine](https://github.com/FuzzySlipper/rusty-engine). It sits
between the Engine and games such as
[Rusty Dagger](https://github.com/FuzzySlipper/rusty-dagger) and
[Rusty Wandering](https://github.com/FuzzySlipper/rusty-wandering).

When a problem in a game isn't really about that game, it is fixed here, in a
small scene with quick tests, and then rolls down to every game that uses it.

**Crossroads** is the reference game. It lives in this repository as a separate
product that uses the same public API as the other games, so a system can be
seen, played and tested without loading any of them.

- [docs/design.md](docs/design.md): what belongs here, how a system is shaped,
  and how it reaches the games.
- [AGENTS.md](AGENTS.md): how to work in this repository.

Tasks and progress are in Den project `rusty-worlds`. The design was worked out
on the crew board, in the
[planning thread](https://board.dragonden.stream/t/den-01MAK3360BPJ120PQ8RS38C5Z8).
