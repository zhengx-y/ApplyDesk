using System.Configuration;
using System.Data;
using System.Windows;

namespace ApplyDesk
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            try { ApplyDesk.Services.LegacyMigration.Run(); }
            catch (System.Exception ex)
            {
                MessageBox.Show("ApplyDesk migration could not finish. Original data was retained. Close the old application and retry.\n" + ex.Message);
                Shutdown(1);
                return;
            }
            var service = new ApplyDesk.Services.FileService();
            var settings = service.LoadSettings();

            var culture = new System.Globalization.CultureInfo(settings.Language);
            System.Threading.Thread.CurrentThread.CurrentCulture = culture;
            System.Threading.Thread.CurrentThread.CurrentUICulture = culture;

            base.OnStartup(e);
        }
    }

}
