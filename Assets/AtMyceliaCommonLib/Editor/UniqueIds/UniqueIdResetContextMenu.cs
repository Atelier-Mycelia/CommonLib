using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityObj = UnityEngine.Object;

namespace AtMycelia.EditorExt
{
    /// <summary>
    /// Adds "Reset Unique Id" to the Inspector context menu of anything opted in. Unity
    /// can't hide menu items per object, so it shows greyed out on everything else.
    /// </summary>
    internal static class UniqueIdResetContextMenu
    {
        private const string BehaviourPath = "CONTEXT/MonoBehaviour/Reset Unique Id";
        private const string ScriptableObjectPath = "CONTEXT/ScriptableObject/Reset Unique Id";
        private const string UndoName = "Reset Unique Id";

        [MenuItem(BehaviourPath)]
        private static void ResetBehaviour(MenuCommand command) => ConfirmAndReset(command.context);

        [MenuItem(BehaviourPath, true)]
        private static bool CanResetBehaviour(MenuCommand command) => CanReset(command.context);

        [MenuItem(ScriptableObjectPath)]
        private static void ResetScriptableObject(MenuCommand command) =>
            ConfirmAndReset(command.context);

        [MenuItem(ScriptableObjectPath, true)]
        private static bool CanResetScriptableObject(MenuCommand command) => CanReset(command.context);

        internal static bool CanReset(UnityObj target)
        {
            if (!(target is IHasResettableUniqueID) || UniqueIdEditGuard.IsInPlayMode)
            {
                return false;
            }

            return UniqueIdEditGuard.IsSavedSceneObject(target as Component) ||
                UniqueIdEditGuard.IsWritableAsset(target);
        }

        private static void ConfirmAndReset(UnityObj target)
        {
            string message = $"Give {target.name} a new Unique Id?\n\nAnything that looks " +
                "it up by its current id won't find it anymore.";
            if (EditorUtility.DisplayDialog("Reset Unique Id", message, "Reset", "Cancel"))
            {
                Reset(target);
            }
        }

        /// <summary>
        /// The part of the menu item that comes after the confirmation.
        /// </summary>
        internal static void Reset(UnityObj target)
        {
            if (!CanReset(target))
            {
                return;
            }

            var holder = (IHasResettableUniqueID)target;
            string previousId = holder.UniqueId;
            if (EditorUtility.IsPersistent(target))
            {
                string path = AssetDatabase.GetAssetPath(target);
                Undo.RecordObject(target, UndoName);
                holder.ForceResetUid();
                holder.UniqueIdOwnerGuid = AssetDatabase.AssetPathToGUID(path);
                UniqueIdAssetDeduplicator.MarkChanged(target);
                UniqueIdAssetDeduplicator.Save(path);
            }
            else
            {
                UniqueIdSceneDeduplicator.Reset((Component)target, UndoName);
            }

            Debug.Log($"[UniqueId] Gave {target.name} a new UniqueId: {holder.UniqueId}", target);
            UniqueIdSignals.RaiseUidsReset(new List<UniqueIdChange>
            {
                new UniqueIdChange(target, previousId, holder.UniqueId)
            });
        }
    }
}
