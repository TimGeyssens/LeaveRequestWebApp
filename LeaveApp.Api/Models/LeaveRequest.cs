using System.ComponentModel.DataAnnotations;

namespace LeaveApp.Api.Models
{

    public class LeaveRequest
    {
        public int RequestID { get; set; }
        public int UserID { get; set; }
        public int LeaveTypeID { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public bool IsHalfDayStart { get; set; }
        public bool IsHalfDayEnd { get; set; }
        public string HalfDayStartType { get; set; }
        public string HalfDayEndType { get; set; }
        public string Status { get; set; }
        public string Comment { get; set; }
        public DateTime CreatedAt { get; set; }
    }

}





