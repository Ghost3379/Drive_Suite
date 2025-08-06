namespace GDrive_File_Manager
{
    public class FileItem
    {
        public string Name { get; set; } = string.Empty;
        public string Path { get; set; } = string.Empty;
        public string Size { get; set; } = string.Empty;
        public bool IsDirectory { get; set; }
        public DateTime LastModified { get; set; }
        public long FileSize { get; set; }

        public FileItem(string name, string path, bool isDirectory = false)
        {
            Name = name;
            Path = path;
            IsDirectory = isDirectory;
            LastModified = DateTime.Now;
        }
    }

    public class ProjectItem
    {
        public string ProjectName { get; set; } = string.Empty;
        public string SourcePath { get; set; } = string.Empty;
        public string LocalPath { get; set; } = string.Empty;
        public DateTime PulledDate { get; set; }
        public DateTime? LastPushedDate { get; set; }

        public ProjectItem(string projectName, string sourcePath, string localPath)
        {
            ProjectName = projectName;
            SourcePath = sourcePath;
            LocalPath = localPath;
            PulledDate = DateTime.Now;
        }
    }
} 