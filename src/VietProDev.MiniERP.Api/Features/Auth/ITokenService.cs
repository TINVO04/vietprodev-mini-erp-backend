using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Auth.Dtos;

namespace VietProDev.MiniERP.Api.Features.Auth;

public interface ITokenService
{
    AuthTokenResponse CreateAccessToken(
        User user,
        IReadOnlyCollection<string> roles);
}
