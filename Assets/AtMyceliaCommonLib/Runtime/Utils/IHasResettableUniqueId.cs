namespace AtMycelia
{
    /// <summary>
    /// Opts a component or ScriptableObject into having its unique ID kept unique: in the
    /// editor, a duplicate gets a new ID while the original keeps its own.
    /// <br></br><br></br>
    /// Back both properties with serialized fields of your own, outside any
    /// #if UNITY_EDITOR block. Their setters and <see cref="ForceResetUid"/> can be called
    /// while assets are being imported, so they should only change those fields: no saving
    /// or refreshing the AssetDatabase.
    /// </summary>
    public interface IHasResettableUniqueID : IHasUniqueID
    {
        /// <summary>
        /// GUID of the asset that <see cref="IHasUniqueID.UniqueId"/> was given to. It
        /// getting copied along with the ID is how a duplicate is told apart from its
        /// original. Maintained by the editor; don't assign to it yourself.
        /// </summary>
        string UniqueIdOwnerGuid { get; set; }

        /// <summary>
        /// Replaces the current ID with a new one.
        /// </summary>
        void ForceResetUid();
    }
}
