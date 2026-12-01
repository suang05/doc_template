namespace SmkDoc.Application.Common.Models;

public enum IdempotencyStatus
{
    None = 0,
    InProgress = 1,
    Completed = 2,
}
