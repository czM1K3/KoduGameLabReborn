namespace Cab;

using System.Runtime.InteropServices;

public static class Win32
{
    [DllImport("kernel32.dll")]
    public static extern bool FileTimeToDosDateTime(
        [In] ref System.Runtime.InteropServices.ComTypes.FILETIME lpFileTime,
        out ushort lpFatDate,
        out ushort lpFatTime);
}