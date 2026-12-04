using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AtMycelia.EditorExt
{
    /// <summary>
    /// Gives a new unique ID to anything that's added to a scene (or prefab stage) already
    /// holding that ID, as happens when objects are duplicated, pasted or instantiated.
    /// <br></br><br></br>
    /// This responds to edits as they happen, since that's the only time we can tell which
    /// object is the new one. Only the scene is looked at, so a prefab instance may share
    /// its asset's ID.
    /// </summary>
    [InitializeOnLoad]
    public static class UniqueIdSceneDeduplicator
    {
        static UniqueIdSceneDeduplicator()
        {
            ObjectChangeEvents.changesPublished -= OnChangesPublished;
            ObjectChangeEvents.changesPublished += OnChangesPublished;
        }

        private static void OnChangesPublished(ref ObjectChangeEventStream stream)
        {
            if (UniqueIdEditGuard.IsInPlayMode)
            {
                return;
            }

            List<GameObject> created = null;
            for (int i = 0; i < stream.length; i++)
            {
                if (stream.GetEventType(i) != ObjectChangeKind.CreateGameObjectHierarchy)
                {
                    continue;
                }

                stream.GetCreateGameObjectHierarchyEvent(i, out CreateGameObjectHierarchyEventArgs args);
                GameObject root = GetCreatedObject(args);
                if (root != null)
                {
                    created ??= new List<GameObject>();
                    created.Add(root);
                }
            }

            if (created != null)
            {
                DeduplicateAll(created);
            }
        }

        private static GameObject GetCreatedObject(CreateGameObjectHierarchyEventArgs args)
        {
#if UNITY_6000_4_OR_NEWER
            return EditorUtility.EntityIdToObject(args.entityId) as GameObject;
#elif UNITY_6000_3_OR_NEWER
            // 6.3 has the EntityId lookup, but its event args still give an instance id
            return EditorUtility.EntityIdToObject(args.instanceId) as GameObject;
#else
            return EditorUtility.InstanceIDToObject(args.instanceId) as GameObject;
#endif
        }

        /// <summary>
        /// Treats everything under the given object as newly added. Creation that's
        /// registered with Undo gets this automatically; editor scripts that don't
        /// register theirs can call it themselves.
        /// </summary>
        /// <returns>What got a new ID.</returns>
        public static IReadOnlyList<UniqueIdChange> Deduplicate(GameObject newRoot)
        {
            return DeduplicateAll(new[] { newRoot });
        }

        private static IReadOnlyList<UniqueIdChange> DeduplicateAll(IReadOnlyList<GameObject> newRoots)
        {
            var changes = new List<UniqueIdChange>();
            if (UniqueIdEditGuard.IsInPlayMode)
            {
                return changes;
            }

            // How many objects in each scene have each id, so that a scene only needs
            // going through once no matter how many objects were added to it
            var countsByScene = new Dictionary<Scene, Dictionary<string, int>>();
            for (int i = 0; i < newRoots.Count; i++)
            {
                GameObject root = newRoots[i];
                if (root == null || !root.scene.IsValid())
                {
                    continue;
                }

                var newcomers = root.GetComponentsInChildren<IHasResettableUniqueID>(true);
                if (newcomers.Length == 0)
                {
                    continue;
                }

                Scene scene = root.scene;
                if (!countsByScene.TryGetValue(scene, out Dictionary<string, int> counts))
                {
                    counts = CountIdsIn(scene);
                    countsByScene.Add(scene, counts);
                }

                for (int j = 0; j < newcomers.Length; j++)
                {
                    ResetIfTaken(newcomers[j], counts, changes);
                }
            }

            UniqueIdSignals.RaiseUidsReset(changes);
            return changes;
        }

        private static Dictionary<string, int> CountIdsIn(Scene scene)
        {
            var counts = new Dictionary<string, int>();
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                var holders = roots[i].GetComponentsInChildren<IHasResettableUniqueID>(true);
                for (int j = 0; j < holders.Length; j++)
                {
                    string id = holders[j].UniqueId;
                    if (string.IsNullOrEmpty(id) ||
                        !UniqueIdEditGuard.IsSavedSceneObject(holders[j] as Component))
                    {
                        continue;
                    }

                    counts.TryGetValue(id, out int count);
                    counts[id] = count + 1;
                }
            }

            return counts;
        }

        private static void ResetIfTaken(IHasResettableUniqueID added,
            Dictionary<string, int> counts, List<UniqueIdChange> changes)
        {
            Component component = added as Component;
            string oldId = added.UniqueId;
            if (string.IsNullOrEmpty(oldId) || !counts.TryGetValue(oldId, out int count) ||
                count < 2 || !UniqueIdEditGuard.IsSavedSceneObject(component))
            {
                return;
            }

            Reset(component, "Reset Duplicate Unique Id");
            counts[oldId] = count - 1;
            counts[added.UniqueId] = 1;
            changes.Add(new UniqueIdChange(component, oldId, added.UniqueId));

            string logMessage = $"[UniqueId] {component.GetType().Name} on {component.name} had " +
                $"the same UniqueId ({oldId}) as another object in its scene, so it got a new " +
                $"one: {added.UniqueId}";
            Debug.Log(logMessage, component);
        }

        /// <summary>
        /// Gives a scene or prefab stage object a new ID, with Undo support.
        /// </summary>
        internal static void Reset(Component component, string undoName)
        {
            Undo.RecordObject(component, undoName);
            ((IHasResettableUniqueID)component).ForceResetUid();
            EditorUtility.SetDirty(component);
            if (PrefabUtility.IsPartOfPrefabInstance(component))
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(component);
            }

            EditorSceneManager.MarkSceneDirty(component.gameObject.scene);
        }
    }
}
