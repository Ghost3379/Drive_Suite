using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Collections.ObjectModel;

namespace GDrive_File_Manager
{
    public class TodoItem : INotifyPropertyChanged
    {
        private string _text = string.Empty;
        private bool _isCompleted;
        private string _project = string.Empty;
        private string _priority = string.Empty;
        private DateTime _createdDate;
        private ObservableCollection<TodoItem> _tasks;

        public string Text
        {
            get => _text;
            set
            {
                _text = value;
                OnPropertyChanged();
            }
        }

        public bool IsCompleted
        {
            get => _isCompleted;
            set
            {
                _isCompleted = value;
                OnPropertyChanged();
            }
        }

        public string Project
        {
            get => _project;
            set
            {
                _project = value;
                OnPropertyChanged();
            }
        }

        public string Priority
        {
            get => _priority;
            set
            {
                _priority = value;
                OnPropertyChanged();
            }
        }

        public DateTime CreatedDate
        {
            get => _createdDate;
            set
            {
                _createdDate = value;
                OnPropertyChanged();
            }
        }

        public ObservableCollection<TodoItem> Tasks
        {
            get => _tasks;
            set
            {
                _tasks = value;
                OnPropertyChanged();
            }
        }

        public TodoItem()
        {
            CreatedDate = DateTime.Now;
            _tasks = new ObservableCollection<TodoItem>();
        }

        public TodoItem(string text, string project = "", string priority = "")
        {
            Text = text;
            Project = project;
            Priority = priority;
            IsCompleted = false;
            CreatedDate = DateTime.Now;
            _tasks = new ObservableCollection<TodoItem>();
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    public class TodoData
    {
        public List<TodoItem> QuickTodos { get; set; } = new List<TodoItem>();
        public List<TodoItem> ProjectTodos { get; set; } = new List<TodoItem>();
    }
} 