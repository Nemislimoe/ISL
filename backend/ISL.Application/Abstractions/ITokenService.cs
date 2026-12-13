using ISL.Domain.Entities;

namespace ISL.Application.Abstractions;

public interface ITokenService
{
    string CreateAccessToken(User user, IEnumerable<string> roles);
}