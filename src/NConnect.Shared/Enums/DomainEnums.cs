namespace NConnect.Shared.Enums;

public enum WorkArrangement
{
    Remote = 1,
    Hybrid = 2,
    Office = 3
}

public enum EmploymentType
{
    FullTime = 1,
    Contract = 2,
    PartTime = 3
}

public enum VacancyStatus
{
    Open = 1,
    OnHold = 2,
    Filled = 3,
    Cancelled = 4,
    Closed = 5
}

public enum AvailabilityStatus
{
    ActivelyLooking = 1,
    Interviewing = 2,
    OfferReceived = 3,
    NotLooking = 4
}

public enum AccountStatus
{
    Active = 1,
    Disabled = 2,
    Pending = 3
}

public enum PostType
{
    JobOpening = 1,
    LookingForJob = 2
}
