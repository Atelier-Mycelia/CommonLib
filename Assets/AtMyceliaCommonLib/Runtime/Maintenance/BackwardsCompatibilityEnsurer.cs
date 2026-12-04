using System.Collections;
using System.Collections.Generic;
using UnityObj = UnityEngine.Object;
using UnityEngine;

namespace AtMycelia.EditorExt
{
    /// <summary>
    /// Calls ApplyBackwardsCompatibility on all Components implementing IBackwardsCompatibilityApplier.
    /// Discovered and run by MaintenanceRunner.
    /// </summary>
    public class BackwardsCompatibilityEnsurer : MaintenanceModule
    {
        public override IEnumerator RunSceneMaintenance()
        {
            IList<MonoBehaviour> potentialAppliers = UnityObj.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None);

            foreach (var mb in potentialAppliers)
            {
                if (mb is IBackwardsCompatibilityApplier confirmedApplier)
                {
                    confirmedApplier.ApplyBackwardsCompatibility();
                }
            }

            yield break;
        }
    }
}
