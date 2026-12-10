using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ApplyDesk.Services;
using ApplyDesk.Resources.Languages;

namespace ApplyDesk.Views
{
    public partial class ApplicationHistoryControl : UserControl
    {
        private readonly ApplicationHistoryService _history = new(new FileService());
        private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(15) };
        private MainWindow? _main;
        private DateOnly _day;
        private readonly HashSet<DateOnly> _expanded = new();
        private bool _initial = true;
        public ApplicationHistoryControl()
        {
            InitializeComponent();
            _timer.Tick += (_, _) => { if (_day != DateOnly.FromDateTime(DateTime.Now)) Refresh(); };
        }
        private void Control_Loaded(object sender, RoutedEventArgs e)
        {
            if (_main != null) return;
            _main = Window.GetWindow(this) as MainWindow;
            if (_main != null) _main.ApplicationHistoryChanged += HistoryChanged;
            Refresh();
            _timer.Start();
        }
        private void Control_Unloaded(object sender, RoutedEventArgs e)
        {
            _timer.Stop();
            if (_main != null) _main.ApplicationHistoryChanged -= HistoryChanged;
            _main = null;
        }
        private void Toggle_Changed(object sender, RoutedEventArgs e)
        {
            if (HistoryBody != null) HistoryBody.Visibility = HistoryToggle.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        }
        private void HistoryChanged(object? sender, EventArgs e) => Refresh();
        private static TextBlock Text(string value, string brush)
        {
            var text = new TextBlock { Text = value, TextWrapping = TextWrapping.Wrap };
            text.SetResourceReference(TextBlock.ForegroundProperty, brush);
            return text;
        }
        private void Refresh()
        {
            _day = DateOnly.FromDateTime(DateTime.Now);
            DaysPanel.Children.Clear();
            try
            {
                var entries = _history.Load();
                var stats = ApplicationHistoryService.Calculate(entries, _day);
                TodayCount.Text = stats.Today.ToString();
                AllCount.Text = stats.AllTime.ToString();
                BestCount.Text = stats.BestDayCount.ToString();
                BestDate.Text = stats.BestDayDate?.ToString("d", CultureInfo.CurrentCulture) ?? "—";
                if (_initial) { _expanded.Add(_day); _initial = false; }
                if (entries.Count == 0) DaysPanel.Children.Add(Text(Langs.HistoryEmpty, "MutedBrush"));
                foreach (var day in ApplicationHistoryService.GroupByDay(entries))
                {
                    var expander = new Expander { Header = $"{day.Date.ToString("d", CultureInfo.CurrentCulture)}   ·   {day.Entries.Count}", IsExpanded = _expanded.Contains(day.Date), Margin = new Thickness(0,0,0,6), Padding = new Thickness(6) };
                    expander.SetResourceReference(Control.ForegroundProperty, "TextBrush");
                    expander.SetResourceReference(Control.BackgroundProperty, "SurfaceBrush");
                    var list = new StackPanel { Margin = new Thickness(8,4,4,4) };
                    foreach (var entry in day.Entries)
                    {
                        var text = Text($"{entry.SubmittedAt:HH:mm}   {entry.CompanyName}", "TextBrush");
                        text.Margin = new Thickness(0,3,0,3);
                        var row = new DockPanel { LastChildFill = true };
                        var remove = new Button { Content = "×", Width = 26, Height = 26, Margin = new Thickness(4,0,0,0), ToolTip = Langs.HistoryDeleteRecord };
                        remove.SetResourceReference(FrameworkElement.StyleProperty, "ApplyDeskDangerButton");
                        System.Windows.Automation.AutomationProperties.SetName(remove, Langs.HistoryDeleteRecord);
                        remove.Click += (_, _) => _main?.DeleteHistoryRecord(entry.Id);
                        DockPanel.SetDock(remove, Dock.Right);
                        row.Children.Add(remove);
                        row.Children.Add(text);
                        list.Children.Add(row);
                    }
                    expander.Content = list;
                    expander.Expanded += (_, _) => _expanded.Add(day.Date);
                    expander.Collapsed += (_, _) => _expanded.Remove(day.Date);
                    DaysPanel.Children.Add(expander);
                }
            }
            catch (Exception ex)
            {
                TodayCount.Text = AllCount.Text = BestCount.Text = "—";
                BestDate.Text = "—";
                DaysPanel.Children.Clear();
                DaysPanel.Children.Add(Text(ex.Message, "ErrorBrush"));
            }
        }
    }
}
