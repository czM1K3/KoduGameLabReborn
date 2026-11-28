// Usage: CabCheck <file.cab> <destination folder>
// Expands the cabinet with the Cab.Decompressor used by LevelPackage and lists what was written.
using System;
using System.IO;

class LoggingDecompressor : Cab.Decompressor
{
    public override bool QueryExpandFile(ref string filepath, ref string filename)
    {
        Console.WriteLine("  expand: path=" + filepath + " file=" + filename);
        return true;
    }
}

static class Program
{
    static int Main(string[] args)
    {
        if (args.Length != 2)
        {
            Console.WriteLine("Usage: CabCheck <file.cab> <destination folder>");
            return 2;
        }
        Console.WriteLine("64-bit process: " + Environment.Is64BitProcess);
        LoggingDecompressor d = new LoggingDecompressor();
        d.Create();
        try { d.Expand(args[1], args[0]); }
        finally { d.Destroy(); }
        foreach (string f in Directory.GetFiles(args[1], "*", SearchOption.AllDirectories))
        {
            Console.WriteLine("  wrote " + f + " (" + new FileInfo(f).Length + " bytes)");
        }
        return 0;
    }
}
