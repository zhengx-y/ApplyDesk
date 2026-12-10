using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using Microsoft.Win32;
using ApplyDesk.Models;
using ApplyDesk.Resources.Languages;

namespace ApplyDesk.Services
{
    public class FileService
    {
        private string _basePath;
        private string _filePath;
        private string _userFilesPath;
        private string _applicationsPath;
        private readonly string _resumeName = "CV.pdf";
        private const string RegistryPath = @"Software\ApplyDesk";
        private const string PathValueName = "UserDataPath";
        private string _settingsPath;

        private readonly JsonSerializerOptions _jsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() }
        };

        public FileService()
        {
            _basePath = GetStoragePath();
            _filePath = Path.Combine(_basePath, "companies.json");
            _userFilesPath = Path.Combine(_basePath, "user-files");
            _applicationsPath = Path.Combine(_basePath, "applications");
            _settingsPath = Path.Combine(_basePath, "settings.json");

            try
            {
                if (!Directory.Exists(_basePath)) Directory.CreateDirectory(_basePath);
                if (!Directory.Exists(_userFilesPath)) Directory.CreateDirectory(_userFilesPath);
                if (!Directory.Exists(_applicationsPath)) Directory.CreateDirectory(_applicationsPath);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("Fehler beim Erstellen der Ordner: " + ex.Message);
            }
        }

        private static string BackupPath(string path) => Path.Combine(
            Path.GetDirectoryName(path)!, "backups", Path.GetFileName(path) + ".bak");

        private static void PrepareBackup(string path)
        {
            string backup = BackupPath(path);
            string folder = Path.GetDirectoryName(backup)!;
            Directory.CreateDirectory(folder);
            RejectLinkedPath(folder);
            if (File.Exists(backup)) RejectLinkedPath(backup);
            string legacy = path + ".bak";
            if (File.Exists(legacy) && !File.Exists(backup))
            {
                RejectLinkedPath(legacy);
                File.Move(legacy, backup);
            }
        }

        private T ReadJson<T>(string path, Func<T> missing) where T : class
        {
            // Move existing backups even when the primary data is unchanged.
            if (File.Exists(path + ".bak")) PrepareBackup(path);
            string json;
            try { json = File.ReadAllText(path); }
            catch (FileNotFoundException)
            {
                if (File.Exists(BackupPath(path)) || File.Exists(path + ".bak"))
                    throw new IOException("Primary data file is missing; a recovery backup exists: " + path);
                return missing();
            }
            return JsonSerializer.Deserialize<T>(json, _jsonOptions)
                ?? throw new IOException("Invalid null JSON data: " + path);
        }

        private void WriteJson<T>(string path, T value) where T : class
        {
            // Validate existing data before replacing it, even after startup.
            if (path == _filePath) Load();
            else if (path == _settingsPath) LoadSettings();
            else if (path == Path.Combine(_basePath, "application_history.json")) LoadApplicationHistory();
            else LoadCustomLinks();
            string json = JsonSerializer.Serialize(value, _jsonOptions);
            if (File.Exists(path) && File.ReadAllText(path) == json) return;
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    byte[] bytes = System.Text.Encoding.UTF8.GetBytes(json);
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (File.Exists(path))
                {
                    PrepareBackup(path);
                    File.Replace(temp, path, BackupPath(path));
                }
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        public List<ApplicationHistoryEntry> LoadApplicationHistory()
        {
            string path = Path.Combine(_basePath, "application_history.json");
            var entries = ReadJson(path, () => new List<ApplicationHistoryEntry>());
            var ids = new HashSet<Guid>();
            foreach (var entry in entries)
                if (entry is null || entry.Id == Guid.Empty || entry.CompanyId == Guid.Empty ||
                    string.IsNullOrWhiteSpace(entry.CompanyName) || entry.SubmittedAt == default || !ids.Add(entry.Id))
                    throw new IOException("Invalid application history record: " + path);
            return entries;
        }

        public void SaveApplicationHistory(IEnumerable<ApplicationHistoryEntry> entries)
        {
            var records = new List<ApplicationHistoryEntry>(entries);
            var ids = new HashSet<Guid>();
            foreach (var entry in records)
                if (entry is null || entry.Id == Guid.Empty || entry.CompanyId == Guid.Empty ||
                    string.IsNullOrWhiteSpace(entry.CompanyName) || entry.SubmittedAt == default || !ids.Add(entry.Id))
                    throw new IOException("Invalid application history record.");
            WriteJson(Path.Combine(_basePath, "application_history.json"), records);
        }

        public List<Company> Load()
        {
            var companies = ReadJson(_filePath, () => new List<Company>());
            if (companies.Exists(c => c is null)) throw new IOException("Invalid company record: " + _filePath);
            return companies;
        }

        public bool Save(IEnumerable<Company> companies)
        {
            try
            {
                WriteJson(_filePath, new List<Company>(companies));
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"{Langs.MsgInfo}: {ex.Message}");
                return false;
            }
        }

        // Never execute shell commands or recursively remove the configured storage root.
        public bool FullCleanup(bool deleteAllUserData, bool deleteAppFolder)
        {
            bool german = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de";
            string Text(string en, string de) => german ? de : en;
            var files = new List<string>();
            var folders = new List<string>();
            string storage;
            string program;
            try
            {
                storage = Path.TrimEndingDirectorySeparator(Path.GetFullPath(GetStoragePath()));
                program = Path.TrimEndingDirectorySeparator(Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory));
                if (deleteAllUserData)
                {
                    if (string.Equals(storage, Path.GetPathRoot(storage), StringComparison.OrdinalIgnoreCase)
                        || string.Equals(storage, program, StringComparison.OrdinalIgnoreCase)
                        || IsInside(storage, program) || IsInside(program, storage))
                        throw new IOException(Text("Unsafe storage location. No files were deleted.", "Unsicherer Speicherort. Keine Dateien wurden gelöscht."));
                    RejectLinkedPath(storage);
                    foreach (string name in new[] { "companies.json", "settings.json", "custom_links.json", "application_history.json" })
                        foreach (string suffix in new[] { "", ".bak" })
                            CollectCleanupEntry(Path.Combine(storage, name + suffix), false, files, folders);
                    foreach (string name in new[] { "companies.json", "settings.json", "custom_links.json", "application_history.json" })
                        CollectCleanupEntry(BackupPath(Path.Combine(storage, name)), false, files, folders);
                    foreach (string name in new[] { "applications", "user-files" })
                        CollectCleanupEntry(Path.Combine(storage, name), true, files, folders);
                }
                using var current = Process.GetCurrentProcess();
                foreach (var other in Process.GetProcessesByName(current.ProcessName))
                {
                    using (other)
                        if (other.Id != current.Id)
                            throw new IOException(Text("Close other ApplyDesk instances before cleanup.", "Andere ApplyDesk-Instanzen vor dem Bereinigen schließen."));
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, Langs.MsgInfo, MessageBoxButton.OK, MessageBoxImage.Error);
                return false;
            }

            string details = Text("Remove ApplyDesk autostart. The application will close.", "ApplyDesk-Autostart entfernen. Die Anwendung wird beendet.");
            if (deleteAllUserData)
                details += "\n\n" + Text("Permanently delete the four JSON files and their .bak backups (including backups/), plus ALL contents of applications and user-files, if present, under:", "Die vier JSON-Dateien und ihre .bak-Sicherungen (auch in backups/) sowie ALLE Inhalte von applications und user-files, falls vorhanden, dauerhaft löschen unter:")
                    + "\n" + storage + "\n" + Text("Other entries and the storage root remain. Registry settings will be removed. Back up your data first.", "Andere Einträge und der Speicherordner bleiben erhalten. Registry-Einstellungen werden entfernt. Daten vorher sichern.");
            if (deleteAppFolder)
                details += "\n\n" + Text("Program files are NOT deleted automatically. Explorer will open this folder for manual removal:", "Programmdateien werden NICHT automatisch gelöscht. Der Explorer öffnet diesen Ordner zur manuellen Entfernung:") + "\n" + program;
            if (deleteAppFolder)
                details += "\n\n" + Text("The current desktop shortcut is removed only if it points to this installation. Other shortcuts remain.", "Die Desktop-Verknüpfung wird nur entfernt, wenn sie auf diese Installation verweist. Andere Verknüpfungen bleiben erhalten.");
            details += "\n\n" + Text("Old migration copies must be removed manually if desired.", "Alte Migrationskopien bei Bedarf manuell entfernen.");
            if (MessageBox.Show(details, Langs.MsgConfirmDeleteTitle, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                return false;

            // From this point onward, close even on partial failure: do not autosave stale data.
            if (Application.Current.MainWindow is MainWindow main)
                main.SuppressSaveOnCleanup = deleteAllUserData;
            try
            {
                foreach (string file in files)
                {
                    RejectLinkedPath(file);
                    File.Delete(file);
                }
                foreach (string folder in folders)
                {
                    RejectLinkedPath(folder);
                    Directory.Delete(folder, false);
                }
                using (var key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true))
                    key?.DeleteValue("ApplyDesk", false);
                if (deleteAllUserData)
                    Registry.CurrentUser.DeleteSubKeyTree(RegistryPath, false);
                if (deleteAppFolder)
                {
                    try { ShortcutService.RemoveCurrentInstallationShortcut(); }
                    catch (Exception ex)
                    {
                        MessageBox.Show(Text("Desktop shortcut could not be removed. Remove it manually if appropriate.\n", "Desktop-Verknüpfung konnte nicht entfernt werden. Bei Bedarf manuell entfernen.\n") + ex.Message, Langs.MsgInfo, MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                    try
                    {
                        Process.Start(new ProcessStartInfo(program) { UseShellExecute = true });
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(Text("Could not open the program folder. Open it manually:\n", "Programmordner konnte nicht geöffnet werden. Manuell öffnen:\n") + program + "\n" + ex.Message, Langs.MsgInfo, MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                    // Brief pause before the caller shuts down; no success dialog is required.
                    System.Threading.Thread.Sleep(500);
                }
                else
                    MessageBox.Show(Text("Cleanup finished.", "Bereinigung abgeschlossen."), Langs.MsgInfo);
            }
            catch (Exception ex)
            {
                MessageBox.Show(Text("Cleanup stopped and may be partial. Inspect the remaining files before restarting.\n", "Bereinigung abgebrochen und möglicherweise unvollständig. Verbleibende Dateien vor dem Neustart prüfen.\n") + ex.Message, Langs.MsgInfo, MessageBoxButton.OK, MessageBoxImage.Error);
            }
            return true;
        }

        private static void CollectCleanupEntry(string path, bool expectDirectory, List<string> files, List<string> folders)
        {
            FileAttributes attributes;
            try { attributes = File.GetAttributes(path); }
            catch (FileNotFoundException) { return; }
            catch (DirectoryNotFoundException) { return; }
            RejectLinkedPath(path);
            bool directory = (attributes & FileAttributes.Directory) != 0;
            if (directory != expectDirectory)
                throw new IOException("Unexpected cleanup entry type: " + path);
            if (!directory) { files.Add(path); return; }
            foreach (string entry in Directory.GetFileSystemEntries(path))
                CollectCleanupEntry(entry, (File.GetAttributes(entry) & FileAttributes.Directory) != 0, files, folders);
            folders.Add(path); // Children first; never use recursive deletion.
        }

        public string GetStoragePath()
        {
            using (RegistryKey? key = Registry.CurrentUser.OpenSubKey(RegistryPath))
            {
                string? savedPath = key?.GetValue(PathValueName) as string;
                if (!string.IsNullOrEmpty(savedPath)) return savedPath;
            }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ApplyDesk");
        }

        public void SaveStoragePath(string newPath)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RegistryPath))
            {
                key.SetValue(PathValueName, newPath);
            }
        }

        public string ChooseAndSaveNewPath(string currentPath)
        {
            var dialog = new OpenFileDialog
            {
                Title = Langs.BtnChooseFolder,
                InitialDirectory = currentPath,
                ValidateNames = false,
                CheckFileExists = false,
                CheckPathExists = true,
                FileName = Langs.BtnChooseFolder // "Ordner auswählen" Ersatz
            };

            return (dialog.ShowDialog() == true)
                ? Path.GetDirectoryName(dialog.FileName) ?? currentPath
                : currentPath;
        }

        public void MigrateData(string oldPath, string newPath)
        {
            string source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(oldPath));
            string target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(newPath));
            if (string.Equals(source, target, StringComparison.OrdinalIgnoreCase)) return;
            if (IsInside(source, target) || IsInside(target, source))
                throw new IOException("Storage folders must not contain one another.");
            RejectLinkedPath(source);
            RejectLinkedPath(target);
            if (!Directory.Exists(source) || !Directory.Exists(target))
                throw new IOException("Both storage folders must exist.");
            if (Directory.GetFileSystemEntries(target).Length != 0)
                throw new IOException("Choose an empty destination folder for migration.");
            Load(); LoadSettings(); LoadCustomLinks(); LoadApplicationHistory();
            // Retain the original and any partial destination on failure for manual recovery.
            foreach (string name in new[] { "companies.json", "settings.json", "custom_links.json", "application_history.json" })
                foreach (string suffix in new[] { "", ".bak" })
                {
                    string file = Path.Combine(source, name + suffix);
                    if (File.Exists(file)) CopyVerified(file, Path.Combine(target, name + suffix));
                }
            foreach (string name in new[] { "companies.json", "settings.json", "custom_links.json", "application_history.json" })
            {
                string backup = BackupPath(Path.Combine(source, name));
                if (File.Exists(backup))
                {
                    string destination = BackupPath(Path.Combine(target, name));
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    CopyVerified(backup, destination);
                }
            }
            foreach (string name in new[] { "applications", "user-files" })
            {
                string folder = Path.Combine(source, name);
                if (Directory.Exists(folder)) CopyFolder(folder, Path.Combine(target, name));
            }
            foreach (string file in new[] { Path.Combine(target, "companies.json"), Path.Combine(target, "companies.json.bak"), BackupPath(Path.Combine(target, "companies.json")) })
            {
                if (!File.Exists(file)) continue;
                var records = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))?.AsArray()
                    ?? throw new IOException("Invalid company data: " + file);
                foreach (var record in records)
                    foreach (string property in new[] { "LastApplicationPath", "PhotoReference" })
                    {
                        string? path = record?[property]?.GetValue<string>();
                        if (string.IsNullOrEmpty(path) || !Path.IsPathFullyQualified(path) || !IsInside(source, path)) continue;
                        string replacement = Path.Combine(target, Path.GetRelativePath(source, path));
                        if (File.Exists(replacement) && record != null) record[property] = replacement;
                    }
                File.WriteAllText(file, records.ToJsonString(_jsonOptions));
            }
            SaveStoragePath(target);
        }

        private static bool IsInside(string root, string path)
        {
            string relative = Path.GetRelativePath(root, path);
            return relative != "." && relative != ".." && !Path.IsPathRooted(relative)
                && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
        }

        private static void RejectLinkedPath(string path)
        {
            for (string? current = path; current != null; current = Path.GetDirectoryName(current))
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Linked storage paths require manual migration: " + current);
        }

        private static void CopyFolder(string source, string target)
        {
            RejectLinkedPath(source);
            Directory.CreateDirectory(target);
            foreach (string file in Directory.GetFiles(source)) CopyVerified(file, Path.Combine(target, Path.GetFileName(file)));
            foreach (string folder in Directory.GetDirectories(source)) CopyFolder(folder, Path.Combine(target, Path.GetFileName(folder)));
        }

        private static void CopyVerified(string source, string target)
        {
            RejectLinkedPath(source);
            File.Copy(source, target, false);
            using var original = File.OpenRead(source);
            using var copy = File.OpenRead(target);
            if (!System.Security.Cryptography.SHA256.HashData(original).AsSpan().SequenceEqual(System.Security.Cryptography.SHA256.HashData(copy)))
                throw new IOException("Copied file verification failed: " + source);
        }

        public void OpenOrSelectResume()
        {
            string pdfInUserFiles = Path.Combine(_userFilesPath, _resumeName);
            if (File.Exists(pdfInUserFiles))
            {
                OpenFile(pdfInUserFiles);
            }
            else
            {
                // Nutzt Langs für Titel und Filter
                var dialog = new OpenFileDialog { Title = Langs.BtnOpenResume, Filter = "PDF (*.pdf)|*.pdf" };
                if (dialog.ShowDialog() == true)
                {
                    try
                    {
                        // Extract just the file name (e.g., "my_resume.pdf") from the full path
                        string selectedFileName = Path.GetFileName(dialog.FileName);

                        File.Copy(dialog.FileName, pdfInUserFiles, true);
                        File.Copy(pdfInUserFiles, Path.Combine(_applicationsPath, selectedFileName), true);
                        OpenFile(pdfInUserFiles);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(ex.Message);
                    }
                }
            }
        }

        public void OpenBewerbungenFolder()
        {
            if (Directory.Exists(_applicationsPath))
                Process.Start(new ProcessStartInfo(_applicationsPath) { UseShellExecute = true });
        }

        private void OpenFile(string path)
        {
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        public void SaveCustomLinks(List<SidebarLink> links)
        {
            WriteJson(Path.Combine(_basePath, "custom_links.json"), links);
        }

        public List<SidebarLink> LoadCustomLinks()
        {
            var links = ReadJson(Path.Combine(_basePath, "custom_links.json"), () => new List<SidebarLink>());
            if (links.Exists(link => link is null || link.Name is null || link.Url is null))
                throw new IOException("Invalid custom link record.");
            return links;
        }

        public AppSettings LoadSettings()
        {
            var settings = ReadJson(_settingsPath, () => new AppSettings());
            if (string.IsNullOrWhiteSpace(settings.Language)) throw new IOException("Invalid language setting.");
            _ = new System.Globalization.CultureInfo(settings.Language);
            return settings;
        }

        public void SaveSettings(AppSettings settings)
        {
            WriteJson(_settingsPath, settings);
        }
    }
}