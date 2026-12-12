using System;
using System.Security.Claims;
using System.Threading.Tasks;
using backend.HelperClasses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;

namespace backend.Hubs;

// Keeps a real-time SignalR connection open so the backend can notify each signed-in user immediately.
// Protected by authoritative cookie authentication.
[Authorize(AuthenticationSchemes = "CompanyCookie")]
public class NotificationHub : Hub
{
    private readonly ILogger<NotificationHub> _logger;

    public NotificationHub(ILogger<NotificationHub> logger)
    {
        _logger = logger;
    }

    // Builds a private SignalR group name from the signed-in user's ID.
    public static string GetUserGroup(string userId) => $"user_{userId.Trim().ToLowerInvariant()}";

    // Identifies a newly connected user and adds that connection to the user's private group.
    public override async Task OnConnectedAsync()
    {
        var httpCtx = Context.GetHttpContext();
        string? userId = null;

        if (Context.User?.Identity?.IsAuthenticated == true)
        {
            userId = Context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        }

        if (string.IsNullOrWhiteSpace(userId) && httpCtx != null && APIHelper.TryGetAuthenticatedUserId(httpCtx, out var resolvedUserId))
        {
            userId = resolvedUserId;
        }

        if (string.IsNullOrWhiteSpace(userId))
        {
            _logger.LogWarning("Rejecting unauthenticated SignalR client connection {ConnectionId}", Context.ConnectionId);
            Context.Abort();
            return;
        }

        var groupName = GetUserGroup(userId);
        await Groups.AddToGroupAsync(Context.ConnectionId, groupName);
        _logger.LogInformation("SignalR client {ConnectionId} authenticated as user '{UserId}' joined group {GroupName}",
            Context.ConnectionId, userId, groupName);

        await base.OnConnectedAsync();
    }

    // Removes a disconnected client from the private group when the user identity is available.
    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var httpCtx = Context.GetHttpContext();
        string? userId = null;

        if (Context.User?.Identity?.IsAuthenticated == true)
        {
            userId = Context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        }

        if (string.IsNullOrWhiteSpace(userId) && httpCtx != null && APIHelper.TryGetAuthenticatedUserId(httpCtx, out var resolvedUserId))
        {
            userId = resolvedUserId;
        }

        if (!string.IsNullOrWhiteSpace(userId))
        {
            var groupName = GetUserGroup(userId);
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, groupName);
        }

        await base.OnDisconnectedAsync(exception);
    }
}
