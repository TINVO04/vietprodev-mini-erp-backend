using Microsoft.EntityFrameworkCore;

namespace VietProDev.MiniERP.Api.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
}
