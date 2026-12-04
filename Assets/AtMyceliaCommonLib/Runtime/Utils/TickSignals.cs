using System;

namespace AtMycelia
{
    /// <summary>
    /// Per-frame signals for things that aren't MonoBehaviours, and so don't get Unity's
    /// update messages. Raised by <see cref="Ticker"/> while playing.
    /// </summary>
    public static class TickSignals
    {
        public static Action Updated = delegate { };
        public static Action FixedUpdated = delegate { };
        public static Action LateUpdated = delegate { };
    }
}
