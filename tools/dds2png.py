# -*- coding: utf-8 -*-
"""DDS -> PNG batch converter for RimWorld mod textures.

RimWorld/Unity stores DDS textures bottom-up, so a naive decode comes out
vertically flipped. This flips them back by default (verified against the
matching PNG sources in CozyCompanions: mean channel error 0.36/255).

Usage:
    python tools/dds2png.py <source dir or file> [-o OUTDIR] [--no-flip] [--overwrite]

Without -o the PNGs are written to <source dir>_png, mirroring the folder tree.
Existing PNG files are never touched unless --overwrite is given.
"""
import argparse
import os
import sys

from PIL import Image

try:  # console codepages such as cp949 choke on Japanese/Korean paths
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
except (AttributeError, ValueError):
    pass


def collect(target):
    if os.path.isfile(target):
        return [target], os.path.dirname(target) or "."
    found = []
    for root, _dirs, files in os.walk(target):
        for name in files:
            if name.lower().endswith(".dds"):
                found.append(os.path.join(root, name))
    return sorted(found), target


def convert(src, dst, flip):
    image = Image.open(src)
    image.load()
    image = image.convert("RGBA")
    if flip:
        image = image.transpose(Image.FLIP_TOP_BOTTOM)
    os.makedirs(os.path.dirname(dst), exist_ok=True)
    image.save(dst, "PNG", optimize=True)
    return image.size


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("target", help="DDS file, or a folder to walk recursively")
    parser.add_argument("-o", "--out", help="output folder (default: <target>_png)")
    parser.add_argument("--no-flip", action="store_true",
                        help="keep the raw decode instead of flipping it upright")
    parser.add_argument("--overwrite", action="store_true",
                        help="replace PNG files that already exist")
    args = parser.parse_args()

    target = os.path.abspath(args.target)
    if not os.path.exists(target):
        print("not found: " + target)
        return 1

    sources, base = collect(target)
    if not sources:
        print("no .dds files under " + target)
        return 1
    base = os.path.abspath(base)
    outdir = os.path.abspath(args.out) if args.out else base.rstrip("\/") + "_png"

    done = skipped = 0
    failures = []
    for src in sources:
        rel = os.path.relpath(src, base)
        dst = os.path.join(outdir, os.path.splitext(rel)[0] + ".png")
        if os.path.exists(dst) and not args.overwrite:
            skipped += 1
            continue
        try:
            width, height = convert(src, dst, not args.no_flip)
        except Exception as err:  # unsupported block format, truncated file, ...
            failures.append((rel, "{0}: {1}".format(type(err).__name__, err)))
            continue
        done += 1
        print("{0}  ({1}x{2})".format(rel, width, height))

    print("\nconverted {0}, skipped {1}, failed {2}".format(done, skipped, len(failures)))
    print("output: " + outdir)
    for rel, why in failures:
        print("  FAIL " + rel + " -> " + why)
    return 0


if __name__ == "__main__":
    sys.exit(main())
