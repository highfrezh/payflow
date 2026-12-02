using System.ComponentModel.DataAnnotations;

namespace PayFlow.Api.Contracts;

public sealed record CreateWalletRequest(
    [param: Required, StringLength(3, MinimumLength = 3)] string Currency = "NGN");

public sealed record WalletResponse(Guid Id, Guid UserId, string Currency, decimal Balance);
