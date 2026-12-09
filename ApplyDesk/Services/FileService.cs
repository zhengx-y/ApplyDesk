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

        private T ReadJson<T>(string path, Func<T> missing) where T : class
        {
            string json;
            try { json = File.ReadAllText(path); }
            catch (FileNotFoundException)
            {
                if (File.Exists(path + ".bak"))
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
                if (File.Exists(path)) File.Replace(temp, path, path + ".bak");
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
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

        public void FullCleanup(bool deleteAllUserData, bool deleteAppFolder, string currentPath)
        {
            string userDataPath = (!string.IsNullOrEmpty(currentPath) ? currentPath : GetStoragePath()).TrimEnd('\\');
            string exePath = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            string batchFile = Path.Combine(Path.GetTempPath(), "cleanup_applydesk.bat");

            // 1. AUTOSTART ENTFERNEN
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    key?.DeleteValue("ApplyDesk", false);
                }
            }
            catch { }

            // 2. REGISTRY-EINSTELLUNGEN LÖSCHEN
            if (deleteAllUserData)
            {
                try
                {
                    using (var key = Registry.CurrentUser.OpenSubKey("Software", true))
                    {
                        key?.DeleteSubKeyTree("ApplyDesk", false);
                    }
                }
                catch { }
            }

            // 3. BATCH-SKRIPT VORBEREITEN
            string commands = "@echo off\n" +
                              "timeout /t 2 > nul\n" +
                              "cd /d %temp%\n";

            if (deleteAllUserData)
            {
                commands += $"rd /s /q \"{userDataPath}\"\n";
            }

            if (deleteAppFolder)
            {
                commands += $"rd /s /q \"{exePath}\"\n";
            }

            commands += $"del \"{batchFile}\"";

            // 4. AUSFÜHRUNG & SHUTDOWN
            try
            {
                File.WriteAllText(batchFile, commands);
                Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $"/c \"{batchFile}\"",
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                });

                Application.Current.Shutdown();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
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
            Load(); LoadSettings(); LoadCustomLinks();
            // Retain the original and any partial destination on failure for manual recovery.
            foreach (string name in new[] { "companies.json", "settings.json", "custom_links.json" })
                foreach (string suffix in new[] { "", ".bak" })
                {
                    string file = Path.Combine(source, name + suffix);
                    if (File.Exists(file)) CopyVerified(file, Path.Combine(target, name + suffix));
                }
            foreach (string name in new[] { "applications", "user-files" })
            {
                string folder = Path.Combine(source, name);
                if (Directory.Exists(folder)) CopyFolder(folder, Path.Combine(target, name));
            }
            foreach (string suffix in new[] { "", ".bak" })
            {
                string file = Path.Combine(target, "companies.json" + suffix);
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