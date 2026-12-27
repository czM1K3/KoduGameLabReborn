// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

// PORT: new file (not in the original). Linux desktop portals (xdg-desktop-portal) over D-Bus.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Tmds.DBus.Protocol;

namespace Boku.Platform
{
    /// <summary>
    /// PORT (§11): the desktop's own file dialogs, link and file opening through xdg-desktop-portal. Needs no helper
    /// program, and is the only way to reach the player's files from inside the Flatpak sandbox, where a picked file
    /// shows up under /run/user/.../doc/ (the document portal).
    /// The Try* methods return false when the portal could not do the job (not Linux, no session bus, no portal or no
    /// backend for it), so the caller can fall back to something else. A cancelled dialog counts as done.
    /// </summary>
    static class XdgPortal
    {
        const string Service = "org.freedesktop.portal.Desktop";
        const string ObjectPath = "/org/freedesktop/portal/desktop";
        const string FileChooser = "org.freedesktop.portal.FileChooser";
        const string OpenURI = "org.freedesktop.portal.OpenURI";

        /// <summary>For calls that answer at once. Generous because the first one may have to start the portal.</summary>
        static readonly TimeSpan callTimeout = TimeSpan.FromSeconds(30);

        /// <summary>True inside a Flatpak sandbox.</summary>
        public static readonly bool InFlatpak = OperatingSystem.IsLinux() && File.Exists("/.flatpak-info");

        #region File dialogs

        /// <summary>Multi-select open. <paramref name="files"/> is null if cancelled. Blocks until the dialog closes.</summary>
        public static bool TryOpenFiles(string title, List<UnixFileDialogs.Filter> filters, string directory, out string[] files)
        {
            Dictionary<string, VariantValue> options = FileOptions(filters, directory);
            options["multiple"] = true;
            return TryChooseFiles("OpenFile", title, options, out files);
        }

        /// <summary>Save picker, asks before overwriting. <paramref name="file"/> is null if cancelled. Blocks until the dialog closes.</summary>
        public static bool TrySaveFile(string title, List<UnixFileDialogs.Filter> filters, string directory, string defaultFileName, out string file)
        {
            Dictionary<string, VariantValue> options = FileOptions(filters, directory);
            if (!string.IsNullOrEmpty(defaultFileName))
            {
                options["current_name"] = defaultFileName;
            }
            string[] files;
            bool done = TryChooseFiles("SaveFile", title, options, out files);
            file = files == null ? null : files[0];
            return done;
        }

        static bool TryChooseFiles(string method, string title, Dictionary<string, VariantValue> options, out string[] files)
        {
            files = null;
            Dictionary<string, VariantValue> results;
            if (!TryRequest(FileChooser, method, "ssa{sv}", options, (ref MessageWriter w) => w.WriteString(title ?? string.Empty), out results))
            {
                return false;
            }
            VariantValue uris;
            if (results != null && results.TryGetValue("uris", out uris))
            {
                files = uris.GetArray<string>().Select(PathFromUri).Where(p => p != null).ToArray();
                if (files.Length == 0) { files = null; }
            }
            return true;
        }

        static Dictionary<string, VariantValue> FileOptions(List<UnixFileDialogs.Filter> filters, string directory)
        {
            Dictionary<string, VariantValue> options = new Dictionary<string, VariantValue>();
            if (filters.Count > 0)
            {
                // a(sa(us)): name, then (0 = glob, pattern) pairs. Portal globs are case-sensitive.
                options["filters"] = new Array<Struct<string, Array<Struct<uint, string>>>>(filters.Select(f =>
                    Struct.Create(f.Name, new Array<Struct<uint, string>>(
                        f.Patterns.Select(p => Struct.Create(0u, UnixFileDialogs.CaseInsensitiveGlob(p)))))));
            }
            if (directory != null)
            {
                // A byte string: the path with its terminating zero.
                options["current_folder"] = VariantValue.Array(Encoding.UTF8.GetBytes(directory + "\0"));
            }
            return options;
        }

        /// <summary>The path of a file:// URI, or null for anything else.</summary>
        internal static string PathFromUri(string uri)
        {
            const string scheme = "file://";
            if (uri == null || !uri.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
            int slash = uri.IndexOf('/', scheme.Length);   // skips an optional host name
            return slash < 0 ? null : Uri.UnescapeDataString(uri.Substring(slash));
        }

        #endregion

        #region Document portal paths

        /// <summary>
        /// The document id if the path is a single file the document portal lends to the sandbox
        /// (/run/user/1000/doc/ID/name), else null. Only that exact file name can be written there.
        /// </summary>
        internal static string DocumentId(string path)
        {
            string[] parts = (path ?? string.Empty).Split('/');   // "", run, user, UID, doc, ID, name
            int doc = parts.Length > 3 && parts[0].Length == 0 && parts[1] == "run" ? (parts[2] == "user" ? 4 : parts[2] == "flatpak" ? 3 : -1) : -1;
            return doc > 0 && parts.Length == doc + 3 && parts[doc] == "doc" ? parts[doc + 1] : null;
        }

        /// <summary>The path to show to the player: where a file of the document portal really is (or just its name if the portal is too old to tell).</summary>
        public static string DisplayPath(string path)
        {
            string id = DocumentId(path);
            if (id == null)
            {
                return path;
            }
            try
            {
                string host = Task.Run(async () =>
                {
                    using (DBusConnection connection = new DBusConnection(DBusAddress.Session))
                    {
                        await connection.ConnectAsync().AsTask().WaitAsync(callTimeout);
                        return await connection.CallMethodAsync(HostPathsMessage(connection, id), (Message m, object s) =>
                        {
                            Reader reader = m.GetBodyReader();   // a{say}
                            ArrayEnd end = reader.ReadDictionaryStart();
                            while (reader.HasNext(end))
                            {
                                reader.ReadString();
                                return Encoding.UTF8.GetString(reader.ReadArrayOfByte()).TrimEnd('\0');
                            }
                            return null;
                        }).WaitAsync(callTimeout);
                    }
                }).GetAwaiter().GetResult();
                if (!string.IsNullOrEmpty(host)) { return host; }
            }
            catch (Exception e)
            {
                PortLog.Write("Portal GetHostPaths: " + e.Message);
            }
            return Path.GetFileName(path);
        }

        static MessageBuffer HostPathsMessage(DBusConnection connection, string id)
        {
            using (MessageWriter writer = connection.GetMessageWriter())
            {
                writer.WriteMethodCallHeader("org.freedesktop.portal.Documents", "/org/freedesktop/portal/documents",
                    "org.freedesktop.portal.Documents", "GetHostPaths", "as");
                writer.WriteArray(new[] { id });
                return writer.CreateMessage();
            }
        }

        #endregion

        #region Opening links and files

        /// <summary>Opens a web link in the player's browser. May show a dialog to choose one, and waits for it.</summary>
        public static bool TryOpenUri(string uri)
        {
            return TryRequest(OpenURI, "OpenURI", "ssa{sv}", new Dictionary<string, VariantValue>(),
                (ref MessageWriter w) => w.WriteString(uri), out _);
        }

        /// <summary>Opens a file (read-only) in the player's program for its type. May show a dialog to choose one, and waits for it.</summary>
        public static bool TryOpenFile(string path)
        {
            try
            {
                using (FileStream file = File.OpenRead(path))
                {
                    // Not "using": the message takes over the handle and closes it once sent.
                    var handle = file.SafeFileHandle;
                    return TryRequest(OpenURI, "OpenFile", "sha{sv}", new Dictionary<string, VariantValue>(),
                        (ref MessageWriter w) => w.WriteHandle(handle), out _);
                }
            }
            catch (IOException e)
            {
                PortLog.Write("Portal OpenFile: " + e.Message);
                return false;
            }
        }

        #endregion

        #region Requests

        delegate void WriteArgument(ref MessageWriter writer);

        /// <summary>
        /// Calls a portal method of the form (parent window, one argument, options) and waits for its answer.
        /// False if the portal is not available; results is null when the player cancelled.
        /// Response codes: 0 = done, 1 = cancelled, 2 = ended in some other way. For a dialog that can mean its window was
        /// closed, so it counts as cancelled; for opening something it means that it did not open.
        /// </summary>
        static bool TryRequest(string iface, string method, string signature, Dictionary<string, VariantValue> options,
            WriteArgument writeArgument, out Dictionary<string, VariantValue> results)
        {
            results = null;
            if (!OperatingSystem.IsLinux() || string.IsNullOrEmpty(DBusAddress.Session))
            {
                return false;
            }
            try
            {
                var answer = Task.Run(() => RequestAsync(iface, method, signature, options, writeArgument)).GetAwaiter().GetResult();
                results = answer.Code == 0 ? answer.Results : null;
                return answer.Code < 2 || iface == FileChooser;
            }
            catch (Exception e)
            {
                PortLog.Write("Portal " + method + " failed: " + e.Message);
                return false;
            }
        }

        static async Task<(uint Code, Dictionary<string, VariantValue> Results)> RequestAsync(string iface, string method, string signature,
            Dictionary<string, VariantValue> options, WriteArgument writeArgument)
        {
            using (DBusConnection connection = new DBusConnection(DBusAddress.Session))
            {
                await connection.ConnectAsync().AsTask().WaitAsync(callTimeout);

                // Starts the portal if it isn't running, and fails if it has no backend for this interface.
                uint version = await connection.CallMethodAsync(VersionMessage(connection, iface),
                    (Message m, object s) => m.GetBodyReader().ReadVariantValue().GetUInt32()).WaitAsync(callTimeout);

                // The answer is a signal on a request object whose path is known beforehand, so it can't be missed.
                string token = "kodu" + Guid.NewGuid().ToString("N");
                options["handle_token"] = token;

                var response = new TaskCompletionSource<(uint Code, Dictionary<string, VariantValue> Results)>(TaskCreationOptions.RunContinuationsAsynchronously);
                using (await connection.WatchSignalAsync(Service, RequestPath(connection.UniqueName, token), "org.freedesktop.portal.Request", "Response",
                    (Message m, object s) =>
                    {
                        Reader reader = m.GetBodyReader();
                        return (reader.ReadUInt32(), reader.ReadDictionaryOfStringToVariantValue());
                    },
                    (Notification<(uint, Dictionary<string, VariantValue>)> n) =>
                    {
                        // Also ends the wait if the portal or the bus goes away while the dialog is open.
                        if (n.HasValue) { response.TrySetResult(n.Value); }
                        else { response.TrySetException(new IOException("the portal went away", n.Exception)); }
                    },
                    ObserverFlags.EmitAll, false, null))
                {
                    await connection.CallMethodAsync(RequestMessage(connection, iface, method, signature, options, writeArgument)).WaitAsync(callTimeout);
                    var answer = await response.Task;
                    PortLog.Write("Portal " + method + " (version " + version + "): response " + answer.Code);
                    return answer;
                }
            }
        }

        /// <summary>":1.42" + token → the path of the request object the portal will create.</summary>
        internal static string RequestPath(string uniqueName, string token)
        {
            return ObjectPath + "/request/" + uniqueName.TrimStart(':').Replace('.', '_') + "/" + token;
        }

        static MessageBuffer VersionMessage(DBusConnection connection, string iface)
        {
            using (MessageWriter writer = connection.GetMessageWriter())
            {
                writer.WriteMethodCallHeader(Service, ObjectPath, "org.freedesktop.DBus.Properties", "Get", "ss");
                writer.WriteString(iface);
                writer.WriteString("version");
                return writer.CreateMessage();
            }
        }

        static MessageBuffer RequestMessage(DBusConnection connection, string iface, string method, string signature,
            Dictionary<string, VariantValue> options, WriteArgument writeArgument)
        {
            MessageWriter writer = connection.GetMessageWriter();
            try
            {
                writer.WriteMethodCallHeader(Service, ObjectPath, iface, method, signature);
                // No parent window: SDL2 can't export a Wayland surface handle for it.
                writer.WriteString(string.Empty);
                writeArgument(ref writer);
                writer.WriteDictionary(options);
                return writer.CreateMessage();
            }
            finally
            {
                writer.Dispose();
            }
        }

        #endregion
    }
}
