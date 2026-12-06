using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace AtMycelia
{
    /// <summary>
    /// Runs one phase of one module a step at a time. We step it ourselves rather than
    /// use StartCoroutine, since this has to work in edit mode too, and a module that
    /// throws must not stall the ones after it.
    /// </summary>
    internal sealed class ModuleRoutine
    {//
        internal ModuleRoutine(IMaintenanceModule module, bool startup)
        {
            _module = module;
            _phaseName = startup ?
            "RunStartup" :
            "RunSceneMaintenance";

            try
            {
                // The try covers implementations that aren't iterators, which can throw
                // before returning anything
                IEnumerator routine = startup
                    ? module.RunStartup()
                    : module.RunSceneMaintenance();
                if (routine != null)
                {
                    _stack.Push(routine);
                }
            }
            catch (Exception excep)
            {
                LogFailure(excep);
            }
        }

        private readonly IMaintenanceModule _module;
        private readonly string _phaseName;

        private readonly Stack<IEnumerator> _stack = new Stack<IEnumerator>();

        /// <summary>
        /// Advances the routine (and anything nested in it) as far as it can go this
        /// frame. Returns true when it's done (or faulted), false when it's waiting.
        /// </summary>
        internal bool Step()
        {
            try
            {
                if (_toWaitOn != null)
                {
                    if (StillWaitingOn(_toWaitOn))
                    {
                        return false;
                    }

                    _toWaitOn = null;
                }

                while (_stack.Count > 0)
                {
                    IEnumerator top = _stack.Peek();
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
                        if (StillWaitingOn(yielded))
                        {
                            _toWaitOn = yielded;
                            return false;
                        }

                        continue;
                    }

                    string logMessage = $"[MaintenanceRunner] {_module.GetType().FullName} yielded unsupported " +
                        $"{yielded.GetType().Name}; treating it as a one-frame wait.";
                    Debug.LogWarning(logMessage);
                    return false;
                }

                return true;
            }
            catch (Exception excep)
            {
                LogFailure(excep);
                _stack.Clear();
                return true;
            }
        }

        private object _toWaitOn;

        private static bool StillWaitingOn(object yielded)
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

        private void LogFailure(Exception excep)
        {
            var modType = _module.GetType();
            string logMessage = $"[MaintenanceRunner] {modType.FullName}.{_phaseName} failed: {excep}";
            Debug.LogError(logMessage);
        }

    }
}
