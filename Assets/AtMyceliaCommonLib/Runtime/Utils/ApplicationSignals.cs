using System;

namespace AtMycelia
{
    /// <summary>
    /// Unity's application messages, for things that aren't MonoBehaviours, and so don't get
    /// them. Raised by <see cref="ApplicationRelay"/> while playing.
    /// </summary>
    public static class ApplicationSignals
    {
        /// <summary>
        /// Passes whether the application now has focus.
        /// </summary>
        public static Action<bool> FocusChanged = delegate { };

        /// <summary>
        /// Passes whether the application is now paused.
        /// </summary>
        public static Action<bool> PauseChanged = delegate { };

        public static Action Quitting = delegate { };
    }
}
