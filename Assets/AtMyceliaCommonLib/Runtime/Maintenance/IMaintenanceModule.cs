using System.Collections;

namespace AtMycelia
{
    /// <summary>
    /// A unit of maintenance that MaintenanceRunner discovers automatically (any concrete,
    /// non-generic class with a public parameterless constructor, in any loaded assembly)
    /// and runs in a predictable order. Packages that depend on this one can implement this
    /// instead of using their own [InitializeOnLoad]/[RuntimeInitializeOnLoadMethod] hooks.
    /// Consider deriving from MaintenanceModule so you only override what you need.
    /// <para>
    /// Each phase is a coroutine that MaintenanceRunner steps until it completes. Only
    /// then does the next module (by Priority) begin. A phase that never yields anything
    /// finishes within the frame it started in.
    /// </para>
    /// <para>
    /// Supported yields: null (resume next frame), a nested IEnumerator, a
    /// CustomYieldInstruction (WaitUntil, WaitWhile, WaitForSecondsRealtime...) or an
    /// AsyncOperation. Other YieldInstructions (WaitForSeconds, WaitForEndOfFrame...) are
    /// not supported: they log a warning and count as a one-frame wait.
    /// </para>
    /// <para>
    /// Don't wait on MaintenanceRunner.WaitUntilIdle() from inside a phase; the runner
    /// can't go idle until you finish, so it would deadlock.
    /// </para>
    /// <para>
    /// If you call a phase yourself, yield it or start it as a coroutine. An iterator
    /// method does nothing until it's enumerated.
    /// </para>
    /// </summary>
    public interface IMaintenanceModule
    {
        /// <summary>
        /// Lower values run first. Ties are broken by type name, so order is always deterministic.
        /// </summary>
        int Priority { get; }

        /// <summary>
        /// Runs once per Play Mode/player start. It begins before the first scene loads,
        /// but that load doesn't wait for modules that yield (or for any module queued
        /// behind one). May return null for "nothing to do".
        /// </summary>
        IEnumerator RunStartup();

        /// <summary>
        /// Runs after assembly reloads, scene loads/changes and (in the editor) once editor
        /// initialization settles. Must be safe to call repeatedly. May return null for
        /// "nothing to do".
        /// </summary>
        IEnumerator RunSceneMaintenance();
    }
}
