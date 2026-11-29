// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

using System;
using System.IO;

using Microsoft.Xna.Framework.Content;

namespace Boku.Platform
{
    /// <summary>
    /// PORT (Linux/macOS, §7 item 3): asset names in the code ("Content\Textures\UI2D\AButtonWhite") don't
    /// always match the casing of the built .xnb files, which only matters on a case-sensitive file system.
    /// Off Windows this resolves the .xnb path case-insensitively before opening it; MonoGame already turns
    /// '\' into '/'. On Windows it is the stock ContentManager.
    /// </summary>
    public class KoduContentManager : ContentManager
    {
        public KoduContentManager(IServiceProvider services, string rootDirectory)
            : base(services, rootDirectory)
        {
        }

        protected override Stream OpenStream(string assetName)
        {
            if (PlatformPath.NeedsFixup)
            {
                string relative = Path.Combine(PlatformPath.Native(RootDirectory) ?? string.Empty, PlatformPath.Native(assetName)) + ".xnb";
                string full = Path.IsPathRooted(relative) ? relative : Path.Combine(AppContext.BaseDirectory, relative);
                string resolved = PlatformPath.Resolve(full);
                if (File.Exists(resolved))
                {
                    return File.OpenRead(resolved);
                }
            }
            return base.OpenStream(assetName);
        }
    }
}
