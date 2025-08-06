using System.Windows;
using System.Windows.Input;

namespace GDrive_File_Manager
{
    public partial class GothamDialog : Window
    {
        public enum GothamDialogResult { Accept, Cancel }
        public GothamDialogResult Result { get; private set; } = GothamDialogResult.Cancel;

        public GothamDialog(string title, string message, string acceptText = "Akzeptieren", string cancelText = "Abbrechen")
        {
            InitializeComponent();
            TitleText.Text = title;
            MessageText.Text = message;
            AcceptButton.Content = acceptText;
            CancelButton.Content = cancelText;
            AcceptButton.Click += (s, e) => { Result = GothamDialogResult.Accept; DialogResult = true; Close(); };
            CancelButton.Click += (s, e) => { Result = GothamDialogResult.Cancel; DialogResult = false; Close(); };
            this.KeyDown += GothamDialog_KeyDown;

            // Hide Cancel button if no text, and center Accept button
            if (string.IsNullOrWhiteSpace(cancelText))
            {
                CancelButton.Visibility = Visibility.Collapsed;
                AcceptButton.HorizontalAlignment = System.Windows.HorizontalAlignment.Center;
            }
            else
            {
                CancelButton.Visibility = Visibility.Visible;
                AcceptButton.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
            }

            // Focus AcceptButton by default and play popup sound when dialog is loaded
            Loaded += (s, e) => 
            { 
                AcceptButton.Focus();
                // Play pop-up appears sound when dialog is actually visible
                SoundManager.PlayPopUpOccurs();
            };
        }

        private void GothamDialog_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Enter)
            {
                Result = GothamDialogResult.Accept;
                DialogResult = true;
                Close();
            }
            else if (e.Key == System.Windows.Input.Key.Escape)
            {
                Result = GothamDialogResult.Cancel;
                DialogResult = false;
                Close();
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e);
            if (Result == GothamDialogResult.Accept)
                SoundManager.PlayPopUpAccept();
            else
                SoundManager.PlayPopUpDecline();
        }

        public static GothamDialogResult ShowDialog(Window owner, string title, string message, string acceptText = "Akzeptieren", string cancelText = "Abbrechen")
        {
            var dialog = new GothamDialog(title, message, acceptText, cancelText)
            {
                Owner = owner
            };
            dialog.ShowDialog();
            return dialog.Result;
        }
    }
} 