using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace AtMycelia.EditorExt
{
    /// <summary>
    /// A snapshot of one opted-in object inside an asset file. Holds no reference to the
    /// object itself, since saving assets can replace what's loaded.
    /// </summary>
    internal sealed class UniqueIdAssetHolder
    {
        internal string path, assetGuid, id, ownerGuid;
        internal long localId;
        internal bool isReadOnly;

        /// <summary>
        /// How many prefabs this object was inherited through. A variant's base has a
        /// lower number than the variant.
        /// </summary>
        internal int depth;

        /// <summary>
        /// Whether this is in a nested prefab instance and still has the nested asset's
        /// id, which makes that asset the id's owner rather than this one.
        /// </summary>
        internal bool isSharedWithNestedPrefab;

        /// <summary>
        /// Whether the owner stamp was inherited from a source prefab whose id differs
        /// from this one's, meaning this has an id of its own that was never stamped.
        /// </summary>
        internal bool hasInheritedStampOnly;

        internal bool IsStampedAsOwn => ownerGuid == assetGuid;

        internal static List<UniqueIdAssetHolder> LoadAll(string path)
        {
            var result = new List<UniqueIdAssetHolder>();
            if (!UniqueIdEditGuard.IsSerializedAssetFile(path))
            {
                return result;
            }

            string assetGuid = AssetDatabase.AssetPathToGUID(path);
            bool isReadOnly = UniqueIdEditGuard.IsReadOnlyPath(path);
            List<Object> objects = LoadObjects(path);
            for (int i = 0; i < objects.Count; i++)
            {
                Object obj = objects[i];
                if ((obj.hideFlags & HideFlags.DontSaveInEditor) != 0 ||
                    !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(obj, out string _, out long localId))
                {
                    continue;
                }

                var target = (IHasResettableUniqueID)obj;
                var holder = new UniqueIdAssetHolder
                {
                    path = path,
                    assetGuid = assetGuid,
                    localId = localId,
                    id = target.UniqueId,
                    ownerGuid = target.UniqueIdOwnerGuid ?? string.Empty,
                    isReadOnly = isReadOnly
                };

                if (obj is Component component)
                {
                    holder.ReadPrefabSources(component);
                }

                result.Add(holder);
            }

            return result;
        }

        /// <summary>
        /// Every opted-in object in the file: components anywhere in a prefab, plus any
        /// ScriptableObjects, whether they're the main asset or sub-assets.
        /// </summary>
        internal static List<Object> LoadObjects(string path)
        {
            var result = new List<Object>();
            if (AssetDatabase.LoadMainAssetAtPath(path) is GameObject prefabRoot)
            {
                var components = prefabRoot.GetComponentsInChildren<IHasResettableUniqueID>(true);
                for (int i = 0; i < components.Length; i++)
                {
                    result.Add((Object)components[i]);
                }
            }

            Object[] allAssets = AssetDatabase.LoadAllAssetsAtPath(path);
            for (int i = 0; i < allAssets.Length; i++)
            {
                if (allAssets[i] is ScriptableObject so && so is IHasResettableUniqueID)
                {
                    result.Add(so);
                }
            }

            return result;
        }

        private void ReadPrefabSources(Component component)
        {
            bool isNested = IsInNestedInstance(component);
            bool foundNestedSource = false;
            Component source = PrefabUtility.GetCorrespondingObjectFromSource(component);
            while (source != null)
            {
                depth++;
                string sourceId = ((IHasResettableUniqueID)source).UniqueId;

                // The nested prefab is the first source where this isn't itself nested
                if (isNested && !foundNestedSource && !IsInNestedInstance(source))
                {
                    foundNestedSource = true;
                    isSharedWithNestedPrefab = sourceId == id;
                }

                string sourcePath = AssetDatabase.GetAssetPath(source);
                if (sourceId != id && !string.IsNullOrEmpty(ownerGuid) &&
                    AssetDatabase.AssetPathToGUID(sourcePath) == ownerGuid)
                {
                    hasInheritedStampOnly = true;
                }

                source = PrefabUtility.GetCorrespondingObjectFromSource(source);
            }
        }

        private static bool IsInNestedInstance(Component component)
        {
            GameObject instanceRoot = PrefabUtility.GetNearestPrefabInstanceRoot(component.gameObject);
            // A variant's root is an instance of its base, which doesn't count as nesting
            return instanceRoot != null && instanceRoot.transform.parent != null;
        }
    }
}
