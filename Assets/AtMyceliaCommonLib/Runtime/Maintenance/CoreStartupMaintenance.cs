using System.Collections;

namespace AtMycelia
{
    /// <summary>
    /// Core startup work that other modules may depend on, which is why this runs before
    /// everything else.
    /// </summary>
    public class CoreStartupMaintenance : MaintenanceModule
    {
        public override int Priority => int.MinValue;
        // ^This is to ensure that this runs before the other modules. 
        // They're all run in ascending Priority order, so...

        public override IEnumerator RunStartup()
        {
            UnityThreadUtil.Init();
            GameObjectRootBootstrapper.EnsureRoot();
            yield break;
            // ^No yielding before this point: the above has to be done before
            // the first scene loads
        }
    }
}
