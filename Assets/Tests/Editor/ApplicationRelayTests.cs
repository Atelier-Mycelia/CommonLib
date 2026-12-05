using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace AtMycelia.Tests
{
    public class ApplicationRelayTests
    {
        private readonly List<string> _received = new List<string>();
        private GameObject _holder;
        private ApplicationRelay _relay;

        [SetUp]
        public void SetUp()
        {
            _holder = new GameObject("ApplicationRelayTests");
            _relay = _holder.AddComponent<ApplicationRelay>();
            _received.Clear();
            ApplicationSignals.FocusChanged += OnFocusChanged;
            ApplicationSignals.PauseChanged += OnPauseChanged;
            ApplicationSignals.Quitting += OnQuitting;
        }

        [TearDown]
        public void TearDown()
        {
            ApplicationSignals.FocusChanged -= OnFocusChanged;
            ApplicationSignals.PauseChanged -= OnPauseChanged;
            ApplicationSignals.Quitting -= OnQuitting;
            Object.DestroyImmediate(_holder);
        }

        private void OnFocusChanged(bool focus) => _received.Add($"focus {focus}");

        private void OnPauseChanged(bool pause) => _received.Add($"pause {pause}");

        private void OnQuitting() => _received.Add("quit");

        [Test]
        public void ApplicationMessages_RaiseTheirSignals()
        {
            Send("OnApplicationFocus", false);
            Send("OnApplicationPause", true);
            Send("OnApplicationQuit");

            CollectionAssert.AreEqual(new[] { "focus False", "pause True", "quit" }, _received);
        }

        // Unity doesn't send components messages in Edit Mode, so they get called directly
        private void Send(string message, params object[] args)
        {
            typeof(ApplicationRelay).GetMethod(message, BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(_relay, args);
        }
    }
}
