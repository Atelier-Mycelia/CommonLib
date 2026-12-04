using System.Collections;

namespace AtMycelia
{
    /// <summary>
    /// An IMaintenanceModule whose phases may span multiple frames. Each phase's sync
    /// method (RunStartup/RunSceneMaintenance) runs first, then the matching Async
    /// enumerator is stepped by MaintenanceRunner until it completes. Only after that
    /// does the next module (by Priority) begin, so ordering guarantees still hold.
    /// <para>
    /// Supported yields: null (resume next frame), a nested IEnumerator, a
    /// CustomYieldInstruction (WaitUntil, WaitWhile, WaitForSecondsRealtime...) or an
    /// AsyncOperation. Other YieldInstructions (WaitForSeconds, WaitForEndOfFrame...) are
    /// not supported: they log a warning and count as a one-frame wait.
    /// </para>
    /// <para>
    /// Don't wait on MaintenanceRunner.WaitUntilIdle() from inside one of these
    /// enumerators; the runner can't go idle until you finish, so it would deadlock.
    /// </para>
    /// Deriving from MaintenanceModule gives you no-op defaults for both phases.
    /// </summary>
    public interface IAsyncMaintenanceModule : IMaintenanceModule
    {
        /// <summary>
        /// Multi-frame follow-up to RunStartup. May return null for "nothing to do".
        /// </summary>
        IEnumerator RunStartupAsync();

        /// <summary>
        /// Multi-frame follow-up to RunSceneMaintenance. May return null for "nothing
        /// to do". Must be safe to call repeatedly.
        /// </summary>
        IEnumerator RunSceneMaintenanceAsync();
    }
}
