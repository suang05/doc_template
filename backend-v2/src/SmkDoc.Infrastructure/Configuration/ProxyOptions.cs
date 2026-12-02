using System.Collections.ObjectModel;
using System.ComponentModel.DataAnnotations;

namespace SmkDoc.Infrastructure.Configuration;

public sealed class ProxyOptions
{
    public const string SectionName = "Security:Proxy";

    [Range(0, 10)]
    public int ForwardLimit { get; init; } = 1;

    public Collection<string> KnownProxies { get; } = [];

    public Collection<string> KnownNetworks { get; } = [];
}
