namespace SmkDoc.Application.Common.Exceptions;

public enum WorkerRetryPolicy
{
    Terminal = 0,
    Transient = 1,
    ReQueue = 2,
}
