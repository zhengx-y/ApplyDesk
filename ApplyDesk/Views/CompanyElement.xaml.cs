using ApplyDesk.Models;
using ApplyDesk.Services;
using ApplyDesk.Resources.Languages;
using Microsoft.Win32;
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using static ApplyDesk.Models.Company;

namespace ApplyDesk.Views
{
    public partial class CompanyElement : Page
    {
        public Company Company { get; }
        private bool _isUpdating = false;
        private bool _notesLoadFailed;
        private readonly NotizenBoxImageInsertService _imageService = new NotizenBoxImageInsertService();

        // --- 1. INITIALISIERUNG & LADEN ---
        public CompanyElement(Company company)
        {
            InitializeComponent();
            Company = company;
            this.DataContext = Company;

            this.Loaded += (s, e) => {
                _isUpdating = true; // Sperre gegen ungewollte Zeitstempel-Updates beim Laden

                LoadNotizen();
                LoadPhotoPreview();
                UpdatePlaceholder();

                // Erst nach dem Rendern freigeben
                Dispatcher.BeginInvoke(new Action(() => { _isUpdating = false; }),
                    System.Windows.Threading.DispatcherPriority.ContextIdle);
            };
        }

        private void StatusComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is ComboBox combo && Application.Current.MainWindow is MainWindow main)
                main.HandleStatusSelection(combo, e);
        }

        public void LoadNotizen()
        {
            if (NotizenBox == null) return;
            _isUpdating = true;
            _notesLoadFailed = false;
            NotizenBox.IsReadOnly = false;
            try
            {
                if (!string.IsNullOrEmpty(Company.NotesXaml))
                {
                    TextRange range = new TextRange(NotizenBox.Document.ContentStart, NotizenBox.Document.ContentEnd);
                    byte[] data = Encoding.UTF8.GetBytes(Company.NotesXaml);
                    using (MemoryStream ms = new MemoryStream(data)) { range.Load(ms, DataFormats.Rtf); }
                }
                else { NotizenBox.Document.Blocks.Clear(); }
            }
            catch (Exception ex)
            {
                _notesLoadFailed = true;
                NotizenBox.IsReadOnly = true;
                MessageBox.Show($"{Langs.MsgInfo}: {ex.Message}");
            }
            finally
            {
                _isUpdating = false;
                UpdatePlaceholder();
            }
        }

        private void LoadPhotoPreview()
        {
            if (!string.IsNullOrEmpty(Company.PhotoReference) && File.Exists(Company.PhotoReference))
            {
                try
                {
                    PhotoPreview.Source = new BitmapImage(new Uri(Company.PhotoReference));
                    PhotoPlaceholderText.Visibility = Visibility.Collapsed;
                }
                catch { }
            }
        }

        // --- 2. NOTIZEN-LOGIK (SYNC & UI) ---
        public void SyncNotizenToModel()
        {
            if (_isUpdating || _notesLoadFailed || NotizenBox == null || Company == null) return;

            TextRange range = new TextRange(NotizenBox.Document.ContentStart, NotizenBox.Document.ContentEnd);
            bool hasText = !string.IsNullOrWhiteSpace(range.Text) && range.Text != "\r\n";
            bool hasImages = NotizenBox.Document.Blocks.Any(b => b is Paragraph p && p.Inlines.Any(i => i is InlineUIContainer));

            if (!hasText && !hasImages)
            {
                if (Company.NotesXaml != null) Company.NotesXaml = null;
                return;
            }

            string newRtf;
            using (MemoryStream ms = new MemoryStream())
            {
                range.Save(ms, DataFormats.Rtf);
                newRtf = Encoding.UTF8.GetString(ms.ToArray());
            }

            // DIRTY CHECK: Nur bei echtem Unterschied Zeitstempel triggern
            if (Company.NotesXaml != newRtf)
            {
                Company.NotesXaml = newRtf;
            }
        }

        private void UpdatePlaceholder()
        {
            if (NotizenBox == null || PlaceholderText == null) return;
            TextRange range = new TextRange(NotizenBox.Document.ContentStart, NotizenBox.Document.ContentEnd);
            bool hasContent = (!string.IsNullOrWhiteSpace(range.Text) && range.Text != "\r\n")
                              || NotizenBox.Document.Blocks.Any(b => b is Paragraph p && p.Inlines.Any(i => i is InlineUIContainer));
            PlaceholderText.Visibility = hasContent ? Visibility.Collapsed : Visibility.Visible;
        }

        private void NotizenBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            UpdatePlaceholder();
            if (!_isUpdating) SyncNotizenToModel();
        }

        private void NotizenBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Tab)
            {
                EditingCommands.TabForward.Execute(null, NotizenBox);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.V && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                if (_imageService.HandleImagePaste(NotizenBox, 500)) e.Handled = true;
            }
        }

        // --- 3. EXTERNE AKTIONEN (BUTTONS & LINKS) ---
        private void Select_Photo_Click(object sender, MouseButtonEventArgs e)
        {
            OpenFileDialog dialog = new OpenFileDialog { Filter = Langs.FilterImages };
            if (dialog.ShowDialog() == true)
            {
                Company.PhotoReference = dialog.FileName;
                LoadPhotoPreview();
                Company.UpdateTimestamp();
            }
        }

        private void OpenLink_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrEmpty(Company.Website))
                BrowserService.OpenUrl(Company.Website);
        }

        private void Tipps_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag != null)
            {
                var type = btn.Tag.ToString() == "Bewerbungstipps" ? TippsType.Bewerbungstipps : TippsType.Lebenslauftipps;
                BrowserService.OpenTipps(type);
            }
        }

        private void Apply_Click(object sender, RoutedEventArgs e)
        {
            SyncNotizenToModel();
            var templatesWin = new TemplatesWindow(Company, this);
            templatesWin.Owner = Application.Current.MainWindow;
            templatesWin.ShowDialog();
        }

        private void ContinueButton_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrEmpty(Company.LastApplicationPath))
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Company.LastApplicationPath) { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"{Langs.MsgErrorOpenOriginal}: {ex.Message}");
                    // Retain the reference so a temporary access failure can be retried.
                }
            }
        }

        private void Grid_MouseDown(object sender, MouseButtonEventArgs e) => Keyboard.ClearFocus();
    }
}