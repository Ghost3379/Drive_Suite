using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Newtonsoft.Json;

namespace GDrive_File_Manager
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window, INotifyPropertyChanged
    {
        private readonly AppConfig _config;
        private readonly ObservableCollection<FileItem> _searchResults;
        private readonly ObservableCollection<FileItem> _recommendations;
        private readonly ObservableCollection<ProjectItem> _pulledProjects;
        private readonly ObservableCollection<TodoItem> _quickTodos;
        private readonly ObservableCollection<TodoItem> _projectTodos;
        private readonly DispatcherTimer _searchTimer;
        private CancellationTokenSource? _searchCancellation;
        private string? _lastHoveredItem; // Track last hovered item to prevent repeated sounds
        private bool _wasMinimized = false; // Track if window was previously minimized
        private WindowState _stateBeforeMinimize = WindowState.Normal; // Track state before minimizing
        private TodoItem? _currentProjectTodo;
        private bool _suppressCheckboxSounds = true;
        private bool _closeSoundPlayed = false;

        public event PropertyChangedEventHandler? PropertyChanged;

        public MainWindow()
        {
            _suppressCheckboxSounds = true;
            InitializeComponent();
            this.Loaded += MainWindow_Loaded;
            this.StateChanged += MainWindow_StateChanged;
            this.Closing += MainWindow_Closing;

            // Test sound files first
            if (!SoundManager.TestSoundFiles())
            {
                System.Diagnostics.Debug.WriteLine("Warning: Some sound files could not be found!");
            }

            // Debug: Check mute state
            System.Diagnostics.Debug.WriteLine($"Initial mute state: {SoundManager.GetMute()}");

            // Tab-Initialisierung: File Search ist aktiv
            // The following controls are now in the correct grid rows after XAML update
            // and should be found by name as before.
            FileSearchTabButton.IsEnabled = false;
            ProjectSyncTabButton.IsEnabled = true;
            TodoListTabButton.IsEnabled = true;
            FileSearchContentGrid.Visibility = Visibility.Visible;
            ProjectSyncContentGrid.Visibility = Visibility.Collapsed;
            TodoListContentGrid.Visibility = Visibility.Collapsed;
            ProjectSyncSubTabPanel.Visibility = Visibility.Collapsed;
            TodoListSubTabPanel.Visibility = Visibility.Collapsed;

            _config = AppConfig.Load() ?? new AppConfig();

            _searchResults = new ObservableCollection<FileItem>();
            _recommendations = new ObservableCollection<FileItem>();
            _pulledProjects = new ObservableCollection<ProjectItem>();
            _quickTodos = new ObservableCollection<TodoItem>();
            _projectTodos = new ObservableCollection<TodoItem>();

            FileListView.ItemsSource = _searchResults;
            RecommendationsListView.ItemsSource = _recommendations;
            PulledProjectsListView.ItemsSource = _pulledProjects;
            QuickTodosListView.ItemsSource = _quickTodos;
            ProjectTodosListView.ItemsSource = _projectTodos;

            // Setup search timer for real-time search
            _searchTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(300)
            };
            _searchTimer.Tick += SearchTimer_Tick;

            // Apply saved settings
            ApplySettings();
            UpdateRecommendations();
            LoadPulledProjects();
            LoadTodos();

            // Check if Google Drive path is set
            if (string.IsNullOrEmpty(_config.GoogleDrivePath))
            {
                GothamDialog.ShowDialog(this, "Setup Required", "Please set your Google Drive path first!", "OK", "");
            }

            // Apply saved audio settings
            SoundManager.SetMasterVolume(_config.Volume);
            SoundManager.SetMute(_config.Mute);

            // Play startup and ambient sounds (after settings are applied)
            SoundManager.PlayStartup();

            UpdateMaxBounds();
            this.WindowState = WindowState.Normal; // Workaround gegen falsches Auto-Maximize

            this.StateChanged += (_, __) =>
            {
                if (WindowState == WindowState.Maximized)
                {
                    UpdateMaxBounds();
                }
            };

        }

        private void UpdateMaxBounds()
        {
            var screen = System.Windows.Forms.Screen.FromHandle(
                new System.Windows.Interop.WindowInteropHelper(this).Handle);

            // Verwende WorkingArea statt Fullscreen
            MaxHeight = screen.WorkingArea.Height;
            MaxWidth = screen.WorkingArea.Width;
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            _suppressCheckboxSounds = false;
        }

        private void MainWindow_StateChanged(object? sender, EventArgs e)
        {
            if (WindowState == WindowState.Minimized)
            {
                // Play close sound and stop ambient when minimizing
                SoundManager.PlayClose();
                SoundManager.StopAmbient();
                _wasMinimized = true;
            }
            else if (WindowState == WindowState.Normal || WindowState == WindowState.Maximized)
            {
                // Always treat restore as a fresh open if previously minimized
                if (_wasMinimized)
                {
                    SoundManager.PlayStartup(false); // Play startup sound, don't auto-start ambient
                    SoundManager.PlayAmbient(); // Start ambient immediately
                    _wasMinimized = false;
                }
            }
        }

        private void ApplySettings()
        {
            // All settings are now handled by the theme or have been removed.
        }

        private void SearchTextBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                SoundManager.PlayPopUpAccept();
                PerformSearch();
                e.Handled = true; // Mark the event as handled
            }
        }

        private void SearchButton_Click(object sender, RoutedEventArgs e)
        {
            SoundManager.PlayPopUpAccept();
            PerformSearch();
        }

        private void SearchTimer_Tick(object? sender, EventArgs e)
        {
            _searchTimer.Stop();
            PerformSearch();
        }

        private async void PerformSearch()
        {
            var searchTerm = SearchTextBox.Text.Trim();
            if (string.IsNullOrEmpty(searchTerm))
            {
                _searchResults.Clear();
                return;
            }

            if (string.IsNullOrEmpty(_config.GoogleDrivePath))
            {
                GothamDialog.ShowDialog(this, "Error", "Please set your Google Drive path first!", "OK", "");
                return;
            }

            // Cancel previous search
            _searchCancellation?.Cancel();
            _searchCancellation = new CancellationTokenSource();

            try
            {
                _searchResults.Clear();

                bool includeFolders = FoldersCheckBox.IsChecked == true;
                bool includeDocuments = DocumentsCheckBox.IsChecked == true;
                bool includeImages = ImagesCheckBox.IsChecked == true;
                bool include3D = ThreeDCheckBox.IsChecked == true;
                bool includeZips = ZipsCheckBox.IsChecked == true;

                await Task.Run(() => SearchFiles(searchTerm, includeFolders, includeDocuments, includeImages, include3D, includeZips, _searchCancellation.Token));

                _config.Save();
            }
            catch (OperationCanceledException)
            {
                // Search was cancelled, do nothing
            }
            catch (Exception ex)
            {
                GothamDialog.ShowDialog(this, "Error", $"Error during search: {ex.Message}", "OK", "");
            }
        }

        private void SearchFiles(string searchTerm, bool includeFolders, bool includeDocuments, bool includeImages, bool include3D, bool includeZips, CancellationToken cancellationToken)
        {
            try
            {
                foreach (var path in Directory.EnumerateFileSystemEntries(_config.GoogleDrivePath, "*", SearchOption.AllDirectories))
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var name = Path.GetFileName(path);
                    var isDirectory = Directory.Exists(path);

                    if (string.IsNullOrEmpty(name) || !name.ToLower().Contains(searchTerm.ToLower()))
                        continue;

                    // Apply filters
                    if (!ShouldIncludeItem(name, isDirectory, includeFolders, includeDocuments, includeImages, include3D, includeZips))
                        continue;

                    var fileItem = new FileItem(name, path, isDirectory);
                    if (!isDirectory)
                    {
                        try
                        {
                            var fileInfo = new FileInfo(path);
                            fileItem.LastModified = fileInfo.LastWriteTime;
                            fileItem.FileSize = fileInfo.Length;
                            fileItem.Size = FormatFileSize(fileInfo.Length);
                        }
                        catch { }
                    }
                    Dispatcher.Invoke(() => _searchResults.Add(fileItem));
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Dispatcher.Invoke(() =>
                {
                    GothamDialog.ShowDialog(this, "Error", $"Error searching files: {ex.Message}", "OK", "");
                });
            }
        }

        private bool ShouldIncludeItem(string fileName, bool isDirectory, bool includeFolders, bool includeDocuments, bool includeImages, bool include3D, bool includeZips)
        {
            if (isDirectory)
            {
                return includeFolders;
            }

            if (!includeDocuments && !includeImages && !include3D && !includeZips)
            {
                return true;
            }

            var extension = Path.GetExtension(fileName).ToLower();

            if (includeDocuments && extension is ".pdf" or ".docx" or ".doc" or ".txt" or ".xlsx" or ".xls" or ".pptx" or ".ppt")
            {
                return true;
            }

            if (includeImages && extension is ".jpg" or ".jpeg" or ".png" or ".gif" or ".bmp")
            {
                return true;
            }

            if (include3D && extension is ".obj" or ".stl" or ".fbx" or ".3mf")
            {
                return true;
            }

            if (includeZips && extension is ".zip")
            {
                return true;
            }

            return false;
        }

        private string FormatFileSize(long bytes)
        {
            string[] sizes = { "B", "KB", "MB", "GB", "TB" };
            double len = bytes;
            int order = 0;
            while (len >= 1024 && order < sizes.Length - 1)
            {
                order++;
                len = len / 1024;
            }
            return $"{len:0.##} {sizes[order]}";
        }

        private void FileListView_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (FileListView.SelectedItem is FileItem item)
            {
                OpenFile(item);
            }
        }

        private void RecommendationsListView_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (RecommendationsListView.SelectedItem is FileItem item)
            {
                OpenFile(item);
            }
        }

        private void OpenFile(FileItem item)
        {
            try
            {
                if (File.Exists(item.Path) || Directory.Exists(item.Path))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = item.Path,
                        UseShellExecute = true
                    });

                    _config.IncrementFileUsage(item.Path);
                    _config.Save();
                    UpdateRecommendations();
                }
                else
                {
                    GothamDialog.ShowDialog(this, "Error", "File or folder not found!", "OK", "");
                }
            }
            catch (Exception ex)
            {
                GothamDialog.ShowDialog(this, "Error", $"Error opening file: {ex.Message}", "OK", "");
            }
        }

        private void UpdateRecommendations()
        {
            _recommendations.Clear();
            
            var topFiles = _config.FileUsage
                .OrderByDescending(x => x.Value)
                .Take(10)
                .ToList();

            foreach (var (filePath, _) in topFiles)
            {
                if (File.Exists(filePath) || Directory.Exists(filePath))
                {
                    var name = Path.GetFileName(filePath);
                    var isDirectory = Directory.Exists(filePath);
                    var item = new FileItem(name, filePath, isDirectory);
                    _recommendations.Add(item);
                }
            }
        }

        private void LoadPulledProjects()
        {
            _pulledProjects.Clear();
            foreach (var project in _config.PulledProjects)
            {
                // Only add projects that still exist locally
                if (Directory.Exists(project.LocalPath))
                {
                    _pulledProjects.Add(project);
                }
            }
        }

        private void SetDrivePathButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = "Select your Google Drive folder",
                ShowNewFolderButton = false
            };

            if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                _config.GoogleDrivePath = dialog.SelectedPath;
                _config.Save();
                GothamDialog.ShowDialog(this, "Success", $"Google Drive path set to: {dialog.SelectedPath}", "OK", "");
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            // Set closing flag to prevent immediate shutdown
            App.SetClosing();
            
            // Use the same approach as ambient sound
            SoundManager.PlayCloseSync();
            
            // Close immediately after starting the sound
            this.Close();
        }

        private void Maximize_Click(object sender, RoutedEventArgs e)
        {
            if (this.WindowState == WindowState.Maximized)
                this.WindowState = WindowState.Normal;
            else
                this.WindowState = WindowState.Maximized;
        }

        private void Minimize_Click(object sender, RoutedEventArgs e)
        {
            // Store the current state before minimizing
            _stateBeforeMinimize = this.WindowState;
            this.WindowState = WindowState.Minimized;
        }

        private void FileListView_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            var listView = sender as System.Windows.Controls.ListView;
            if (listView == null) return;

            var originalSource = e.OriginalSource as DependencyObject;
            while (originalSource != null && !(originalSource is System.Windows.Controls.ListViewItem))
            {
                originalSource = VisualTreeHelper.GetParent(originalSource);
            }

            if (originalSource is System.Windows.Controls.ListViewItem item)
            {
                // Ensure the item is selected before showing the context menu
                item.IsSelected = true;
            }
        }

        private void OpenFileLocation_Click(object sender, RoutedEventArgs e)
        {
            SoundManager.PlayPopUpAccept();
            FileItem? item = null;
            
            // Check if item is selected in search results
            if (FileListView.SelectedItem is FileItem searchItem)
            {
                item = searchItem;
            }
            // Check if item is selected in frequently used
            else if (RecommendationsListView.SelectedItem is FileItem recommendationItem)
            {
                item = recommendationItem;
            }
            
            if (item != null)
            {
                try
                {
                    SoundManager.PlayPopUpOccurs();
                    Process.Start("explorer.exe", $"/select,\"{item.Path}\"");
                }
                catch (Exception ex)
                {
                    GothamDialog.ShowDialog(this, "Error", $"Error opening file location: {ex.Message}", "OK", "");
                }
            }
        }

        private void CopyPathToClipboard_Click(object sender, RoutedEventArgs e)
        {
            SoundManager.PlayPopUpAccept();
            FileItem? item = null;
            
            // Check if item is selected in search results
            if (FileListView.SelectedItem is FileItem searchItem)
            {
                item = searchItem;
            }
            // Check if item is selected in frequently used
            else if (RecommendationsListView.SelectedItem is FileItem recommendationItem)
            {
                item = recommendationItem;
            }
            
            if (item != null)
            {
                try
                {
                    System.Windows.Clipboard.SetText(item.Path);
                }
                catch (Exception ex)
                {
                    GothamDialog.ShowDialog(this, "Error", $"Error copying path to clipboard: {ex.Message}", "OK", "");
                }
            }
        }

        private void OpenInFileExplorer_Click(object sender, RoutedEventArgs e)
        {
            SoundManager.PlayPopUpAccept();
            FileItem? item = null;
            
            // Check if item is selected in search results
            if (FileListView.SelectedItem is FileItem searchItem)
            {
                item = searchItem;
            }
            // Check if item is selected in frequently used
            else if (RecommendationsListView.SelectedItem is FileItem recommendationItem)
            {
                item = recommendationItem;
            }
            
            if (item != null)
            {
                try
                {
                    SoundManager.PlayPopUpOccurs();
                    Process.Start("explorer.exe", Path.GetDirectoryName(item.Path) ?? item.Path);
                }
                catch (Exception ex)
                {
                    GothamDialog.ShowDialog(this, "Error", $"Error opening file explorer: {ex.Message}", "OK", "");
                }
            }
        }

        private void FileSearchTab_Click(object sender, RoutedEventArgs e)
        {
            SoundManager.PlayMainTabClickFS();
            FileSearchTabButton.IsEnabled = false;
            ProjectSyncTabButton.IsEnabled = true;
            TodoListTabButton.IsEnabled = true;
            FileSearchContentGrid.Visibility = Visibility.Visible;
            ProjectSyncContentGrid.Visibility = Visibility.Collapsed;
            TodoListContentGrid.Visibility = Visibility.Collapsed;
            ProjectSyncSubTabPanel.Visibility = Visibility.Collapsed;
            TodoListSubTabPanel.Visibility = Visibility.Collapsed;
            ProjectPullContentGrid.Visibility = Visibility.Collapsed;
            ProjectPushContentGrid.Visibility = Visibility.Collapsed;
            QuickTodosContentGrid.Visibility = Visibility.Collapsed;
            ProjectTodosContentGrid.Visibility = Visibility.Collapsed;
        }

        private void ProjectSyncTab_Click(object sender, RoutedEventArgs e)
        {
            SoundManager.PlayMainTabClickPS();
            FileSearchTabButton.IsEnabled = true;
            ProjectSyncTabButton.IsEnabled = false;
            TodoListTabButton.IsEnabled = true;
            FileSearchContentGrid.Visibility = Visibility.Collapsed;
            ProjectSyncContentGrid.Visibility = Visibility.Visible;
            TodoListContentGrid.Visibility = Visibility.Collapsed;
            ProjectSyncSubTabPanel.Visibility = Visibility.Visible;
            TodoListSubTabPanel.Visibility = Visibility.Collapsed;
            // Set initial state - show pull by default
            ProjectPullButton.IsEnabled = false;
            ProjectPushButton.IsEnabled = true;
            ProjectPullContentGrid.Visibility = Visibility.Visible;
            ProjectPushContentGrid.Visibility = Visibility.Collapsed;
            QuickTodosContentGrid.Visibility = Visibility.Collapsed;
            ProjectTodosContentGrid.Visibility = Visibility.Collapsed;
        }

        private void ProjectPullButton_Click(object sender, RoutedEventArgs e)
        {
            SoundManager.PlaySubTabClick();
            ProjectPullButton.IsEnabled = false;
            ProjectPushButton.IsEnabled = true;
            ProjectPullContentGrid.Visibility = Visibility.Visible;
            ProjectPushContentGrid.Visibility = Visibility.Collapsed;
        }

        private void ProjectPushButton_Click(object sender, RoutedEventArgs e)
        {
            SoundManager.PlaySubTabClick();
            ProjectPullButton.IsEnabled = true;
            ProjectPushButton.IsEnabled = false;
            ProjectPullContentGrid.Visibility = Visibility.Collapsed;
            ProjectPushContentGrid.Visibility = Visibility.Visible;
        }

        private void SelectPullFolder_Click(object sender, RoutedEventArgs e)
        {
            var folderDialog = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = "Select project folder from Google Drive",
                ShowNewFolderButton = false
            };
            if (folderDialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                PullSourceTextBox.Text = folderDialog.SelectedPath;
                ValidatePullInputs();
            }
        }

        private void SelectPullZip_Click(object sender, RoutedEventArgs e)
        {
            var fileDialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Select project .zip file from Google Drive",
                Filter = "Zip Files (*.zip)|*.zip|All Files|*.*",
                CheckFileExists = true,
                Multiselect = false
            };
            if (fileDialog.ShowDialog() == true)
            {
                PullSourceTextBox.Text = fileDialog.FileName;
                ValidatePullInputs();
            }
        }

        private void ValidatePullInputs()
        {
            string path = PullSourceTextBox.Text;
            bool isValid = (Directory.Exists(path) || (File.Exists(path) && Path.GetExtension(path).Equals(".zip", StringComparison.OrdinalIgnoreCase)))
                && !string.IsNullOrEmpty(PullDestinationTextBox.Text);
            ExecutePullButton.IsEnabled = isValid;
        }

        private void SelectPushLocalProject_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = "Select local project folder to push",
                ShowNewFolderButton = false
            };

            if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                PushLocalProjectTextBox.Text = dialog.SelectedPath;
                ValidatePushInputs();
            }
        }

        private void ValidatePushInputs()
        {
            ExecutePushButton.IsEnabled = !string.IsNullOrEmpty(PushLocalProjectTextBox.Text) &&
                                        Directory.Exists(PushLocalProjectTextBox.Text);
        }

        private void PushLocalProjectTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            ValidatePushInputs();
        }

        private void PullSourceTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            ValidatePullInputs();
        }

        private void PullDestinationTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            ValidatePullInputs();
        }

        private async void ExecutePull_Click(object sender, RoutedEventArgs e)
        {
            SoundManager.PlayPopUpAccept();
            try
            {
                ExecutePullButton.IsEnabled = false;
                PullProgressBar.Value = 0;
                PullStatusTextBlock.Text = "Starting pull operation...";
                
                var sourcePath = PullSourceTextBox.Text;
                var destinationPath = PullDestinationTextBox.Text;

                if (!File.Exists(sourcePath) && !Directory.Exists(sourcePath))
                {
                    GothamDialog.ShowDialog(this, "Error", "Source file or folder does not exist!", "OK", "");
                    return;
                }

                // If source is a zip file
                if (File.Exists(sourcePath) && Path.GetExtension(sourcePath).Equals(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    var projectName = Path.GetFileNameWithoutExtension(sourcePath);
                    var extractFolder = Path.Combine(destinationPath, projectName);

                    var result = GothamDialog.ShowDialog(this, "Extract Zip?", $"The selected project is a zip file. Do you want to extract it to '{extractFolder}'? (If no, the zip will just be copied)", "Yes", "No");
                    if (result != GothamDialog.GothamDialogResult.Accept)
                        return;

                    // Create the destination folder if it doesn't exist
                    if (!Directory.Exists(extractFolder))
                        Directory.CreateDirectory(extractFolder);

                    PullStatusTextBlock.Text = "Extracting zip...";
                    await Task.Run(() => ZipFile.ExtractToDirectory(sourcePath, extractFolder, true));

                    // Add to pulled projects
                    var project = new ProjectItem(projectName, sourcePath, extractFolder);
                    _config.AddPulledProject(project);
                    _config.Save();

                    // Update UI
                    LoadPulledProjects();
                    PullSourceTextBox.Text = string.Empty;
                    PullDestinationTextBox.Text = string.Empty;
                    ValidatePullInputs();

                    PullProgressBar.Value = 100;
                    PullStatusTextBlock.Text = $"Project '{projectName}' extracted successfully!";
                    await Task.Delay(2000);
                    PullProgressBar.Value = 0;
                    PullStatusTextBlock.Text = "Ready to pull";
                    return;
                }

                // If source is a folder, use the existing logic
                // Get the project name from the source path
                var folderProjectName = Path.GetFileName(sourcePath);
                var fullDestinationPath = Path.Combine(destinationPath, folderProjectName);
                if (Directory.Exists(fullDestinationPath))
                {
                    var result = GothamDialog.ShowDialog(this, "Project Exists", $"Project '{folderProjectName}' already exists in the destination. Do you want to overwrite it?", "Yes", "No");
                    if (result != GothamDialog.GothamDialogResult.Accept)
                        return;
                    Directory.Delete(fullDestinationPath, true);
                }
                PullStatusTextBlock.Text = "Counting files...";
                var totalFiles = CountFiles(sourcePath);
                var currentFile = 0;
                await Task.Run(() => CopyDirectoryWithProgress(sourcePath, fullDestinationPath, totalFiles, ref currentFile, 
                    (progress, status) => 
                    {
                        Dispatcher.Invoke(() => 
                        {
                            PullProgressBar.Value = progress;
                            PullStatusTextBlock.Text = status;
                        });
                    }));
                var folderProject = new ProjectItem(folderProjectName, sourcePath, fullDestinationPath);
                _config.AddPulledProject(folderProject);
                _config.Save();
                LoadPulledProjects();
                PullSourceTextBox.Text = string.Empty;
                PullDestinationTextBox.Text = string.Empty;
                ValidatePullInputs();
                PullProgressBar.Value = 100;
                PullStatusTextBlock.Text = $"Project '{folderProjectName}' pulled successfully!";
                await Task.Delay(2000);
                PullProgressBar.Value = 0;
                PullStatusTextBlock.Text = "Ready to pull";
            }
            catch (Exception ex)
            {
                GothamDialog.ShowDialog(this, "Error", $"Error pulling project: {ex.Message}", "OK", "");
                PullStatusTextBlock.Text = "Error occurred";
            }
            finally
            {
                ExecutePullButton.IsEnabled = true;
            }
        }

        private int CountFiles(string directory)
        {
            int count = 0;
            try
            {
                count += Directory.GetFiles(directory).Length;
                foreach (var subDir in Directory.GetDirectories(directory))
                {
                    count += CountFiles(subDir);
                }
            }
            catch
            {
                // Ignore access errors
            }
            return count;
        }

        private void CopyDirectoryWithProgress(string sourceDir, string destinationDir, int totalFiles, ref int currentFile, Action<double, string> progressCallback)
        {
            var dir = new DirectoryInfo(sourceDir);
            DirectoryInfo[] dirs = dir.GetDirectories();

            // Create the destination directory
            if (!Directory.Exists(destinationDir))
            {
                Directory.CreateDirectory(destinationDir);
            }

            // Copy files
            foreach (FileInfo file in dir.GetFiles())
            {
                try
                {
                    string targetFilePath = Path.Combine(destinationDir, file.Name);
                    file.CopyTo(targetFilePath, true);
                    currentFile++;
                    
                    var progress = (double)currentFile / totalFiles * 100;
                    progressCallback(progress, $"Copying {file.Name}... ({currentFile}/{totalFiles})");
                }
                catch
                {
                    // Continue with other files
                }
            }

            // Copy subdirectories
            foreach (DirectoryInfo subDir in dirs)
            {
                try
                {
                    string newDestinationDir = Path.Combine(destinationDir, subDir.Name);
                    CopyDirectoryWithProgress(subDir.FullName, newDestinationDir, totalFiles, ref currentFile, progressCallback);
                }
                catch
                {
                    // Continue with other directories
                }
            }
        }

        private async void ExecutePush_Click(object sender, RoutedEventArgs e)
        {
            SoundManager.PlayPopUpAccept();
            try
            {
                ExecutePushButton.IsEnabled = false;
                PushProgressBar.Value = 0;
                PushStatusTextBlock.Text = "Starting push operation...";
                var localProjectPath = PushLocalProjectTextBox.Text;

                if (!Directory.Exists(localProjectPath))
                {
                    GothamDialog.ShowDialog(this, "Error", "Local project folder does not exist!", "OK", "");
                    return;
                }

                var project = _config.GetProjectByLocalPath(localProjectPath);
                bool isNewCloudProject = false;
                if (project == null)
                {
                    var result = GothamDialog.ShowDialog(this, "Set Google Drive Location", "This project was not pulled using this tool. Do you want to set a Google Drive project location for it?", "Yes", "No");
                    if (result != GothamDialog.GothamDialogResult.Accept)
                    {
                        // User chose not to set a location
                        PushStatusTextBlock.Text = "Push cancelled.";
                        return;
                    }
                    
                    // Let user select the Google Drive location
                    var dialog = new System.Windows.Forms.FolderBrowserDialog
                    {
                        Description = "Select Google Drive project location",
                        ShowNewFolderButton = true
                    };

                    if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                    {
                        var projectName = Path.GetFileName(localProjectPath);
                        var selectedDrivePath = dialog.SelectedPath;
                        
                        // Create a new project entry
                        project = new ProjectItem(projectName, selectedDrivePath, localProjectPath);
                        _config.AddPulledProject(project);
                        _config.Save();
                        isNewCloudProject = true;
                    }
                    else
                    {
                        // User cancelled folder selection
                        PushStatusTextBlock.Text = "Push cancelled.";
                        return;
                    }
                }

                var sourcePath = project.SourcePath;
                bool sourceIsZip = File.Exists(sourcePath) && Path.GetExtension(sourcePath).Equals(".zip", StringComparison.OrdinalIgnoreCase);
                bool sourceIsFolder = Directory.Exists(sourcePath);

                if (isNewCloudProject)
                {
                    // For new projects: copy the entire local folder (including the folder itself) into the selected Google Drive location
                    PushStatusTextBlock.Text = "Copying project to Google Drive...";
                    string localFolderName = Path.GetFileName(localProjectPath.TrimEnd(Path.DirectorySeparatorChar));
                    string destinationPath = Path.Combine(sourcePath, localFolderName);
                    await Task.Run(() => CopyDirectory(localProjectPath, destinationPath, true, false));
                    
                    // Only zip if the checkbox is checked
                    if (ConvertToZipCheckBox.IsChecked == true)
                    {
                        PushStatusTextBlock.Text = "Zipping local project...";
                        string localZipPath = localProjectPath.TrimEnd(Path.DirectorySeparatorChar) + ".zip";
                        await Task.Run(() => ZipFile.CreateFromDirectory(localProjectPath, localZipPath, CompressionLevel.Optimal, false));
                    }
                    
                    // Remove project from config after successful push
                    _config.RemoveProjectAfterPush(localProjectPath);
                    _config.Save();
                    
                    string successMessage = ConvertToZipCheckBox.IsChecked == true 
                        ? $"Project '{project.ProjectName}' pushed and zipped successfully!"
                        : $"Project '{project.ProjectName}' pushed successfully!";
                    PushStatusTextBlock.Text = successMessage;
                    await Task.Delay(2000);
                    PushStatusTextBlock.Text = "Ready to push";
                    return;
                }
                else
                {
                    // Only create a backup if this is NOT a new cloud project
                    bool shouldBackup = false;
                    if (sourceIsZip)
                    {
                        shouldBackup = File.Exists(sourcePath);
                    }
                    else if (sourceIsFolder)
                    {
                        // Check if the folder contains any files or subfolders
                        shouldBackup = Directory.EnumerateFileSystemEntries(sourcePath).Any();
                    }

                    if (CreateBackupCheckBox.IsChecked == true && shouldBackup)
                {
                    if (sourceIsZip)
                    {
                        var backupZipPath = sourcePath + "_backup_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".zip";
                        PushStatusTextBlock.Text = "Creating backup zip...";
                        await Task.Run(() => File.Copy(sourcePath, backupZipPath, true));
                    }
                    else if (sourceIsFolder)
                    {
                        // Place backup zip in the parent directory of the project folder
                        var parentDir = Directory.GetParent(sourcePath)?.FullName ?? sourcePath;
                        var backupZipPath = Path.Combine(parentDir, "backup_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".zip");
                        PushStatusTextBlock.Text = "Creating backup zip...";
                        await Task.Run(() => ZipFile.CreateFromDirectory(sourcePath, backupZipPath, CompressionLevel.Optimal, false));
                    }
                }
            }

            if (sourceIsFolder)
            {
                // Count total files for progress
                PushStatusTextBlock.Text = "Counting files...";
                var totalFiles = CountFiles(localProjectPath);
                var currentFile = 0;

                // Copy the contents of the local project folder directly into the source folder
                // This replaces the existing contents instead of creating a nested folder
                await Task.Run(() => CopyDirectoryWithProgress(localProjectPath, sourcePath, totalFiles, ref currentFile, (progress, status) =>
                {
                    Dispatcher.Invoke(() =>
                    {
                        PushProgressBar.Value = progress;
                        PushStatusTextBlock.Text = status;
                    });
                }));
            }

            // Update push date
            _config.UpdateProjectPushDate(localProjectPath);
            
            // Only zip if the checkbox is checked
            if (ConvertToZipCheckBox.IsChecked == true)
            {
                // Zip the local project folder if not already zipped, then delete the folder
                string zipPath = localProjectPath.TrimEnd(Path.DirectorySeparatorChar) + ".zip";
                if (!File.Exists(zipPath))
                {
                    PushStatusTextBlock.Text = "Zipping local project...";
                    string localZipPath = localProjectPath.TrimEnd(Path.DirectorySeparatorChar) + ".zip";
                    await Task.Run(() => ZipFile.CreateFromDirectory(localProjectPath, localZipPath, CompressionLevel.Optimal, false));
                }
                // Delete the local project folder after zipping
                if (Directory.Exists(localProjectPath))
                {
                    try { Directory.Delete(localProjectPath, true); } catch { /* ignore errors */ }
                }
            }

            // Remove project from config after successful push
            _config.RemoveProjectAfterPush(localProjectPath);
            _config.Save();

            // Show completion status
            PushProgressBar.Value = 100;
            string finalSuccessMessage = ConvertToZipCheckBox.IsChecked == true 
                ? $"Project '{project.ProjectName}' pushed and zipped successfully!"
                : $"Project '{project.ProjectName}' pushed successfully!";
            PushStatusTextBlock.Text = finalSuccessMessage;
            LoadPulledProjects(); // Refresh pulled projects list
            await Task.Delay(2000);
            PushProgressBar.Value = 0;
            PushStatusTextBlock.Text = "Ready to push";
        }
        catch (Exception ex)
        {
            GothamDialog.ShowDialog(this, "Error", $"Error pushing project: {ex.Message}", "OK", "");
            PushStatusTextBlock.Text = "Error occurred";
        }
        finally
        {
            ExecutePushButton.IsEnabled = true;
        }
    }

        private void OpenPulledProject_Click(object sender, RoutedEventArgs e)
        {
            if (sender is System.Windows.Controls.Button button && button.Tag is string localPath)
            {
                try
                {
                    SoundManager.PlayPopUpOccurs();
                    Process.Start("explorer.exe", localPath);
                }
                catch (Exception ex)
                {
                    GothamDialog.ShowDialog(this, "Error", $"Error opening project: {ex.Message}", "OK", "");
                }
            }
        }

        private void ClearPulledProjects_Click(object sender, RoutedEventArgs e)
        {
            var result = GothamDialog.ShowDialog(this, "Clear Projects", "Are you sure you want to clear all pulled projects? This will remove them from the list but won't delete the actual files.", "Yes", "No");
            
            if (result == GothamDialog.GothamDialogResult.Accept)
            {
                _config.PulledProjects.Clear();
                _config.Save();
                LoadPulledProjects();
            }
        }

        private void ClearRecommendations_Click(object sender, RoutedEventArgs e)
        {
            _config.FileUsage.Clear();
            _config.Save();
            UpdateRecommendations();
        }

        private void CopyDirectory(string sourceDir, string destinationDir, bool overwrite = true, bool includeHidden = false)
        {
            var dir = new DirectoryInfo(sourceDir);
            DirectoryInfo[] dirs = dir.GetDirectories();

            // Create the destination directory
            if (!Directory.Exists(destinationDir))
            {
                Directory.CreateDirectory(destinationDir);
            }

            // Copy files
            foreach (FileInfo file in dir.GetFiles())
            {
                if (!includeHidden && (file.Attributes & FileAttributes.Hidden) == FileAttributes.Hidden)
                    continue;

                string targetFilePath = Path.Combine(destinationDir, file.Name);
                file.CopyTo(targetFilePath, overwrite);
            }

            // Copy subdirectories
            foreach (DirectoryInfo subDir in dirs)
            {
                if (!includeHidden && (subDir.Attributes & FileAttributes.Hidden) == FileAttributes.Hidden)
                    continue;

                string newDestinationDir = Path.Combine(destinationDir, subDir.Name);
                CopyDirectory(subDir.FullName, newDestinationDir, overwrite, includeHidden);
            }
        }

        private void ClearDirectory(string directoryPath)
        {
            if (!Directory.Exists(directoryPath))
                return;

            var dir = new DirectoryInfo(directoryPath);

            // Delete all files
            foreach (FileInfo file in dir.GetFiles())
            {
                try
                {
                    file.Delete();
                }
                catch
                {
                    // Continue with other files if one fails
                }
            }

            // Delete all subdirectories
            foreach (DirectoryInfo subDir in dir.GetDirectories())
            {
                try
                {
                    subDir.Delete(true); // true = recursive delete
                }
                catch
                {
                    // Continue with other directories if one fails
                }
            }
        }

        private void SelectPullDestination_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = "Select local destination folder",
                ShowNewFolderButton = true
            };

            if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                PullDestinationTextBox.Text = dialog.SelectedPath;
                ValidatePullInputs();
            }
        }

        private void SetAsPullSource_Click(object sender, RoutedEventArgs e)
        {
            SoundManager.PlayPopUpAccept();
            FileItem? item = null;
            
            // Check if item is selected in search results
            if (FileListView.SelectedItem is FileItem searchItem)
            {
                item = searchItem;
            }
            // Check if item is selected in frequently used
            else if (RecommendationsListView.SelectedItem is FileItem recommendationItem)
            {
                item = recommendationItem;
            }
            
            if (item != null)
            {
                // Switch to Project Sync tab and Pull Project subtab
                ProjectSyncTabButton.IsEnabled = false;
                FileSearchTabButton.IsEnabled = true;
                FileSearchContentGrid.Visibility = Visibility.Collapsed;
                ProjectSyncContentGrid.Visibility = Visibility.Visible;
                ProjectSyncSubTabPanel.Visibility = Visibility.Visible;
                ProjectPullButton.IsEnabled = false;
                ProjectPushButton.IsEnabled = true;
                ProjectPullContentGrid.Visibility = Visibility.Visible;
                ProjectPushContentGrid.Visibility = Visibility.Collapsed;

                // Set the pull source
                PullSourceTextBox.Text = item.Path;
                ValidatePullInputs();
            }
        }

        private void ListView_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
        {
            SoundManager.PlayHover();
        }

        private void ListViewItem_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (sender is Border border && border.DataContext is FileItem item)
            {
                if (_lastHoveredItem != item.Path)
                {
                    SoundManager.PlayHover();
                    _lastHoveredItem = item.Path;
                }
            }
        }

        private void ListViewItem_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (sender is Border border && border.DataContext is FileItem item)
            {
                if (_lastHoveredItem == item.Path)
                {
                    _lastHoveredItem = null;
                }
            }
        }

        protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        protected override void OnClosed(EventArgs e)
        {
            SoundManager.PlayCloseSync();
            base.OnClosed(e);
        }

        private void MainWindow_Closing(object? sender, CancelEventArgs e)
        {
            if (!_closeSoundPlayed)
            {
                e.Cancel = true;
                _closeSoundPlayed = true;
                this.Hide(); // Fenster sofort verstecken
                SoundManager.PlayCloseSync(); // NAudio-Sound abspielen
                System.Threading.Thread.Sleep(2000); // Warte, bis der Sound fertig ist (ggf. anpassen)
                System.Windows.Application.Current.Shutdown(); // Prozess beenden
            }
        }

        private void SettingsButton_Click(object sender, RoutedEventArgs e)
        {
            var settings = new SettingsOverlay(_config) { Owner = this };
            settings.ShowDialog();
        }

        private void MainContent_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // Clear selections when clicking on empty main content area
            ClearAllSelections();
        }

        private void FileSearchContent_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // Clear selections when clicking on empty file search content area
            ClearAllSelections();
        }

        private void ProjectSyncContent_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // Clear selections when clicking on empty project sync content area
            ClearAllSelections();
        }

        private void LeftPanel_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // Clear selections when clicking on empty left panel area
            ClearAllSelections();
        }

        private void RightPanel_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // Clear selections when clicking on empty right panel area
            ClearAllSelections();
        }

        private void ClearAllSelections()
        {
            // Clear selections from both ListViews
            FileListView.SelectedItem = null;
            RecommendationsListView.SelectedItem = null;
        }

        // To-Do List Tab Methods
        private void TodoListTab_Click(object sender, RoutedEventArgs e)
        {
            SoundManager.PlayMainTabClickPS();
            FileSearchTabButton.IsEnabled = true;
            ProjectSyncTabButton.IsEnabled = true;
            TodoListTabButton.IsEnabled = false;
            FileSearchContentGrid.Visibility = Visibility.Collapsed;
            ProjectSyncContentGrid.Visibility = Visibility.Collapsed;
            TodoListContentGrid.Visibility = Visibility.Visible;
            ProjectSyncSubTabPanel.Visibility = Visibility.Collapsed;
            TodoListSubTabPanel.Visibility = Visibility.Visible;
            // Set initial state - show quick todos by default
            QuickTodosButton.IsEnabled = false;
            ProjectTodosButton.IsEnabled = true;
            QuickTodosContentGrid.Visibility = Visibility.Visible;
            ProjectTodosContentGrid.Visibility = Visibility.Collapsed;
        }

        private void QuickTodosButton_Click(object sender, RoutedEventArgs e)
        {
            SoundManager.PlaySubTabClick();
            QuickTodosButton.IsEnabled = false;
            ProjectTodosButton.IsEnabled = true;
            QuickTodosContentGrid.Visibility = Visibility.Visible;
            ProjectTodosContentGrid.Visibility = Visibility.Collapsed;
        }

        private void ProjectTodosButton_Click(object sender, RoutedEventArgs e)
        {
            SoundManager.PlaySubTabClick();
            QuickTodosButton.IsEnabled = true;
            ProjectTodosButton.IsEnabled = false;
            QuickTodosContentGrid.Visibility = Visibility.Collapsed;
            ProjectTodosContentGrid.Visibility = Visibility.Visible;
        }

        // To-Do Data Management
        private void LoadTodos()
        {
            try
            {
                if (string.IsNullOrEmpty(_config.TodoJsonPath) || !File.Exists(_config.TodoJsonPath))
                {
                    return;
                }

                var json = File.ReadAllText(_config.TodoJsonPath);
                var todoData = JsonConvert.DeserializeObject<TodoData>(json);
                
                if (todoData != null)
                {
                    _quickTodos.Clear();
                    _projectTodos.Clear();
                    
                    foreach (var todo in todoData.QuickTodos)
                    {
                        _quickTodos.Add(todo);
                    }

                    foreach (var todo in todoData.ProjectTodos)
                    {
                        // Sortiere jede enthaltene Taskliste
                        SortTasks(todo.Tasks);

                        _projectTodos.Add(todo);
                    }
                    
                    // Sort Project Todos by priority (5 highest, 1 lowest)
                    SortProjectTodos();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error loading todos: {ex.Message}");
            }
        }

        private void SaveTodos()
        {
            try
            {
                if (string.IsNullOrEmpty(_config.TodoJsonPath))
                {
                    return;
                }

                var directory = Path.GetDirectoryName(_config.TodoJsonPath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                var todoData = new TodoData
                {
                    QuickTodos = _quickTodos.ToList(),
                    ProjectTodos = _projectTodos.ToList()
                };

                var settings = new JsonSerializerSettings
                {
                    Formatting = Formatting.Indented,
                    ReferenceLoopHandling = ReferenceLoopHandling.Ignore
                };

                var json = JsonConvert.SerializeObject(todoData, settings);
                File.WriteAllText(_config.TodoJsonPath, json);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error saving todos: {ex.Message}");
            }
        }

        // Quick To-Do Methods
        private void QuickTodoTextBox_GotFocus(object sender, RoutedEventArgs e)
        {
            if (QuickTodoTextBox.Text == "Enter a quick to-do item...")
            {
                QuickTodoTextBox.Text = "";
                QuickTodoTextBox.Foreground = System.Windows.Media.Brushes.White;
            }
        }

        private void QuickTodoTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(QuickTodoTextBox.Text))
            {
                QuickTodoTextBox.Text = "Enter a quick to-do item...";
                QuickTodoTextBox.Foreground = System.Windows.Media.Brushes.Gray;
            }
        }

        private void QuickTodoTextBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                AddQuickTodo();
                e.Handled = true;
            }
        }

        private void AddQuickTodo_Click(object sender, RoutedEventArgs e)
        {
            SoundManager.PlayPopUpAccept();
            AddQuickTodo();
        }

        private void AddQuickTodo()
        {
            var text = QuickTodoTextBox.Text.Trim();
            if (!string.IsNullOrEmpty(text) && text != "Enter a quick to-do item...")
            {
                var todo = new TodoItem(text);
                _quickTodos.Add(todo);
                QuickTodoTextBox.Text = "Enter a quick to-do item...";
                QuickTodoTextBox.Foreground = System.Windows.Media.Brushes.Gray;
                SaveTodos();
            }
        }

        private void QuickTodo_CheckedChanged(object sender, RoutedEventArgs e)
        {
            if (_suppressCheckboxSounds) return;
            if (sender is System.Windows.Controls.CheckBox cb)
            {
                if (cb.IsChecked == true)
                    SoundManager.PlayPopUpAccept();
                else
                    SoundManager.PlayPopUpDecline();
            }
            SaveTodos();
        }

        private void DeleteQuickTodo_Click(object sender, RoutedEventArgs e)
        {
            if (sender is System.Windows.Controls.Button button && button.Tag is TodoItem todo)
            {
                _quickTodos.Remove(todo);
                SaveTodos();
            }
        }

        private void ClearCompletedQuickTodos_Click(object sender, RoutedEventArgs e)
        {
            var completedTodos = _quickTodos.Where(t => t.IsCompleted).ToList();
            foreach (var todo in completedTodos)
            {
                _quickTodos.Remove(todo);
            }
            SaveTodos();
        }

        // Project To-Do Methods
        private void ProjectTodoTextBox_GotFocus(object sender, RoutedEventArgs e)
        {
            if (ProjectTodoTextBox.Text == "Enter project name...")
            {
                ProjectTodoTextBox.Text = "";
                ProjectTodoTextBox.Foreground = System.Windows.Media.Brushes.White;
            }
        }

        private void ProjectTodoTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(ProjectTodoTextBox.Text))
            {
                ProjectTodoTextBox.Text = "Enter project name...";
                ProjectTodoTextBox.Foreground = System.Windows.Media.Brushes.Gray;
            }
        }

        private void ProjectTodoProjectTextBox_GotFocus(object sender, RoutedEventArgs e)
        {
            if (ProjectTodoProjectTextBox.Text == "Project description (optional)")
            {
                ProjectTodoProjectTextBox.Text = "";
                ProjectTodoProjectTextBox.Foreground = System.Windows.Media.Brushes.White;
            }
        }

        private void ProjectTodoProjectTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(ProjectTodoProjectTextBox.Text))
            {
                ProjectTodoProjectTextBox.Text = "Project description (optional)";
                ProjectTodoProjectTextBox.Foreground = System.Windows.Media.Brushes.Gray;
            }
        }

        private void ProjectTodoPriorityTextBox_GotFocus(object sender, RoutedEventArgs e)
        {
            if (ProjectTodoPriorityTextBox.Text == "Priority (1-5, optional)")
            {
                ProjectTodoPriorityTextBox.Text = "";
                ProjectTodoPriorityTextBox.Foreground = System.Windows.Media.Brushes.White;
            }
        }

        private void ProjectTodoPriorityTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(ProjectTodoPriorityTextBox.Text))
            {
                ProjectTodoPriorityTextBox.Text = "Priority (1-5, optional)";
                ProjectTodoPriorityTextBox.Foreground = System.Windows.Media.Brushes.Gray;
            }
        }

        private void ProjectTodoTextBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                AddProjectTodo();
                e.Handled = true;
            }
        }

        private void AddProjectTodo_Click(object sender, RoutedEventArgs e)
        {
            SoundManager.PlayPopUpAccept();
            AddProjectTodo();
        }

        private void AddProjectTodo()
        {
            var text = ProjectTodoTextBox.Text.Trim();
            if (!string.IsNullOrEmpty(text) && text != "Enter project name...")
            {
                var project = ProjectTodoProjectTextBox.Text.Trim();
                if (project == "Project description (optional)")
                    project = "";
                
                var priority = ProjectTodoPriorityTextBox.Text.Trim();
                if (priority == "Priority (1-5, optional)")
                    priority = "";

                var todo = new TodoItem(text, project, priority);
                _projectTodos.Add(todo);
                
                // Sort Project Todos by priority (5 highest, 1 lowest)
                SortProjectTodos();
                
                ProjectTodoTextBox.Text = "Enter project name...";
                ProjectTodoTextBox.Foreground = System.Windows.Media.Brushes.Gray;
                ProjectTodoProjectTextBox.Text = "Project description (optional)";
                ProjectTodoProjectTextBox.Foreground = System.Windows.Media.Brushes.Gray;
                ProjectTodoPriorityTextBox.Text = "Priority (1-5, optional)";
                ProjectTodoPriorityTextBox.Foreground = System.Windows.Media.Brushes.Gray;
                SaveTodos();
            }
        }

        private void ProjectTodo_CheckedChanged(object sender, RoutedEventArgs e)
        {
            if (_suppressCheckboxSounds) return;
            if (sender is System.Windows.Controls.CheckBox cb)
            {
                if (cb.IsChecked == true)
                    SoundManager.PlayPopUpAccept();
                else
                    SoundManager.PlayPopUpDecline();
            }
            SaveTodos();
        }

        private void ProjectTodo_PriorityChanged(object sender, RoutedEventArgs e)
        {
            // Re-sort Project Todos when priority changes
            SortProjectTodos();
            SaveTodos();
        }

        private void DeleteProjectTodo_Click(object sender, RoutedEventArgs e)
        {
            if (sender is System.Windows.Controls.Button button && button.Tag is TodoItem todo)
            {
                _projectTodos.Remove(todo);
                SaveTodos();
            }
        }

        private void ClearCompletedProjectTodos_Click(object sender, RoutedEventArgs e)
        {
            var completedTodos = _projectTodos.Where(t => t.IsCompleted).ToList();
            foreach (var todo in completedTodos)
            {
                _projectTodos.Remove(todo);
            }
            SaveTodos();
        }

        // Mouse event handlers for To-Do content
        private void TodoListContent_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // Handle mouse events for To-Do content
        }

        // Selection handling for Project Todos
        private void ProjectTodosListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Handle selection changes
        }

        private void ProjectTodosListView_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (ProjectTodosListView.SelectedItem is TodoItem projectTodo)
            {
                SoundManager.PlayPopUpOccurs();
                _currentProjectTodo = projectTodo;
                TaskDialogListView.ItemsSource = projectTodo.Tasks;
                SubtaskDialogOverlay.Visibility = Visibility.Visible;
                TaskTextBox.Focus();
            }
        }

        // Subtask functionality
        private void AddTasks_Click(object sender, RoutedEventArgs e)
        {
            if (sender is System.Windows.Controls.Button button && button.Tag is TodoItem projectTodo)
            {
                SoundManager.PlayPopUpOccurs();
                _currentProjectTodo = projectTodo;
                TaskDialogListView.ItemsSource = projectTodo.Tasks;
                SubtaskDialogOverlay.Visibility = Visibility.Visible;
                TaskTextBox.Focus();
            }
        }

        private void TaskTextBox_GotFocus(object sender, RoutedEventArgs e)
        {
            if (TaskTextBox.Text == "Enter task...")
            {
                TaskTextBox.Text = "";
                TaskTextBox.Foreground = System.Windows.Media.Brushes.White;
            }
        }

        private void TaskTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(TaskTextBox.Text))
            {
                TaskTextBox.Text = "Enter task...";
                TaskTextBox.Foreground = System.Windows.Media.Brushes.Gray;
            }
        }

        private void TaskTextBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Enter)
            {
                AddTask();
            }
        }

        private void AddTask_Click(object sender, RoutedEventArgs e)
        {
            AddTask();
        }

        private static int GetPriorityRank(string priority)
        {
            // Handle numeric priorities (1-5) where 5 is highest priority
            if (int.TryParse(priority, out int numericPriority))
            {
                // Invert the ranking so that 5 becomes 0 (highest), 1 becomes 4 (lowest)
                return 5 - numericPriority;
            }
            
            // Handle text priorities as fallback
            return priority.ToLower() switch
            {
                "5" => 0,
                "4" => 1,
                "3" => 2,
                "2" => 3,
                "1" => 4,
                "high" => 0,
                "medium" => 2,
                "low" => 4,
                _ => 5 // Default for empty or invalid priorities
            };
        }

        private void SortProjectTodos()
        {
            // Sort Project Todos by priority (5 highest, 1 lowest)
            var sortedTodos = _projectTodos.OrderBy(t => GetPriorityRank(t.Priority)).ToList();
            _projectTodos.Clear();
            foreach (var item in sortedTodos)
            {
                _projectTodos.Add(item);
            }
        }

        private void AddTask()
        {
            if (_currentProjectTodo == null) return;
            var text = TaskTextBox.Text.Trim();
            if (!string.IsNullOrEmpty(text) && text != "Enter task...")
            {
                var task = new TodoItem(text);
                _currentProjectTodo.Tasks.Add(task);

                TaskTextBox.Text = "";
                TaskTextBox.Foreground = System.Windows.Media.Brushes.Gray;

                SoundManager.PlayPopUpAccept();
                SaveTodos();

                // Sort tasks without reassigning the collection
                SortTasks(_currentProjectTodo.Tasks);
            }
        }

        private void SortTasks(ObservableCollection<TodoItem> tasks)
        {
            var sortedTasks = tasks.OrderBy(t => GetPriorityRank(t.Priority)).ToList();
            tasks.Clear();
            foreach (var task in sortedTasks)
            {
                tasks.Add(task);
            }
        }

        private void Task_CheckedChanged(object sender, RoutedEventArgs e)
        {
            if (_suppressCheckboxSounds) return;
            if (sender is System.Windows.Controls.CheckBox cb)
            {
                if (cb.IsChecked == true)
                    SoundManager.PlayPopUpAccept();
                else
                    SoundManager.PlayPopUpDecline();
            }
            SaveTodos();
        }

        private void TaskDialog_CheckedChanged(object sender, RoutedEventArgs e)
        {
            if (_suppressCheckboxSounds) return;
            if (sender is System.Windows.Controls.CheckBox cb)
            {
                if (cb.IsChecked == true)
                    SoundManager.PlayPopUpAccept();
                else
                    SoundManager.PlayPopUpDecline();
            }
            SaveTodos();
        }

        private void DeleteTask_Click(object sender, RoutedEventArgs e)
        {
            if (_currentProjectTodo == null) return;
            if (sender is System.Windows.Controls.Button button && button.Tag is TodoItem task)
            {
                _currentProjectTodo.Tasks.Remove(task);
                SaveTodos();
            }
        }

        private void DeleteTaskDialog_Click(object sender, RoutedEventArgs e)
        {
            if (_currentProjectTodo == null) return;
            if (sender is System.Windows.Controls.Button button && button.Tag is TodoItem task)
            {
                _currentProjectTodo.Tasks.Remove(task);
                SaveTodos();
            }
        }

        private void CloseTaskDialog_Click(object sender, RoutedEventArgs e)
        {
            SoundManager.PlayPopUpDecline();
            SubtaskDialogOverlay.Visibility = Visibility.Collapsed;
            _currentProjectTodo = null;
        }

        private void TaskDialogOverlay_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            SubtaskDialogOverlay.Visibility = Visibility.Collapsed;
            _currentProjectTodo = null;
        }

        private void SubtaskDialogOverlay_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            SubtaskDialogOverlay.Visibility = Visibility.Collapsed;
            _currentProjectTodo = null;
        }

        // Click away to deselect functionality
        private void ProjectTodosContent_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // Deselect when clicking on empty space
            ProjectTodosListView.SelectedItem = null;
        }

        private void QuickTodosContent_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // Deselect when clicking on empty space
            QuickTodosListView.SelectedItem = null;
        }

        private void AnyCheckBox_CheckedChanged(object sender, RoutedEventArgs e)
        {
            if (_suppressCheckboxSounds) return;
            if (sender is System.Windows.Controls.CheckBox cb)
            {
                if (cb.IsChecked == true)
                    SoundManager.PlayPopUpAccept();
                else
                    SoundManager.PlayPopUpDecline();
            }
        }

        private void MaximizeToWorkArea()
        {
            this.WindowState = WindowState.Normal;
            this.Left = SystemParameters.WorkArea.Left;
            this.Top = SystemParameters.WorkArea.Top;
            this.Width = SystemParameters.WorkArea.Width;
            this.Height = SystemParameters.WorkArea.Height;
        }
    }
}