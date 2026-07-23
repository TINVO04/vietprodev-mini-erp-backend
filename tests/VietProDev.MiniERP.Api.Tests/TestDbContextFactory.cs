using Microsoft.EntityFrameworkCore;
using VietProDev.MiniERP.Api.Data;

namespace VietProDev.MiniERP.Api.Tests;

internal static class TestDbContextFactory
{
    public static AppDbContext Create()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new AppDbContext(options);
    }
}
