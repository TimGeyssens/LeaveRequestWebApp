namespace LeaveApp.Api.Models
{

    public class DepartmentCapacity
    {
        public int CapacityID { get; set; }
        public int DepartmentID { get; set; }
        public int DayOfWeek { get; set; }
        public int MinimumCapacity { get; set; }
    }

}
