#!/usr/bin/env python3
"""Makes the two pictures of the water in the island's rivers and lakes, always the same: ripples.png, a normal map of small waves that
cross, and foam.png, broken white water. Both tile. They lie beside this script and go into the program. Run it after a change here."""
import math
import random
import struct
import zlib
from pathlib import Path

SIZE = 256


def save(name, pixels):
    rows = b"".join(b"\0" + bytes(value for x in range(SIZE) for value in pixels[y][x]) for y in range(SIZE))
    def part(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))
    head = struct.pack(">IIBBBBB", SIZE, SIZE, 8, 2, 0, 0, 0)
    (Path(__file__).resolve().parent / name).write_bytes(b"\x89PNG\r\n\x1a\n" + part(b"IHDR", head) + part(b"IDAT", zlib.compress(rows, 9)) + part(b"IEND", b""))


def waves(seed, least, most, count, fall):
    """Waves that go a whole number of times across the picture, so that it tiles. The shorter they are the lower."""
    dice, found = random.Random(seed), []
    while len(found) < count:
        x, y = dice.randint(-most, most), dice.randint(-most, most)
        if least <= math.hypot(x, y) <= most:
            found.append((x, y, dice.random() * math.tau, math.hypot(x, y) ** -fall))
    return found


def field(terms):
    """The sum of the waves at every pixel, and how steep it is there, across and down."""
    turn = [(math.sin(math.tau * n / SIZE), math.cos(math.tau * n / SIZE)) for n in range(SIZE)]
    out = []
    for y in range(SIZE):
        row = []
        for x in range(SIZE):
            height = east = south = 0.0
            for fx, fy, phase, size in terms:
                sin, cos = turn[(fx * x + fy * y) % SIZE]
                height += size * (sin * math.cos(phase) + cos * math.sin(phase))
                slope = size * (cos * math.cos(phase) - sin * math.sin(phase))
                east += slope * fx
                south += slope * fy
            row.append((height, east, south))
        out.append(row)
    return out


def ripples():
    ground = field(waves(3, 2, 17, 48, 1.5))
    # A ripple leans about 12 degrees in the mean. The material says how much of that shows.
    mean = math.sqrt(sum(e * e + s * s for row in ground for _, e, s in row) / SIZE ** 2)
    def normal(east, south):
        x, y = -east / mean * .21, -south / mean * .21
        long = math.sqrt(x * x + y * y + 1)
        return tuple(round(127.5 + 127.5 * v / long) for v in (x, y, 1))
    return [[normal(e, s) for _, e, s in row] for row in ground]


def foam():
    # Two fields that cross zero in different places leave threads and patches between them.
    one, two = field(waves(5, 3, 11, 26, .8)), field(waves(8, 5, 23, 34, .8))
    def spread(of):
        return math.sqrt(sum(h * h for row in of for h, _, _ in row) / SIZE ** 2)
    first, second = spread(one), spread(two)
    def white(y, x):
        thread = max(0.0, 1 - abs(one[y][x][0] / first) * 1.5)
        value = min(1.0, .75 * thread + .3 * max(0.0, two[y][x][0] / second))
        return (round(255 * value),) * 3
    return [[white(y, x) for x in range(SIZE)] for y in range(SIZE)]


save("ripples.png", ripples())
save("foam.png", foam())
