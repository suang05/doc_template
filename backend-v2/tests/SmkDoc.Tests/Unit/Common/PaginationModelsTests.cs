using SmkDoc.Api.Contracts.Common;
using SmkDoc.Application.Common.Models;
using Xunit;

namespace SmkDoc.Tests.Unit.Common;

public sealed class PaginationModelsTests
{
    [Fact]
    public void PagedApiResponse_FromPagedResult_ComputesExactPaginationMetadata()
    {
        var result = new PagedResult<string>(["a", "b"], Page: 2, PageSize: 20, TotalCount: 45);

        var response = PagedApiResponse<string>.From(result);

        Assert.Equal(2, response.Data.Count);
        Assert.Equal(2, response.Meta.Page);
        Assert.Equal(20, response.Meta.PageSize);
        Assert.Equal(45, response.Meta.TotalCount);
        Assert.Equal(3, response.Meta.TotalPages);
        Assert.True(response.Meta.HasNextPage);
        Assert.True(response.Meta.HasPreviousPage);
    }

    [Fact]
    public void CursorPagedApiResponse_FromCursorPagedResult_PreservesCursorAndHasMore()
    {
        var result = new CursorPagedResult<string>(["item-1"], NextCursor: "opaque-token", Limit: 50, HasMore: true);

        var response = CursorPagedApiResponse<string>.From(result);

        Assert.Single(response.Data);
        Assert.Equal("opaque-token", response.Meta.NextCursor);
        Assert.Equal(50, response.Meta.Limit);
        Assert.True(response.Meta.HasMore);
    }
}
