using System.Net;

namespace SmkDoc.Infrastructure.Security;

public sealed record ValidatedEndpoint(string OriginalHost, IPAddress PinnedIp, int Port);
