using Microsoft.Win32;
using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;

namespace ApplyDesk.Services
{
    internal static class LegacyMigration
    {
        private const string OldName = "Lehrstellensuchassistenz";
        private const string NewName = "ApplyDesk";
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        internal static void Run()
        {
            using var mutex = new Mutex(false, @"Local\ApplyDesk.LegacyMigration");
            bool acquired = false;
            try
            {
                try { acquired = mutex.WaitOne(TimeSpan.FromSeconds(15)); }
                catch (AbandonedMutexException) { acquired = true; }
                if (!acquired) throw new IOException("Another ApplyDesk migration is running.");
                Migrate();
            }
            finally { if (acquired) mutex.ReleaseMutex(); }
        }

        private static void Migrate()
        {
            using var oldKey = Registry.CurrentUser.OpenSubKey(@"Software\" + OldName);
            using var newKey = Registry.CurrentUser.CreateSubKey(@"Software\" + NewName);
            using var marker = Registry.CurrentUser.CreateSubKey(@"Software\ApplyDeskMigration");
            if (marker.GetValue("Completed") != null) return;
            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string oldDefault = Path.Combine(roaming, OldName);
            string destination = Path.Combine(roaming, NewName);
            string source = Path.GetFullPath(oldKey?.GetValue("UserDataPath") as string ?? oldDefault);
            bool hasLegacy = oldKey != null || Directory.Exists(oldDefault) || Directory.Exists(source);
            if (!hasLegacy) return;
            if (oldKey?.GetValue("UserDataPath") is string && !Directory.Exists(source))
                throw new IOException("The configured legacy storage location is unavailable: " + source);
            if (System.Diagnostics.Process.GetProcessesByName(OldName).Length != 0)
                throw new IOException("Close the legacy application before migration.");
            // Never merge into an existing ApplyDesk installation.
            if (newKey.GetValue("UserDataPath") != null || Directory.Exists(destination))
                throw new IOException("ApplyDesk data already exists. Back it up and resolve the conflict before retrying.");
            string staging = destination + ".migration-" + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(staging);
            bool published = false;
            try
            {
                CopyKnown(source, staging);
                if (!SamePath(source, oldDefault)) CopyKnown(oldDefault, staging, true);
                RewriteCompanyPaths(staging, destination, source, oldDefault);
                Directory.Move(staging, destination);
                published = true;
                if (oldKey != null)
                    foreach (string name in oldKey.GetValueNames())
                        if (name != "UserDataPath" && name != "LegacyMigrationCompleted" && newKey.GetValue(name) == null)
                            newKey.SetValue(name, oldKey.GetValue(name)!, oldKey.GetValueKind(name));
                using var run = Registry.CurrentUser.CreateSubKey(RunKey);
                if (run.GetValue(OldName) != null && run.GetValue(NewName) == null)
                    run.SetValue(NewName, "\"" + Environment.ProcessPath + "\"");
                marker.SetValue("Completed", 1);
                // Old data and registry are retained as a recovery copy.
                // Remove the obsolete startup entry only after committing migration.
                try { run.DeleteValue(OldName, false); } catch { }
            }
            catch
            {
                // Do not delete published data or the original. A conflict requires review.
                if (!published && Directory.Exists(staging)) Directory.Delete(staging, true);
                throw;
            }
        }

        private static bool SamePath(string a, string b) =>
            string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase);

        private static void CopyKnown(string source, string target, bool auxiliaryOnly = false)
        {
            if (!Directory.Exists(source)) return;
            if (!auxiliaryOnly)
                foreach (string file in new[] { "companies.json", "settings.json", "custom_links.json" }.Distinct(StringComparer.OrdinalIgnoreCase))
                    CopyFile(Path.Combine(source, file), Path.Combine(target, file));
            foreach (string folder in new[] { "applications", "user-files" })
                CopyDirectory(Path.Combine(source, folder), Path.Combine(target, folder));
        }

        private static void CopyDirectory(string source, string target)
        {
            if (!Directory.Exists(source)) return;
            if ((File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0) throw new IOException("Linked folder requires manual migration: " + source);
            Directory.CreateDirectory(target);
            foreach (string file in Directory.GetFiles(source)) CopyFile(file, Path.Combine(target, Path.GetFileName(file)));
            foreach (string folder in Directory.GetDirectories(source)) CopyDirectory(folder, Path.Combine(target, Path.GetFileName(folder)));
        }

        private static void CopyFile(string source, string target)
        {
            if (!File.Exists(source)) return;
            if ((File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0) throw new IOException("Linked file requires manual migration: " + source);
            if (File.Exists(target))
            {
                if (!File.ReadAllBytes(source).SequenceEqual(File.ReadAllBytes(target))) throw new IOException("Conflicting legacy files: " + source);
                return;
            }
            File.Copy(source, target, false);
        }

        private static void RewriteCompanyPaths(string staging, string destination, params string[] roots)
        {
            string file = Path.Combine(staging, "companies.json");
            if (!File.Exists(file)) return;
            var companies = JsonNode.Parse(File.ReadAllText(file))?.AsArray() ?? throw new IOException("Invalid companies.json");
            foreach (var company in companies)
                foreach (string property in new[] { "LastApplicationPath", "PhotoReference" })
                {
                    string? path = company?[property]?.GetValue<string>();
                    if (string.IsNullOrEmpty(path) || !Path.IsPathFullyQualified(path)) continue;
                    foreach (string root in roots)
                    {
                        string relative = Path.GetRelativePath(root, path);
                        if (Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar)) continue;
                        if (!File.Exists(Path.Combine(staging, relative))) continue;
                        company![property] = Path.Combine(destination, relative);
                        break;
                    }
                }
            File.WriteAllText(file, companies.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        }
    }
}
