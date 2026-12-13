namespace ISL.Application.Profile;

public interface IAccountService
{
    Task<DeleteAccountResult> DeleteAsync(Guid userId, DeleteAccountRequest request, CancellationToken ct = default);
}