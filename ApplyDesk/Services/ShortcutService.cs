using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;

namespace ApplyDesk.Services
{
    public class ShortcutService
    {
        private const string RegistryKeyPath =
            @"SOFTWARE\ApplyDesk";

        private const string RegistryValueName =
            "DesktopShortcutAsked";

        private readonly Window _parentWindow;

        public ShortcutService(Window parentWindow)
        {
            _parentWindow = parentWindow;
        }

        public void CreateDesktopShortcut()
        {
            object? shell = null;
            object? shortcut = null;

            try
            {
                string desktopPath = Environment.GetFolderPath(
                    Environment.SpecialFolder.DesktopDirectory);

                string shortcutName =
                    ApplyDesk.Resources.Languages.Langs
                        .ShortcutDescription;

                string shortcutLocation = Path.Combine(
                    desktopPath, $"{shortcutName}.lnk");

                string exePath =
                    Process.GetCurrentProcess().MainModule!.FileName!;

                string projectFolder =
                    Path.GetDirectoryName(exePath)!;

                string iconPath = Path.Combine(
                    projectFolder,
                    "resources",
                    "images",
                    "shortcut_icon.ico");

                if (!File.Exists(iconPath))
                {
                    iconPath = exePath;
                }

                // WScript.Shell zur Laufzeit laden:
                // keine COMReference in der Projektdatei erforderlich.
                Type shellType =
                    Type.GetTypeFromProgID("WScript.Shell")
                    ?? throw new InvalidOperationException(
                        "WScript.Shell ist nicht verfügbar.");

                shell = Activator.CreateInstance(shellType)
                    ?? throw new InvalidOperationException(
                        "WScript.Shell konnte nicht gestartet werden.");

                shortcut = shellType.InvokeMember(
                    "CreateShortcut",
                    BindingFlags.InvokeMethod,
                    null,
                    shell,
                    new object[] { shortcutLocation })
                    ?? throw new InvalidOperationException(
                        "Die Verknüpfung konnte nicht erstellt werden.");

                Type shortcutType = shortcut.GetType();

                SetComProperty(shortcutType, shortcut,
                    "Description", shortcutName);

                SetComProperty(shortcutType, shortcut,
                    "TargetPath", exePath);

                SetComProperty(shortcutType, shortcut,
                    "WorkingDirectory", projectFolder);

                SetComProperty(shortcutType, shortcut,
                    "IconLocation", iconPath);

                shortcutType.InvokeMember(
                    "Save",
                    BindingFlags.InvokeMethod,
                    null,
                    shortcut,
                    null);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"{ApplyDesk.Resources.Languages.Langs.ErrShortcut} {ex.Message}");
            }
            finally
            {
                ReleaseComObject(shortcut);
                ReleaseComObject(shell);
            }
        }

        // Only remove the known current-user shortcut when its target matches this process.
        internal static void RemoveCurrentInstallationShortcut()
        {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string? executable = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(desktop) || string.IsNullOrWhiteSpace(executable)) return;
            string location = Path.Combine(desktop, "ApplyDesk.lnk");
            if (!File.Exists(location)) return;
            if ((File.GetAttributes(location) & FileAttributes.ReparsePoint) != 0) return;

            object? shell = null;
            object? shortcut = null;
            bool matches = false;
            try
            {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell")
                    ?? throw new InvalidOperationException("WScript.Shell is unavailable.");
                shell = Activator.CreateInstance(shellType)
                    ?? throw new InvalidOperationException("Cannot open WScript.Shell.");
                shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod,
                    null, shell, new object[] { location })
                    ?? throw new InvalidOperationException("Cannot inspect desktop shortcut.");
                string? target = shortcut.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty,
                    null, shortcut, null) as string;
                matches = !string.IsNullOrWhiteSpace(target) && Path.IsPathFullyQualified(target)
                    && string.Equals(Path.GetFullPath(target), Path.GetFullPath(executable),
                        StringComparison.OrdinalIgnoreCase);
            }
            finally
            {
                ReleaseComObject(shortcut);
                ReleaseComObject(shell);
            }
            if (matches) File.Delete(location);
        }

        private static void SetComProperty(
            Type type, object instance, string property, object value)
        {
            type.InvokeMember(
                property,
                BindingFlags.SetProperty,
                null,
                instance,
                new[] { value });
        }

        private static void ReleaseComObject(object? instance)
        {
            if (instance != null && Marshal.IsComObject(instance))
            {
                Marshal.FinalReleaseComObject(instance);
            }
        }

        public void CheckDesktopShortcut()
        {
            using var key =
                Registry.CurrentUser.CreateSubKey(RegistryKeyPath);

            object? value = key?.GetValue(RegistryValueName);

            if (value == null)
            {
                var result = MessageBox.Show(
                    ApplyDesk.Resources.Languages.Langs
                        .MsgShortcutQuestion,
                    ApplyDesk.Resources.Languages.Langs
                        .HeaderShortcut,
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (result == MessageBoxResult.Yes)
                {
                    CreateDesktopShortcut();
                    key?.SetValue(RegistryValueName, "Yes");
                }
                else
                {
                    key?.SetValue(RegistryValueName, "No");
                }
            }
        }
    }
}