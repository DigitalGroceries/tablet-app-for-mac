using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenTabletDriver.Desktop.Interop.Input
{
    /// <summary>
    /// Version 25 (OTD issue #4726): macOS treats a display as [min, max - 1/64] while OTD maps the
    /// tablet to [min, max]. A pointer posted at exactly the bottom (or right) edge is outside the display,
    /// so the Dock and hot corners don't always trigger. Clamp to the display that contains the point,
    /// inset by 1/64 px at the far edges.
    /// </summary>
    public static class MacOSScreenEdge
    {
        public const float Inset = 1f / 64f;

        /// <summary>#338: how long a pen that stopped on an outer edge keeps reporting a push (long enough for the Dock to show).</summary>
        public const int PushMs = 1500;

        public readonly record struct Rect(Vector2 Position, Vector2 Size);

        /// <summary>Clamps <paramref name="pos"/> into the display that contains it (or the nearest one),
        /// falling back to <paramref name="virtualScreen"/> when there are no displays.</summary>
        public static Vector2 Clamp(Vector2 pos, IReadOnlyList<Rect>? displays, Rect virtualScreen)
        {
            var target = virtualScreen;
            if (displays is { Count: > 0 })
            {
                var best = float.MaxValue;
                foreach (var d in displays)
                {
                    var dist = DistanceSquared(pos, d);
                    if (dist < best) { best = dist; target = d; }
                    if (dist == 0) break;
                }
            }
            return ClampTo(pos, target);
        }

        public static Vector2 ClampTo(Vector2 pos, Rect r)
        {
            var min = r.Position;
            var max = r.Position + r.Size - new Vector2(Inset, Inset);
            if (max.X < min.X) max.X = min.X;
            if (max.Y < min.Y) max.Y = min.Y;
            return new Vector2(Math.Clamp(pos.X, min.X, max.X), Math.Clamp(pos.Y, min.Y, max.Y));
        }

        /// <summary>
        /// Version 35 (#338, Jay's report; reproduced on Digital Groceries' Mac 16 Dec 21:11: a hovering pen at the screen's bottom showed the
        /// hidden Dock about 30% of the time, a click always): a mouse pushed against the bottom of the screen stays on the last row
        /// but keeps reporting "moving down", and macOS uses that push to show the Dock. The pen's area is clipped, so at the edge its
        /// position stops changing and every event said "not moving". When the pointer sits on an outer edge of its display (no other
        /// display beyond it) and does not move along that axis, the delta along it is 1 px outwards, as a mouse's would be. A real
        /// move, and everything away from the outer edges, is unchanged.
        /// </summary>
        public static Vector2 EdgePush(Vector2 clamped, Vector2 delta, IReadOnlyList<Rect>? displays)
        {
            if (displays is not { Count: > 0 }) return delta;
            Rect? home = null;
            foreach (var d in displays)
                if (DistanceSquared(clamped, d) == 0) { home = d; break; }
            if (home is not { } r) return delta;
            const float near = 0.5f;
            var max = r.Position + r.Size - new Vector2(Inset, Inset);
            bool Outside(Vector2 p)
            {
                foreach (var d in displays)
                    if (p.X >= d.Position.X && p.X < d.Position.X + d.Size.X && p.Y >= d.Position.Y && p.Y < d.Position.Y + d.Size.Y)
                        return false;
                return true;
            }
            if (clamped.Y >= max.Y - near && delta.Y == 0 && Outside(new Vector2(clamped.X, r.Position.Y + r.Size.Y + 1))) delta.Y = 1;
            else if (clamped.Y <= r.Position.Y + near && delta.Y == 0 && Outside(new Vector2(clamped.X, r.Position.Y - 1))) delta.Y = -1;
            if (clamped.X >= max.X - near && delta.X == 0 && Outside(new Vector2(r.Position.X + r.Size.X + 1, clamped.Y))) delta.X = 1;
            else if (clamped.X <= r.Position.X + near && delta.X == 0 && Outside(new Vector2(r.Position.X - 1, clamped.Y))) delta.X = -1;
            return delta;
        }

        /// <summary>V35 #338c (Digital Groceries 17 Dec 2026: "the app should be setup to always over size the mapping a bit as insurance that
        /// all hot corners and docks (vertical or horizontal) are reached"; OpenGrok, Lumo and Genspark agreed, per exposed segment):
        /// a tablet often reports one unit less than its maximum (the Intuos4 PTK-440: 19684 of 19685), which leaves the pointer a
        /// fraction of a pixel inside the screen. A position within <see cref="SnapBand"/> px of an OUTER edge of its display (no
        /// display just beyond it, checked at that very point, so a stretch shared with a neighbour never snaps) is put onto that
        /// edge: the top or left line, or the last line (size - 1/64) at the bottom or right. Corners get both. Everything else is
        /// unchanged.</summary>
        public static Vector2 SnapToOuterEdge(Vector2 clamped, IReadOnlyList<Rect>? displays)
        {
            if (displays is not { Count: > 0 }) return clamped;
            Rect? home = null;
            foreach (var d in displays)
                if (DistanceSquared(clamped, d) == 0) { home = d; break; }
            if (home is not { } r) return clamped;
            var max = r.Position + r.Size - new Vector2(Inset, Inset);
            bool Outside(Vector2 p)
            {
                foreach (var d in displays)
                    if (p.X >= d.Position.X && p.X < d.Position.X + d.Size.X && p.Y >= d.Position.Y && p.Y < d.Position.Y + d.Size.Y)
                        return false;
                return true;
            }
            var x = clamped.X; var y = clamped.Y;
            if (y >= max.Y - SnapBand && Outside(new Vector2(x, r.Position.Y + r.Size.Y + 1))) y = max.Y;
            else if (y <= r.Position.Y + SnapBand && Outside(new Vector2(x, r.Position.Y - 1))) y = r.Position.Y;
            if (x >= max.X - SnapBand && Outside(new Vector2(r.Position.X + r.Size.X + 1, y))) x = max.X;
            else if (x <= r.Position.X + SnapBand && Outside(new Vector2(r.Position.X - 1, y))) x = r.Position.X;
            return new Vector2(x, y);
        }

        /// <summary>#338c: how close (px) to an outer edge a position is put onto it.</summary>
        public const float SnapBand = 1f;

        /// <summary>
        /// Push <paramref name="pos"/> out of every mask. A point inside a box leaves by the nearest edge.
        /// Digital Groceries 18 Dec 2026: boxes on the screen map that the pen must not enter.
        /// </summary>
        public static Vector2 Exclude(Vector2 pos, IReadOnlyList<Rect>? masks) => Exclude(pos, masks, null);

        /// <summary>
        /// Push a point out of every mask. Version 35 (Digital Groceries' 3a7 test, 19 Dec 2026: "The cursor still reaches the
        /// corners even though it glitches around them"): a mask in a screen corner has the screen's outer edge as its nearest side,
        /// so pushing through it put the point off the desktop and macOS put it straight back in the corner. With the displays
        /// given, the point leaves only through a side that lands on a display, the nearest such side.
        /// </summary>
        public static Vector2 Exclude(Vector2 pos, IReadOnlyList<Rect>? masks, IReadOnlyList<Rect>? displays)
        {
            if (masks is not { Count: > 0 }) return pos;
            bool OnDisplay(Vector2 p)
            {
                if (displays is not { Count: > 0 }) return true;
                foreach (var d in displays)
                    if (p.X >= d.Position.X && p.X < d.Position.X + d.Size.X && p.Y >= d.Position.Y && p.Y < d.Position.Y + d.Size.Y) return true;
                return false;
            }
            for (int n = 0; n < 8; n++)
            {
                var moved = false;
                foreach (var m in masks)
                {
                    if (m.Size.X <= 0 || m.Size.Y <= 0) continue;
                    var max = m.Position + m.Size;
                    if (pos.X < m.Position.X || pos.X >= max.X || pos.Y < m.Position.Y || pos.Y >= max.Y) continue;
                    var candidates = new (float Dist, Vector2 Pos)[]
                    {
                        (pos.X - m.Position.X, new Vector2(m.Position.X - 0.01f, pos.Y)),
                        (max.X - pos.X, new Vector2(max.X, pos.Y)),
                        (pos.Y - m.Position.Y, new Vector2(pos.X, m.Position.Y - 0.01f)),
                        (max.Y - pos.Y, new Vector2(pos.X, max.Y)),
                    };
                    (float Dist, Vector2 Pos)? best = null;
                    foreach (var c in candidates)
                        if (OnDisplay(c.Pos) && (best is null || c.Dist < best.Value.Dist)) best = c;
                    if (best is null)   // no side lands on a display (should not happen): the nearest side, as before
                        foreach (var c in candidates)
                            if (best is null || c.Dist < best.Value.Dist) best = c;
                    pos = best!.Value.Pos;
                    moved = true;
                    break;
                }
                if (!moved) break;
            }
            return pos;
        }

        /// <summary>How close (px) a mask's side may come to the side of a screen it lies on and still count as touching it.</summary>
        public const float MaskEdgeBand = 40f;

        /// <summary>
        /// Version 35 (Digital Groceries' 3a9 test, 19 Dec 2026, diagnostic 2026-12-19-2056: the top-right patch sat 7 px under the screen's
        /// top, less than a dot in the drawing, and the pen slid along that strip into the hot corner): a mask side within
        /// <see cref="MaskEdgeBand"/> of the same side of a screen it lies on is stretched out to it, so no thin gap is left at a screen
        /// edge. Masks are only ever made bigger.
        /// </summary>
        public static List<Rect> SnapMasksToScreenEdges(IReadOnlyList<Rect> masks, IReadOnlyList<Rect>? displays, float band = MaskEdgeBand)
        {
            var result = new List<Rect>(masks.Count);
            foreach (var m in masks)
            {
                float l = m.Position.X, t = m.Position.Y, r = l + m.Size.X, b = t + m.Size.Y;
                if (displays != null && m.Size.X > 0 && m.Size.Y > 0)
                    foreach (var d in displays)
                    {
                        float dl = d.Position.X, dt = d.Position.Y, dr = dl + d.Size.X, db = dt + d.Size.Y;
                        if (r <= dl || l >= dr || b <= dt || t >= db) continue;   // not on this screen
                        if (l > dl && l - dl <= band) l = dl;
                        if (t > dt && t - dt <= band) t = dt;
                        if (r < dr && dr - r <= band) r = dr;
                        if (b < db && db - b <= band) b = db;
                    }
                result.Add(new Rect(new Vector2(l, t), new Vector2(r - l, b - t)));
            }
            return result;
        }

        /// <summary>One mask per line: "x y w h" in desktop pixels. Blank lines are skipped.</summary>
        public static List<Rect> ParseMasks(string? text)
        {
            var list = new List<Rect>();
            if (string.IsNullOrWhiteSpace(text)) return list;
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                var p = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (p.Length < 4) continue;
                if (!float.TryParse(p[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x)) continue;
                if (!float.TryParse(p[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var y)) continue;
                if (!float.TryParse(p[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var w)) continue;
                if (!float.TryParse(p[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var h)) continue;
                if (w <= 0 || h <= 0) continue;
                list.Add(new Rect(new Vector2(x, y), new Vector2(w, h)));
            }
            return list;
        }

        private static float DistanceSquared(Vector2 p, Rect r)
        {
            // A point on the far edge (max) belongs to this display, as OTD maps to [min, max].
            var dx = p.X < r.Position.X ? r.Position.X - p.X : p.X > r.Position.X + r.Size.X ? p.X - (r.Position.X + r.Size.X) : 0;
            var dy = p.Y < r.Position.Y ? r.Position.Y - p.Y : p.Y > r.Position.Y + r.Size.Y ? p.Y - (r.Position.Y + r.Size.Y) : 0;
            return dx * dx + dy * dy;
        }
    }
}
