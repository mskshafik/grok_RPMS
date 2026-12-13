namespace Rpms.Web.Services;

public class WorkflowService
{
    private readonly AppDbContext _db;
    private readonly AppConfig _config;
    public WorkflowService(AppDbContext db, AppConfig config)
    {
        _db = db;
        _config = config;
    }

    public async Task<string> NextComplaintNumber()
    {
        int year = Clock.Today.Year;
        int count = await _db.Complaints.CountAsync(c => c.CreatedAt.Year == year);
        return $"BL-{year}-{(count + 1):000}";
    }

    public async Task<string> NextOrderNumber()
    {
        int year = Clock.Today.Year;
        int count = await _db.WorkOrders.CountAsync(o => o.CreatedAt.Year == year);
        return $"WO-{year}-{(count + 1):000}";
    }

    public async Task<WorkOrder> OpenOrder(
        NetworkElement element,
        OrderSource source,
        int? sourceRefId,
        TreatKind treatment,
        string title,
        decimal area,
        string contractor,
        int? contractId,
        DateTime? due,
        int userId,
        string? notes = null)
    {
        var order = new WorkOrder
        {
            Number = await NextOrderNumber(),
            Title = title,
            ElementId = element.Id,
            Source = source,
            SourceRefId = sourceRefId,
            Status = OrderStatus.InProgress,
            Treatment = treatment,
            Contractor = contractor,
            ContractId = contractId,
            PlannedArea = area <= 0 ? element.AreaM2 : area,
            CreatedAt = Clock.Now,
            DueAt = due ?? Clock.Today.AddDays(14),
            CreatedByUserId = userId,
            ProgressPct = 0,
            Notes = notes ?? ""
        };
        _db.WorkOrders.Add(order);
        await _db.SaveChangesAsync();
        return order;
    }

    public async Task Complete(WorkOrder order, decimal executedArea, int userId)
    {
        var element = await _db.Elements.FirstAsync(e => e.Id == order.ElementId);
        order.Status = OrderStatus.Completed;
        order.ProgressPct = 100;
        order.ExecutedArea = executedArea <= 0 ? order.PlannedArea : executedArea;
        order.CompletedAt = Clock.Now;
        var contractRef = order.ContractId is int cid
            ? await _db.Contracts.Where(c => c.Id == cid).Select(c => c.Number).FirstOrDefaultAsync()
            : null;
        ElementCondition.ApplyTreatment(element, order.Treatment, Clock.Now, contractRef);

        if (order.Source == OrderSource.Complaint && order.SourceRefId is int complaintId)
        {
            var complaint = await _db.Complaints.FirstOrDefaultAsync(c => c.Id == complaintId);
            if (complaint is not null && complaint.Status != TicketStatus.Closed)
            {
                complaint.Status = TicketStatus.Closed;
                complaint.ClosedAt = Clock.Now;
                complaint.RespondedAt ??= Clock.Now;
                complaint.WorkOrderId = order.Id;
            }
        }
        else
        {
            var linked = await _db.Complaints.FirstOrDefaultAsync(c => c.WorkOrderId == order.Id);
            if (linked is not null && linked.Status != TicketStatus.Closed)
            {
                linked.Status = TicketStatus.Closed;
                linked.ClosedAt = Clock.Now;
                linked.RespondedAt ??= Clock.Now;
            }
        }

        if (order.Source == OrderSource.Plan && order.SourceRefId is int itemId)
        {
            var item = await _db.PlanItems.FirstOrDefaultAsync(i => i.Id == itemId);
            if (item is not null)
            {
                item.Status = ItemStatus.Executed;
                item.WorkOrderId = order.Id;
            }
        }
        else
        {
            var item = await _db.PlanItems.FirstOrDefaultAsync(i => i.WorkOrderId == order.Id);
            if (item is not null) item.Status = ItemStatus.Executed;
        }

        if (order.Source == OrderSource.Preventive && order.SourceRefId is int scheduleId)
        {
            var schedule = await _db.Schedules.FirstOrDefaultAsync(s => s.Id == scheduleId);
            if (schedule is not null)
            {
                schedule.LastDone = Clock.Today;
                schedule.NextDue = Clock.Today.AddMonths(Math.Max(1, schedule.IntervalMonths));
            }
        }

        if (order.Source == OrderSource.Asset && order.SourceRefId is int assetId)
        {
            var asset = await _db.Assets.FirstOrDefaultAsync(a => a.Id == assetId);
            if (asset is not null)
            {
                var previous = asset.Condition;
                asset.Condition = AssetState.Good;
                asset.LastInspectionAt = Clock.Now;
                _db.AssetChecks.Add(new AssetCheck
                {
                    AssetId = asset.Id,
                    At = Clock.Now,
                    Previous = previous,
                    Current = AssetState.Good,
                    Notes = "أُغلق مع إكمال أمر الصيانة",
                    UserId = userId
                });
            }
        }
    }

    public async Task<int> DefaultSla(TicketPriority priority) => await _config.Sla(priority);
}
