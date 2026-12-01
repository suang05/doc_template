using System.Diagnostics.CodeAnalysis;

namespace SmkDoc.Api.Contracts.Common;

[ExcludeFromCodeCoverage]
public sealed record ApiResponse<T>(T Data);
