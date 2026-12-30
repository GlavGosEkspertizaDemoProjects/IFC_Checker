using Microsoft.AspNetCore.SignalR;

namespace IfcChecker.Services;

/// <summary>
/// SignalR Hub для real-time уведомлений о статусе проверки.
/// </summary>
public class ValidationHub : Hub
{
    public async Task JoinJobGroup(Guid jobId)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, jobId.ToString());
    }

    public async Task LeaveJobGroup(Guid jobId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, jobId.ToString());
    }
}