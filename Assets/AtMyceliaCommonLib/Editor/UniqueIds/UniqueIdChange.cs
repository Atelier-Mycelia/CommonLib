using UnityEngine;

namespace AtMycelia.EditorExt
{
    /// <summary>
    /// One object that was given a new unique ID.
    /// </summary>
    public readonly struct UniqueIdChange
    {
        public UniqueIdChange(Object target, string previousId, string newId)
        {
            Target = target;
            PreviousId = previousId;
            NewId = newId;
        }

        /// <summary>
        /// The component or ScriptableObject that changed.
        /// </summary>
        public Object Target { get; }

        public string PreviousId { get; }
        public string NewId { get; }
    }
}
