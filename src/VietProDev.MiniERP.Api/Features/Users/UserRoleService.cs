using Microsoft.EntityFrameworkCore;
using Npgsql;
using VietProDev.MiniERP.Api.Common.Authorization;
using VietProDev.MiniERP.Api.Common.Exceptions;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Users.Dtos;

namespace VietProDev.MiniERP.Api.Features.Users;

public sealed class UserRoleService(
    AppDbContext dbContext,
    ILogger<UserRoleService> logger) : IUserRoleService
{
    public async Task<UserRoleResponse> AssignRoleAsync(
        Guid userId,
        AssignRoleRequest request,
        CancellationToken cancellationToken = default)
    {
        var user = await dbContext.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == userId, cancellationToken)
            ?? throw new NotFoundException($"User '{userId}' was not found.");

        if (!user.IsActive)
        {
            throw new ConflictException("Role cannot be assigned to an inactive user.");
        }

        var role = await dbContext.Roles
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == request.RoleId, cancellationToken)
            ?? throw new NotFoundException($"Role '{request.RoleId}' was not found.");

        if (!SystemRoles.All.Contains(role.Name))
        {
            throw new ConflictException("Only canonical system roles can be assigned.");
        }

        var existingAssignment = await dbContext.UserRoles
            .AsNoTracking()
            .SingleOrDefaultAsync(
                userRole => userRole.UserId == userId && userRole.RoleId == role.Id,
                cancellationToken);

        if (existingAssignment is not null)
        {
            return MapToResponse(user, role, existingAssignment.AssignedAtUtc);
        }

        var assignedAtUtc = DateTimeOffset.UtcNow;
        dbContext.UserRoles.Add(new UserRole
        {
            UserId = user.Id,
            RoleId = role.Id,
            AssignedAtUtc = assignedAtUtc
        });

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: "PK_user_roles"
            })
        {
            dbContext.ChangeTracker.Clear();

            assignedAtUtc = await dbContext.UserRoles
                .AsNoTracking()
                .Where(userRole => userRole.UserId == userId && userRole.RoleId == role.Id)
                .Select(userRole => userRole.AssignedAtUtc)
                .SingleAsync(cancellationToken);
        }

        logger.LogInformation(
            "Role {RoleName} was assigned to user {UserId}.",
            role.Name,
            user.Id);

        return MapToResponse(user, role, assignedAtUtc);
    }

    private static UserRoleResponse MapToResponse(
        User user,
        Role role,
        DateTimeOffset assignedAtUtc) =>
        new(
            user.Id,
            user.Email,
            role.Id,
            role.Name,
            assignedAtUtc);
}
