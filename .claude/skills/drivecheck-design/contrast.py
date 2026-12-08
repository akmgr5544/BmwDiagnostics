#!/usr/bin/env python3
"""WCAG contrast check for the DriveCheck tokens.

Usage: python3 contrast.py docs/design/tokens.json
Prints every pair and ratio for both themes; exits 1 if any is below its minimum.
"""
import json
import sys

TEXT_PAIRS = [
    ("text", "bg"), ("text", "surface"), ("muted", "bg"), ("muted", "surface"),
    ("mutedDisabled", "surface"), ("mutedDisabled", "bg"), ("mutedDisabled", "accentSoft"),
    ("accent", "surface"), ("accent", "accentSoft"),
    ("ok", "okSoft"), ("warn", "warnSoft"), ("stop", "stopSoft"), ("stop", "surface"),
    ("onAccent", "accentFill"), ("onAccent", "stopFill"),
    ("muted", "accentSoft"), ("ok", "surface"), ("warn", "surface"), ("muted", "border"),
]
NON_TEXT_PAIRS = [("borderStrong", "surface"), ("borderStrong", "bg")]


def channel(v):
    c = v / 255.0
    return c / 12.92 if c <= 0.03928 else ((c + 0.055) / 1.055) ** 2.4


def luminance(hex_colour):
    h = hex_colour.lstrip("#")
    r, g, b = (int(h[i:i + 2], 16) for i in (0, 2, 4))
    return 0.2126 * channel(r) + 0.7152 * channel(g) + 0.0722 * channel(b)


def ratio(a, b):
    la, lb = luminance(a), luminance(b)
    return (max(la, lb) + 0.05) / (min(la, lb) + 0.05)


def main(path):
    with open(path, encoding="utf-8") as f:
        colours = json.load(f)["colors"]
    failed = False
    for theme in ("light", "dark"):
        print(theme)
        for pairs, minimum in ((TEXT_PAIRS, 4.5), (NON_TEXT_PAIRS, 3.0)):
            for fg, bg in pairs:
                r = ratio(colours[fg][theme], colours[bg][theme])
                ok = r >= minimum
                failed |= not ok
                print(f"  {fg:14} on {bg:10} {r:5.2f}:1  min {minimum}  {'ok' if ok else 'FAIL'}")
    return 1 if failed else 0


if __name__ == "__main__":
    if len(sys.argv) != 2:
        print(__doc__)
        sys.exit(2)
    sys.exit(main(sys.argv[1]))
