#!/usr/bin/env python3
"""Whether anything in Crossroads is drawn the wrong way round, by a few pictures of a scene that is there for nothing else.

    WorldsSource="$PWD" scripts/drawn.py [--card] [--keep FOLDER]

It starts Crossroads with `rusty dev`, asks it for the scenes of crossroads/Checks/DrawnScene.cs, and looks at single
spots of each picture. No picture is compared with an older one. First everything has to be right, in the light and in
the dark. Then one thing after the other is wrong on purpose, and each time just that has to be found.

It draws in software where Mesa's driver for that is installed, so it needs no graphics card and gets in nobody's way.
  --card         draws with the graphics card of this machine
  --keep FOLDER  leaves the pictures there
"""
import argparse, json, os, pathlib, struct, subprocess, sys, time, urllib.request, zlib

ROOT = pathlib.Path(__file__).resolve().parent.parent
GAME = ROOT / "crossroads"
SOFTWARE = sorted(pathlib.Path("/usr/share/vulkan/icd.d").glob("lvp_icd*.json"))
WIDE, HIGH = 960, 480
# How many seconds a picture may take until everything in it is there, for shaders are made while the game goes on, and
# how many all of them together. The first that is wrong ends the check, which so takes under a minute either way.
PATIENCE, AT_MOST = 20, 40
VIEWS = ("perspective", "orthographic")

# What is wrong on purpose, whether it is wrong in the light or in the dark, and the only fact that may then fail.
BROKEN = {
    "drawn-swapped": ("light", "the near thing hides the far one"),
    "drawn-flipped": ("light", "a shader sees the sides that face the camera as the front"),
    "drawn-mirrored": ("light", "a picture on a thing isn't mirrored"),
    "drawn-dull": ("dark", "what glows stays bright in the dark"),
    "drawn-undimmed": ("dark", "what is only lit gets dark with the lamp out"),
}


def is_colour(name):
    """Whether a spot has a colour, however bright it is."""
    red, green, blue = {"red": (1, 0, 0), "green": (0, 1, 0), "blue": (0, 0, 1), "yellow": (1, 1, 0)}[name]
    def fits(spot):
        on = [part for part, wanted in zip(spot, (red, green, blue)) if wanted]
        off = [part for part, wanted in zip(spot, (red, green, blue)) if not wanted]
        return min(on) >= 60 and min(on) >= 2 * max(off)
    return fits


def wrong(light, dark):
    """The facts that don't hold, as (fact, view, what was seen). `light` and `dark` give the colour of a named spot in a view."""
    found = []
    for view in VIEWS:
        def look(fact, seen, holds):
            if not holds: found.append((fact, view, seen))
        def colours(fact, wanted):
            seen = {name: light(view, name) for name in wanted}
            look(fact, seen, all(is_colour(colour)(seen[name]) for name, colour in wanted.items()))
        colours("the near thing hides the far one", {"near": "blue", "far": "red"})
        colours("a shader sees the sides that face the camera as the front", {"turned side": "green", "turned bottom": "green", "turned flank": "green"})
        colours("a picture on a thing isn't mirrored", {"upper left": "red", "upper right": "green", "lower left": "blue", "lower right": "yellow"})
        for fact, name, holds in (
            ("what glows stays bright in the dark", "glowing", lambda before, after: after >= 120 and after >= .6 * before),
            ("what is only lit gets dark with the lamp out", "lit", lambda before, after: before >= 80 and after <= .3 * before),
        ):
            seen = {"in the light": light(view, name), "in the dark": dark(view, name)}
            look(fact, seen, holds(*(sum(spot) / 3 for spot in seen.values())))
    return found


class Game:
    def __init__(self, card):
        self.env = {name: value for name, value in os.environ.items() if name != "CI"}  # A check in CI refuses local source, and this is one on purpose.
        if not card and SOFTWARE: self.env["VK_DRIVER_FILES"] = str(SOFTWARE[0])
        self.rusty = self.env.get("RUSTY", "rusty")
        self.name = f"drawn-{os.getpid()}"

    def __enter__(self):
        started = self.run("start", "--live-debug", "--idle-timeout", "5", "--label", "scripts/drawn.py", timeout=600)
        self.url = json.loads(started[started.index("{"):])["url"].rstrip("/")
        pin = next(line.split(">")[1].split("<")[0] for line in (GAME / "Directory.Build.props").read_text().splitlines() if "<RustyEnginePackageVersion>" in line)
        cache = self.env.get("RUSTY_ENGINE_CACHE") or os.path.join(self.env.get("XDG_CACHE_HOME") or os.path.expanduser("~/.cache"), "rusty-engine")
        self.asks = f"{cache}/pairs/{pin}/runtime-pack/bin/rusty-live-debug"
        return self

    def __exit__(self, *_):
        self.run("stop")

    def run(self, what, *more, timeout=60):
        done = subprocess.run([self.rusty, "dev", what, "--project", str(GAME / "Crossroads.csproj"), "--instance", self.name, *more],
                              env=self.env, stdin=subprocess.DEVNULL, capture_output=True, text=True, timeout=timeout)
        if done.returncode: sys.exit(f"rusty dev {what} failed:\n{done.stdout[-3000:]}\n{done.stderr[-3000:]}")
        return done.stdout

    def start(self, scene):
        """Starts a scene and returns where in the picture its spots are."""
        said = subprocess.run([self.asks, "--origin", self.url, "--command", f"scene.start {scene}"], stdin=subprocess.DEVNULL, capture_output=True, text=True, timeout=60)
        at = facts(said.stdout)
        if at is None: sys.exit(f"{scene} didn't start:\n{said.stdout[-2000:]}\n{said.stderr[-2000:]}")
        return at

    def picture(self):
        with urllib.request.urlopen(f"{self.url}/__rusty/product/runtime/frames/capture?format=rgba&width={WIDE}&height={HIGH}", timeout=60) as answer:
            self.adapter = answer.headers.get("X-Rusty-Frame-Adapter")
            frame = answer.read()
        # The Engine puts something of its own before the picture, and says there how much.
        pixels = frame[struct.unpack_from("<I", frame, 4)[0]:]
        if len(pixels) != WIDE * HIGH * 4: sys.exit(f"A picture has {len(pixels)} bytes and not {WIDE} x {HIGH} x 4.")
        return pixels


def facts(text):
    """The scene's own word on where its spots are, from whatever the tool prints round it."""
    def within(value):
        if isinstance(value, str) and value.lstrip().startswith("{"):
            try: return within(json.loads(value))
            except ValueError: return None
        if isinstance(value, dict):
            if all(view in value for view in VIEWS): return value
            value = list(value.values())
        if isinstance(value, list): return next((found for one in value if (found := within(one)) is not None), None)
        return None
    return within(text)


def spots(pixels, at):
    """Gives the middle colour of three by three points round a named spot."""
    def colour(view, name):
        x, y = (int(share * size) for share, size in zip(at[view][name], (WIDE, HIGH)))
        near = [pixels[4 * ((y + down) * WIDE + x + right):][:3] for down in (-1, 0, 1) for right in (-1, 0, 1)]
        return tuple(sorted(part)[4] for part in zip(*near))
    return colour


def png(pixels):
    def chunk(kind, data): return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))
    rows = b"".join(b"\0" + pixels[row * WIDE * 4:(row + 1) * WIDE * 4] for row in range(HIGH))
    return b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", WIDE, HIGH, 8, 6, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(rows)) + chunk(b"IEND", b"")


def main():
    asked = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    asked.add_argument("--card", action="store_true")
    asked.add_argument("--keep", type=pathlib.Path, metavar="FOLDER")
    asked = asked.parse_args()
    if asked.keep: asked.keep.mkdir(parents=True, exist_ok=True)
    began = time.monotonic()
    with Game(asked.card) as game:
        ready = time.monotonic()

        def ends(failed):
            print(f"{time.monotonic() - ready:.0f} seconds, after {ready - began:.0f} to build and start.")
            sys.exit(failed)

        def see(scene, holds):
            """Takes pictures of a scene until one is as it should be, or patience ends. Returns the last, and what is wrong in it."""
            at, until = game.start(scene), min(time.monotonic() + PATIENCE, ready + AT_MOST)
            while True:
                pixels = game.picture()
                seen = spots(pixels, at)
                found = holds(seen)
                if not found[0] or time.monotonic() > until: break
                time.sleep(.2)
            if asked.keep: (asked.keep / f"{scene}.png").write_bytes(png(pixels))
            return seen, found[1]

        # In the light first, for which the dark doesn't count yet.
        by_light = lambda found: [one for one in found if one[0] not in (fact for place, fact in BROKEN.values() if place == "dark")]
        light, found = see("drawn", lambda seen: (by_light(wrong(seen, seen)),) * 2)
        print(f"Drawn by {game.adapter}.")
        if not found: dark, found = see("drawn-dark", lambda seen: (wrong(light, seen),) * 2)
        for fact, view, seen in found: print(f"WRONG, {view}: {fact}. Seen: {seen}")
        if found: ends(True)
        print("All is the right way round, in perspective and without it.")

        for scene, (place, fact) in BROKEN.items():
            wanted = {(fact, view) for view in VIEWS}
            def misses(seen):
                found = wrong(seen, dark) if place == "light" else wrong(light, seen)
                return {(one, view) for one, view, _ in found} != wanted, found
            _, found = see(scene, misses)
            noticed = {(one, view) for one, view, _ in found} == wanted
            print(f"{scene}: {'noticed' if noticed else f'NOT NOTICED as it should be. Found: {found}'}")
            if not noticed: ends(True)
        ends(False)


if __name__ == "__main__":
    main()
