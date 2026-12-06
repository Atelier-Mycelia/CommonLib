using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityObj = UnityEngine.Object;

namespace AtMycelia.EditorExt
{
    /// <summary>
    /// Keeps the ids in ScriptableObject and prefab assets unique. Each id is stamped with
    /// the GUID of the asset that owns it, so a copied asset gives itself away by having a
    /// stamp that points elsewhere.
    /// <br></br><br></br>
    /// A batch gets planned in full before anything changes, so that the order of the
    /// assets in it doesn't affect the outcome.
    /// </summary>
    internal sealed class UniqueIdAssetDeduplicator
    {
        internal static IReadOnlyList<UniqueIdChange> ProcessBatch(IReadOnlyList<string> paths)
        {
            var changes = new List<UniqueIdChange>();
            if (UniqueIdEditGuard.IsInPlayMode ||
                TypeCache.GetTypesDerivedFrom<IHasResettableUniqueID>().Count == 0)
            {
                return changes;
            }

            var deduplicator = new UniqueIdAssetDeduplicator(paths);
            deduplicator.Plan();
            deduplicator.Apply(changes);
            UniqueIdSignals.RaiseUidsReset(changes);
            return changes;
        }

        private UniqueIdAssetDeduplicator(IReadOnlyList<string> paths)
        {
            _batch = new HashSet<string>(paths);
        }

        private readonly HashSet<string> _batch;

        #region Planning
        private sealed class PlannedEdit
        {
            internal UniqueIdAssetHolder holder;
            internal bool resetId;
        }

        private readonly Dictionary<(string, long), PlannedEdit> _plan =
            new Dictionary<(string, long), PlannedEdit>();
        private readonly HashSet<string> _resolvedIds = new HashSet<string>();

        private void Plan()
        {
            foreach (string path in _batch)
            {
                // Checked first, since most imports aren't files we care about
                if (!UniqueIdEditGuard.IsSerializedAssetFile(path) ||
                    UniqueIdEditGuard.IsReadOnlyPath(path))
                {
                    continue;
                }

                List<UniqueIdAssetHolder> holders = UniqueIdAssetHolder.LoadAll(path);
                for (int i = 0; i < holders.Count; i++)
                {
                    PlanFor(holders[i]);
                }
            }
        }

        private void PlanFor(UniqueIdAssetHolder holder)
        {
            // Empty ids are left for their owners to assign
            if (string.IsNullOrEmpty(holder.id) || holder.isSharedWithNestedPrefab ||
                holder.IsStampedAsOwn)
            {
                return;
            }

            // A stamp pointing nowhere (say, from a lost .meta file) counts as no stamp
            if (!AssetExists(holder.ownerGuid))
            {
                ResolveUnstamped(holder.id);
            }
            else
            {
                AddEdit(holder, !holder.hasInheritedStampOnly);
            }
        }

        private static bool AssetExists(string guid)
        {
            if (string.IsNullOrEmpty(guid))
            {
                return false;
            }

            string path = AssetDatabase.GUIDToAssetPath(guid);
            // The path of a deleted asset can linger for the rest of the session
            return !string.IsNullOrEmpty(path) && AssetDatabase.GetMainAssetTypeAtPath(path) != null;
        }

        private void AddEdit(UniqueIdAssetHolder holder, bool resetId)
        {
            var key = (holder.assetGuid, holder.localId);
            if (!_plan.TryGetValue(key, out PlannedEdit edit))
            {
                edit = new PlannedEdit { holder = holder };
                _plan.Add(key, edit);
            }

            edit.resetId |= resetId;
        }

        /// <summary>
        /// For an id on an object that has no usable stamp: one of the objects holding the
        /// id keeps it, and the rest of the unstamped ones get new ones.
        /// </summary>
        private void ResolveUnstamped(string id)
        {
            if (!_resolvedIds.Add(id) || !Index.TryGetValue(id, out List<UniqueIdAssetHolder> sharers))
            {
                return;
            }

            sharers.Sort(CompareKeeperPriority);
            UniqueIdAssetHolder keeper = sharers[0];
            if (!keeper.isReadOnly && !keeper.IsStampedAsOwn)
            {
                AddEdit(keeper, false);
            }

            List<string> resetPaths = null;
            for (int i = 1; i < sharers.Count; i++)
            {
                UniqueIdAssetHolder other = sharers[i];
                if (other.isReadOnly || other.IsStampedAsOwn)
                {
                    continue;
                }

                AddEdit(other, true);
                resetPaths ??= new List<string>();
                resetPaths.Add(other.path);
            }

            if (resetPaths != null)
            {
                string logMessage = $"[UniqueId] Several assets shared the UniqueId {id}. " +
                    $"Kept it in: {keeper.path}. Gave new ids to those in: " +
                    string.Join(", ", resetPaths);
                Debug.LogWarning(logMessage);
            }
        }

        private int CompareKeeperPriority(UniqueIdAssetHolder first, UniqueIdAssetHolder second)
        {
            // false sorts before true, so each of these is phrased as a drawback
            int result = (!first.isReadOnly).CompareTo(!second.isReadOnly);
            if (result == 0)
            {
                result = (!first.IsStampedAsOwn).CompareTo(!second.IsStampedAsOwn);
            }

            if (result == 0)
            {
                result = IsKnownCopy(first).CompareTo(IsKnownCopy(second));
            }

            if (result == 0)
            {
                result = first.depth.CompareTo(second.depth);
            }

            if (result == 0)
            {
                // Something that isn't being imported has likely been around longer
                result = _batch.Contains(first.path).CompareTo(_batch.Contains(second.path));
            }

            if (result == 0)
            {
                // Without extensions, so that "Foo" comes before "Foo 1"
                result = string.CompareOrdinal(WithoutExtension(first.path),
                    WithoutExtension(second.path));
            }

            return result != 0 ? result : first.localId.CompareTo(second.localId);
        }

        private static bool IsKnownCopy(UniqueIdAssetHolder holder)
        {
            return !holder.IsStampedAsOwn && !holder.hasInheritedStampOnly &&
                AssetExists(holder.ownerGuid);
        }

        private static string WithoutExtension(string path)
        {
            int dotIndex = path.LastIndexOf('.');
            return dotIndex > path.LastIndexOf('/') ? path.Substring(0, dotIndex) : path;
        }
        #endregion

        #region Indexing
        // Built only if something unstamped turns up, and at most once per batch
        private Dictionary<string, List<UniqueIdAssetHolder>> Index => _index ??= BuildIndex();
        private Dictionary<string, List<UniqueIdAssetHolder>> _index;

        private Dictionary<string, List<UniqueIdAssetHolder>> BuildIndex()
        {
            var result = new Dictionary<string, List<UniqueIdAssetHolder>>();
            foreach (string path in FindCandidatePaths())
            {
                List<UniqueIdAssetHolder> holders = UniqueIdAssetHolder.LoadAll(path);
                for (int i = 0; i < holders.Count; i++)
                {
                    UniqueIdAssetHolder holder = holders[i];
                    if (string.IsNullOrEmpty(holder.id) || holder.isSharedWithNestedPrefab)
                    {
                        continue;
                    }

                    if (!result.TryGetValue(holder.id, out List<UniqueIdAssetHolder> sharers))
                    {
                        sharers = new List<UniqueIdAssetHolder>();
                        result.Add(holder.id, sharers);
                    }

                    sharers.Add(holder);
                }
            }

            return result;
        }

        private HashSet<string> FindCandidatePaths()
        {
            var result = new HashSet<string>(_batch);
            bool anyComponentTypes = false;
            foreach (Type type in TypeCache.GetTypesDerivedFrom<IHasResettableUniqueID>())
            {
                if (type.IsAbstract || type.IsGenericTypeDefinition)
                {
                    continue;
                }

                if (typeof(Component).IsAssignableFrom(type))
                {
                    anyComponentTypes = true;
                }
                else if (typeof(ScriptableObject).IsAssignableFrom(type))
                {
                    AddPathsMatching($"t:{type.Name}", result);
                }
            }

            if (anyComponentTypes)
            {
                AddPathsMatching("t:Prefab", result);
            }

            return result;
        }

        private static void AddPathsMatching(string filter, HashSet<string> paths)
        {
            string[] guids = AssetDatabase.FindAssets(filter);
            for (int i = 0; i < guids.Length; i++)
            {
                paths.Add(AssetDatabase.GUIDToAssetPath(guids[i]));
            }
        }
        #endregion

        #region Applying
        private void Apply(List<UniqueIdChange> changes)
        {
            var editsByPath = new Dictionary<string, List<PlannedEdit>>();
            foreach (PlannedEdit edit in _plan.Values)
            {
                if (!editsByPath.TryGetValue(edit.holder.path, out List<PlannedEdit> edits))
                {
                    edits = new List<PlannedEdit>();
                    editsByPath.Add(edit.holder.path, edits);
                }

                edits.Add(edit);
            }

            // Bases before their variants
            var paths = new List<string>(editsByPath.Keys);
            paths.Sort((first, second) =>
                MaxDepth(editsByPath[first]).CompareTo(MaxDepth(editsByPath[second])));

            var resets = new List<(string path, long localId, string previousId)>();
            for (int i = 0; i < paths.Count; i++)
            {
                try
                {
                    ApplyTo(paths[i], editsByPath[paths[i]], resets);
                }
                catch (Exception excep)
                {
                    Debug.LogError($"[UniqueId] Couldn't update {paths[i]}: {excep}");
                }
            }

            // Looked up only now, since saving can replace what was loaded
            for (int i = 0; i < resets.Count; i++)
            {
                var (path, localId, previousId) = resets[i];
                if (LoadByLocalId(path).TryGetValue(localId, out UnityObj target))
                {
                    string newId = ((IHasUniqueID)target).UniqueId;
                    changes.Add(new UniqueIdChange(target, previousId, newId));
                    Debug.Log($"[UniqueId] Gave {target.name} in {path} a new UniqueId: {newId} " +
                        $"(was {previousId})", target);
                }
            }
        }

        private static int MaxDepth(List<PlannedEdit> edits)
        {
            int result = 0;
            for (int i = 0; i < edits.Count; i++)
            {
                result = Math.Max(result, edits[i].holder.depth);
            }

            return result;
        }

        private static Dictionary<long, UnityObj> LoadByLocalId(string path)
        {
            var result = new Dictionary<long, UnityObj>();
            List<UnityObj> objects = UniqueIdAssetHolder.LoadObjects(path);
            for (int i = 0; i < objects.Count; i++)
            {
                if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(objects[i], out string _,
                    out long localId))
                {
                    result[localId] = objects[i];
                }
            }

            return result;
        }

        private static void ApplyTo(string path, List<PlannedEdit> edits,
            List<(string, long, string)> resets)
        {
            Dictionary<long, UnityObj> loaded = LoadByLocalId(path);
            for (int i = 0; i < edits.Count; i++)
            {
                UniqueIdAssetHolder holder = edits[i].holder;
                if (!loaded.TryGetValue(holder.localId, out UnityObj obj))
                {
                    continue;
                }

                var target = (IHasResettableUniqueID)obj;
                if (edits[i].resetId)
                {
                    target.ForceResetUid();
                    resets.Add((path, holder.localId, holder.id));
                }

                target.UniqueIdOwnerGuid = holder.assetGuid;
                MarkChanged(obj);
            }

            Save(path);
        }

        internal static void MarkChanged(UnityObj obj)
        {
            // Without this, a variant or nested instance wouldn't keep the new values
            if (obj is Component && PrefabUtility.IsPartOfPrefabInstance(obj))
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(obj);
            }

            EditorUtility.SetDirty(obj);
        }

        internal static void Save(string path)
        {
            if (AssetDatabase.LoadMainAssetAtPath(path) is GameObject prefabRoot)
            {
                PrefabUtility.SavePrefabAsset(prefabRoot);
            }
            else
            {
                AssetDatabase.SaveAssetIfDirty(AssetDatabase.GUIDFromAssetPath(path));
            }
        }
        #endregion
    }
}
