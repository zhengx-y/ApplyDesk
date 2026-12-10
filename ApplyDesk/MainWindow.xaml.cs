using ApplyDesk.Models;
using ApplyDesk.Resources.Languages;
using ApplyDesk.Services;
using ApplyDesk.Views;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ApplyDesk
{
    public partial class MainWindow : Window
    {
        // Datenquellen
        public ObservableCollection<Company> Companies { get; } = new ObservableCollection<Company>();
        public ObservableCollection<SidebarLink> CustomLinks { get; } = new ObservableCollection<SidebarLink>();

        // Services
        private readonly FileService _fileService = new FileService();
        public readonly CompanyService CompanyService;
        public readonly NavigationService NavigationService;
        private readonly UIService _uiService = new UIService();
        private readonly MultiSelectService _multiSelectService;

        private bool _isSorting = false;
        private bool _changingStatus;
        public event EventHandler? ApplicationHistoryChanged;

        public bool ChangeCompanyStatuses(System.Collections.Generic.IEnumerable<Company> companies, ApplicationStatus status)
        {
            if (_changingStatus) return false;
            var targets = companies.Distinct().Where(c => c.Status != status).ToArray();
            if (targets.Length == 0) return true;
            _changingStatus = true;
            try
            {
                var previous = targets.Select(c => (Company: c, Status: c.Status, Submission: c.RecordedSubmissionId, Modified: c.LastModified)).ToArray();
                var history = _fileService.LoadApplicationHistory();
                int repeatCount = targets.Count(c => c.Status != ApplicationStatus.Unbeworben);
                bool record = status == ApplicationStatus.Beworben && repeatCount > 0 && MessageBox.Show(this,
                    string.Format(Langs.HistoryConfirmRecord, repeatCount), Langs.HistoryRecordTitle,
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
                bool historyChanged = false;
                foreach (var company in targets)
                {
                    if (status == ApplicationStatus.Beworben)
                    {
                        company.RecordedSubmissionId = null;
                        if (company.Status == ApplicationStatus.Unbeworben || record)
                        {
                            var entry = new ApplicationHistoryEntry { CompanyId = company.Id,
                                CompanyName = string.IsNullOrWhiteSpace(company.Name) ? Langs.HistoryUnnamedCompany : company.Name!,
                                SubmittedAt = DateTimeOffset.Now };
                            history.Add(entry);
                            company.RecordedSubmissionId = entry.Id;
                            historyChanged = true;
                        }
                    }
                    else if (company.Status == ApplicationStatus.Beworben && status == ApplicationStatus.Unbeworben)
                    {
                        historyChanged |= history.RemoveAll(h => h.Id == company.RecordedSubmissionId && h.CompanyId == company.Id) > 0;
                        company.RecordedSubmissionId = null;
                    }
                    company.Status = status;
                }
                bool saved = false;
                try
                {
                    saved = SaveAllData();
                    if (saved && historyChanged) _fileService.SaveApplicationHistory(history);
                    if (saved) return true;
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, ex.Message, Langs.MsgInfo, MessageBoxButton.OK, MessageBoxImage.Error);
                }
                foreach (var old in previous)
                {
                    old.Company.RecordedSubmissionId = old.Submission;
                    old.Company.Status = old.Status;
                    old.Company.LastModified = old.Modified;
                }
                if (saved && !SaveAllData())
                    MessageBox.Show(this, Langs.HistoryRollbackFailed, Langs.MsgInfo, MessageBoxButton.OK, MessageBoxImage.Error);
                return false;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, Langs.MsgInfo, MessageBoxButton.OK, MessageBoxImage.Error);
                return false;
            }
            finally { _changingStatus = false; }
        }

        public void DeleteHistoryRecord(Guid id)
        {
            if (_changingStatus) return;
            _changingStatus = true;
            try
            {
                var history = _fileService.LoadApplicationHistory();
                var entry = history.FirstOrDefault(h => h.Id == id);
                if (entry == null) return;
                if (MessageBox.Show(this, string.Format(Langs.HistoryConfirmDelete, entry.CompanyName),
                    Langs.HistoryDeleteRecord, MessageBoxButton.YesNo, MessageBoxImage.Question,
                    MessageBoxResult.No) != MessageBoxResult.Yes) return;
                history.Remove(entry);
                _fileService.SaveApplicationHistory(history);
                ApplicationHistoryChanged?.Invoke(this, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, Langs.MsgInfo, MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally { _changingStatus = false; }
        }

        public void HandleStatusSelection(ComboBox combo, SelectionChangedEventArgs e)
        {
            if (_changingStatus || !combo.IsLoaded || combo.DataContext is not Company company ||
                e.RemovedItems.Count != 1 || e.RemovedItems[0] is not ApplicationStatus oldStatus ||
                combo.SelectedItem is not ApplicationStatus status || oldStatus != company.Status || status == company.Status) return;
            bool success = ChangeCompanyStatuses(new[] { company }, status);
            combo.GetBindingExpression(ComboBox.SelectedItemProperty)?.UpdateTarget();
            if (success)
            {
                ApplicationHistoryChanged?.Invoke(this, EventArgs.Empty);
                if (MainFrame.Content is CompanyListPage)
                    Dispatcher.BeginInvoke(new Action(ApplySorting));
            }
        }


        public MainWindow()
        {
            InitializeComponent();
            UpdateThemeButton();

            // Services initialisieren
            CompanyService = new CompanyService(Companies);
            NavigationService = new NavigationService(MainFrame);
            _multiSelectService = new MultiSelectService(Companies);

            // Daten laden
            LoadAllData();
            LoadCustomLinks();

            // Startseite anzeigen
            NavigationService.NavigateTo(new CompanyListPage(Companies));

            this.Loaded += MainWindow_Loaded;
        }

        private void UpdateThemeButton()
        {
            bool dark = ThemeService.Current == AppThemeMode.Dark;

            ThemeToggleButton.Content = dark ? "☀" : "☾";
            ThemeToggleButton.ToolTip = dark
                ? Langs.ThemeSwitchLight
                : Langs.ThemeSwitchDark;

            System.Windows.Automation.AutomationProperties.SetName(
                ThemeToggleButton,
                dark ? Langs.ThemeSwitchLight : Langs.ThemeSwitchDark);
        }

        private void ThemeToggle_Click(object sender, RoutedEventArgs e)
        {
            var previous = ThemeService.Current;

            try
            {
                var settings = _fileService.LoadSettings();

                settings.Theme = previous == AppThemeMode.Dark
                    ? AppThemeMode.Light
                    : AppThemeMode.Dark;

                ThemeService.Apply(settings.Theme);

                try
                {
                    _fileService.SaveSettings(settings);
                }
                catch
                {
                    ThemeService.Apply(previous);
                    throw;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    ex.Message,
                    Langs.MsgInfo,
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            finally
            {
                UpdateThemeButton();
            }
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            var welcomeService = new WelcomeService(this);
            welcomeService.CheckFirstStart();

            // ComboBox für Massen-Statusänderung befüllen
            BulkStatusCombo.ItemsSource = Enum.GetValues(typeof(ApplicationStatus));

            // Initialer Check der UI-Sichtbarkeit
            RefreshMultiSelectVisibility();
        }

        #region Speichern & Laden
        private void LoadAllData()
        {
            var loaded = _fileService.Load();
            Companies.Clear();
            foreach (var c in loaded) Companies.Add(c);
            ApplySorting();
        }

        public void LoadCustomLinks()
        {
            var links = _fileService.LoadCustomLinks();
            CustomLinks.Clear();
            foreach (var link in links) CustomLinks.Add(link);
        }

        public bool SaveAllData()
        {
            if (MainFrame.Content is CompanyElement detailPage)
            {
                detailPage.SyncNotizenToModel();
            }
            return _fileService.Save(Companies);
        }

        private void SaveAllData_Click(object sender, RoutedEventArgs e)
        {
            if (!SaveAllData()) return;
            MessageBox.Show(Langs.MsgSaved, Langs.MsgInfo, MessageBoxButton.OK, MessageBoxImage.Information);
            ApplySorting();
        }
        #endregion

        #region Multi-Select Logik (Massenauswahl)

        /// <summary>
        /// Steuert die Sichtbarkeit der Massenbearbeitungs-Leiste basierend auf der Auswahl.
        /// </summary>
        public void RefreshMultiSelectVisibility()
        {
            // Prüfen, ob irgendeine Firma markiert ist
            bool anySelected = Companies != null && Companies.Any(c => c.IsSelectedForAction);

            // Steuert die im XAML definierte MultiSelectBar
            if (MultiSelectBar != null)
            {
                MultiSelectBar.Visibility = anySelected ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void ClearSelection_Click(object sender, RoutedEventArgs e)
        {
            // Alle Häkchen über den Service entfernen
            _multiSelectService.ClearSelection();

            // Leiste sofort ausblenden
            RefreshMultiSelectVisibility();

            // UI in der Liste aktualisieren
            if (MainFrame.Content is CompanyListPage listPage)
                listPage.RefreshList();
        }

        private void BulkDelete_Click(object sender, RoutedEventArgs e)
        {
            var selected = _multiSelectService.GetSelectedCompanies();

            if (selected.Any())
            {
                // Massenlöschung
                if (_multiSelectService.DeleteSelected())
                {
                    RefreshMultiSelectVisibility();
                    FinishBulkChange();
                }
            }
            else
            {
                // Einzellöschung (Fallback falls nichts selektiert ist, aber Button aktiv war)
                Company? toDelete = (MainFrame.Content is CompanyListPage lp) ? lp.SelectedCompany :
                                   (MainFrame.Content is CompanyElement dp ? dp.Company : null);

                if (toDelete != null && CompanyService.ConfirmAndDelete(toDelete))
                {
                    if (MainFrame.Content is CompanyElement)
                        NavigationService.NavigateTo(new CompanyListPage(Companies));

                    FinishBulkChange();
                }
            }
        }

        private void BulkStatus_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (BulkStatusCombo.SelectedIndex == -1) return;

            if (BulkStatusCombo.SelectedItem is ApplicationStatus status)
            {
                // Status für alle markierten ändern
                if (!ChangeCompanyStatuses(_multiSelectService.GetSelectedCompanies(), status))
                {
                    BulkStatusCombo.SelectedIndex = -1;
                    return;
                }
                ApplicationHistoryChanged?.Invoke(this, EventArgs.Empty);
                BulkStatusCombo.SelectedIndex = -1;

                // UI aufräumen: Häkchen weg und Leiste ausblenden
                _multiSelectService.ClearSelection();
                RefreshMultiSelectVisibility();

                if (MainFrame.Content is CompanyListPage listPage)
                    listPage.RefreshList();

                FinishBulkChange();
            }
        }

        private void FinishBulkChange()
        {
            SaveAllData();
            ApplySorting();
        }

        #endregion

        #region UI, Zoom & Navigation
        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.S) { if (SaveAllData()) MessageBox.Show(Langs.MsgSaved, Langs.MsgInfo, MessageBoxButton.OK, MessageBoxImage.Information); ApplySorting(); e.Handled = true; }
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.N) { AddCompany_Click(this, new RoutedEventArgs()); e.Handled = true; }
            if (e.Key == Key.Delete && !IsUserTyping()) { BulkDelete_Click(this, new RoutedEventArgs()); e.Handled = true; }
        }

        private void Window_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                double? factor = _uiService.GetZoomFactor(e.Delta);
                if (factor.HasValue) ApplyZoom(factor.Value);
                e.Handled = true;
            }
        }

        private void ApplyZoom(double factor)
        {
            TopBarGrid.Margin = ScaleThickness(TopBarGrid.Margin, factor);
            ScaleChildren(TopBarGrid, factor);
            ScaleSidebar(factor);
        }

        private Thickness ScaleThickness(Thickness old, double factor) => new Thickness(old.Left * factor, old.Top * factor, old.Right * factor, old.Bottom * factor);

        private void ScaleChildren(Panel parent, double factor)
        {
            foreach (UIElement child in parent.Children)
            {
                if (child is FrameworkElement fe)
                {
                    if (!double.IsNaN(fe.Width)) fe.Width *= factor;
                    if (!double.IsNaN(fe.Height)) fe.Height *= factor;
                    fe.Margin = ScaleThickness(fe.Margin, factor);
                    if (fe is Control ctrl) ctrl.FontSize *= factor;
                    if (fe is TextBlock tb) tb.FontSize *= factor;

                    if (fe is Panel p) ScaleChildren(p, factor);
                }
            }
        }

        private void ScaleSidebar(double factor)
        {
            SidebarGrid.Width *= factor;
            ScaleChildren(SidebarGrid, factor);
        }

        private bool IsUserTyping() => Keyboard.FocusedElement is TextBox || Keyboard.FocusedElement is RichTextBox;

        private void Quicklink_Click(object sender, RoutedEventArgs e) { if (sender is Button btn && btn.Tag is string url) BrowserService.OpenUrl(url); }
        private void Resume_Click(object sender, RoutedEventArgs e) => _fileService.OpenOrSelectResume();
        private void OpenApplicationsFolder_Click(object sender, RoutedEventArgs e) => _fileService.OpenBewerbungenFolder();

        private void NavigateBack_Click(object sender, RoutedEventArgs e)
        {
            if (!SaveAllData()) return;

            // 3. Sortierung neu berechnen (jetzt steht die geänderte Firma oben)
            ApplySorting();

            // 4. Erst jetzt zurück zur Liste
            NavigationService.NavigateTo(new CompanyListPage(Companies));
        }

        private void AddCompany_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new AddCompany { Owner = this };
            if (dialog.ShowDialog() == true && dialog.Answer != null)
            {
                CompanyService.AddCompany(dialog.Answer);
                SaveAllData();
                ApplySorting();
                NavigationService.NavigateTo(new CompanyElement(dialog.Answer));
            }
        }

        public void ApplySorting()
        {
            if (CompanyService == null || CheckUnappliedTop == null || _isSorting) return;
            try
            {
                _isSorting = true;
                var criteria = GetCurrentSortCriteria();
                var sorted = CompanyService.GetSortedList(criteria);
                Companies.Clear();
                foreach (var c in sorted) Companies.Add(c);
                if (MainFrame.Content is CompanyListPage listPage) listPage.RefreshList();
            }
            finally { _isSorting = false; }
        }

        private void SortComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e) => ApplySorting();
        private void SortTrigger_Click(object sender, RoutedEventArgs e) => ApplySorting();
        private void Settings_Click(object sender, RoutedEventArgs e)
        {
            if (!SaveAllData()) return;
            NavigationService.NavigateTo(new SettingsPage());
        }

        public CompanyService.SortCriteria GetCurrentSortCriteria()
        {
            return new CompanyService.SortCriteria
            {
                Tag = (SortComboBox?.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "DateDesc",
                UnbeworbenOben = CheckUnappliedTop?.IsChecked ?? false,
                AbgelehntUnten = CheckRejectedBottom?.IsChecked ?? false,
                KeineAntwortUnten = CheckNoResponseBottom?.IsChecked ?? false
            };
        }

        internal bool SuppressSaveOnCleanup { get; set; }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            base.OnClosing(e);
            if (!e.Cancel && !SuppressSaveOnCleanup && !SaveAllData())
                e.Cancel = true;
        }
        #endregion
    }
}