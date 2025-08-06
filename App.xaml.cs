using System.Configuration;
using System.Data;
using System.Windows;
using System.Threading.Tasks;

namespace GDrive_File_Manager
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : System.Windows.Application
    {
        private static bool _isClosing = false;

        protected override void OnExit(System.Windows.ExitEventArgs e)
        {
            // Clean up sound resources
            SoundManager.StopAmbient();
            
            // If we're closing and close sound is playing, give it time
            if (_isClosing)
            {
                // Give the close sound time to play
                Task.Delay(2000).Wait();
            }
            
            base.OnExit(e);
        }

        public static void SetClosing()
        {
            _isClosing = true;
        }
    }
}
