using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using ApplyDesk.Models;
using ApplyDesk.Services;
using ApplyDesk.Resources.Languages;

namespace ApplyDesk.Views
{
    public partial class TemplatesWindow : Window
    {
        private readonly Company _company;
        private readonly CompanyElement _companyElement;

        private enum ApplicationType
        {
            Generic,
            Empty,
            Custom
        }

        public TemplatesWindow(Company company, CompanyElement companyElement)
        {
            InitializeComponent();
            _company = company;
            _companyElement = companyElement;
            LoadCustomPreview();
        }

        private static string PreviewPath => Path.Combine(new FileService().GetStoragePath(),
            "user-files", "User_Template_Preview.png");

        private static BitmapImage ReadPreview(string path)
        {
            using var stream = File.OpenRead(path);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 1600;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }

        private void ShowPreview(BitmapImage? image)
        {
            CustomPreviewImage.Source = image;
            CustomPreviewPlaceholder.Visibility = image == null ? Visibility.Visible : Visibility.Collapsed;
            RemovePreviewButton.Visibility = image == null ? Visibility.Collapsed : Visibility.Visible;
        }

        private void LoadCustomPreview()
        {
            try
            {
                ShowPreview(File.Exists(PreviewPath) ? ReadPreview(PreviewPath) : null);
            }
            catch (Exception ex)
            {
                ShowPreview(null);
                RemovePreviewButton.Visibility = Visibility.Visible;
                MessageBox.Show(this, ex.Message, Langs.MsgInfo, MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void SelectPreview_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog { Title = Langs.BtnSelectTemplatePreview, Filter = Langs.FilterImages };
            if (dialog.ShowDialog(this) != true) return;
            string? temporary = null;
            try
            {
                var image = ReadPreview(dialog.FileName);
                string target = PreviewPath;
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image));
                using (var stream = new FileStream(temporary, FileMode.CreateNew))
                {
                    encoder.Save(stream);
                    stream.Flush(true);
                }
                File.Move(temporary, target, true);
                ShowPreview(image);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, Langs.MsgInfo, MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                if (temporary != null)
                {
                    try { File.Delete(temporary); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }

        private void RemovePreview_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                File.Delete(PreviewPath);
                ShowPreview(null);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, Langs.MsgInfo, MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void SelectGenericTemplate_Click(object sender, RoutedEventArgs e)
            => CreateApplication(ApplicationType.Generic);

        private void SelectEmptyTemplate_Click(object sender, RoutedEventArgs e)
            => CreateApplication(ApplicationType.Empty);

        private void UseCustomTemplate_Click(object sender, RoutedEventArgs e)
            => CreateApplication(ApplicationType.Custom);

        private void UploadCustomTemplate_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog dialog = new OpenFileDialog
            {
                Title = Langs.BtnUploadCustomTemplate,
                Filter = "Word-Dokumente (*.docx;*.doc)|*.docx;*.doc"
            };

            if (dialog.ShowDialog() == true)
            {
                string appDataPath = new ApplyDesk.Services.FileService().GetStoragePath();
                string userFilesPath = Path.Combine(appDataPath, "user-files");

                Directory.CreateDirectory(userFilesPath);
                string targetPath = Path.Combine(userFilesPath, "User_Template.docx");

                try
                {
                    File.Copy(dialog.FileName, targetPath, true);
                    MessageBox.Show(Langs.MsgSaved, Langs.MsgInfo, MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"{Langs.MsgInfo}: {ex.Message}");
                }
            }
        }

        private void CreateApplication(ApplicationType type)
        {
            try
            {
                string? sourceFile = null;
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string appDataPath = new ApplyDesk.Services.FileService().GetStoragePath();

                switch (type)
                {
                    case ApplicationType.Generic:
                        sourceFile = Path.Combine(baseDir, "Resources", "Templates", "Application_Example.docx");
                        break;
                    case ApplicationType.Empty:
                        sourceFile = Path.Combine(baseDir, "Resources", "Templates", "Empty.docx");
                        break;
                    case ApplicationType.Custom:
                        sourceFile = Path.Combine(appDataPath, "user-files", "User_Template.docx");
                        break;
                }

                if (sourceFile != null) sourceFile = Path.GetFullPath(sourceFile);

                if (string.IsNullOrEmpty(sourceFile) || !File.Exists(sourceFile))
                {
                    // Fehler lokalisieren mit Pfad-Info
                    MessageBox.Show($"{Langs.ErrLinkOpened}: {sourceFile}", Langs.MsgInfo, MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                string targetFolder = Path.Combine(appDataPath, "applications");
                Directory.CreateDirectory(targetFolder);

                string companyName = string.IsNullOrWhiteSpace(_company.Name) ? "Company" : _company.Name;
                foreach (char c in Path.GetInvalidFileNameChars()) companyName = companyName.Replace(c, '_');

                string newFileName = $"{companyName}_{Langs.TextApplication}_{DateTime.Now:yyyyMMdd_HHmm}.docx";
                string targetPath = Path.Combine(targetFolder, newFileName);

                int suffix = 2;
                while (File.Exists(targetPath))
                {
                    targetPath = Path.Combine(targetFolder,
                        $"{Path.GetFileNameWithoutExtension(newFileName)}_{suffix++}.docx");
                }
                File.Copy(sourceFile, targetPath, false);

                if (_company != null)
                {
                    _company.LastApplicationPath = targetPath;
                    _company.Status = ApplicationStatus.Beworben;
                    _company.UpdateTimestamp();
                }

                _companyElement?.LoadNotizen();

                Process.Start(new ProcessStartInfo(targetPath) { UseShellExecute = true });

                this.DialogResult = true;
                this.Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"{Langs.MsgInfo}: {ex.Message}");
            }
        }
    }
}