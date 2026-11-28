// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

using System;
using System.IO;

namespace Boku.Platform
{
    /// <summary>
    /// PORT (Phase 5, R9): replaces the Registry MachineGuid / WMI MAC address lookups in Storage4.Init.
    /// The id only has to be stable per machine; it is used in file and folder names so that machines
    /// sharing a network home folder keep separate options and AutoSave stacks.
    /// </summary>
    public interface IMachineIdentity
    {
        /// <summary>A stable, machine-unique string (Windows: MachineGuid). Null or empty if unavailable.</summary>
        string GetMachineId();

        /// <summary>Fallback id: the MAC address of the first enabled adapter, or empty.</summary>
        string GetFirstMacAddress();
    }

    /// <summary>
    /// Used where no OS specific implementation exists: a random GUID that is created once and stored in the user folder.
    /// </summary>
    class FileMachineIdentity : IMachineIdentity
    {
        readonly string path;

        public FileMachineIdentity(string folder)
        {
            path = Path.Combine(folder, "MachineId.txt");
        }

        public string GetMachineId()
        {
            try
            {
                if (File.Exists(path))
                {
                    string id = File.ReadAllText(path).Trim();
                    if (id.Length > 0) { return id; }
                }
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string created = Guid.NewGuid().ToString();
                File.WriteAllText(path, created);
                return created;
            }
            catch (Exception)
            {
                return null;
            }
        }

        public string GetFirstMacAddress() { return string.Empty; }
    }
}
