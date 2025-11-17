namespace LeaveApp.Api.Models
{
    public class WebhookSubscription
    {
        public int WebhookSubscriptionID { get; set; }
        public string Event { get; set; } = string.Empty;
        public string Url { get; set; } = string.Empty;
        public string? Secret { get; set; }
        public bool IsActive { get; set; } = true;
        public string? Description { get; set; }
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
