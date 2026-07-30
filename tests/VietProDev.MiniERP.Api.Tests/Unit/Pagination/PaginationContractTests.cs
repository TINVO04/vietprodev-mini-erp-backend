using VietProDev.MiniERP.Api.Common.Pagination;

namespace VietProDev.MiniERP.Api.Tests;

public sealed class PaginationContractTests
{
    [Fact]
    public void PaginatedResponse_Create_ComputesMetadata()
    {
        var response = PaginatedResponse<int>.Create([21, 22], 3, 10, 22);

        Assert.Equal([21, 22], response.Items);
        Assert.Equal(3, response.Page);
        Assert.Equal(10, response.Limit);
        Assert.Equal(22, response.TotalItems);
        Assert.Equal(3, response.TotalPages);
        Assert.True(response.HasPreviousPage);
        Assert.False(response.HasNextPage);
    }

    [Fact]
    public void PaginatedResponse_Create_EmptyPageKeepsRequestedPage()
    {
        var response = PaginatedResponse<int>.Create([], 2, 20, 0);

        Assert.Empty(response.Items);
        Assert.Equal(2, response.Page);
        Assert.Equal(0, response.TotalPages);
        Assert.True(response.HasPreviousPage);
        Assert.False(response.HasNextPage);
    }
}
