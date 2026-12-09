using ApplyDesk.Models;
using System.Windows;

namespace ApplyDesk.Services
{
    internal static class ThemeService
    {
        public static AppThemeMode Current { get; private set; } = AppThemeMode.Light;

        public static void Apply(AppThemeMode mode)
        {
            mode = mode == AppThemeMode.Dark ? AppThemeMode.Dark : AppThemeMode.Light;

            var dictionaries = Application.Current.Resources.MergedDictionaries;

            var palette = new ResourceDictionary
            {
                Source = new Uri(
                    $"/ApplyDesk;component/Resources/Themes/{mode}Theme.xaml",
                    UriKind.Relative)
            };

            // Replace only the palette; shared control templates remain installed.
            var index = dictionaries.ToList().FindIndex(d =>
                d.Source?.OriginalString.EndsWith("LightTheme.xaml", StringComparison.Ordinal) == true
                || d.Source?.OriginalString.EndsWith("DarkTheme.xaml", StringComparison.Ordinal) == true);

            if (index < 0)
                throw new InvalidOperationException("Theme palette is missing.");

            dictionaries[index] = palette;
            Current = mode;
        }
    }
}
