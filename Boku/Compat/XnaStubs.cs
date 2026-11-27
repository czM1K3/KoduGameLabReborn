// PORT: XNA-only namespaces that MonoGame does not provide. Stubs only exist so the original
// `using` directives and the few type references keep compiling. Nothing here has behavior.
// (Original XNA Storage/GamerServices code paths were Xbox-only; the PC path uses plain files via Storage4.)

namespace Microsoft.Xna.Framework.Storage
{
    // PORT: empty - Common/Storage.cs bodies are inside `#if END_OF__THE_WORLD`.
    internal static class StorageNamespaceAnchor { }
}

namespace Microsoft.Xna.Framework.Net
{
    // PORT: only used by Strings.GetNetworkSessionEndReason (dead UI string lookup).
    public enum NetworkSessionEndReason
    {
        ClientSignedOut,
        Disconnected,
        HostEndedSession,
        RemovedByHost,
    }
}
