namespace SmkDoc.Application.Common.Interfaces;

public interface IEgressRuntimePolicy
{
    bool AllowInsecureHttpWebhooks { get; }
}
