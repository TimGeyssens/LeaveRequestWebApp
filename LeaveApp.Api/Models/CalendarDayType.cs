namespace LeaveApp.Api.Models
{
    public class CalendarDayType
    {

        public int CalendarDayTypeID { get; set; }
        public DateTime Date { get; set; }
        public string Type { get; set; } // "Weekday", "Weekend", "Holiday", etc.
        public string Description { get; set; }

    }
}
