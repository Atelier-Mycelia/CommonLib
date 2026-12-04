using UnityEngine;

namespace AtMycelia
{
    /// <summary>
    /// Relays Unity's update messages to <see cref="TickSignals"/>, so one component serves
    /// every subscriber. The <see cref="CommonLibManager"/> adds it.
    /// </summary>
    [AddComponentMenu("")]
    public sealed class Ticker : MonoBehaviour
    {
        private void Update()
        {
            TickSignals.Updated?.Invoke();
        }

        private void FixedUpdate()
        {
            TickSignals.FixedUpdated?.Invoke();
        }

        private void LateUpdate()
        {
            TickSignals.LateUpdated?.Invoke();
        }
    }
}
