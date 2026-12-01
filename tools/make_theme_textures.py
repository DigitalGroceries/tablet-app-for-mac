#!/usr/bin/env python3
"""Draws the backdrops of the four new themes (Version 32, TASKS #262) from code: brushed metal light and dark,
figured wood light and dark. Nothing is copied from a photo; the pictures in Team/Tablet App for Mac/Themes were only
looked at to learn the look (Technics silver and black faceplates, curly koa, mahogany and burl).

Usage: python3 tools/make_theme_textures.py OUT_DIR [--size W H]
"""
import sys, os
import numpy as np
from scipy.ndimage import gaussian_filter, map_coordinates
from PIL import Image

RNG = np.random.default_rng(20261201)


def fbm(h, w, scales, weights):
    """Smooth noise: white noise blurred at several sizes and added up, scaled to -1..1."""
    out = np.zeros((h, w))
    for s, wt in zip(scales, weights):
        n = gaussian_filter(RNG.standard_normal((h, w)), s, mode="wrap")
        out += wt * n / (n.std() + 1e-9)
    return out / (np.abs(out).max() + 1e-9)


def brushed(h, w, base, spread, sheen):
    """Brushed metal: thousands of fine scratches running left to right, a slow wave in their brightness, and a soft
    broad sheen lit from the top left (brighter at the top, a gentle band of light across the plate)."""
    streak = RNG.standard_normal((h, w))
    streak = gaussian_filter(streak, (0.45, 60), mode="wrap")          # long thin scratches
    streak /= streak.std()
    fine = gaussian_filter(RNG.standard_normal((h, w)), (0.3, 14), mode="wrap")
    fine /= fine.std()
    rows = gaussian_filter(RNG.standard_normal(h), 3, mode="wrap")     # some rows a touch brighter all the way along
    rows /= rows.std()
    y = np.linspace(0, 1, h)[:, None]
    x = np.linspace(0, 1, w)[None, :]
    light = sheen * (0.55 * (1 - y) + 0.25 * np.exp(-((y - 0.32) / 0.18) ** 2) - 0.15 * x)
    v = base + spread * (0.55 * streak + 0.30 * fine + 0.25 * rows[:, None]) + light
    return v


def to_rgb(v, tint):
    t = np.array(tint, dtype=float)[None, None, :]
    rgb = np.clip(v[:, :, None] * t, 0, 255)
    return Image.fromarray(rgb.astype(np.uint8), "RGB")


def ramp(v, stops):
    """Colour from a list of (position 0..1, (r,g,b))."""
    v = np.clip(v, 0, 1)
    pos = np.array([p for p, _ in stops]); cols = np.array([c for _, c in stops], dtype=float)
    out = np.empty(v.shape + (3,))
    for k in range(3):
        out[..., k] = np.interp(v, pos, cols[:, k])
    return out


def aniso(h, w, sy, sx):
    """Smooth noise stretched along the grain (sx much larger than sy), scaled to -1..1."""
    n = gaussian_filter(RNG.standard_normal((h, w)), (sy, sx), mode="wrap")
    return n / (np.abs(n).max() + 1e-9)


def figured_wood(h, w, stops, lines=90, flow=0.05, flame=0.12, flame_waves=26, colour_bands=0.35, pores=0.06, warp_curl=1.0):
    """Figured wood, quarter-sawn and lacquered: many fine grain lines of uneven width running left to right in long
    gentle waves (flow), slow changes of colour between bands of heart wood, a soft shimmering curl across the grain
    (flame: the light catching rippled fibres, as on curly koa or maple) and fine pores drawn out along the grain."""
    yy, xx = np.mgrid[0:h, 0:w].astype(float)
    ny, nx = yy / h, xx / w
    sway = aniso(h, w, h / 10, w / 3) + 0.35 * aniso(h, w, h / 30, w / 8)      # long waves of the whole grain
    v = ny + flow * sway
    # grain lines: two close frequencies with their own wander give lines of uneven width and spacing
    l1 = 0.5 + 0.5 * np.sin(2 * np.pi * lines * v + 3.0 * aniso(h, w, h / 60, w / 6))
    l2 = 0.5 + 0.5 * np.sin(2 * np.pi * lines * 1.73 * v + 2.0 * aniso(h, w, h / 80, w / 5))
    grain = (l1 ** 3) * 0.65 + (l2 ** 6) * 0.35                                 # thin dark lines on light wood
    bands = aniso(h, w, h / 14, w / 2)                                          # heart-wood colour bands
    tone = 0.62 - 0.38 * grain + colour_bands * 0.5 * bands
    if flame > 0:
        # the curl is not straight or even: its stripes bend with the grain, bunch up and spread out, and fade in and out
        stretch = 1.0 + 0.35 * aniso(h, w, h / 3, w / 6)
        ph = 2 * np.pi * (nx * flame_waves * stretch + warp_curl * (0.9 * aniso(h, w, h / 4, w / 30) + 1.3 * sway) + 0.4 * ny)
        ripple = np.sin(ph)
        ripple = np.sign(ripple) * np.abs(ripple) ** 0.7
        strength = np.clip(0.55 + 0.6 * aniso(h, w, h / 5, w / 7), 0.1, 1.0)
        tone = tone + flame * ripple * strength
    p = gaussian_filter(RNG.standard_normal((h, w)), (0.5, 9), mode="wrap")
    tone = tone - pores * np.clip(p / p.std() - 1.2, 0, None)
    lo, hi = np.percentile(tone, 0.5), np.percentile(tone, 99.5)
    tone = (tone - lo) / (hi - lo)
    rgb = ramp(tone, stops)
    light = 1.0 + 0.08 * (1 - ny) - 0.04 * nx                                   # a lacquered finish lit from the top left
    rgb = np.clip(rgb * light[..., None], 0, 255)
    return Image.fromarray(rgb.astype(np.uint8), "RGB")


def main():
    out = sys.argv[1] if len(sys.argv) > 1 else "."
    W, H = 1600, 1200
    if "--size" in sys.argv:
        i = sys.argv.index("--size"); W, H = int(sys.argv[i + 1]), int(sys.argv[i + 2])
    os.makedirs(out, exist_ok=True)
    # brushed aluminium, silver (light): a cool silver around #C4C7CA
    to_rgb(brushed(H, W, 196, 9, 26), (0.985, 1.0, 1.015)).save(os.path.join(out, "metal-light.jpg"), quality=90)
    # black anodised aluminium (dark): around #26282A
    to_rgb(brushed(H, W, 38, 5.5, 16), (0.98, 1.0, 1.03)).save(os.path.join(out, "metal-dark.jpg"), quality=90)
    # curly koa (light): honey gold with darker grain lines and a strong flame; light enough for dark words on it (V32 readability)
    figured_wood(H, W, [(0, (150, 96, 44)), (0.35, (196, 138, 72)), (0.7, (222, 172, 106)), (1, (238, 200, 140))],
                 lines=70, flow=0.06, flame=0.13, flame_waves=30, warp_curl=0.8).save(os.path.join(out, "wood-light.jpg"), quality=90)
    # dark figured rosewood / mahogany: deep red-brown with a quieter curl
    figured_wood(H, W, [(0, (24, 9, 5)), (0.4, (64, 25, 13)), (0.75, (104, 44, 22)), (1, (140, 66, 34))],
                 lines=55, flow=0.09, flame=0.09, flame_waves=22, colour_bands=0.5, warp_curl=1.9).save(os.path.join(out, "wood-dark.jpg"), quality=90)


if __name__ == "__main__":
    main()
