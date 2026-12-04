using System;
using UnityEngine;

namespace AtMycelia.Tests
{
    /// <summary>
    /// Stand-in for a plugin's ScriptableObject that owns its unique ID fields.
    /// </summary>
    public class DummyUidAsset : ScriptableObject, IHasResettableUniqueID
    {
        [SerializeField] private string _uniqueId = string.Empty;
        [SerializeField] private string _uniqueIdOwnerGuid = string.Empty;

        public string UniqueId
        {
            get => _uniqueId;
            set => _uniqueId = value;
        }

        public string UniqueIdOwnerGuid
        {
            get => _uniqueIdOwnerGuid;
            set => _uniqueIdOwnerGuid = value;
        }

        public void ForceResetUid()
        {
            _uniqueId = Guid.NewGuid().ToString();
        }
    }
}
