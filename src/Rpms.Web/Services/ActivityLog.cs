namespace Rpms.Web.Services;

public class ActivityLog
{
    private readonly AppDbContext _db;
    public ActivityLog(AppDbContext db) => _db = db;

    public void Add(ClaimsPrincipal user, string action, string entity, string entityId, string details)
    {
        _db.Activities.Add(new ActivityEntry
        {
            UserId = user.Id(),
            UserName = user.Identity?.Name ?? "",
            Action = action,
            Entity = entity,
            EntityId = entityId,
            Details = details,
            At = Clock.Now
        });
    }

    public async Task WriteAsync(ClaimsPrincipal user, string action, string entity, string entityId, string details)
    {
        Add(user, action, entity, entityId, details);
        await _db.SaveChangesAsync();
    }

    public void Record(int? userId, string userName, string action, string entity, string entityId, string details)
    {
        _db.Activities.Add(new ActivityEntry
        {
            UserId = userId,
            UserName = userName ?? "",
            Action = action,
            Entity = entity,
            EntityId = entityId ?? "",
            Details = details ?? "",
            At = Clock.Now
        });
    }
}
