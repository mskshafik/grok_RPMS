namespace Rpms.Domain;

public enum AppRole
{
    Admin = 1,
    Manager = 2,
    Engineer = 3,
    Inspector = 4,
    Viewer = 5
}

public enum ElementKind
{
    Section = 1,
    Intersection = 2,
    Region = 3,
    LocalStreet = 4
}

public enum RoadClass
{
    A = 1,
    B = 2,
    C = 3,
    D = 4
}

public enum SurfaceKind
{
    Asphalt = 1,
    Concrete = 2,
    Block = 3,
    Unpaved = 4
}

public enum OpStatus
{
    Active = 1,
    Inactive = 2
}

public enum CondBand
{
    Unknown = 0,
    Excellent = 1,
    Good = 2,
    Acceptable = 3,
    Poor = 4
}

public enum CondSource
{
    None = 0,
    Gis = 1,
    Pci = 2,
    Pcr = 3,
    Blend = 4,
    Treatment = 5
}

public enum AssetKind
{
    Sign = 1,
    Marking = 2,
    Lighting = 3,
    Drainage = 4,
    Barrier = 5,
    Sidewalk = 6,
    Manhole = 7
}

public enum AssetState
{
    Good = 1,
    Acceptable = 2,
    Poor = 3,
    Failed = 4
}

public enum TicketPriority
{
    Critical = 1,
    High = 2,
    Medium = 3,
    Low = 4
}

public enum TicketStatus
{
    New = 1,
    InProgress = 2,
    Converted = 3,
    Closed = 4
}

public enum TicketKind
{
    Pothole = 1,
    Drainage = 2,
    Lighting = 3,
    Marking = 4,
    Crack = 5,
    Other = 6
}

public enum OrderStatus
{
    Draft = 1,
    InProgress = 2,
    Completed = 3,
    Cancelled = 4
}

public enum OrderSource
{
    Manual = 0,
    Complaint = 1,
    Preventive = 2,
    Asset = 3,
    Plan = 4
}

public enum CostKind
{
    Labor = 1,
    Equipment = 2,
    Material = 3
}

public enum ItemStatus
{
    Proposed = 1,
    Approved = 2,
    InExecution = 3,
    Executed = 4,
    Rejected = 5
}

public enum BatchStatus
{
    Imported = 1,
    InReview = 2,
    Verified = 3,
    Accepted = 4,
    Rejected = 5
}

public enum TreatKind
{
    Monitor = 0,
    CrackSeal = 1,
    ThinOverlay = 2,
    MillOverlay = 3,
    Reconstruction = 4,
    Patching = 5,
    Preventive = 6
}

public enum LaneDir
{
    Northbound = 1,
    Southbound = 2,
    Eastbound = 3,
    Westbound = 4
}

public enum LaneUse
{
    Through = 1,
    Turn = 2,
    Shoulder = 3
}
