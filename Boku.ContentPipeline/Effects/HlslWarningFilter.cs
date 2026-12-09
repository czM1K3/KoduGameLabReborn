// PORT: new file (not in the original). MIT license, same as the rest of the port.
//
// The original Kodu shaders rely on HLSL's implicit vector truncation (float4 -> float3 etc.)
// and put semantics on both a struct member and the variable that uses it. fxc reports these as
// X3206 / X3576 for every technique that includes the code, which buried a clean content build
// under ~21,000 warning lines. Both are intended (XNA built the same files the same way), so
// KoduEffectProcessor runs MonoGame's EffectProcessor with a context whose logger drops just
// these two codes and reports how many it dropped as one message per effect. Every other
// warning, and every error, is passed through unchanged.

using System;
using System.Collections.Generic;

using Microsoft.Xna.Framework.Content.Pipeline;
using Microsoft.Xna.Framework.Graphics;

namespace Boku.ContentPipeline.Effects
{
    sealed class HlslWarningFilterLogger : ContentBuildLogger
    {
        static readonly string[] IgnoredCodes = { "X3206", "X3576" };

        readonly ContentBuildLogger inner;
        readonly SortedDictionary<string, int> dropped = new SortedDictionary<string, int>(StringComparer.Ordinal);

        public HlslWarningFilterLogger(ContentBuildLogger inner)
        {
            this.inner = inner;
            LoggerRootDirectory = inner.LoggerRootDirectory;
            LoggerLogLevel = inner.LoggerLogLevel;
        }

        /// <summary>Dropped warnings per code, e.g. "X3206" → 312.</summary>
        public IReadOnlyDictionary<string, int> Dropped => dropped;

        public override void Log(LogLevel level, string message)
        {
            if (level == LogLevel.Warning && message != null)
            {
                foreach (string code in IgnoredCodes)
                {
                    if (message.Contains("warning " + code + ":", StringComparison.Ordinal))
                    {
                        dropped[code] = dropped.TryGetValue(code, out int n) ? n + 1 : 1;
                        return;
                    }
                }
            }
            inner.Log(level, message);
        }
    }

    /// <summary>Forwards everything to the real context, except that the log goes through <see cref="HlslWarningFilterLogger"/>.</summary>
    sealed class HlslWarningFilterContext : ContentProcessorContext
    {
        readonly ContentProcessorContext inner;
        readonly HlslWarningFilterLogger logger;

        public HlslWarningFilterContext(ContentProcessorContext inner)
        {
            this.inner = inner;
            logger = new HlslWarningFilterLogger(inner.Logger);
        }

        public HlslWarningFilterLogger FilterLogger => logger;

        public override string BuildConfiguration => inner.BuildConfiguration;
        public override string IntermediateDirectory => inner.IntermediateDirectory;
        public override ContentBuildLogger Logger => logger;
        public override ContentIdentity SourceIdentity => inner.SourceIdentity;
        public override string OutputDirectory => inner.OutputDirectory;
        public override string OutputFilename => inner.OutputFilename;
        public override OpaqueDataDictionary Parameters => inner.Parameters;
        public override string ProjectDirectory => inner.ProjectDirectory;
        public override TargetPlatform TargetPlatform => inner.TargetPlatform;
        public override GraphicsProfile TargetProfile => inner.TargetProfile;

        public override void AddDependency(string filename) => inner.AddDependency(filename);
        public override void AddOutputFile(string filename) => inner.AddOutputFile(filename);

        public override TOutput BuildAndLoadAsset<TInput, TOutput>(ExternalReference<TInput> sourceAsset, IContentImporter importer, IContentProcessor processor)
            => inner.BuildAndLoadAsset<TInput, TOutput>(sourceAsset, importer, processor);

        public override ExternalReference<TOutput> BuildAsset<TInput, TOutput>(ExternalReference<TInput> sourceAsset, IContentImporter importer, IContentProcessor processor, string assetName)
            => inner.BuildAsset<TInput, TOutput>(sourceAsset, importer, processor, assetName);

        public override TOutput Convert<TInput, TOutput>(TInput input, IContentProcessor processor)
            => inner.Convert<TInput, TOutput>(input, processor);

        // Still abstract in MonoGame 3.8.6.1 although obsolete.
        [Obsolete]
        public override TOutput BuildAndLoadAsset<TInput, TOutput>(ExternalReference<TInput> sourceAsset, string processorName, OpaqueDataDictionary processorParameters, string importerName)
            => inner.BuildAndLoadAsset<TInput, TOutput>(sourceAsset, processorName, processorParameters, importerName);

        [Obsolete]
        public override ExternalReference<TOutput> BuildAsset<TInput, TOutput>(ExternalReference<TInput> sourceAsset, string processorName, OpaqueDataDictionary processorParameters, string importerName, string assetName)
            => inner.BuildAsset<TInput, TOutput>(sourceAsset, processorName, processorParameters, importerName, assetName);

        [Obsolete]
        public override TOutput Convert<TInput, TOutput>(TInput input, string processorName, OpaqueDataDictionary processorParameters)
            => inner.Convert<TInput, TOutput>(input, processorName, processorParameters);
    }
}
