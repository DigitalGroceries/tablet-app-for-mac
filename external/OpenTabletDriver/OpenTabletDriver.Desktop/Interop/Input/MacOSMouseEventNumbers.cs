namespace OpenTabletDriver.Desktop.Interop.Input
{
    /// <summary>Tablet App for Mac (V36 item 47, Reddit u/jhalmos: a pen click on a Tapback bubble in Messages "nets no result while clicking
    /// with trackpad works"; reproduced 23 Dec 2026): a real mouse gives every click a new event number, the same on its down, its drags and
    /// its up. Our posted clicks always had number 0, and Mac Catalyst apps such as Messages use the number to pair a down with its up.
    /// This hands out the numbers: a new one on each button down, the same one until that button's up.</summary>
    public sealed class MacOSMouseEventNumbers
    {
        private readonly long[] _held = new long[32];
        private long _last;

        /// <summary>A new number for a press of <paramref name="button"/>.</summary>
        public long Down(int button)
        {
            var n = ++_last;
            if ((uint)button < (uint)_held.Length) _held[button] = n;
            return n;
        }

        /// <summary>The number of the press of <paramref name="button"/> still going on (its drags), or 0 when it isn't held.</summary>
        public long Held(int button) => (uint)button < (uint)_held.Length ? _held[button] : 0;

        /// <summary>The number for the release of <paramref name="button"/>: the one its down got (a new one if no down was seen).</summary>
        public long Up(int button)
        {
            if ((uint)button >= (uint)_held.Length) return ++_last;
            var n = _held[button] != 0 ? _held[button] : ++_last;
            _held[button] = 0;
            return n;
        }

        /// <summary>The last number handed out.</summary>
        public long Last => _last;
    }
}
