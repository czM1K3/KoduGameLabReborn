// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

using System;
using System.Management;
using Microsoft.Win32;

namespace Boku.Platform.Windows
{
    /// <summary>Registry MachineGuid and WMI MAC address, moved out of Storage4 (same lookups as the original).</summary>
    class WindowsMachineIdentity : IMachineIdentity
    {
        public string GetMachineId()
        {
            try
            {
                using (RegistryKey regKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey subKey = regKey.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography"))
                {
                    return subKey.GetValue("MachineGuid").ToString();
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        public string GetFirstMacAddress()
        {
            try
            {
                using (ManagementClass mc = new ManagementClass("Win32_NetworkAdapterConfiguration"))
                using (ManagementObjectCollection moc = mc.GetInstances())
                {
                    foreach (ManagementObject mo in moc)
                    {
                        using (mo)
                        {
                            if ((bool)mo["IPEnabled"])
                            {
                                string mac = mo["MacAddress"] as string;
                                if (!string.IsNullOrEmpty(mac))
                                {
                                    return mac.Replace(":", "");
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception)
            {
            }
            return string.Empty;
        }
    }
}
