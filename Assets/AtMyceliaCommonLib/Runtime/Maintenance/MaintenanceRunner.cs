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
    /// Each module's phase is a coroutine, which may span multiple frames. The runner
    /// waits for it to finish before starting the next module, and
    /// coalesces triggers that arrive mid-run into one follow-up run. Check IsRunning,
    /// Completed or WaitUntilIdle() to know when maintenance is done. Since startup
    /// maintenance can't hold up the first scene load, multi-frame startup work may still
    /// be running when the first scene's Awake/Start fire.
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

        private static void ToggleSubs(bool wantsSubsActive)
        {
            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            // ^To prevent double-subs

            if (wantsSubsActive)
            {
                SceneManager.activeSceneChanged += OnActiveSceneChanged;
            }

            ToggleEditorSubs(wantsSubsActive);
        }

        private static void ToggleEditorSubs(bool wantsSubsActive)
        {
            #if UNITY_EDITOR
            AssemblyReloadEvents.afterAssemblyReload -= RunSceneMaintenance;
            EditorSceneManager.sceneOpened -= OnSceneOpened;
            EditorApplication.delayCall -= RunSceneMaintenance;

            if (wantsSubsActive)
            {
                AssemblyReloadEvents.afterAssemblyReload += RunSceneMaintenance;
                EditorSceneManager.sceneOpened += OnSceneOpened;
                EditorApplication.delayCall += RunSceneMaintenance;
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
            if (_runningRoutine == null)
            {
                Pump();
            }
        }

        private static IEnumerator _runningRoutine;

        /// <summary>
        /// Advances the current run (starting one if need be) until it's done or has to
        /// wait for a later frame.
        /// </summary>
        private static void Pump()
        {
            // The first check covers being called back into from within a module
            if (_pumping || !IsRunning)
            {
                return;
            }

            _pumping = true;
            bool waiting = false;
            try
            {
                if (_runningRoutine == null)
                {
                    _runningRoutine = RunQueuedPhases();
                }

                waiting = _runningRoutine.MoveNext();
            }
            finally
            {
                _pumping = false;
                if (!waiting)
                {
                    _runningRoutine = null; // Done (or broken); either way, it can't be resumed
                }
            }

            UpdateTicking();
            if (!IsRunning)
            {
                RaiseCompleted();
            }
        }

        /// <summary>
        /// Runs every queued phase, one module at a time. Only yields while the current
        /// module is waiting, so modules that don't yield finish in the calling frame.
        /// </summary>
        private static IEnumerator RunQueuedPhases()
        {
            while (_startupQueued || _sceneQueued)
            {
                bool startup = _startupQueued; // Startup goes first
                if (startup)
                {
                    _startupQueued = false;
                }
                else
                {
                    _sceneQueued = false;
                }

                foreach (IMaintenanceModule moduleEl in Modules)
                {
                    var routine = new ModuleRoutine(moduleEl, startup);
                    bool routineFinished = routine.Step();
                    while (!routineFinished)
                    {
                        yield return null;
                        // Yielding here lets the module's own multi-frame work run
                        // before we start the next module.
                        
                        routineFinished = routine.Step();
                        
                    }
                }
            }
        }

        private static void UpdateTicking()
        {
#if UNITY_EDITOR
            EditorApplication.update -= Tick;
            if (IsRunning)
            {
                EditorApplication.update += Tick;
            }
#else
            MaintenanceDriver.SetActive(IsRunning);
#endif
        }

        /// <summary>
        /// Called every frame (by EditorApplication.update in the editor, MaintenanceDriver
        /// in player builds) while multi-frame work is in progress.
        /// </summary>
        internal static void Tick()
        {
            Pump();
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
        /// Raised whenever the runner goes idle (nothing running or queued) after doing work.
        /// </summary>
        public static event Action Completed = delegate {};

        /// <summary>
        /// Yields until the runner is idle. Don't use this from inside a module's own
        /// phase; the runner can't go idle until that phase finishes.
        /// </summary>
        public static IEnumerator WaitUntilIdle()
        {
            while (IsRunning)
            {
                yield return null;
            }
        }

        /// <summary>
        /// True while any maintenance phase is running or queued (i.e., some module's
        /// multi-frame work hasn't finished yet).
        /// </summary>
        public static bool IsRunning => _runningRoutine != null || _startupQueued || _sceneQueued;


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
            _runningRoutine = null;
            _pumping = false;
            _startupQueued = false;
            _sceneQueued = false;
            _modules = null;
            Completed = delegate { };
            UpdateTicking();
        }

        

        
        private static bool _pumping;
        private static bool _startupQueued;
        private static bool _sceneQueued;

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
