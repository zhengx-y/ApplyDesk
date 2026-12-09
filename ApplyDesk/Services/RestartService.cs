using System;
using System.Windows; // Wichtig für Application.Current

namespace ApplyDesk.Services
{
    // Klasse auf public setzen
    public static class RestartService
    {
        // Methode auf public setzen
        public static bool RestartApplication()
        {
            try
            {
                string? exePath = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName;
                if (string.IsNullOrEmpty(exePath)) exePath = Environment.ProcessPath;

                if (!string.IsNullOrEmpty(exePath))
                {
                    var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = exePath,
                        UseShellExecute = true
                    });
                    if (process == null) throw new InvalidOperationException("Unable to start ApplyDesk.");
                    Environment.Exit(0);
                    return true;
                }
                else
                {
                    throw new InvalidOperationException("Unable to determine the executable path.");
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
                return false;
            }
        }
    }
}