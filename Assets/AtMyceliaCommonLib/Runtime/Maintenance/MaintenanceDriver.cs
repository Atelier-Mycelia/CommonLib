#if !UNITY_EDITOR
using UnityEngine;

namespace AtMycelia
{
    /// <summary>
    /// Ticks MaintenanceRunner each frame in player builds while multi-frame maintenance
    /// is in progress. (In the editor, the runner uses EditorApplication.update instead.)
    /// It doesn't depend on GameObjectRootBootstrapper's root, since that root is created
    /// by a module the runner itself may still be running.
    /// </summary>
    internal sealed class MaintenanceDriver : MonoBehaviour
    {
        internal static void SetActive(bool on)
        {
            if (_instance == null)
            {
                if (!on)
                {
                    return;
                }

                var go = new GameObject("AtMycelia.MaintenanceDriver");
                go.hideFlags = HideFlags.HideInHierarchy;
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<MaintenanceDriver>();
            }

            _instance.enabled = on;
        }

        private void Update()
        {
            MaintenanceRunner.Tick();
        }

        private static MaintenanceDriver _instance;
    }
}
#endif
