namespace LeaveApp.Api.Models
{
    public class UserPreferenceSettings
    {
        public int SettingsID { get; set; }
        public int UserID { get; set; }
        public bool IncludeHolidays { get; set; } = false;
    }
}
