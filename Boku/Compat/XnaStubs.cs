// PORT: XNA-only namespaces that MonoGame does not provide. Stubs only exist so the original
// `using` directives keep compiling. Nothing here has behavior.
// (Original XNA Storage/GamerServices code paths were Xbox-only; the PC path uses plain files via Storage4.)

namespace Microsoft.Xna.Framework.Storage
{
    // PORT: empty - Common/Storage.cs bodies are inside `#if END_OF__THE_WORLD`. Kept on purpose: about 415
    // copied files say `using Microsoft.Xna.Framework.Storage;`, and removing those lines would only make
    // every file differ from the original.
    internal static class StorageNamespaceAnchor { }
}
