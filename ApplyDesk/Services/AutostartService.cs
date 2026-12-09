using Microsoft.Win32;
using System;

namespace ApplyDesk.Services
{
    public class AutostartService
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AppName = "ApplyDesk";

        public void SetAutostart(bool enable)
        {
            try
            {
                using (RegistryKey? key = enable
                    ? Registry.CurrentUser.CreateSubKey(RunKey)
                    : Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (key == null)
                    {
                        if (enable) throw new InvalidOperationException("Unable to open the autostart registry key.");
                        return;
                    }

                    if (enable)
                    {
                        // Pfad zur aktuellen .exe holen
                        string? exePath = Environment.ProcessPath;
                        if (string.IsNullOrEmpty(exePath))
                            throw new InvalidOperationException("Unable to determine the executable path.");
                        key.SetValue(AppName, $"\"{exePath}\"");
                    }
                    else
                    {
                        // Eintrag entfernen, falls vorhanden
                        key.DeleteValue(AppName, false);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show("Autostart-Fehler: " + ex.Message);
            }
        }

        public bool IsAutostartEnabled()
        {
            using (RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKey, false))
            {
                return key?.GetValue(AppName) != null;
            }
        }
    }
}