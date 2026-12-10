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
            ApplyDesk.Models.AppSettings settings;
            try
            {
                settings = service.LoadSettings();
                service.Load();
                service.LoadCustomLinks();
                service.LoadApplicationHistory();
            }
            catch (System.Exception ex)
            {
                MessageBox.Show("ApplyDesk could not read its data. No data was reset. Check the files and recovery backups before restarting.\n" + ex.Message);
                Shutdown(1);
                return;
            }

            var culture = new System.Globalization.CultureInfo(settings.Language);
            System.Threading.Thread.CurrentThread.CurrentCulture = culture;
            System.Threading.Thread.CurrentThread.CurrentUICulture = culture;

            ApplyDesk.Services.ThemeService.Apply(settings.Theme);
            base.OnStartup(e);
        }
    }

}
