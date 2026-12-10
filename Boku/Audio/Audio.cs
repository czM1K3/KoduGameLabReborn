// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.



using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;
using Microsoft.Xna.Framework.Graphics;

using Boku.Base;
using Boku.Common;
using Boku.Common.Xml;
using Boku.Platform;

namespace Boku.Audio
{
    public partial class Audio
    {
        #region Members
        readonly private bool enabled;
        
        private AudioEngine engine = null;

        private WaveBank inMemoryWavebank = null;
        private WaveBank inMemoryWavebank2 = null;
        private WaveBank streamingWavebank = null;
        private SoundBank soundbank = null;

        private WaveBank startupWavebank = null;
        private SoundBank startupSoundbank = null;

        private AudioListener listener = null;

        private static AudioEmitter emitter = null;

        private List<AudioCue> activeCues = new List<AudioCue>();
        private List<AudioCue> spareCues = new List<AudioCue>();

        private double lastFrameTimeSeconds;
        //        PerfTimer updateTimer = new PerfTimer(">>> Update Audio ");

        #endregion Members

        #region Accessors

        public SoundBank SoundBank
        {
            get { return soundbank; }
        }
        public SoundBank StartupSoundBank
        {
            get { return startupSoundbank; }
        }
        public static AudioEmitter Emitter
        {
            get { return emitter; }
        }
        public bool Enabled
        {
            get { return enabled; }
        }
        public List<AudioCue> ActiveCues
        {
            get { return activeCues; }
        }
        #endregion Accessors

        // PORT: MonoGame's XACT classes open files through TitleContainer, which rejects absolute paths (and
        // resolves relative ones against the exe folder), so Storage4.TitleLocation is no longer prefixed.
        private static string AudioPath(string file)
        {
            return Path.Combine("Content", "Audio", file);
        }

        #region Public
        public Audio(bool enabled)
        {
            if (enabled)
            {
                try
                {
                    engine = new AudioEngine(AudioPath("Kodu.xgs"));

                    listener = new AudioListener();
                    emitter = new AudioEmitter();

                    // Load these early and synchronously so that the title screen
                    // can play the startup sound while we asynchronously load
                    // additional assets, including the "real" sound and wave banks.
                    startupWavebank = new WaveBank(engine, AudioPath("Startup Wave Bank.xwb"));
                    startupSoundbank = new SoundBank(engine, AudioPath("Startup Sound Bank.xsb"));

                    // Load these later.
                    //inMemoryWavebank = new WaveBank(engine, @"Content\Audio\In Memory Wave Bank.xwb");
                    //inMemoryWavebank2 = new WaveBank(engine, @"Content\Audio\In Memory Wave Bank2.xwb");
                    //streamingWavebank = new WaveBank(engine, @"Content\Audio\Streaming Wave Bank.xwb");
                    //soundbank = new SoundBank(engine, @"Content\Audio\Sound Bank.xsb");

                    activeCues = new List<AudioCue>();
                    spareCues = new List<AudioCue>();

                    SetVolume("UI", XmlOptionsData.UIVolume);
                    SetVolume("Foley", XmlOptionsData.FoleyVolume);
                    SetVolume("Music", XmlOptionsData.MusicVolume);
                    PortLog.Write("Audio: engine and startup banks OK");   // PORT

                }
                catch(Exception e)
                {
                    PortLog.Write("Audio: engine/startup banks failed, audio disabled", e);   // PORT: the original swallowed this silently
                    // Failed to create AudioEngine, so run with audio disabled.
                    // Note that this will modify audio-based gameplay since the
                    // hearable database is driven by what audio cues are active.
                    engine = null;
                }
            }
            this.enabled = engine != null;
        }

        public void LoadContent(bool immediate)
        {
            if (engine != null)
            {
                if (inMemoryWavebank == null)
                {
                    try
                    {
                        inMemoryWavebank = new WaveBank(engine, AudioPath("In Memory Wave Bank.xwb"));
                    }
                    catch (Exception e)
                    {
                        PortLog.Write("Audio: In Memory Wave Bank failed", e);
                    }
                }
                if (inMemoryWavebank2 == null)
                {
                    try
                    {
                        inMemoryWavebank2 = new WaveBank(engine, AudioPath("In Memory Wave Bank2.xwb"));
                    }
                    catch (Exception e)
                    {
                        PortLog.Write("Audio: In Memory Wave Bank2 failed", e);
                    }
                }
                if (streamingWavebank == null)
                {
                    try
                    {
                        // PORT: MonoGame's DesktopGL XACT runtime has no streaming (PlatformCreateStream throws
                        // NotImplementedException, which would make every music/ambience cue fail), so the bank is
                        // loaded fully into memory like the other two (about 107 MB of PCM).
                        streamingWavebank = new WaveBank(engine, AudioPath("Streaming Wave Bank.xwb"));
                    }
                    catch (Exception e)
                    {
                        PortLog.Write("Audio: Streaming Wave Bank failed", e);
                    }
                }

                if (soundbank == null)
                {
                    try
                    {
                        soundbank = new SoundBank(engine, AudioPath("Sound Bank.xsb"));
                    }
                    catch (Exception e)
                    {
                        PortLog.Write("Audio: Sound Bank failed", e);
                    }
                }

                // Needed to init the streaming wavebank.
                engine.Update();
                PortLog.Write("Audio: banks loaded, sound bank " + (soundbank != null ? "OK" : "MISSING"));   // PORT
            }
        }

        public void InitDeviceResources(GraphicsDevice device)
        {
        }

        public void UnloadContent()
        {
        }

        public void DeviceReset(GraphicsDevice device)
        {
        }

        public void PlayStartupSound()
        {
            if (enabled && startupSoundbank != null)
            {
                Cue cue = startupSoundbank.GetCue("Boku Enter");
                cue.Play();
            }
        }


        /// <summary>
        /// Pass an update to the underlying audio engine, as well as
        /// cull dead sounds from our active list. Finally, give active
        /// cues a chance to apply 3d effects.
        /// </summary>
        public void Update()
        {
            //            this.updateTimer.Start();

            // Limit audio updates to 60 fps
            //if (Time.GameTimeTotalSeconds > lastFrameTimeSeconds &&
            //    Time.GameTimeTotalSeconds - lastFrameTimeSeconds < 1 / 60.0f)
            //    return;

            lastFrameTimeSeconds = Time.GameTimeTotalSeconds;

            if (Enabled)
            {
                engine.Update();

                if (InGame.inGame != null)
                {
                    // Update 3D audio listener values from camera state
                    listener.Position = InGame.inGame.Camera.ActualFrom;
                    listener.Up = InGame.inGame.Camera.ViewUp;
                    listener.Forward = InGame.inGame.Camera.ViewDir;
                    listener.Velocity = Vector3.Zero; // Camera doesn't expose a "Velocity" property
                }
            }

            // Loop through active audio cues, updating 3D values and recycling completed cues
            for (int cueIndex = activeCues.Count - 1; cueIndex >= 0; --cueIndex)
            {
                AudioCue cue = activeCues[cueIndex];

                if (cue.VirtualDone())
                {
                    cue.DetachSound();
                }

                // If cue is done playing, recycle it. Because we create
                // and destroy AudioCue objects frequently, this helps avoid
                // unnecessary garbage collector activity.
                if (cue.IsComplete)
                {
                    cue.Reset();
                    spareCues.Add(cue);
                    activeCues.RemoveAt(cueIndex);
                    continue;
                }

                // Update cue's 3D audio values
                if (Enabled)
                {
                    cue.Apply3D(listener);
                }
            }
            //            this.updateTimer.Stop();
        }

        public void AddCueToActiveList(AudioCue audioCue)
        {
            if (!activeCues.Contains(audioCue))
            {
                activeCues.Add(audioCue);
            }
        }   // end of AddCueToActiveList()

        /// <summary>
        /// Kill the Looping categories
        /// </summary>
        public void StopGameMusic()
        {
            if (engine != null)
            {
                engine.GetCategory("Music").Stop(AudioStopOptions.Immediate);
                engine.GetCategory("EnvTemp").Stop(AudioStopOptions.Immediate);
            }
        }

        public void StopAllAudio()
        {
            if (engine != null)
            {
                StopGameMusic();
                ForCategoryTree("Foley", c => c.Stop(AudioStopOptions.Immediate));
            }
        }
        /// <summary>
        /// Pause game audio, but don't stop, because game things may be holding on to their cues.
        /// </summary>
        public void PauseGameAudio()
        {
            if (engine != null)
            {
                engine.GetCategory("Music").Pause();
                ForCategoryTree("Foley", c => c.Pause());
                engine.GetCategory("EnvTemp").Pause();
            }
        }

        /// <summary>
        /// Resume paused audio
        /// </summary>
        public void ResumeGameAudio()
        {
            if (engine != null)
            {
                engine.GetCategory("Music").Resume();
                ForCategoryTree("Foley", c => c.Resume());
                engine.GetCategory("EnvTemp").Resume();
            }
        }

        /// <summary>
        /// Set the volume for the given category. volume is [0..1].
        /// </summary>
        /// <param name="category"></param>
        /// <param name="volume"></param>
        public void SetVolume(string category, float volume)
        {
            if (engine != null)
            {
                ForCategoryTree(category, c => c.SetVolume(volume));
                if (category == "Foley")
                {
                    engine.GetCategory("EnvTemp").SetVolume(volume);
                }
            }
        }

        // PORT: XACT categories are hierarchical (Kodu.xap: "User" and "Characters" are children of "Foley"),
        // and XNA's AudioCategory Pause/Resume/Stop/SetVolume also act on the child categories. MonoGame's
        // AudioCategory only touches the sounds assigned directly to that category, so the character idle/move
        // loops (Kodu, boat, ...) kept playing in the main menu after PauseGameAudio(). Apply each call to the
        // children too. Copying the parent's volume to a child matches XNA because the children are authored at 0 dB.
        private static readonly Dictionary<string, string[]> childCategories = new Dictionary<string, string[]>()
        {
            { "Foley", new string[] { "User", "Characters" } },
        };

        private void ForCategoryTree(string category, Action<AudioCategory> action)
        {
            action(engine.GetCategory(category));
            string[] children;
            if (childCategories.TryGetValue(category, out children))
            {
                foreach (string child in children)
                {
                    ForCategoryTree(child, action);
                }
            }
        }

        /// <summary>
        /// Full version of GetCue allows the overriding of whether it is spatialized.
        /// </summary>
        /// <param name="name"></param>
        /// <param name="thing"></param>
        /// <param name="spatial"></param>
        /// <returns></returns>
        public AudioCue GetCue(string name, GameThing thing, bool? spatial)
        {
            AudioCue audioCue = null;

            if (spareCues.Count > 0)
            {
                // Reuse a spare AudioCue instance
                audioCue = spareCues[0];
                spareCues.RemoveAt(0);
            }
            else
            {
                // No spare AudioCue instances available, so create a new one
                audioCue = new AudioCue();
            }

            // Initialize the sound cue
            if (Enabled)
            {
                try
                {
                    Cue cue = SoundBank.GetCue(name);
                    audioCue.Set(cue, thing);

                    if (spatial != null)
                        audioCue.Spatial = spatial.Value;

                    // Apply initial 3D audio values
                    audioCue.Apply3D(listener);
                }
                catch
                {
                    audioCue.Set(null, thing);
                }
            }
            else
            {
                audioCue.Set(null, thing);
            }

            // Cue is not added to activeCues list until played.

            return audioCue;
        }
        /// <summary>
        /// Create a new cue. Thing is optional, but necessary for applying 3d effects.
        /// </summary>
        /// <param name="name"></param>
        /// <param name="thing"></param>
        /// <returns></returns>
        public AudioCue GetCue(string name, GameThing thing)
        {
            return GetCue(name, thing, null);
        }

        /// <summary>
        /// Version of GetCue spatialized with a fixed position.
        /// </summary>
        /// <param name="name"></param>
        /// <param name="position"></param>
        /// <returns></returns>
        public AudioCue GetCue(string name, Vector3 position)
        {
            AudioCue audioCue = null;

            if (spareCues.Count > 0)
            {
                // Reuse a spare AudioCue instance
                audioCue = spareCues[0];
                spareCues.RemoveAt(0);
            }
            else
            {
                // No spare AudioCue instances available, so create a new one
                audioCue = new AudioCue();
            }

            // Initialize the sound cue
            if (Enabled)
            {
                Cue cue = SoundBank.GetCue(name);
                audioCue.Set(cue, position);

                // Apply initial 3D audio values
                audioCue.Apply3D(listener);
            }
            else
            {
                audioCue.Set(null, position);
            }
            // Cue is not added to activeCues list until played.

            return audioCue;
        }

        /// <summary>
        /// Create a new non-spatialized (no 3d) cue.
        /// </summary>
        /// <param name="name"></param>
        /// <returns></returns>
        public AudioCue GetCue(string name)
        {
            return GetCue(name, null);
        }

        #endregion Public
    }
}
