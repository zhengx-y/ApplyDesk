using System.ComponentModel;

namespace ApplyDesk.Models
{
    public enum ApplicationStatus
    {
        Unbeworben,
        Beworben,
        KeineAntwort,
        Eingeladen,
        Abgelehnt,
        Zusage
    }

    public static class ApplicationStatusExtensions
    {
        public static string ToDisplayName(this ApplicationStatus status)
        {
            // Holt den Text direkt aus der Langs.resx (und damit automatisch die richtige Sprache)
            return ApplyDesk.Resources.Languages.Langs.ResourceManager.GetString("Status" + status.ToString()) ?? status.ToString();
        }
    }
}