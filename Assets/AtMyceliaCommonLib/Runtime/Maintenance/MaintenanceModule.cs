using System.Collections;

namespace AtMycelia
{
    /// <summary>
    /// Convenience base for IMaintenanceModule. Override only the phases you care about.
    /// </summary>
    public abstract class MaintenanceModule : IMaintenanceModule
    {
        public static int EarlyPriority => -1000;
        public static int DefaultPriority => 0;
        public static int LatePriority => 1000;

        public virtual int Priority => DefaultPriority;
        public virtual IEnumerator RunStartup() { yield break; }
        public virtual IEnumerator RunSceneMaintenance() { yield break; }
    }
}
