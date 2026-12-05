using UnityEngine;

namespace AtMycelia
{
    /// <summary>
    /// Relays Unity's application messages to <see cref="ApplicationSignals"/>. The
    /// <see cref="CommonLibManager"/> adds it.
    /// </summary>
    [AddComponentMenu("")]
    public sealed class ApplicationRelay : MonoBehaviour
    {
        private void OnApplicationFocus(bool focus)
        {
            ApplicationSignals.FocusChanged?.Invoke(focus);
        }

        private void OnApplicationPause(bool pause)
        {
            ApplicationSignals.PauseChanged?.Invoke(pause);
        }

        private void OnApplicationQuit()
        {
            ApplicationSignals.Quitting?.Invoke();
        }
    }
}
