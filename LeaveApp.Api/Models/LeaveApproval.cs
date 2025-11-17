namespace LeaveApp.Api.Models
{
    public class LeaveApproval
    {
        public int ApprovalID { get; set; }
        public int RequestID { get; set; }
        public int ApproverID { get; set; }
        public string Decision { get; set; }
        public DateTime DecisionDate { get; set; }
        public string Comment { get; set; }
    }
}
