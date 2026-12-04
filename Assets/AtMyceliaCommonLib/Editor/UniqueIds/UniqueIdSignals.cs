using System;
using System.Collections.Generic;

namespace AtMycelia.EditorExt
{
    /// <summary>
    /// For plugins that keep registries keyed by unique ID.
    /// </summary>
    public static class UniqueIdSignals
    {
        /// <summary>
        /// Raised after IDs have been reset, once per batch of changes. Not raised when an
        /// Undo or Redo brings an ID back; see UnityEditor.Undo.undoRedoPerformed for that.
        /// </summary>
        public static Action<IReadOnlyList<UniqueIdChange>> UidsReset = delegate { };

        internal static void RaiseUidsReset(IReadOnlyList<UniqueIdChange> changes)
        {
            if (changes.Count > 0)
            {
                UidsReset?.Invoke(changes);
            }
        }
    }
}
