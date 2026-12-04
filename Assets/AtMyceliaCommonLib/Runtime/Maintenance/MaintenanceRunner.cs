using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

namespace AtMycelia
{
    /// <summary>
    /// The master maintenance module. It discovers every IMaintenanceModule in all loaded
    /// assemblies, instantiates them, sorts them by Priority (then type name), and runs them
    /// one by one. This is the only maintenance entry point, so we never rely on Unity's
    /// unspecified ordering between separate init hooks (or on frame delays).
    /// <para>
    /// Other packages hook in by implementing IMaintenanceModule (or deriving MaintenanceModule).
    /// A module that throws is logged and skipped; the rest still run.
    /// </para>
    /// <para>
    /// Modules that need more than one frame implement IAsyncMaintenanceModule. The runner
    /// waits for each module's async phase to finish before starting the next module, and
    /// coalesces triggers that arrive mid-run into one follow-up run. Check IsRunning,
    /// Completed or WaitUntilIdle() to know when maintenance is done. Since startup
    /// maintenance can't hold up the first scene load, async startup work may still be
    /// running when the first scene's Awake/Start fire.
    /// </para>
    /// </summary>
#if UNITY_EDITOR
    [InitializeOnLoad]
#endif
    public static class MaintenanceRunner
    {
        static MaintenanceRunner()
        {
            ToggleSubs(false);
            ToggleSubs(true);
        }

        
        static void ToggleSubs(bool on)
        {
            if (on)
            {
                SceneManager.activeSceneChanged += OnActiveSceneChanged;
            }
            else
            {
                SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            }

#if UNITY_EDITOR
            if (on)
            {
                AssemblyReloadEvents.afterAssemblyReload += RunSceneMaintenance;
                EditorSceneManager.sceneOpened += OnSceneOpened;
                EditorApplication.delayCall += RunSceneMaintenance;
            }
            else
            {
                AssemblyReloadEvents.afterAssemblyReload -= RunSceneMaintenance;
                EditorSceneManager.sceneOpened -= OnSceneOpened;
                EditorApplication.delayCall -= RunSceneMaintenance;
            }
#endif
        }

        static void OnActiveSceneChanged(Scene previous, Scene next) => RunSceneMaintenance();

        /// <summary>
        /// Runs on scene changes and (in the editor) after assembly reloads and
        /// editor init.
        /// </summary>
        public static void RunSceneMaintenance()
        {
            // If a run is already in progress, this coalesces into a single follow-up run
            // instead of overlapping with it.
            _sceneQueued = true;
            PumpIfIdle();
        }

        /// <summary>
        /// Starts queued work, unless a run is already in progress. In that case, the
        /// per-frame Tick advances it (and then picks up whatever is queued), so extra
        /// triggers can't make a module's "wait a frame" take less than a frame.
        /// </summary>
        private static void PumpIfIdle()
        {
            if (!_running)
            {
                Pump();
            }
        }

        /// <summary>
        /// True while any maintenance phase is running or queued (i.e., some module's
        /// multi-frame work hasn't finished yet).
        /// </summary>
        public static bool IsRunning => _running || _startupQueued || _sceneQueued;

        /// <summary>
        /// Raised whenever the runner goes idle (nothing running or queued) after doing work.
        /// </summary>
        public static event Action Completed = delegate {};

        /// <summary>
        /// Yields until the runner is idle. Don't use this from inside a module's own
        /// async phase; the runner can't go idle until that phase finishes.
        /// </summary>
        public static IEnumerator WaitUntilIdle()
        {
            while (IsRunning)
            {
                yield return null;
            }
        }

        private static void EnsureModules()
        {
            if (_modules != null)
            {
                return;
            }

            _modules = DiscoverModules();
        }

        /// <summary>
        /// The discovered modules (sorted by execution order first, name second).
        /// </summary>
        private static List<IMaintenanceModule> _modules;

        private static List<IMaintenanceModule> DiscoverModules()
        {
            var modules = new List<IMaintenanceModule>();

            foreach (var type in FindModuleTypes())
            {
                var constr = type.GetConstructor(Type.EmptyTypes);
                if (!type.IsConcrete() || constr == null)
                {
                    continue;
                }

                try
                {
                    var newInstance = (IMaintenanceModule)Activator.CreateInstance(type);
                    modules.Add(newInstance);
                }
                catch (Exception excep)
                {
                    Debug.LogError($"[MaintenanceRunner] Could not instantiate {type.FullName}: {excep}");
                }
            }

            modules.Sort(ModuleSort);
            return modules;
        }

        private static IEnumerable<Type> FindModuleTypes()
        {
            IEnumerable<Type> result = null;
            // We can't use TypeCache in player builds, hence us needing to
            // take different approaches based on whether this is running
            // in such a build or not.
            if (Application.isEditor)
            {
#if UNITY_EDITOR
                result = TypeCache.GetTypesDerivedFrom<IMaintenanceModule>();
#endif
            }
            else
            {
                result = FindModuleTypesForPlayerBuild();
            }

            return result;
        }

        private static IEnumerable<Type> FindModuleTypesForPlayerBuild()
        {
            var found = new List<Type>();
            var moduleType = typeof(IMaintenanceModule);
            var assemblies = AppDomain.CurrentDomain.GetAssemblies();
            foreach (var assemblyEl in assemblies)
            {
                Type[] types;
                try
                {
                    types = assemblyEl.GetTypes();
                }
                catch (ReflectionTypeLoadException excep)
                {
                    types = excep.Types; // may contain nulls
                }
                catch (Exception)
                {
                    continue;
                }

                foreach (var typeEl in types)
                {
                    if (typeEl != null && moduleType.IsAssignableFrom(typeEl))
                    {
                        found.Add(typeEl);
                    }
                }
            }

            return found;
        }

        private static int ModuleSort(IMaintenanceModule first, IMaintenanceModule second)
        {
            int byPriority = first.Priority.CompareTo(second.Priority);
            string firstFullName = first.GetType().FullName;
            string secondFullName = second.GetType().FullName;
            bool sameNumericPriority = byPriority == 0;
            // ^When false, we fall back to sorting by name
            return sameNumericPriority
                ? string.CompareOrdinal(firstFullName, secondFullName)
                : byPriority;
        }

        #region Phase execution

        private enum Phase { Startup, Scene }

        private static string PhaseName => _phase == Phase.Startup ? 
        "RunStartup" : 
        "RunSceneMaintenance";

        /// <summary>
        /// Drives queued phases forward until everything is done or a module has to wait
        /// for a later frame. Sync-only modules (and async ones that finish without
        /// yielding) complete within the calling frame, same as before async support.
        /// </summary>
        private static void Pump()
        {
            if (_pumping)
            {
                return; // A module called back into us; the outer Pump will pick up the queue
            }

            _pumping = true;
            bool didWork = false;
            try
            {
                while (true)
                {
                    if (!_running && !BeginNextQueuedPhase())
                    {
                        break;
                    }

                    didWork = true;
                    if (!AdvanceModules())
                    {
                        break; // Waiting on a later frame
                    }

                    _running = false;
                }
            }
            finally
            {
                _pumping = false;
            }

            UpdateTicking();
            if (didWork && !IsRunning)
            {
                RaiseCompleted();
            }
        }

        private static bool BeginNextQueuedPhase()
        {
            if (_startupQueued)
            {
                _startupQueued = false;
                BeginPhase(Phase.Startup);
                return true;
            }

            if (_sceneQueued)
            {
                _sceneQueued = false;
                BeginPhase(Phase.Scene);
                return true;
            }

            return false;
        }

        private static void BeginPhase(Phase phase)
        {
            EnsureModules();
            _phase = phase;
            _moduleIndex = 0;
            _moduleStarted = false;
            _stack.Clear();
            _wait = null;
            _running = true;
        }

        /// <summary>
        /// Returns true when every module has finished the current phase, false if we
        /// have to resume on a later frame.
        /// </summary>
        private static bool AdvanceModules()
        {
            while (_moduleIndex < _modules.Count)
            {
                var module = _modules[_moduleIndex];
                if (!_moduleStarted)
                {
                    _moduleStarted = true;
                    BeginModule(module);
                }

                if (!StepModule(module))
                {
                    return false;
                }

                _moduleIndex++;
                _moduleStarted = false;
            }

            return true;
        }

        private static void BeginModule(IMaintenanceModule module)
        {
            try
            {
                if (_phase == Phase.Startup)
                {
                    module.RunStartup();
                }
                else
                {
                    module.RunSceneMaintenance();
                }

                if (module is IAsyncMaintenanceModule asyncModule)
                {
                    var routine = _phase == Phase.Startup
                        ? asyncModule.RunStartupAsync()
                        : asyncModule.RunSceneMaintenanceAsync();
                    if (routine != null)
                    {
                        _stack.Push(routine);
                    }
                }
            }
            catch (Exception excep)
            {
                LogModuleFailure(module, excep);
                _stack.Clear();
            }
        }

        /// <summary>
        /// Steps the current module's async routine (and anything nested in it). Returns
        /// true when the module is done (or faulted), false when it's waiting.
        /// </summary>
        private static bool StepModule(IMaintenanceModule module)
        {
            try
            {
                if (_wait != null)
                {
                    if (StillWaiting(_wait))
                    {
                        return false;
                    }

                    _wait = null;
                }

                while (_stack.Count > 0)
                {
                    var top = _stack.Peek();
                    if (!top.MoveNext())
                    {
                        _stack.Pop();
                        continue;
                    }

                    object yielded = top.Current;
                    if (yielded == null)
                    {
                        return false;
                    }

                    if (yielded is IEnumerator nested)
                    {
                        _stack.Push(nested);
                        continue;
                    }

                    if (yielded is CustomYieldInstruction || yielded is AsyncOperation)
                    {
                        if (StillWaiting(yielded))
                        {
                            _wait = yielded;
                            return false;
                        }

                        continue;
                    }

                    Debug.LogWarning($"[MaintenanceRunner]{module.GetType().FullName} yielded unsupported " +
                        $"{yielded.GetType().Name}; treating it as a one-frame wait.");
                    return false;
                }

                return true;
            }
            catch (Exception excep)
            {
                LogModuleFailure(module, excep);
                _stack.Clear();
                _wait = null;
                return true;
            }
        }

        private static bool StillWaiting(object yielded)
        {
            if (yielded is CustomYieldInstruction custom)
            {
                return custom.keepWaiting;
            }

            if (yielded is AsyncOperation operation)
            {
                return !operation.isDone;
            }

            return false;
        }

        private static void LogModuleFailure(IMaintenanceModule module, Exception excep)
        {
            var modType = module.GetType();
            string logMessage = $"[MaintenanceRunner]{modType.FullName}.{PhaseName} failed: {excep}";
            Debug.LogError(logMessage);
        }

        private static void RaiseCompleted()
        {
            try
            {
                Completed.Invoke();
            }
            catch (Exception excep)
            {
                Debug.LogError($"[MaintenanceRunner] A Completed handler threw: {excep}");
            }
        }

        /// <summary>
        /// Called every frame (by EditorApplication.update in the editor, MaintenanceDriver
        /// in player builds) while multi-frame work is in progress.
        /// </summary>
        internal static void Tick()
        {
            Pump();
        }

        /// <summary>
        /// Test seam: discards all run state and swaps discovery for the given modules.
        /// </summary>
        internal static void SetModulesForTesting(IEnumerable<IMaintenanceModule> modules)
        {
            ResetForTesting();
            _modules = new List<IMaintenanceModule>(modules);
            _modules.Sort(ModuleSort);
        }

        /// <summary>
        /// Test seam: discards all run state and forces module re-discovery.
        /// </summary>
        internal static void ResetForTesting()
        {
            _running = false;
            _pumping = false;
            _startupQueued = false;
            _sceneQueued = false;
            _moduleIndex = 0;
            _moduleStarted = false;
            _wait = null;
            _stack.Clear();
            _modules = null;
            Completed = delegate { };
            UpdateTicking();
        }

        private static void UpdateTicking()
        {
            bool shouldTick = IsRunning;
            if (shouldTick == _ticking)
            {
                return;
            }

            _ticking = shouldTick;
#if UNITY_EDITOR
            EditorApplication.update -= Tick;
            if (shouldTick)
            {
                EditorApplication.update += Tick;
            }
#else
            MaintenanceDriver.SetActive(shouldTick);
#endif
        }

        private static Phase _phase;
        private static int _moduleIndex;
        private static bool _moduleStarted;
        private static bool _running;
        private static bool _pumping;
        private static bool _ticking;
        private static bool _startupQueued;
        private static bool _sceneQueued;
        private static object _wait;
        private static readonly Stack<IEnumerator> _stack = new Stack<IEnumerator>();

        #endregion

#if UNITY_EDITOR
        static void OnSceneOpened(Scene scene, OpenSceneMode mode) => RunSceneMaintenance();
#endif

        /// <summary>
        /// Runs once per Play Mode/player start, before the first scene loads.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void RunStartupMaintenance()
        {
            _startupQueued = true;
            PumpIfIdle();
            ToggleSubs(false);
            ToggleSubs(true);
        }

        public static IReadOnlyList<IMaintenanceModule> Modules
        {
            get
            {
                EnsureModules();
                return _modules;
            }
        }

    }
}
