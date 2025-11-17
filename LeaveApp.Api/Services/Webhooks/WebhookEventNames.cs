namespace LeaveApp.Api.Services.Webhooks;

public static class WebhookEventNames
{
    public const string UserCreated = "user.created";
    public const string UserRolesUpdated = "user.roles.updated";
    public const string UserCoordinatorAssigned = "user.coordinator.assigned";
    public const string LeaveRequestCreated = "leave.request.created";
    public const string LeaveRequestUpdated = "leave.request.updated";
    public const string LeaveRequestApproved = "leave.request.approved";
    public const string LeaveRequestDenied = "leave.request.denied";
}
