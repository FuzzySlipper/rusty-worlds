#!/usr/bin/env python3
"""Draws the pictures of the things in Crossroads, always the same: content/pictures/<thing>.svg. Each is a few boxes seen from a corner above,
as everything in Crossroads is made of boxes. Run it after a change here. Pictures.cs names the things that have one."""
from pathlib import Path

INTO = Path(__file__).resolve().parent.parent / "content" / "pictures"
SIZE, ROOM = 128, 8

WOOD, IRON, GOLD, SILVER, COPPER = "8a6238", "a0a5ae", "d9b13f", "d3d6dc", "c0713c"


def pile(color, *at):
    """Flat coins, some on top of each other: where each lies, how high, and how far it is pushed aside."""
    return [(x, y, z, 5, 5, 1.1, color) for x, y, z in at]


# Each box: its corner to the left, to the back and below, how wide, deep and high it is, and its colour. Those behind and below come first.
THINGS = {
    "apple": [(1, 1, 0, 8, 8, 1, "8f2a20"), (0, 0, 1, 10, 10, 7, "b83a2c"), (1, 1, 8, 8, 8, 1, "c9503f"), (4.4, 4.4, 9, 1.2, 1.2, 3, "5a4028"), (5.6, 4, 10.4, 4, 2.4, .8, "5f8a3c")],
    "bread": [(0, 0, 0, 16, 8, 5, "b67c3e"), (1, 1, 5, 14, 6, 1.6, "cf9a58"), (3, 1, 6.6, 1.2, 6, .5, "ecd0a0"), (7.4, 1, 6.6, 1.2, 6, .5, "ecd0a0"), (11.8, 1, 6.6, 1.2, 6, .5, "ecd0a0")],
    "coin": pile(GOLD, (0, 0, 0), (0, 0, 1.3), (.4, 0, 2.6), (6, 0, 0), (1, 6, 0), (1, 6, 1.3), (7, 6, 0)),
    "copper": pile(COPPER, (0, 0, 0), (6, 1, 0), (6, 1, 1.3), (2, 7, 0)),
    "silver": pile(SILVER, (0, 0, 0), (.4, .2, 1.3), (0, 0, 2.6), (.3, .4, 3.9), (6, 3, 0)),
    "cup": [(3, 3, 0, 6, 6, 1, "b9bdc6"), (5, 5, 1, 2, 2, 4, "b9bdc6"), (2, 2, 5, 8, 8, 1, "c6cad2"), (1.4, 1.4, 6, 9.2, 9.2, 6, SILVER), (2.6, 2.6, 12, 6.8, 6.8, .1, "6e2130")],
    "flour": [(0, 0, 0, 11, 9, 10, "d8ccb0"), (1.6, 1.4, 10, 7.8, 6.2, 1.2, "8a6a42"), (.8, .6, 11.2, 9.4, 7.8, 2, "e8dfc8")],
    "house-key": [(0, 0, 0, 2, 8, 1.6, IRON), (6, 0, 0, 2, 8, 1.6, IRON), (2, 0, 0, 4, 2, 1.6, IRON), (2, 6, 0, 4, 2, 1.6, IRON), (8, 3, 0, 12, 2, 1.6, IRON), (14, 5, 0, 1.8, 3, 1.6, IRON), (17.6, 5, 0, 1.8, 4, 1.6, IRON)],
    "knife": [(0, 0, 0, 7, 2.6, 2, "6b4526"), (7, -.6, 0, 1.4, 3.8, 2.2, "7d828c"), (8.4, .2, .5, 12, 2.2, .8, "c4c9d2"), (20.4, .8, .5, 1.6, 1.4, .8, "c4c9d2")],
    "lantern": [(0, 0, 0, 8, 8, 1.4, "5d4a22"), (1.6, 1.6, 1.4, 4.8, 4.8, 8, "ffdf82"), (0, 0, 1.4, 1, 1, 8, "8a7030"), (7, 0, 1.4, 1, 1, 8, "8a7030"), (0, 7, 1.4, 1, 1, 8, "8a7030"), (7, 7, 1.4, 1, 1, 8, "8a7030"),
                (0, 0, 9.4, 8, 8, 1.4, "8a7030"), (2, 2, 10.8, 4, 4, 1.4, "8a7030"), (3.4, 3.4, 12.2, 1.2, 1.2, 2, "5d4a22")],
    "ring": [(1, 1, 0, 9, 2, 2, GOLD), (1, 1, 0, 2, 9, 2, GOLD), (8, 3, 0, 2, 7, 2, GOLD), (3, 8, 0, 5, 2, 2, GOLD), (4, 7.4, 2, 3.2, 3.2, 2.6, "4f9fb8")],
    "torch": [(0, 0, 0, 2.2, 2.2, 13, WOOD), (-.6, -.6, 11, 3.4, 3.4, 3, "4a3423"), (-.2, -.2, 14, 2.6, 2.6, 2.4, "e8892e"), (.4, .4, 16.4, 1.4, 1.4, 2, "ffd35c")],
}


def shade(color, by):
    return "#" + "".join(f"{min(255, round(int(color[i:i + 2], 16) * by)):02x}" for i in (0, 2, 4))


def seen(x, y, z):
    return (x - y) * .866, (x + y) * .5 - z


def faces(box):
    x, y, z, w, d, h, color = box
    x1, y1, z1 = x + w, y + d, z + h
    yield shade(color, .78), [(x, y1, z), (x1, y1, z), (x1, y1, z1), (x, y1, z1)]
    yield shade(color, .58), [(x1, y, z), (x1, y1, z), (x1, y1, z1), (x1, y, z1)]
    yield shade(color, 1.06), [(x, y, z1), (x1, y, z1), (x1, y1, z1), (x, y1, z1)]


def draw(boxes):
    drawn = [(color, [seen(*corner) for corner in corners]) for box in boxes for color, corners in faces(box)]
    across, down = [x for _, face in drawn for x, _ in face], [y for _, face in drawn for _, y in face]
    scale = (SIZE - 2 * ROOM) / max(max(across) - min(across), max(down) - min(down))
    left, top = SIZE / 2 - scale * (max(across) + min(across)) / 2, SIZE / 2 - scale * (max(down) + min(down)) / 2
    lines = [f'<path fill="{color}" stroke="{color}" d="M{"L".join(f"{left + scale * x:.1f} {top + scale * y:.1f}" for x, y in face)}Z"/>' for color, face in drawn]
    return f'<svg xmlns="http://www.w3.org/2000/svg" width="{SIZE}" height="{SIZE}" viewBox="0 0 {SIZE} {SIZE}" stroke-width=".6" stroke-linejoin="round">\n' + "\n".join(lines) + "\n</svg>\n"


INTO.mkdir(exist_ok=True)
for thing, boxes in THINGS.items():
    (INTO / f"{thing}.svg").write_text(draw(boxes))
