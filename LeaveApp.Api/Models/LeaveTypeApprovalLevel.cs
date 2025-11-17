namespace LeaveApp.Api.Models
{

    public class LeaveTypeApprovalLevel
    {
        public int LeaveTypeApprovalLevelID { get; set; }
        public int LeaveTypeID { get; set; }
        public int MinimumRoleLevel { get; set; }
    }

}
