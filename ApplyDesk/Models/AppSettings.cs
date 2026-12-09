namespace ApplyDesk.Models
{
    public class AppSettings
    {
        public string Language { get; set; } = "en-US"; // Default: English
        public AppThemeMode Theme { get; set; } = AppThemeMode.Light;
    }
}