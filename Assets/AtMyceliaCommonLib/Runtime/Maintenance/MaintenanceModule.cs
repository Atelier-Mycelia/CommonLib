using System.Collections;

namespace AtMycelia
{
    /// <summary>
    /// Convenience base for IAsyncMaintenanceModule. Override only the phases you care about.
    /// </summary>
    public abstract class MaintenanceModule : IAsyncMaintenanceModule
    {
        public static int EarlyPriority => -1000;
        public static int DefaultPriority => 0;
        public static int LatePriority => 1000;

        public virtual int Priority => DefaultPriority;
        public virtual void RunStartup() { }
        public virtual void RunSceneMaintenance() { }
        public virtual IEnumerator RunStartupAsync() { yield break; }
        public virtual IEnumerator RunSceneMaintenanceAsync() { yield break; }
    }
}
