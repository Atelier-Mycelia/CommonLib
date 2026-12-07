using UnityObj = UnityEngine.Object;

namespace AtMycelia
{
    /// <summary>
    /// Null checks for references that may hold Unity objects without being typed as one
    /// (an interface, or object). Those compare with C#'s own ==, which doesn't know about
    /// destroyed Unity objects: a destroyed component still exists as a C# object (a
    /// "fake null"), so `thing != null` is true for it, as are `is` and `as`. The same goes
    /// for ?., ?? and ??=, even on Unity-typed references. These ask Unity whenever it's a
    /// Unity object.
    /// </summary>
    public static class UnityNull
    {
        /// <summary>
        /// True if there's nothing there, or it's a Unity object that has been destroyed.
        /// </summary>
        public static bool IsNullOrDestroyed(object toCheck)
        {
            if (toCheck is UnityObj unityObj)
            {
                return unityObj == null; // Unity's check, which sees destroyed objects as null
            }

            return toCheck == null;
        }

        /// <summary>
        /// True if there's something there that isn't a destroyed Unity object.
        /// </summary>
        public static bool IsAlive(object toCheck)
        {
            return !IsNullOrDestroyed(toCheck);
        }
    }
}
