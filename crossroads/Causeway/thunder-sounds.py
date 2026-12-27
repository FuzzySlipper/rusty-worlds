#!/usr/bin/env python3
"""Makes the three sounds of thunder over the downpour, out of nothing but noise, so they are nobody else's: thunder-near.ogg, a crack and what
rolls after it, thunder-far.ogg, a low rumble that swells and fades, and thunder-between.ogg. They lie beside this script and go into the
program. Run it after a change here. It needs numpy, and ffmpeg for the format."""
import subprocess
from pathlib import Path

import numpy

RATE = 44100


def noise(dice, seconds, low, high):
    """Noise between two pitches, with soft edges, as loud as any other."""
    count = int(seconds * RATE)
    heard = numpy.fft.rfft(dice.standard_normal(count))
    pitch = numpy.fft.rfftfreq(count, 1 / RATE)
    heard *= 1 / (1 + (pitch / high) ** 4) * (pitch / low) ** 2 / (1 + (pitch / low) ** 2)
    sound = numpy.fft.irfft(heard, count)
    return sound / numpy.sqrt(numpy.mean(sound**2))


def rolls(dice, seconds, begins, swells, fades):
    """How loud it is from moment to moment: one swell after another, each for another piece of the bolt's way, and the later the weaker."""
    at = numpy.arange(int(seconds * RATE)) / RATE
    # It never falls quite silent between two of them.
    loud = .22 * numpy.clip(at / begins, 0, 1) ** 2 * numpy.exp(-at / fades)
    for i in range(swells):
        middle = begins + (seconds * .7) * (i + dice.random()) / swells
        wide = .12 + .5 * dice.random()
        loud += (.4 + dice.random()) * numpy.exp(-(((at - middle) / wide) ** 2)) * numpy.exp(-middle / fades)
    return loud * numpy.clip((seconds - at) / (seconds * .3), 0, 1)


def crack(dice, seconds, bursts):
    """The bolt itself, tearing: some hard bursts close together."""
    at = numpy.arange(int(seconds * RATE)) / RATE
    loud = numpy.zeros_like(at)
    for i in range(bursts):
        begins = 0 if i == 0 else .32 * dice.random() ** 1.5
        since = at - begins
        loud += (1 if i == 0 else .25 + .5 * dice.random()) * (since >= 0) * numpy.exp(-numpy.clip(since, 0, None) / (.02 + .06 * dice.random()))
    return loud


def save(name, sound):
    # A little pressed together, so that the rumble isn't lost under the loudest moment.
    sound = numpy.tanh(1.6 * sound / numpy.max(numpy.abs(sound)))
    sound[-RATE // 20:] *= numpy.linspace(1, 0, RATE // 20)
    whole = (sound / numpy.max(numpy.abs(sound)) * 30000).astype("<i2").tobytes()
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-f", "s16le", "-ar", str(RATE), "-ac", "1", "-i", "-", "-map_metadata", "-1", "-fflags", "+bitexact", "-flags:a", "+bitexact",
                    "-c:a", "libvorbis", "-q:a", "2", str(Path(__file__).resolve().parent / name)], input=whole, check=True)


def main():
    dice = numpy.random.default_rng(12861)
    seconds = 6.5
    save("thunder-near.ogg", 1.5 * noise(dice, seconds, 180, 6500) * crack(dice, seconds, 9)
         + 1.3 * noise(dice, seconds, 32, 260) * (rolls(dice, seconds, .05, 9, 2.4) + crack(dice, seconds, 3) ** .3 * .4))
    seconds = 8.5
    save("thunder-between.ogg", noise(dice, seconds, 32, 210) * rolls(dice, seconds, .15, 10, 3.2) + .16 * noise(dice, seconds, 200, 1300) * rolls(dice, seconds, .1, 7, 1.2))
    seconds = 10.5
    save("thunder-far.ogg", noise(dice, seconds, 28, 105) * rolls(dice, seconds, .9, 9, 5))


if __name__ == "__main__":
    main()
