using Microsoft.Extensions.Options;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Infrastructure.Configuration;

namespace SmkDoc.Infrastructure.Security;

public sealed class EgressRuntimePolicy(IOptions<EgressPolicyOptions> options) : IEgressRuntimePolicy
{
    public bool AllowInsecureHttpWebhooks => options.Value.AllowPrivateNetworkInDev;
}
