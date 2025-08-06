using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;

namespace GDrive_File_Manager
{
    public static class SoundManager
    {
        private static WaveOutEvent? _ambientOutput;
        private static WaveOutEvent? _startupOutput;
        private static WaveOutEvent? _closeOutput;
        private static AudioFileReader? _ambientReader;
        private static AudioFileReader? _startupReader;
        private static AudioFileReader? _closeReader;
        private static double _masterVolume = 1.0;
        private static double _ambientVolume = 1.0;
        private static double _uiVolume = 1.0;
        private static bool _mute = false;
        private static bool _isAmbientPlaying = false;

        private static string SfxPath(string file) => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", "sfx", file);

        public static double GetMasterVolume() => _masterVolume;
        public static void SetMasterVolume(double value)
        {
            _masterVolume = value;
            UpdateAmbientVolume();
            UpdateUIVolume();
        }

        public static double GetAmbientVolume() => _ambientVolume;
        public static void SetAmbientVolume(double value)
        {
            _ambientVolume = value;
            UpdateAmbientVolume();
        }

        public static double GetUIVolume() => _uiVolume;
        public static void SetUIVolume(double value)
        {
            _uiVolume = value;
            UpdateUIVolume();
        }

        private static void UpdateAmbientVolume()
        {
            if (_ambientReader != null) _ambientReader.Volume = (float)(_mute ? 0 : _masterVolume * _ambientVolume);
        }

        private static void UpdateUIVolume()
        {
            if (_startupReader != null) _startupReader.Volume = (float)(_mute ? 0 : _masterVolume * _uiVolume);
        }
        public static bool GetMute() => _mute;
        public static void SetMute(bool value)
        {
            var wasMuted = _mute;
            _mute = value;
            
            System.Diagnostics.Debug.WriteLine($"Mute changed from {wasMuted} to {_mute}, Ambient playing: {_isAmbientPlaying}, Ambient output: {_ambientOutput != null}");
            
            UpdateAmbientVolume();
            UpdateUIVolume();
            
            // If we're unmuting and ambient should be playing but isn't, restart it immediately
            if (!_mute && wasMuted && _isAmbientPlaying && (_ambientOutput == null || _ambientOutput.PlaybackState == PlaybackState.Stopped))
            {
                System.Diagnostics.Debug.WriteLine("Restarting ambient sound after unmute");
                StopAmbient(); // Clean up any existing instances
                PlayAmbient(); // Restart immediately without delay
            }
        }

        public static void PlayStartup()
        {
            PlayStartup(true); // Default behavior - start ambient after
        }

        public static void PlayStartup(bool startAmbientAfter)
        {
            // Don't play startup sound if muted
            if (_mute) return;
            
            try
            {
                var path = SfxPath("UI_Startup.wav");
                if (!File.Exists(path))
                {
                    System.Diagnostics.Debug.WriteLine($"Startup sound file not found: {path}");
                    return;
                }

                _startupReader = new AudioFileReader(path);
                _startupReader.Volume = (float)(_mute ? 0 : _masterVolume * _uiVolume);
                _startupOutput = new WaveOutEvent();
                _startupOutput.PlaybackStopped += (s, e) =>
                {
                    _startupReader?.Dispose();
                    _startupOutput?.Dispose();
                    _startupReader = null;
                    _startupOutput = null;
                    
                    // Start ambient sound immediately after startup finishes (only if requested)
                    if (startAmbientAfter)
                    {
                        PlayAmbient();
                    }
                };
                
                _startupOutput.Init(_startupReader);
                _startupOutput.Play();
                
                System.Diagnostics.Debug.WriteLine("Startup sound started");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error playing startup sound: {ex.Message}");
            }
        }

        public static void PlayAmbient()
        {
            if (_isAmbientPlaying) return;
            
            try
            {
                var path = SfxPath("UI_Ambient.wav");
                if (!File.Exists(path))
                {
                    System.Diagnostics.Debug.WriteLine($"Ambient sound file not found: {path}");
                    return;
                }

                _isAmbientPlaying = true;
                _ambientReader = new AudioFileReader(path);
                _ambientReader.Volume = (float)(_mute ? 0 : _masterVolume * _ambientVolume);
                _ambientOutput = new WaveOutEvent();
                
                // Calculate when to restart the ambient sound (slightly before it ends)
                var ambientDuration = _ambientReader.TotalTime.TotalMilliseconds;
                var restartDelay = Math.Max(0, ambientDuration - 100); // Restart 100ms before end
                
                _ambientOutput.PlaybackStopped += (s, e) =>
                {
                    // Loop ambient sound seamlessly
                    if (_isAmbientPlaying && !_mute)
                    {
                        _ambientReader.Position = 0; // Reset to beginning
                        _ambientOutput.Play();
                    }
                    else
                    {
                        // Clean up when stopping
                        _ambientReader?.Dispose();
                        _ambientOutput?.Dispose();
                        _ambientReader = null;
                        _ambientOutput = null;
                    }
                };
                
                _ambientOutput.Init(_ambientReader);
                _ambientOutput.Play();
                
                System.Diagnostics.Debug.WriteLine("Ambient sound started");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error playing ambient sound: {ex.Message}");
                _isAmbientPlaying = false;
            }
        }

        public static void StopAmbient()
        {
            _isAmbientPlaying = false;
            _ambientOutput?.Stop();
            _ambientReader?.Dispose();
            _ambientOutput?.Dispose();
            _ambientReader = null;
            _ambientOutput = null;
        }

        public static void PlayClose() => PlayEffect("UI_Close.wav");
        public static void PlayPopUpAccept() => PlayEffect("UI_Pop-up-accept_approve.wav");
        public static void PlayPopUpDecline() => PlayEffect("UI_Pop-up-close_decline.wav");
        public static void PlayPopUpOccurs() => PlayEffect("UI_Pop-up-occurs.wav");
        public static void PlayHover() => PlayEffect("UI_hover.wav");
        public static void PlaySubTabClick() => PlayEffect("UI_Sub-tab-click.wav");
        public static void PlayMainTabClickPS() => PlayEffect("UI_PS-main-tab-click.wav");
        public static void PlayMainTabClickFS() => PlayEffect("UI_FS-tab-click.wav");

        public static void PlayCloseSync()
        {
            if (_mute) return;
            
            try
            {
                // Stop ambient sound first
                StopAmbient();
                
                var path = SfxPath("UI_Close.wav");
                if (!File.Exists(path))
                {
                    System.Diagnostics.Debug.WriteLine($"Close sound file not found: {path}");
                    return;
                }

                System.Diagnostics.Debug.WriteLine($"Starting close sound from: {path}");

                _closeReader = new AudioFileReader(path);
                _closeReader.Volume = (float)(_mute ? 0 : _masterVolume * _uiVolume); // Apply master volume and UI volume
                _closeOutput = new WaveOutEvent();
                
                _closeOutput.PlaybackStopped += (s, e) =>
                {
                    _closeReader?.Dispose();
                    _closeOutput?.Dispose();
                    _closeReader = null;
                    _closeOutput = null;
                    System.Diagnostics.Debug.WriteLine("Close sound finished playing");
                };
                
                _closeOutput.Init(_closeReader);
                _closeOutput.Play();
                
                System.Diagnostics.Debug.WriteLine("Close sound started playing");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error playing close sound: {ex.Message}");
            }
        }

        private static void PlayEffect(string file)
        {
            System.Diagnostics.Debug.WriteLine($"PlayEffect called for: {file}, Mute: {_mute}");
            
            if (_mute) 
            {
                System.Diagnostics.Debug.WriteLine($"Sound {file} blocked by mute");
                return;
            }
            
            try
            {
                var path = SfxPath(file);
                if (!File.Exists(path))
                {
                    System.Diagnostics.Debug.WriteLine($"Sound file not found: {path}");
                    return;
                }

                System.Diagnostics.Debug.WriteLine($"Playing sound: {file} from {path}");

                // Create new instances for each effect
                var reader = new AudioFileReader(path);
                reader.Volume = (float)(_mute ? 0 : _masterVolume * _uiVolume); // Apply master volume and UI volume
                var output = new WaveOutEvent();
                
                output.PlaybackStopped += (s, e) =>
                {
                    reader.Dispose();
                    output.Dispose();
                };
                
                output.Init(reader);
                output.Play();
                
                System.Diagnostics.Debug.WriteLine($"Successfully started playing: {file}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error playing effect {file}: {ex.Message}");
            }
        }

        public static void PlayCloseSoundDetached()
        {
            var soundPath = "assets/sfx/UI_Close.wav"; // Passe den Pfad ggf. an
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "powershell",
                Arguments = $"-c (New-Object Media.SoundPlayer '{soundPath}').PlaySync();",
                CreateNoWindow = true,
                UseShellExecute = false
            };
            System.Diagnostics.Process.Start(psi);
        }

        // Test method to verify sound files exist and can be played
        public static bool TestSoundFiles()
        {
            try
            {
                var testFiles = new[] { "UI_Startup.wav", "UI_Ambient.wav", "UI_hover.wav" };
                foreach (var file in testFiles)
                {
                    var path = SfxPath(file);
                    if (!File.Exists(path))
                    {
                        System.Diagnostics.Debug.WriteLine($"Sound file not found: {path}");
                        return false;
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error testing sound files: {ex.Message}");
                return false;
            }
        }

        // Test method to play a specific sound effect for debugging
        public static void TestSoundEffect(string fileName)
        {
            try
            {
                var path = SfxPath(fileName);
                System.Diagnostics.Debug.WriteLine($"Testing sound: {path}");
                System.Diagnostics.Debug.WriteLine($"File exists: {File.Exists(path)}");
                
                if (File.Exists(path))
                {
                    PlayEffect(fileName);
                    System.Diagnostics.Debug.WriteLine($"Attempted to play: {fileName}");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error testing sound effect {fileName}: {ex.Message}");
            }
        }
    }
} 