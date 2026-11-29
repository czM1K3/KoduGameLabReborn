// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

//#define IMPORT_DEBUG

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.IO;
using System.IO.Compression;
using System.Xml.Serialization;

// PORT (R7): DotNetZip (Ionic.Zip) replaced by System.IO.Compression.ZipArchive for reading .Kodu2 packages.
using System.IO.Packaging;

using Microsoft.Xna.Framework.Graphics;

using Boku.Audio;
using BokuShared;

namespace Boku.Common
{
    /// <summary>
    /// Manages the process of importing and exporting Kodu levels.
    /// </summary>
    public class LevelPackage
    {
        static string LevelFolder = "Level";
        static string StuffFolder = "Stuff";
        static string TerrainFolder = "Terrain";
        static string ThumbnailFolder = "Thumbnail";

        static string DownloadsFolder = "Downloads";
        static string HeightMapsFolder = "TerrainHeightMaps";

        static public string importsPath;

        static string exportsPath;

        static public string ExportsPath
        {
            get { return exportsPath; }
        }

        /// <summary>
        /// Creates working folders if necessary. If a kodu package was given on the command line,
        /// the file will be copied to the imports folder.
        /// </summary>
        /// <param name="cmdLine"></param>
        /// <returns>true on success</returns>
        public static bool Initialize(CmdLine cmdLine)
        {
            string localSpacePath = Storage4.UserLocation;

            // Store the paths of our import/export working folders.
            importsPath = "Imports";

            // Put the exported levels in an easier to find directory.
            exportsPath = "Exports";

            // If we can get to the user location, make sure the full path is created.
            if (!Storage4.DirExists("", StorageSource.UserSpace))
            {
                Storage4.CreateDirectory("");
            }

            // Verify we can get to the user location.  If this fails it means the
            // above code wasn't able to write to the user location.
            if (!Storage4.DirExists("", StorageSource.UserSpace))
            {
                // User path is not found.  Fail.
                Boku.Platform.MessageBox.Show(
                    "The user's Save Folder cannot be accessed : " + Storage4.UserLocation
                    + "\nPlease run the Configuration tool and change to a valid location.", 
                    "Kodu : Save Folder Error",
                    Boku.Platform.MessageBoxButtons.OK,
                    Boku.Platform.MessageBoxIcon.Asterisk);

                return false;
            }

            // Create our working folders if necessary.
            if (!Storage4.DirExists(importsPath, StorageSource.UserSpace))
            {
                Storage4.CreateDirectory(importsPath);
            }
            if (!Storage4.DirExists(exportsPath, StorageSource.UserSpace))
            {
                Storage4.CreateDirectory(exportsPath);
            }

            // If an import was specified on the command line, copy it to our imports folder.
            string srcName = cmdLine.GetString("Import", null);

            // HACK HACK : If srcName is null, check for a Kodu2 file as an arg.
            // This is because the file association which prepends the /Import flag 
            // is only working for .kodu and not .kodu2.
            if (srcName == null)
            {
                foreach (string str in cmdLine.MultiLine)
                {
                    if (str.EndsWith(".kodu2", StringComparison.InvariantCultureIgnoreCase))
                    {
                        srcName = str;
                        break;
                    }
                }
            }


            if (!String.IsNullOrEmpty(srcName) && File.Exists(srcName))
            {
                string dstFilename = Path.Combine(Storage4.UserLocation, "Imports", Path.GetFileName(srcName));
                try
                {
                    File.Copy(srcName, dstFilename);
                }
                catch { }
            }
            return true;
        }

        /// <summary>
        /// Import all .kodu2 packages in the Imports folder into the Downloads bucket.
        /// Note this is the non-WinRT version which uses ZipPackage rather than ZipArchive.
        /// </summary>
        /// <param name="importedLevels">A list of the levels we imported.  This is used on launch to just directly to the imported level.</param>
        /// <returns>True if verything ok, false if one or more levels are from a newer version of Kodu.</returns>
        public static bool ImportLevels2(List<Guid> importedLevels)
        {
            bool result = true;

            // Contains a mapping of old/new filenames for .map files.  This is only used when importing a level
            // where the .map guid doesn't match the main filename's guid.
            // The key is the old guid.  The value is the new.
            // Names which map to themselves are not entered here.
            Dictionary<string, string> mapNames = new Dictionary<string, string>();

            // Get list of files in the imports folder.
            string[] files = Storage4.GetFiles(importsPath, "*.kodu2", StorageSource.UserSpace);

            if (files != null && files.Length > 0)
            {
                foreach (string filename in files)
                {
                    bool success = true;
                    Guid guid = Guid.Empty;     // Set to be the guid of the first level in a multi-level world.
                                                // Used to create the list for running on import.
                                                // Should not be used for anything else.

                    // Open file via DotNetZip and copy level info into proper place (DOWNLOADS folder)
                    try
                    {
                        string path = Path.Combine(importsPath, filename);

                        //System.Windows.Forms.DialogResult dialogResult = Boku.Platform.MessageBox.Show(
                        //    "Importing file : " + path);

                        using (ZipArchive zip = System.IO.Compression.ZipFile.OpenRead(path))
                        {
                            foreach (ZipArchiveEntry e in zip.Entries)
                            {
                                string targetPath = @"Content\Xml\Levels";
                                string mainFilePath = null;

                                string partFullName = e.FullName;
                                string partFilename = Path.GetFileName(partFullName);

                                // If the zip file hase been hand edited we get entries for all the folders
                                // as well as the files.  Skip over the folders.
                                if (string.IsNullOrEmpty(partFilename))
                                {
                                    continue;
                                }

                                if (partFullName.StartsWith(LevelFolder))
                                {
                                    targetPath = Path.Combine(targetPath, DownloadsFolder, partFilename);
                                    // Save path for testing version.
                                    mainFilePath = targetPath;
                                }
                                else if (partFullName.StartsWith(StuffFolder))
                                {
                                    targetPath = Path.Combine(targetPath, DownloadsFolder, StuffFolder, partFilename);
                                }
                                else if (partFullName.StartsWith(ThumbnailFolder))
                                {
                                    targetPath = Path.Combine(targetPath, DownloadsFolder, partFilename);
                                }
                                else if (partFullName.StartsWith(TerrainFolder))
                                {
                                    // Note this is in Downloads.
                                    // Force terrain filename to match worldId.
                                    // If name is in mapNames dictionary then use the remapped name from the dictionary.
                                    string oldGuid = partFilename.Substring(0, partFilename.Length - 4);
                                    string newGuid = null;
                                    if (!mapNames.TryGetValue(oldGuid, out newGuid))
                                    {
                                        // If we didn't get a new guid, use the old one.
                                        newGuid = oldGuid;
                                    }

                                    targetPath = Path.Combine(targetPath, StuffFolder, HeightMapsFolder, newGuid + ".Map");
                                }
                                else
                                {
                                    if (!partFilename.Equals("[Content_Types].xml", StringComparison.OrdinalIgnoreCase))
                                    {
                                        Debug.Assert(false, "Unknown folder found while importing .kodu2 file : " + partFilename);
                                    }
                                    targetPath = null;
                                }

                                if (mainFilePath == null)
                                {
                                    // Not a main file, just copy over with no changes.
                                    if (e != null && targetPath != null)
                                    {
                                        using (var reader = e.Open())
                                        {
                                            byte[] bytes = ReadEntryBytes(reader, e.Length);

                                            Stream fileStream = Storage4.OpenWrite(targetPath);
                                            fileStream.Write(bytes, 0, bytes.Length);
                                            fileStream.Close();
                                        }
                                    }
                                }
                                else
                                {
                                    // It's a main file so we need to:
                                    //      Change the stuff file path from MyWorlds to Downloads.
                                    //      Change genres to be Downloads rather than MyWorlds.
                                    //      Check the version number and set result to false if it is newer than the client we're running.
                                    //      Change the terrain file to .Map if still .Raw.
                                    //      Make sure the filename for the .Map file matches what is in the main file.
                                    Stream fileStream = Storage4.OpenWrite(targetPath);

                                    using (StreamWriter sw = new StreamWriter(fileStream))
                                    {
                                        // Break file into lines.
                                        string[] lines;
                                        using (var reader = e.Open())
                                        {
                                            byte[] bytes = ReadEntryBytes(reader, e.Length);

                                            System.Text.Encoding encoding = new System.Text.UTF8Encoding();
                                            string fullFileString = encoding.GetString(bytes);

                                            char[] seperators = { '\n', '\r' };
                                            lines = fullFileString.Split(seperators);
                                        }

                                        for (int i = 0; i < lines.Length; i++)
                                        {
                                            string line = lines[i];

                                            if (ProcessMainFileLine(ref line, ref guid, mapNames, partFilename) == false)
                                            {
                                                result = false;
                                            }

                                            if (line != null && line.Length > 0)
                                            {
                                                sw.WriteLine(line);
                                            }

                                        }   // end of while loop over lines in file.
                                    }   // end of using statements for StreamReader/Writer

                                }   // end else for main files.

                            }   // end loop over each entry.
                        }   // end of using ZipFile
                    }
                    catch (Exception e)
                    {
                        if (e != null)
                        {
                            success = false;
                        }
                    }

                    if (success)
                    {
                        // Add world to list of successful imports.  For multi-level worlds this
                        // only adds the first level.
                        if (importedLevels != null)
                        {
                            importedLevels.Add(guid);
                        }

                        // Remove the file from the Imports dir.
                        string path = Path.Combine(importsPath, filename);
                        Storage4.Delete(path);
                    }   // end if success

                }   // end loop over each file.
            }   // end if any files

            return result;
        }   // end of ImportLevels2()

        /// <summary>
        /// Filters a line from the main xml file for import.  An effort to 
        /// remove a bunch of code duplication.
        ///
        ///     Change the stuff file path from MyWorlds to Downloads.
        ///     Change genres to be Downloads rather than MyWorlds.
        ///     Check the version number and set result to false if it is newer than the client we're running.
        ///     Change the terrain file to use the .Map extension and have its name match the worldId.
        /// </summary>
        /// <param name="line"></param>
        /// <param name="guid">The guid of the first level in this archive.</param>
        /// <param name="mapNames">Pairing of old and new terrain map names.</param>
        /// <param name="mainFilename">The zip file part.  In this case it should be the main Xml filename for the level.</param>
        /// <returns>true if ok, false if from newer version than current client</returns>
        static bool ProcessMainFileLine(ref string line, ref Guid guid, Dictionary<string, string> mapNames, string mainFilename)
        {
            bool result = true;

            // Is this level from a single level game or the first
            // level of a multi-level game?  If so, save it for
            // addition to the list of imported worlds.
            if (line.Contains("<LinkedFromLevel xsi:nil=\"true\" />"))
            {
                // Save away guid.
                if (mainFilename != null)
                {
                    guid = new Guid(Boku.Platform.PlatformPath.GetFileNameWithoutExtension(mainFilename));   // PORT: also splits on \ off Windows
                }
            }

            //
            // Fix up path of Stuff file.
            //
            int startIndex = line.IndexOf("<stuffFilename>");
            int endIndex = -1;
            if (startIndex >= 0)
            {
                endIndex = line.IndexOf(@"</stuffFilename>");
                // Replace MyWorlds with Downloads.
                // We do it like this to ensure we only replace the correct "MyWorlds".
                // The Replace function has no way of limiting this.
                int index = line.IndexOf("MyWorlds", startIndex);
                if (index >= 0 && index < endIndex)
                {
                    line = line.Remove(index, "MyWorlds".Length);
                    line = line.Insert(index, "Downloads");
                }
            }

            //
            // Fix up Genres.
            //
            startIndex = line.IndexOf("<genres>");
            if (startIndex >= 0)
            {
                int startPos = startIndex + "<genres>".Length;
                int endPos = line.IndexOf("</", startPos);
                if (startPos >= 0 && endPos > startPos)
                {
                    int genre = Int32.Parse(line.Substring(startPos, endPos - startPos));
                    // Clear MyWorlds
                    genre &= ~((int)Genres.MyWorlds);
                    // Set Downloads.
                    genre |= (int)Genres.Downloads;
                    line = line.Substring(0, startPos) + genre.ToString() + line.Substring(endPos);
                }
            }

            //
            // Check version number.
            //
            startIndex = line.IndexOf("<KCodeVersion>");
            if (startIndex >= 0)
            {
                int startPos = startIndex + "<KCodeVersion>".Length;
                int endPos = line.IndexOf("</", startPos);
                if (startPos >= 0 && endPos > startPos)
                {
                    int version = int.Parse(line.Substring(startPos, endPos - startPos));

                    if (version > int.Parse(Program2.CurrentKCodeVersion))
                    {
                        // Spawn warning dialog for user.
                        result = false;
                    }
                }
            }   // end of test for version

            //
            // Fix up path of terrain file.  Need to use .Map extension and force filename to match worldId.
            //

            startIndex = line.IndexOf("<virtualMapFile>");
            endIndex = -1;
            if (startIndex >= 0)
            {
                // Compare the exisiting map file name with our desired one (that matches worldId).
                // If they differ, add this to mapNames dict and replace name here.
                string mainGuid = mainFilename.Substring(0, mainFilename.Length - 4);

                int slashIndex = line.LastIndexOf('\\');
                string mapGuid = line.Substring(slashIndex + 1, mainGuid.Length);

                if (mainGuid == mapGuid)
                {
                    // Nothing to do here. Move along.
                }
                else
                {
                    // Add the new mapping to the dictionary.
                    mapNames.Add(mapGuid, mainGuid);

                    // Replace the guid in the line.
                    line = line.Substring(0, slashIndex + 1);
                    line += mainGuid.ToString() + ".Map</virtualMapFile>";
                }
            }

            return result;
        }   // end of ProcessMainFileLine()


#if IMPORT_DEBUG
        static public void DebugPrint(string text)
        {
            string debugPath = Environment.GetFolderPath(Environment.SpecialFolder.Personal) + @"\ImportDebug.txt";
            TextWriter tw = new StreamWriter(debugPath, true);
            tw.WriteLine(text);
            tw.Close();
        }
#else
        static public void DebugPrint(string text)
        {
            // Do nothing...
        }
#endif


        /// <summary>
        /// 
        /// </summary>
        /// <returns>True if all ok, false if one or more levels from newer version of Kodu.</returns>
        public static bool ImportAllLevels(List<Guid> importedLevelList)
        {
            bool result = true;
#if IMPORT_DEBUG
            DebugPrint("========");
            DebugPrint("user location " + Storage4.UserLocation);
            DebugPrint("title location " + Storage4.TitleLocation);
            try
            {
#endif
                // PORT: the old .kodu (CAB) import and the Cab wrapper were removed (only .Kodu2 is supported).
                result = ImportLevels2(importedLevelList); // Get any .kodu2 levels.
#if IMPORT_DEBUG
            }
            catch (Exception e)
            {
                // We should never get here.  All errors should be caught in the individual
                // import methods and handled there so we can continue and process the next file.
                string str = "ERROR\n" + e.ToString();
                Boku.Platform.MessageBox.Show(str);
            }
#endif
            return result;
        }

        public static string CreateExportFilenameWithoutExtension(string levelTitle, string levelCreator)
        {
            string filenameWithoutExtension = null;

            // Ensure we have a base string from which to create the package filename.
            if (String.IsNullOrEmpty(levelTitle))
            {
                levelTitle = "Level";
            }

            if (String.IsNullOrEmpty(levelCreator))
            {
                levelCreator = "Unknown";
            }

            // Remove leading and trailing spaces.
            levelTitle = levelTitle.Trim();
            levelCreator = levelCreator.Trim();

            // Cap length of each filename component to 32 chars.
            if (levelTitle.Length > 32)
            {
                levelTitle = levelTitle.Substring(0, 32);
            }

            if (levelCreator.Length > 32)
            {
                levelCreator = levelCreator.Substring(0, 32);
            }

            // Remove leading and trailing spaces again.
            levelTitle = levelTitle.Trim();
            levelCreator = levelCreator.Trim();

            char[] invalidChars = Path.GetInvalidFileNameChars();

            // Replace invalid filename characters in level title with a dash.
            StringBuilder sbLevelTitle = new StringBuilder();
            foreach (char ch in levelTitle)
            {
                if (invalidChars.Contains(ch))
                    sbLevelTitle.Append('-');
                else
                    sbLevelTitle.Append(ch);
            }

            // Replace invalid filename characters in level creator with an underscore.
            StringBuilder sbLevelCreator = new StringBuilder();
            foreach (char ch in levelCreator)
            {
                if (invalidChars.Contains(ch))
                    sbLevelCreator.Append('-');
                else
                    sbLevelCreator.Append(ch);
            }

            // Create the base filename in the format "Level Title by Creator Name"
            filenameWithoutExtension = sbLevelTitle.ToString() + ", by " + sbLevelCreator.ToString();

            return filenameWithoutExtension;
        }   // end of CreateExportFilename()

        /// <summary>PORT: ZipArchiveEntry streams don't support Length/partial reads like DotNetZip's reader did.</summary>
        static byte[] ReadEntryBytes(Stream stream, long length)
        {
            using (MemoryStream ms = new MemoryStream((int)length))
            {
                stream.CopyTo(ms);
                return ms.ToArray();
            }
        }

        static void AddFileToZipPackage(Package package, string folder, string path)
        {
            string filename = Boku.Platform.PlatformPath.GetFileName(path);   // PORT: also splits on \ off Windows
            //Uri partUri = new Uri(Path.Combine(folder, filename), UriKind.Relative);
            Uri partUri = new Uri(@"/" + folder + "/" + filename, UriKind.Relative);
            PackagePart part = package.CreatePart(partUri, System.Net.Mime.MediaTypeNames.Text.Xml, CompressionOption.Maximum);
            Stream partStream = part.GetStream();
            using (Stream fileStream = Storage4.OpenRead(path, StorageSource.All))
            {
                // May be null for imported files that don't have hires screenshot.
                if (fileStream != null)
                {
                    fileStream.CopyTo(partStream);
                }
            }

        }   // end of AddFileToZipPackage()


        /// <summary>
        /// Export the given level, writing it to the Exports folder.
        /// </summary>
        /// <param name="levelTitle"></param>
        /// <param name="fullPathToLevelFilename"></param>
        /// <param name="fullPathToStuffFilename"></param>
        /// <param name="fullPathToTerrainFilename"></param>
        /// <param name="fullPathToThumbnailFilename"></param>
        /// <param name="userPath">User specified path for resulting file.  If null, calc default.</param>
        public static void ExportLevel(
            List<string> levelFiles,
            List<string> stuffFiles,
            List<string> thumbnailFiles,
            List<string> screenshotFiles,
            List<string> terrainFiles,
            string fileName)
        {
            // Note We may allow multiple screenshots per level in the future
            // so don't assume a fixed number of them.

            /*
            // Non-WinRT, use DotNetZip.
            using (ZipFile zip = new ZipFile(fileName, Encoding.UTF8))
            {
                foreach (string path in levelFiles)
                {
                    if (!String.IsNullOrEmpty(path))
                    {
                        zip.AddFile(path, LevelFolder);
                    }
                }

                Stream str = Storage4.Open(fileName, FileMode.Create);
                zip.Save(str);
            }
            */
            Stream stream = Storage4.Open(fileName, FileMode.Create);
            using (Package package = ZipPackage.Open(stream, FileMode.Create))
            {
                foreach (string path in levelFiles)
                {
                    if (!String.IsNullOrEmpty(path))
                    {
                        AddFileToZipPackage(package, LevelFolder, path);
                    }
                }
                foreach (string path in stuffFiles)
                {
                    if (!String.IsNullOrEmpty(path))
                    {
                        AddFileToZipPackage(package, StuffFolder, path);
                    }
                }
                foreach (string path in thumbnailFiles)
                {
                    if (!String.IsNullOrEmpty(path))
                    {
                        AddFileToZipPackage(package, ThumbnailFolder, path);
                    }
                }
                // Put screenshots in same folder as thumbnails.
                foreach (string path in screenshotFiles)
                {
                    if (!String.IsNullOrEmpty(path))
                    {
                        AddFileToZipPackage(package, ThumbnailFolder, path);
                    }
                }
                foreach (string path in terrainFiles)
                {
                    if (!String.IsNullOrEmpty(path))
                    {
                        AddFileToZipPackage(package, TerrainFolder, path);
                    }
                }

            }   // end of using around archive.

            stream.Close();

        }   // end of ExportLevel()

        /// <summary>
        /// For the given level:
        ///      If the thumbnail is DDS instead of jpg, create the jpg from the DDS.
        ///      If the _800 image is missing, copy thumbnail to it.
        /// </summary>
        /// <param name="level"></param>
        public static void FixUpThumbAndLargeImage(LevelMetadata level)
        {
            // Verify thumb.
            {
                string thumbFilename = Path.Combine(BokuGame.Settings.MediaPath, BokuGame.MyWorldsPath, level.WorldId.ToString() + ".jpg");
                if (!Storage4.FileExists(thumbFilename, StorageSource.UserSpace))
                {
                    // If we have a DDS, load it and save as jpg.
                    string oldThumbFilename = Path.Combine(BokuGame.Settings.MediaPath, BokuGame.MyWorldsPath, level.WorldId.ToString() + ".dds");
                    if (Storage4.FileExists(oldThumbFilename, StorageSource.UserSpace))
                    {
                        Texture2D thumb = Storage4.TextureLoad(oldThumbFilename);
                        string newThumbPath = Path.Combine(BokuGame.Settings.MediaPath, BokuGame.MyWorldsPath, level.WorldId.ToString() + ".jpg");
                        Storage4.TextureSaveAsJpeg(thumb, newThumbPath);
                        BokuGame.Release(ref thumb);
                    }
                }
            }

            // Verify 800
            {
                string largeFilename = Path.Combine(BokuGame.Settings.MediaPath, BokuGame.MyWorldsPath, level.WorldId.ToString() + "_800.jpg");
                if (!Storage4.FileExists(largeFilename, StorageSource.UserSpace))
                {
                    // No large image so just copy thumb in its place.
                    string thumbFilename = Path.Combine(BokuGame.Settings.MediaPath, BokuGame.MyWorldsPath, level.WorldId.ToString() + ".jpg");
                    using (Stream src = Storage4.OpenRead(thumbFilename, StorageSource.UserSpace))
                    {
                        using (Stream dest = Storage4.OpenWrite(largeFilename))
                        {
                            src.CopyTo(dest);

                            src.Close();
                            dest.Close();
                        }
                    }
                }
            }

        }   // end of FixUpThumbAndLargeImage()

    }   // end of class LevelPackage

}   // end of namespace Boku.Common

