using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AtMycelia.Tests
{
    /// <summary>
    /// Covers MaintenanceRunner's ordering, multi-frame handling, coalescing and fault
    /// isolation. Frames are simulated by calling MaintenanceRunner.Tick() directly.
    /// </summary>
    public class MaintenanceRunnerTests
    {
        [SetUp]
        public void SetUp()
        {
            _log = new List<string>();
        }

        [TearDown]
        public void TearDown()
        {
            // Drops our fake modules, state and any per-frame ticking, so the real
            // runner goes back to discovering real modules.
            MaintenanceRunner.ResetForTesting();
        }

        [Test]
        public void NonYieldingModules_RunInPriorityOrder_WithinTheCallingFrame()
        {
            var late = new ScriptedModule("late", 5, _log);
            var early = new ScriptedModule("early", -5, _log);
            var middle = new ScriptedModule("middle", 0, _log);
            MaintenanceRunner.SetModulesForTesting(new IMaintenanceModule[] { late, early, middle });

            MaintenanceRunner.RunSceneMaintenance();

            CollectionAssert.AreEqual(new[] { "early:scene", "middle:scene", "late:scene" }, _log);
            Assert.IsFalse(MaintenanceRunner.IsRunning);
        }

        [Test]
        public void NestedRoutine_ThatNeverYields_DoesNotDelayLaterModules()
        {
            var first = new ScriptedModule("first", 0, _log)
            {
                SceneScript = () => Immediate(_log, "first:script")
            };
            var second = new ScriptedModule("second", 1, _log);
            MaintenanceRunner.SetModulesForTesting(new IMaintenanceModule[] { first, second });

            MaintenanceRunner.RunSceneMaintenance();

            CollectionAssert.AreEqual(new[] { "first:scene", "first:script", "second:scene" }, _log);
            Assert.IsFalse(MaintenanceRunner.IsRunning);
        }

        [Test]
        public void YieldingModule_HoldsLaterModulesUntilItFinishes_ButEarlierOnesRanAlready()
        {
            var before = new ScriptedModule("before", -1, _log);
            var slow = new ScriptedModule("slow", 0, _log)
            {
                SceneScript = () => YieldOneFrame(_log, "slow:begin", "slow:end")
            };
            var after = new ScriptedModule("after", 1, _log);
            MaintenanceRunner.SetModulesForTesting(new IMaintenanceModule[] { after, slow, before });

            MaintenanceRunner.RunSceneMaintenance();

            CollectionAssert.AreEqual(new[] { "before:scene", "slow:scene", "slow:begin" }, _log);
            Assert.IsTrue(MaintenanceRunner.IsRunning);

            MaintenanceRunner.Tick();

            CollectionAssert.AreEqual(new[]
            {
                "before:scene", "slow:scene", "slow:begin", "slow:end", "after:scene"
            }, _log);
            Assert.IsFalse(MaintenanceRunner.IsRunning);
        }

        [Test]
        public void CustomYieldInstruction_HoldsTheRunnerUntilItsConditionIsMet()
        {
            bool ready = false;
            var waiter = new ScriptedModule("waiter", 0, _log)
            {
                SceneScript = () => WaitThenLog(() => ready, _log, "waiter:resumed")
            };
            var after = new ScriptedModule("after", 1, _log);
            MaintenanceRunner.SetModulesForTesting(new IMaintenanceModule[] { waiter, after });

            MaintenanceRunner.RunSceneMaintenance();
            MaintenanceRunner.Tick();
            MaintenanceRunner.Tick();

            CollectionAssert.AreEqual(new[] { "waiter:scene" }, _log);
            Assert.IsTrue(MaintenanceRunner.IsRunning);

            ready = true;
            MaintenanceRunner.Tick();

            CollectionAssert.AreEqual(new[] { "waiter:scene", "waiter:resumed", "after:scene" }, _log);
            Assert.IsFalse(MaintenanceRunner.IsRunning);
        }

        [Test]
        public void NestedEnumerators_AreFollowedToCompletion()
        {
            var nester = new ScriptedModule("nester", 0, _log)
            {
                SceneScript = () => Outer(_log)
            };
            MaintenanceRunner.SetModulesForTesting(new IMaintenanceModule[] { nester });

            MaintenanceRunner.RunSceneMaintenance();
            CollectionAssert.AreEqual(new[] { "nester:scene", "outer:1", "inner:1" }, _log);

            MaintenanceRunner.Tick();
            CollectionAssert.AreEqual(new[]
            {
                "nester:scene", "outer:1", "inner:1", "inner:2", "outer:2"
            }, _log);
            Assert.IsFalse(MaintenanceRunner.IsRunning);
        }

        [Test]
        public void TriggersDuringARun_CoalesceIntoOneFollowUp_AndDoNotSpeedUpTheRun()
        {
            var slow = new ScriptedModule("slow", 0, _log)
            {
                SceneScript = () => YieldOneFrame(_log, "slow:begin", "slow:end")
            };
            MaintenanceRunner.SetModulesForTesting(new IMaintenanceModule[] { slow });

            MaintenanceRunner.RunSceneMaintenance();
            MaintenanceRunner.RunSceneMaintenance();
            MaintenanceRunner.RunSceneMaintenance();
            MaintenanceRunner.RunSceneMaintenance();

            // Extra triggers must not step the waiting routine ahead of the next frame
            CollectionAssert.AreEqual(new[] { "slow:scene", "slow:begin" }, _log);

            int safety = 20;
            while (MaintenanceRunner.IsRunning && safety-- > 0)
            {
                MaintenanceRunner.Tick();
            }

            Assert.IsFalse(MaintenanceRunner.IsRunning, "Runner never went idle");
            CollectionAssert.AreEqual(new[]
            {
                "slow:scene", "slow:begin", "slow:end",
                "slow:scene", "slow:begin", "slow:end"
            }, _log);
        }

        [Test]
        public void StartupPhase_RunsStartupMethods_NotSceneOnes()
        {
            var module = new ScriptedModule("mod", 0, _log)
            {
                StartupScript = () => Immediate(_log, "mod:startupScript"),
                SceneScript = () => Immediate(_log, "mod:sceneScript")
            };
            MaintenanceRunner.SetModulesForTesting(new IMaintenanceModule[] { module });

            MaintenanceRunner.RunStartupMaintenance();

            CollectionAssert.AreEqual(new[] { "mod:startup", "mod:startupScript" }, _log);
        }

        [Test]
        public void ModuleThatThrowsBeforeYielding_IsLogged_AndLaterModulesStillRun()
        {
            var faulty = new ScriptedModule("faulty", 0, _log) { ThrowInScene = true };
            var healthy = new ScriptedModule("healthy", 1, _log);
            MaintenanceRunner.SetModulesForTesting(new IMaintenanceModule[] { faulty, healthy });
            LogAssert.Expect(LogType.Error, new Regex(@"\[MaintenanceRunner\].*RunSceneMaintenance failed"));

            MaintenanceRunner.RunSceneMaintenance();

            CollectionAssert.AreEqual(new[] { "faulty:scene", "healthy:scene" }, _log);
            Assert.IsFalse(MaintenanceRunner.IsRunning);
        }

        [Test]
        public void ModuleThatThrowsAfterYielding_IsLogged_AndLaterModulesStillRun()
        {
            var faulty = new ScriptedModule("faulty", 0, _log)
            {
                SceneScript = () => ThrowAfterOneFrame(_log)
            };
            var healthy = new ScriptedModule("healthy", 1, _log);
            MaintenanceRunner.SetModulesForTesting(new IMaintenanceModule[] { faulty, healthy });
            LogAssert.Expect(LogType.Error, new Regex(@"\[MaintenanceRunner\].*RunSceneMaintenance failed"));

            MaintenanceRunner.RunSceneMaintenance();
            MaintenanceRunner.Tick();

            CollectionAssert.AreEqual(new[] { "faulty:scene", "faulty:begin", "healthy:scene" }, _log);
            Assert.IsFalse(MaintenanceRunner.IsRunning);
        }

        [Test]
        public void NullRoutine_IsTreatedAsNothingToDo()
        {
            var empty = new NonIteratorModule(0, () => null);
            var after = new ScriptedModule("after", 1, _log);
            MaintenanceRunner.SetModulesForTesting(new IMaintenanceModule[] { empty, after });

            MaintenanceRunner.RunSceneMaintenance();

            CollectionAssert.AreEqual(new[] { "after:scene" }, _log);
            Assert.IsFalse(MaintenanceRunner.IsRunning);
        }

        [Test]
        public void ModuleThatThrowsWhenCalled_IsLogged_AndLaterModulesStillRun()
        {
            var faulty = new NonIteratorModule(0, () => throw new InvalidOperationException("Boom"));
            var healthy = new ScriptedModule("healthy", 1, _log);
            MaintenanceRunner.SetModulesForTesting(new IMaintenanceModule[] { faulty, healthy });
            LogAssert.Expect(LogType.Error, new Regex(@"\[MaintenanceRunner\].*RunSceneMaintenance failed"));

            MaintenanceRunner.RunSceneMaintenance();

            CollectionAssert.AreEqual(new[] { "healthy:scene" }, _log);
            Assert.IsFalse(MaintenanceRunner.IsRunning);
        }

        [Test]
        public void UnsupportedYield_WarnsAndCountsAsOneFrame()
        {
            var odd = new ScriptedModule("odd", 0, _log)
            {
                SceneScript = () => YieldUnsupported(_log)
            };
            MaintenanceRunner.SetModulesForTesting(new IMaintenanceModule[] { odd });
            LogAssert.Expect(LogType.Warning, new Regex(@"\[MaintenanceRunner\].*unsupported"));

            MaintenanceRunner.RunSceneMaintenance();
            Assert.IsTrue(MaintenanceRunner.IsRunning);

            MaintenanceRunner.Tick();

            CollectionAssert.AreEqual(new[] { "odd:scene", "odd:after" }, _log);
            Assert.IsFalse(MaintenanceRunner.IsRunning);
        }

        [Test]
        public void Completed_FiresOnce_OnlyAfterTheLastModuleFinishes()
        {
            int completedCount = 0;
            MaintenanceRunner.SetModulesForTesting(new IMaintenanceModule[]
            {
                new ScriptedModule("slow", 0, _log)
                {
                    SceneScript = () => YieldOneFrame(_log, "slow:begin", "slow:end")
                }
            });
            MaintenanceRunner.Completed += () => completedCount++;

            MaintenanceRunner.RunSceneMaintenance();
            Assert.AreEqual(0, completedCount, "Fired while a module was still waiting");

            MaintenanceRunner.Tick();
            Assert.AreEqual(1, completedCount);

            MaintenanceRunner.Tick();
            Assert.AreEqual(1, completedCount, "Fired again without any new work");
        }

        [Test]
        public void WaitUntilIdle_KeepsYieldingWhileRunning_ThenFinishes()
        {
            MaintenanceRunner.SetModulesForTesting(new IMaintenanceModule[]
            {
                new ScriptedModule("slow", 0, _log)
                {
                    SceneScript = () => YieldOneFrame(_log, "slow:begin", "slow:end")
                }
            });
            MaintenanceRunner.RunSceneMaintenance();

            var waiting = MaintenanceRunner.WaitUntilIdle();

            Assert.IsTrue(waiting.MoveNext(), "Should still be waiting");
            MaintenanceRunner.Tick();
            Assert.IsFalse(waiting.MoveNext(), "Should have finished once idle");
        }

        [Test]
        public void Modules_AreDiscoveredOnFirstAccess_WithoutAPriorRun()
        {
            MaintenanceRunner.ResetForTesting();

            var modules = MaintenanceRunner.Modules;

            Assert.IsNotNull(modules);
            Assert.IsTrue(modules.Count > 0);
            Assert.IsTrue(ContainsType<CoreStartupMaintenance>(modules));
        }

        private static bool ContainsType<T>(IReadOnlyList<IMaintenanceModule> modules)
        {
            foreach (var module in modules)
            {
                if (module is T)
                {
                    return true;
                }
            }

            return false;
        }

        #region Scripted routines

        private static IEnumerator Immediate(List<string> log, string entry)
        {
            log.Add(entry);
            yield break;
        }

        private static IEnumerator YieldOneFrame(List<string> log, string begin, string end)
        {
            log.Add(begin);
            yield return null;
            log.Add(end);
        }

        private static IEnumerator WaitThenLog(Func<bool> condition, List<string> log, string entry)
        {
            yield return new WaitUntil(condition);
            log.Add(entry);
        }

        private static IEnumerator Outer(List<string> log)
        {
            log.Add("outer:1");
            yield return Inner(log);
            log.Add("outer:2");
        }

        private static IEnumerator Inner(List<string> log)
        {
            log.Add("inner:1");
            yield return null;
            log.Add("inner:2");
        }

        private static IEnumerator ThrowAfterOneFrame(List<string> log)
        {
            log.Add("faulty:begin");
            yield return null;
            throw new InvalidOperationException("Boom");
        }

        private static IEnumerator YieldUnsupported(List<string> log)
        {
            yield return new WaitForSeconds(0f);
            log.Add("odd:after");
        }

        #endregion

        /// <summary>
        /// A module whose behavior each test scripts. It deliberately has no public
        /// parameterless constructor, so the runner's real discovery never picks it up.
        /// </summary>
        private sealed class ScriptedModule : IMaintenanceModule
        {
            public ScriptedModule(string name, int priority, List<string> log)
            {
                _name = name;
                Priority = priority;
                _log = log;
            }

            public int Priority { get; }
            public bool ThrowInScene { get; set; }
            public Func<IEnumerator> StartupScript { get; set; }
            public Func<IEnumerator> SceneScript { get; set; }

            public IEnumerator RunStartup()
            {
                _log.Add($"{_name}:startup");
                var script = StartupScript?.Invoke();
                if (script != null)
                {
                    yield return script;
                }
            }

            public IEnumerator RunSceneMaintenance()
            {
                _log.Add($"{_name}:scene");
                if (ThrowInScene)
                {
                    throw new InvalidOperationException("Boom");
                }

                var script = SceneScript?.Invoke();
                if (script != null)
                {
                    yield return script;
                }
            }

            private readonly string _name;
            private readonly List<string> _log;
        }

        /// <summary>
        /// A module whose phases are plain methods rather than iterators, so they can
        /// return null or throw at call time.
        /// </summary>
        private sealed class NonIteratorModule : IMaintenanceModule
        {
            public NonIteratorModule(int priority, Func<IEnumerator> phase)
            {
                Priority = priority;
                _phase = phase;
            }

            public int Priority { get; }
            public IEnumerator RunStartup() => _phase();
            public IEnumerator RunSceneMaintenance() => _phase();

            private readonly Func<IEnumerator> _phase;
        }

        private List<string> _log;
    }
}
