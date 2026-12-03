namespace SmkDoc.Domain.Rendering;

public enum DocumentJobStatus
{
    None = 0,
    Queued = 1,
    Running = 2,
    Succeeded = 3,
    PartiallySucceeded = 4,
    Failed = 5,
    Canceled = 6,
}
