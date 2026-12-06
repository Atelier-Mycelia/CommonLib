using System;
using System.Collections.Generic;
using UnityEditor;

namespace AtMycelia.EditorExt
{
    /// <summary>
    /// Hands each import batch to <see cref="UniqueIdAssetDeduplicator"/>. Imports that
    /// happen during Play Mode are held onto until we're back in Edit Mode.
    /// </summary>
    internal sealed class UniqueIdAssetPostprocessor : AssetPostprocessor
    {
        private const string PendingKey = "AtMycelia.UniqueIds.PendingImports";

        private static bool _isProcessing;

        /// <summary>
        /// Lets tests set up assets in states that would otherwise get fixed right away.
        /// </summary>
        internal static bool Suspended { get; set; }

        private static void OnPostprocessAllAssets(string[] importedAssets,
            string[] deletedAssets,
            string[] movedAssets,
            string[] movedFromAssetPaths)
        {
            if (Suspended || importedAssets == null || importedAssets.Length == 0)
            {
                return;
            }

            if (UniqueIdEditGuard.IsInPlayMode)
            {
                Defer(importedAssets);
                return;
            }

            Process(importedAssets);
        }

        private static void Process(IReadOnlyList<string> paths)
        {
            // Our own saves cause imports, which have nothing left for us to do
            if (_isProcessing)
            {
                return;
            }

            _isProcessing = true;
            try
            {
                UniqueIdAssetDeduplicator.ProcessBatch(paths);
            }
            finally
            {
                _isProcessing = false;
            }
        }

        private static void Defer(string[] paths)
        {
            string pending = SessionState.GetString(PendingKey, string.Empty);
            SessionState.SetString(PendingKey, pending + string.Join("\n", paths) + "\n");
        }

        [InitializeOnLoadMethod]
        private static void ListenForEditMode()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.EnteredEditMode)
            {
                return;
            }

            string pending = SessionState.GetString(PendingKey, string.Empty);
            SessionState.EraseString(PendingKey);
            if (pending.Length > 0)
            {
                Process(pending.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries));
            }
        }
    }
}
