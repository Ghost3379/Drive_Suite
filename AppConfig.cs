using Newtonsoft.Json;
using System.IO;

namespace GDrive_File_Manager
{
    public class AppConfig
    {
        public string GoogleDrivePath { get; set; } = string.Empty;
        public string TodoJsonPath { get; set; } = @"G:\Meine Ablage\10-Gotham Project\15-Tools\151-GDrive Manager\data\to-do.json";
        public Dictionary<string, int> FileUsage { get; set; } = new();
        public List<ProjectItem> PulledProjects { get; set; } = new();
        public double Volume { get; set; } = 1.0;
        public double AmbientVolume { get; set; } = 1.0;
        public double UIVolume { get; set; } = 1.0;
        public bool Mute { get; set; } = false;

        private static readonly string ConfigPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "GoogleDriveFileManager",
            "config.json");

        public static AppConfig Load()
        {
            try
            {
                if (File.Exists(ConfigPath))
                {
                    var json = File.ReadAllText(ConfigPath);
                    return JsonConvert.DeserializeObject<AppConfig>(json) ?? new AppConfig();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error loading config: {ex.Message}");
            }

            return new AppConfig();
        }

        public void Save()
        {
            try
            {
                var directory = Path.GetDirectoryName(ConfigPath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                var json = JsonConvert.SerializeObject(this, Formatting.Indented);
                File.WriteAllText(ConfigPath, json);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error saving config: {ex.Message}");
            }
        }

        public void IncrementFileUsage(string filePath)
        {
            if (FileUsage.ContainsKey(filePath))
                FileUsage[filePath]++;
            else
                FileUsage[filePath] = 1;
        }

        public void AddPulledProject(ProjectItem project)
        {
            // Remove existing project with same local path
            PulledProjects.RemoveAll(p => p.LocalPath.Equals(project.LocalPath, StringComparison.OrdinalIgnoreCase));
            PulledProjects.Add(project);
        }

        public ProjectItem? GetProjectByLocalPath(string localPath)
        {
            return PulledProjects.FirstOrDefault(p => p.LocalPath.Equals(localPath, StringComparison.OrdinalIgnoreCase));
        }

        public void UpdateProjectPushDate(string localPath)
        {
            var project = GetProjectByLocalPath(localPath);
            if (project != null)
            {
                project.LastPushedDate = DateTime.Now;
            }
        }

        public void RemoveProjectAfterPush(string localPath)
        {
            PulledProjects.RemoveAll(p => p.LocalPath.Equals(localPath, StringComparison.OrdinalIgnoreCase));
        }
    }
} 