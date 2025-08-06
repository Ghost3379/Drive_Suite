using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace GDrive_File_Manager
{
    public partial class SettingsOverlay : Window
    {
        private readonly AppConfig _config;
        private double _originalVolume = 1.0;
        private double _originalAmbientVolume = 1.0;
        private double _originalUIVolume = 1.0;
        private bool _originalMute = false;
        private string _originalDrivePath = string.Empty;
        private string _originalTodoPath = string.Empty;
        private bool _muteState = false;

        public SettingsOverlay(AppConfig config)
        {
            InitializeComponent();
            _config = config;
            
            // Load current settings
            _originalVolume = _config.Volume;
            _originalAmbientVolume = _config.AmbientVolume;
            _originalUIVolume = _config.UIVolume;
            _originalMute = _config.Mute;
            _originalDrivePath = _config.GoogleDrivePath;
            _originalTodoPath = _config.TodoJsonPath;
            
            VolumeSlider.Value = _originalVolume;
            AmbientVolumeSlider.Value = _originalAmbientVolume;
            UIVolumeSlider.Value = _originalUIVolume;
            _muteState = _originalMute;
            DrivePathText.Text = _originalDrivePath;
            TodoPathText.Text = _originalTodoPath;

            UpdateMuteLabel();
            
            // Update volume text
            UpdateVolumeText();
            UpdateAmbientVolumeText();
            UpdateUIVolumeText();
            
            // Set initial tab state
            AudioTabContent.Visibility = Visibility.Visible;
            DriveTabContent.Visibility = Visibility.Collapsed;
            AudioTabButton.IsEnabled = false;
            DriveTabButton.IsEnabled = true;
            
            // Add click-to-position functionality for sliders
            VolumeSlider.PreviewMouseDown += VolumeSlider_PreviewMouseDown;
            AmbientVolumeSlider.PreviewMouseDown += AmbientVolumeSlider_PreviewMouseDown;
            UIVolumeSlider.PreviewMouseDown += UIVolumeSlider_PreviewMouseDown;
            
            // Play popup occurs sound when settings open
            Loaded += (s, e) => SoundManager.PlayPopUpOccurs();

            // Enable keyboard arrow key navigation for mute
            this.KeyDown += SettingsOverlay_KeyDown;
        }

        private void UpdateVolumeText()
        {
            int volumePercent = (int)(VolumeSlider.Value * 100);
            VolumeText.Text = $"{volumePercent}%";
        }

        private void UpdateAmbientVolumeText()
        {
            int volumePercent = (int)(AmbientVolumeSlider.Value * 100);
            AmbientVolumeText.Text = $"{volumePercent}%";
        }

        private void UpdateUIVolumeText()
        {
            int volumePercent = (int)(UIVolumeSlider.Value * 100);
            UIVolumeText.Text = $"{volumePercent}%";
        }

        private void UpdateMuteLabel()
        {
            if (MuteStateLabel != null)
                MuteStateLabel.Text = _muteState ? "On" : "Off";

            SoundManager.SetMute(_muteState);

            // Update arrow colors for visual feedback
            if (MuteLeftArrow != null && MuteRightArrow != null)
            {

                if (_muteState)
                {
                    // Mute is ON: left arrow active, right arrow inactive
                    MuteLeftArrow.Visibility = Visibility.Visible;
                    MuteRightArrow.Visibility = Visibility.Hidden;
                }
                else
                {
                    // Mute is OFF: left arrow inactive, right arrow active
                    MuteLeftArrow.Visibility = Visibility.Hidden;
                    MuteRightArrow.Visibility = Visibility.Visible;

                    SoundManager.PlayAmbient(); // ← FIX: start ambient after unmuting
                }
            }
        }

        private void MuteLeftArrow_Click(object sender, RoutedEventArgs e)
        {
            _muteState = false;
            UpdateMuteLabel();
        }

        private void MuteRightArrow_Click(object sender, RoutedEventArgs e)
        {
            _muteState = true;
            UpdateMuteLabel();
        }

        private void VolumeSlider_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            var slider = sender as Slider;
            if (slider != null)
            {
                // Get the Track from the slider template
                Track? track = slider.Template.FindName("PART_Track", slider) as Track;
                if (track != null)
                {
                    System.Windows.Point pt = e.GetPosition(track);

                    // Check if the mouse is over the thumb
                    if (track.Thumb != null)
                    {
                        System.Windows.Point thumbPt = e.GetPosition(track.Thumb);
                        if (thumbPt.X >= 0 && thumbPt.X <= track.Thumb.ActualWidth &&
                            thumbPt.Y >= 0 && thumbPt.Y <= track.Thumb.ActualHeight)
                        {
                            // Clicked on the thumb: let default drag behavior happen
                            return;
                        }
                    }

                    // Clicked on the track: set value and handle event
                    double ratio = pt.X / track.ActualWidth;
                    double newValue = slider.Minimum + (slider.Maximum - slider.Minimum) * ratio;
                    newValue = Math.Max(slider.Minimum, Math.Min(slider.Maximum, newValue));
                    slider.Value = newValue;
                    SoundManager.SetMasterVolume(slider.Value);
                    UpdateVolumeText();
                    e.Handled = true;
                }
            }
        }

        private void AmbientVolumeSlider_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            var slider = sender as Slider;
            if (slider != null)
            {
                // Get the Track from the slider template
                Track? track = slider.Template.FindName("PART_Track", slider) as Track;
                if (track != null)
                {
                    System.Windows.Point pt = e.GetPosition(track);

                    // Check if the mouse is over the thumb
                    if (track.Thumb != null)
                    {
                        System.Windows.Point thumbPt = e.GetPosition(track.Thumb);
                        if (thumbPt.X >= 0 && thumbPt.X <= track.Thumb.ActualWidth &&
                            thumbPt.Y >= 0 && thumbPt.Y <= track.Thumb.ActualHeight)
                        {
                            // Clicked on the thumb: let default drag behavior happen
                            return;
                        }
                    }

                    // Clicked on the track: set value and handle event
                    double ratio = pt.X / track.ActualWidth;
                    double newValue = slider.Minimum + (slider.Maximum - slider.Minimum) * ratio;
                    newValue = Math.Max(slider.Minimum, Math.Min(slider.Maximum, newValue));
                    slider.Value = newValue;
                    SoundManager.SetAmbientVolume(slider.Value);
                    UpdateAmbientVolumeText();
                    e.Handled = true;
                }
            }
        }

        private void UIVolumeSlider_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            var slider = sender as Slider;
            if (slider != null)
            {
                // Get the Track from the slider template
                Track? track = slider.Template.FindName("PART_Track", slider) as Track;
                if (track != null)
                {
                    System.Windows.Point pt = e.GetPosition(track);

                    // Check if the mouse is over the thumb
                    if (track.Thumb != null)
                    {
                        System.Windows.Point thumbPt = e.GetPosition(track.Thumb);
                        if (thumbPt.X >= 0 && thumbPt.X <= track.Thumb.ActualWidth &&
                            thumbPt.Y >= 0 && thumbPt.Y <= track.Thumb.ActualHeight)
                        {
                            // Clicked on the thumb: let default drag behavior happen
                            return;
                        }
                    }

                    // Clicked on the track: set value and handle event
                    double ratio = pt.X / track.ActualWidth;
                    double newValue = slider.Minimum + (slider.Maximum - slider.Minimum) * ratio;
                    newValue = Math.Max(slider.Minimum, Math.Min(slider.Maximum, newValue));
                    slider.Value = newValue;
                    SoundManager.SetUIVolume(slider.Value);
                    UpdateUIVolumeText();
                    e.Handled = true;
                }
            }
        }

        private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (IsLoaded) // Only update if the window is loaded to avoid initialization issues
            {
                SoundManager.SetMasterVolume(VolumeSlider.Value);
                UpdateVolumeText();
            }
        }

        private void AmbientVolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (IsLoaded) // Only update if the window is loaded to avoid initialization issues
            {
                SoundManager.SetAmbientVolume(AmbientVolumeSlider.Value);
                UpdateAmbientVolumeText();
            }
        }

        private void UIVolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (IsLoaded) // Only update if the window is loaded to avoid initialization issues
            {
                SoundManager.SetUIVolume(UIVolumeSlider.Value);
                UpdateUIVolumeText();
            }
        }

        private void AudioTabButton_Click(object sender, RoutedEventArgs e)
        {
            SoundManager.PlayMainTabClickFS();
            AudioTabContent.Visibility = Visibility.Visible;
            DriveTabContent.Visibility = Visibility.Collapsed;
            AudioTabButton.IsEnabled = false;
            DriveTabButton.IsEnabled = true;
        }

        private void DriveTabButton_Click(object sender, RoutedEventArgs e)
        {
            SoundManager.PlayMainTabClickFS();
            AudioTabContent.Visibility = Visibility.Collapsed;
            DriveTabContent.Visibility = Visibility.Visible;
            AudioTabButton.IsEnabled = true;
            DriveTabButton.IsEnabled = false;
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            // Play popup decline sound
            SoundManager.PlayPopUpDecline();
            
            Close();
        }

        private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
                Close();
        }

        private void ChangeDrivePathButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = "Select your Google Drive folder",
                ShowNewFolderButton = false
            };
            if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                DrivePathText.Text = dialog.SelectedPath;
            }
        }

        private void ChangeTodoPathButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Select To-Do JSON file location",
                Filter = "JSON Files (*.json)|*.json|All Files|*.*",
                FileName = "to-do.json"
            };

            if (dialog.ShowDialog() == true)
            {
                TodoPathText.Text = dialog.FileName;
            }
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            // Save audio settings
            SoundManager.SetMasterVolume(VolumeSlider.Value);
            SoundManager.SetAmbientVolume(AmbientVolumeSlider.Value);
            SoundManager.SetUIVolume(UIVolumeSlider.Value);
            SoundManager.SetMute(_muteState);
            _config.Volume = VolumeSlider.Value;
            _config.AmbientVolume = AmbientVolumeSlider.Value;
            _config.UIVolume = UIVolumeSlider.Value;
            _config.Mute = _muteState;
            // Save drive path
            if (_config.GoogleDrivePath != DrivePathText.Text)
            {
                _config.GoogleDrivePath = DrivePathText.Text;
            }
            // Save todo path
            if (_config.TodoJsonPath != TodoPathText.Text)
            {
                _config.TodoJsonPath = TodoPathText.Text;
            }
            _config.Save();
            // Play popup accept sound
            SoundManager.PlayPopUpAccept();
            Close();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            // Restore original settings
            SoundManager.SetMasterVolume(_originalVolume);
            SoundManager.SetAmbientVolume(_originalAmbientVolume);
            SoundManager.SetUIVolume(_originalUIVolume);
            SoundManager.SetMute(_originalMute);
            
            // Play popup decline sound
            SoundManager.PlayPopUpDecline();
            
            Close();
        }

        private void Button_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
        {
            SoundManager.PlayHover();
        }

        private void SettingsOverlay_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == Key.Left)
            {
                if (_muteState) // Only change if currently On
                {
                    _muteState = false;
                    UpdateMuteLabel();
                }
                e.Handled = true;
            }
            else if (e.Key == Key.Right)
            {
                if (!_muteState) // Only change if currently Off
                {
                    _muteState = true;
                    UpdateMuteLabel();
                }
                e.Handled = true;
            }
        }
    }
} 