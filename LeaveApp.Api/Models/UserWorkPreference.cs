namespace LeaveApp.Api.Models
{

    public class UserWorkPreference
    {
        public int PreferenceID { get; set; }
        public int UserID { get; set; }
        public int DepartmentID { get; set; }
        public int DayOfWeek { get; set; } // 0 = zondag, 6 = zaterdag
        public bool IsAvailable { get; set; } = true;
        public TimeSpan StartHour { get; set; } = new TimeSpan(8, 0, 0);
        public TimeSpan EndHour { get; set; } = new TimeSpan(17, 0, 0);
    }

}
