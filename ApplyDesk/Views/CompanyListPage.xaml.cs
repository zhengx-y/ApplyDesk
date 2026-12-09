using ApplyDesk.Models;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Data;

namespace ApplyDesk.Views
{
    public partial class CompanyListPage : Page
    {
        private readonly ObservableCollection<Company> _allCompanies;
        private readonly ListCollectionView _companyView;
        private string _searchQuery = string.Empty;
        private bool _refreshingSearch;

        public Company? SelectedCompany => CompanyListBox.SelectedItem as Company;

        public CompanyListPage(ObservableCollection<Company> companies)
        {
            InitializeComponent();
            _allCompanies = companies;

            // A private view filters the display without changing the saved collection.
            _companyView = new ListCollectionView(_allCompanies);
            _companyView.Filter = item => item is Company company && MatchesSearch(company);
            CompanyListBox.ItemsSource = _companyView;
            CompanySearchBox.TextChanged += CompanySearchBox_TextChanged;
        }

        private bool MatchesSearch(Company company) =>
            _searchQuery.Length == 0 ||
            (company.Name?.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase) ?? false);

        private void CompanySearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            _searchQuery = CompanySearchBox.Text.Trim();
            _refreshingSearch = true;
            try
            {
                // Bulk actions must not affect companies hidden by the search.
                foreach (var company in _allCompanies)
                    if (company.IsSelectedForAction && !MatchesSearch(company))
                        company.IsSelectedForAction = false;

                _companyView.Refresh();
            }
            finally { _refreshingSearch = false; }

            if (Application.Current.MainWindow is MainWindow main)
                main.RefreshMultiSelectVisibility();
        }

        private void ClearCompanySearch_Click(object sender, RoutedEventArgs e)
        {
            CompanySearchBox.Clear();
            CompanySearchBox.Focus();
        }

        /// <summary>
        /// Erzwingt eine visuelle Aktualisierung der Liste.
        /// </summary>
        public void RefreshList()
        {
            if (CompanyListBox.Items != null)
            {
                CompanyListBox.Items.Refresh();
            }
        }

        private void CompanyListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (SelectedCompany != null && Application.Current.MainWindow is MainWindow main)
            {
                main.NavigationService.NavigateTo(new CompanyElement(SelectedCompany));
            }
        }

        private void StatusComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Triggert nur bei Benutzerinteraktion
            if (!_refreshingSearch && e.AddedItems.Count > 0 && e.RemovedItems.Count > 0)
            {
                if (Application.Current.MainWindow is MainWindow main)
                {
                    main.SaveAllData();
                    main.ApplySorting();

                    // Wichtig: Auch hier prüfen, ob die Leiste ein/ausgeblendet werden muss
                    main.RefreshMultiSelectVisibility();
                }
            }
        }

        /// <summary>
        /// DIESER NAME MUSS MIT DEM XAML (Click="SelectionCheckBox_Click") ÜBEREINSTIMMEN
        /// </summary>
        private void SelectionCheckBox_Click(object sender, RoutedEventArgs e)
        {
            if (Application.Current.MainWindow is MainWindow mw)
            {
                // Aktualisiert sofort die Sichtbarkeit der Mass-Select-Leiste im MainWindow
                mw.RefreshMultiSelectVisibility();
            }
        }
    }
}