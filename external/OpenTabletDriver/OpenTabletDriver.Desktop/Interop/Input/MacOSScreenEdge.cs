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

        private static float DistanceSquared(Vector2 p, Rect r)
        {
            // A point on the far edge (max) belongs to this display, as OTD maps to [min, max].
            var dx = p.X < r.Position.X ? r.Position.X - p.X : p.X > r.Position.X + r.Size.X ? p.X - (r.Position.X + r.Size.X) : 0;
            var dy = p.Y < r.Position.Y ? r.Position.Y - p.Y : p.Y > r.Position.Y + r.Size.Y ? p.Y - (r.Position.Y + r.Size.Y) : 0;
            return dx * dx + dy * dy;
        }
    }
}
